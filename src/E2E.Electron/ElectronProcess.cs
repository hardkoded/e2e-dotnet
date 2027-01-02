// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine.Cdp;

namespace E2E.Electron;

/// <summary>What a launch starts. Upstream's <c>LaunchCommand</c> in <c>launcher.ts</c>.</summary>
public sealed record LaunchCommand(
    string Executable,
    IReadOnlyList<string> Args,
    string Cwd,
    IReadOnlyDictionary<string, string> Env
);

/// <summary>
/// How the app's process ended. Upstream's <c>ProcessExit</c>. .NET-only: <see cref="Signal"/> is always null, because .NET reports a
/// process killed by a signal as the exit code <c>128 + signal</c>.
/// </summary>
public sealed record ProcessExit(int? Code, string? Signal);

/// <summary>
/// Starts the Electron binary and holds its process: the DevTools pipe to its windows, the address of its main process's inspector once it
/// prints one, what it wrote to stderr, and the kill that takes its whole process tree. Port of upstream's <c>launcher.ts</c>
/// (<c>ElectronProcess</c> and its free functions, here static members). The DevTools pipe is Unix-only for now: a .NET process cannot pass
/// the two extra descriptors Chromium reads, so the start goes through <c>sh</c>, which maps the child's stdin and stdout to fd 3 and 4.
/// </summary>
public sealed partial class ElectronProcess
{
    /// <summary>How many of the app's last stderr lines a failed launch can quote.</summary>
    private const int StderrLines = 50;

    /// <summary>How long a process that exited gets to hand over the rest of its stderr, in milliseconds.</summary>
    private const int StderrDrainMs = 500;

    /// <summary>The apps still running, which the exit of this process kills. Upstream's <c>running</c>.</summary>
    private static readonly ConcurrentDictionary<ElectronProcess, byte> s_running = new();

    /// <summary>How long <c>ps</c> may take to list the processes, in milliseconds. Upstream's <c>PS_MS</c>.</summary>
    private const int PsMs = 5_000;

    private const string UserDataDirSwitch = "--user-data-dir=";

    private static int s_exitHookInstalled;

    private readonly string? _userDataSwitch;

    private readonly List<string> _stderr = [];

    // The line stderr has not ended yet: only its length and whether it holds more than space, which is all a failure shows.
    private int _unfinished;
    private bool _unfinishedShows;
    private readonly List<Action> _waitingHandlers = [];
    private readonly IElectronChild _child;
    private readonly TaskCompletionSource<ProcessExit> _exited = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private readonly TaskCompletionSource<string> _inspector = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _gate = new();
    private ProcessExit? _exit;
    private bool _finishing;
    private volatile bool _ready;
    private bool _childDisposed;

    /// <summary>Starts <paramref name="command"/>.</summary>
    public ElectronProcess(LaunchCommand command)
    {
        KillAtExit();
        _userDataSwitch = command.Args.FirstOrDefault(argument =>
            argument.StartsWith(UserDataDirSwitch, StringComparison.Ordinal)
        );
        Browser = new Connection(new ClosedTransport());
        try
        {
            _child = OperatingSystem.IsWindows()
                ? WindowsChild.Start(
                    command.Executable,
                    ProcessArguments(command.Args),
                    command.Cwd,
                    command.Env,
                    OnExited
                )
                : StartUnix(command);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SpawnError = error;
            _child = new ClosedChild();
            _inspector.TrySetCanceled();
            Finish(new ProcessExit(null, null));
            return;
        }

        s_running[this] = 0;
        Browser = new Connection(Transports.PipeTransport(_child.StandardInput, _child.StandardOutput));
        _ = ReadStderrAsync();
        _ready = true;
        bool ended;
        lock (_gate)
        {
            // Under the gate that also guards the disposal in Finish: a child disposed already has had its exit handled.
            ended = !_childDisposed && _child.HasExited;
        }

        if (ended)
        {
            OnExited();
        }
    }

    /// <summary>The DevTools protocol of the app's browser process, over the pipe.</summary>
    public Connection Browser { get; private set; }

    /// <summary>Completes when the process ends, however it does; a binary that cannot be started ends at once.</summary>
    public Task<ProcessExit> Exited => _exited.Task;

    /// <summary>The address of the main process's inspector, once it printed one; never completes for an app that opens none.</summary>
    public Task<string> Inspector => _inspector.Task;

    /// <summary>Why the binary could not be started at all.</summary>
    public Exception? SpawnError { get; private set; }

    /// <summary>Whether the main process printed its inspector's address.</summary>
    public bool InspectorSeen { get; private set; }

    /// <summary>The id of the process the binary started, the app's main process; null for a binary that could not be started. Upstream's <c>pid</c>.</summary>
    public int? Pid => _child.Pid;

    /// <summary>How the process ended, or null while it runs. Upstream's <c>ended</c>.</summary>
    public ProcessExit? Ended
    {
        get
        {
            lock (_gate)
            {
                return _exit;
            }
        }
    }

    /// <summary>The command line an app starts with: the engine's switches, the caller's own (the app path first), then the engine's for the OS. Upstream's <c>processArguments</c>.</summary>
    public static List<string> ProcessArguments(IReadOnlyList<string> args, string? platform = null)
    {
        platform ??= NodePlatform.Current;
        var separator = args.ToList().IndexOf("--");
        return
        [
            .. EngineArguments(separator == -1 ? args : args.Take(separator).ToList(), platform),
            .. args,
            // macOS asks, in a modal alert before the app is ready, whether to reopen the windows of an app that quit uncleanly,
            // as the engine's kills leave it: the launch would wait out its timeout. After the app's own arguments, since Electron
            // takes the first one that is no switch as the app's path. Two arguments, both left in the app's argv, the YES no switch: macOS
            // reads no one-argument form (`-ApplePersistenceIgnoreState=YES` sets nothing on Electron 45).
            .. platform == "darwin" ? new[] { "-ApplePersistenceIgnoreState", "YES" } : [],
        ];
    }

    /// <summary>The last lines the app wrote to stderr, in order, without back-to-back repeats. Upstream's <c>stderrTail</c>.</summary>
    public List<string> StderrTail(int count)
    {
        lock (_gate)
        {
            var distinct = _stderr.Where((line, index) => index == 0 || line != _stderr[index - 1]).ToList();
            var tail = distinct.Skip(Math.Max(0, distinct.Count - count)).ToList();
            // Only the length: the run's redaction matches whole secrets, not a line cut short.
            if (_unfinishedShows)
            {
                tail.Add($"(unfinished last line of {_unfinished} characters not shown)");
            }

            return tail;
        }
    }

    /// <summary>Runs <paramref name="handler"/> when the process is done and waits only for the inspector's client to let go. Upstream's <c>onWaitingForInspector</c>.</summary>
    public void OnWaitingForInspector(Action handler)
    {
        lock (_gate)
        {
            _waitingHandlers.Add(handler);
        }
    }

    /// <summary>Kills the process and every process it started, without waiting for them. Upstream's <c>killNow</c>.</summary>
    public void KillNow()
    {
        // Checked and killed under the gate: Finish cannot dispose the child between the two.
        lock (_gate)
        {
            if (_exit is null)
            {
                KillGroup();
            }
        }
    }

    /// <summary>The switches the engine starts every app with, before the caller's own. Upstream's <c>engineArguments</c>.</summary>
    private static List<string> EngineArguments(IReadOnlyList<string> args, string platform) =>
        [
            // The main process's inspector, on a port of its own choosing, for app.evaluate.
            "--inspect=0",
            // The windows' DevTools protocol on a pipe: no port, so no other process can connect.
            "--remote-debugging-pipe",
            // Captures in sRGB whatever the display: a wide-gamut screen would otherwise give other pixels for the same page.
            .. args.Any(argument => argument.StartsWith("--force-color-profile", StringComparison.Ordinal))
                ? []
                : new[] { "--force-color-profile=srgb" },
            // A window another one covers, or the app keeps hidden, still draws and runs its timers: Chromium would
            // otherwise stop both, and a capture of such a window never returns. Parallel workers cover each other's windows.
            "--disable-backgrounding-occluded-windows",
            "--disable-renderer-backgrounding",
            "--disable-background-timer-throttling",
            .. args.Any(argument => argument.StartsWith("--disable-features", StringComparison.Ordinal))
                ? []
                : new[] { "--disable-features=CalculateNativeWinOcclusion" },
            // Chromium's sandbox needs a setuid helper or user namespaces, which a CI container rarely has.
            .. platform == "linux" && !args.Contains("--no-sandbox") ? new[] { "--no-sandbox" } : [],
        ];

    /// <summary>An app the runner leaves behind when it exits would keep its windows open: every one still running is killed. Upstream's <c>killAtExit</c>.</summary>
    private static void KillAtExit()
    {
        if (Interlocked.Exchange(ref s_exitHookInstalled, 1) == 1)
        {
            return;
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            foreach (var launched in s_running.Keys)
            {
                launched.KillNow();
            }
        };
    }

    /// <summary>
    /// Ends the instance <c>app.relaunch()</c> started: it runs in a group of its own, which no kill of the app's reaches, and it is known by
    /// the user-data switch it was handed on. Upstream's <c>killRelaunched</c>.
    /// </summary>
    private static void KillRelaunched(string userDataSwitch)
    {
        var tracked = s_running.Keys.Select(launched => launched.Pid).ToHashSet();
        foreach (var line in ListProcesses().Split('\n'))
        {
            var match = ProcessLine().Match(line);
            if (
                !match.Success
                || tracked.Contains(int.Parse(match.Groups[2].ValueSpan, CultureInfo.InvariantCulture))
                || !$" {match.Groups[3].Value} ".Contains($" {userDataSwitch} ", StringComparison.Ordinal)
            )
            {
                continue;
            }

            _ = KillRaw(int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture), 9);
        }
    }

    /// <summary>Every process with its id, group and command line, as <c>ps</c> prints them; empty when it cannot be run. .NET-only: upstream's <c>spawnSync</c>.</summary>
    private static string ListProcesses()
    {
        var info = new ProcessStartInfo("ps")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in (string[])["-A", "-ww", "-o", "pid=,pgid=,command="])
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var ps = Process.Start(info)!;
            var output = ps.StandardOutput.ReadToEndAsync();
            _ = ps.StandardError.ReadToEndAsync();
            if (!ps.WaitForExit(PsMs))
            {
                ps.Kill(entireProcessTree: true);
            }

            return output.Wait(PsMs) ? output.Result : "";
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            System.Diagnostics.Trace.TraceWarning($"Could not list the processes of a relaunched app: {error.Message}");
            return "";
        }
    }

    [GeneratedRegex(@"^\s*([0-9]+)\s+([0-9]+)\s(.*)\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex ProcessLine();

    [GeneratedRegex(@"^Debugger listening on (ws://\S+)", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex InspectorListening();

    /// <summary>What the Node inspector prints about itself, which is not the app's output.</summary>
    [GeneratedRegex(
        @"^(Debugger listening on |For help, see: https://nodejs\.org/|Debugger attached\.|Waiting for the debugger to disconnect)",
        RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex InspectorNoise();

    /// <summary>Printed when the process is done and only the inspector's client keeps it alive.</summary>
    [GeneratedRegex("Waiting for the debugger to disconnect", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex InspectorWaiting();

    private IElectronChild StartUnix(LaunchCommand command)
    {
        // Started through `sh`, a binary the OS refuses would be an exit code of the shell, not a failed spawn: it is reported as Node's `spawn` reports it.
        if (
            command.Executable.Contains('/', StringComparison.Ordinal)
            && UnixExecFailure(command.Executable) is { } refusal
        )
        {
            throw new System.ComponentModel.Win32Exception($"spawn {command.Executable} {refusal}");
        }

        var info = new ProcessStartInfo("/bin/sh")
        {
            WorkingDirectory = command.Cwd,
            UseShellExecute = false,
            // stdin carries the engine's commands (fd 3 of the app) and stdout the browser's answers (fd 4). The app's own stdin and stdout
            // are closed. stderr is read: an unread pipe would stall the app.
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("-c");
        // The app gets a process group of its own (a session, as upstream's `detached: true` makes one), so the kill reaches every helper
        // Chromium starts. `setsid` execs in place here, since the shell is no group leader, and the pid stays the app's. macOS has no
        // `setsid` command: perl, which it ships, makes the same call. Neither found: the app starts in the runner's group and the kill
        // walks its tree.
        info.ArgumentList.Add(
            "if command -v setsid >/dev/null 2>&1; then exec setsid \"$@\" 3<&0 4>&1 0</dev/null 1>/dev/null; "
                + "elif command -v perl >/dev/null 2>&1; then exec perl -e 'use POSIX (); POSIX::setsid(); exec @ARGV or die \"exec: $!\"' \"$@\" 3<&0 4>&1 0</dev/null 1>/dev/null; "
                + "else exec \"$@\" 3<&0 4>&1 0</dev/null 1>/dev/null; fi"
        );
        info.ArgumentList.Add("sh");
        info.ArgumentList.Add(command.Executable);
        foreach (var argument in ProcessArguments(command.Args))
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment.Clear();
        foreach (var (name, value) in command.Env)
        {
            info.Environment[name] = value;
        }

        var child = new Process { StartInfo = info, EnableRaisingEvents = true };
        child.Exited += (_, _) => OnExited();
        try
        {
            child.Start();
        }
        catch
        {
            child.Dispose();
            throw;
        }

        // Exited fires before Start returns only for a process that ended at once; the check below covers one that ended before the handler.
        return new ProcessChild(child);
    }

    /// <summary>
    /// Why the OS would refuse to start <paramref name="executable"/> on its own, as an errno name for Node's <c>spawn</c> message, or null when it
    /// would start. .NET-only: the start goes through <c>sh</c>, which turns an exec refusal into an exit code of the shell, where upstream's
    /// <c>spawn</c> reports the refusal itself, so a missing binary or a script whose interpreter the OS cannot run is checked here.
    /// </summary>
    private static string? UnixExecFailure(string executable)
    {
        if (Directory.Exists(executable))
        {
            return "EACCES";
        }

        if (!File.Exists(executable))
        {
            return "ENOENT";
        }

        if (!HasExecuteBit(executable))
        {
            return "EACCES";
        }

        string? interpreter;
        try
        {
            interpreter = ShebangInterpreter(executable);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (interpreter is null || interpreter.Length == 0 || interpreter[0] != '/')
        {
            return null;
        }

        if (Directory.Exists(interpreter))
        {
            return "EACCES";
        }

        if (!File.Exists(interpreter))
        {
            return "ENOENT";
        }

        return HasExecuteBit(interpreter) ? null : "EACCES";
    }

    /// <summary>.NET-only: <c>access(X_OK)</c> is read off the mode, where any execute bit stands for it.</summary>
    private static bool HasExecuteBit(string file) =>
        OperatingSystem.IsWindows()
        || (
            File.GetUnixFileMode(file)
            & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)
        ) != 0;

    /// <summary>
    /// The interpreter path of a <c>#!</c> script, empty when the line names none, or null when the file is not a script. .NET-only: the OS reads it
    /// when it starts a script, but the start goes through <c>sh</c>, whose child finds the refusal after the shell has already started.
    /// </summary>
    private static string? ShebangInterpreter(string file)
    {
        using var stream = File.OpenRead(file);
        Span<byte> line = stackalloc byte[256];
        var length = 0;
        while (length < line.Length)
        {
            var next = stream.ReadByte();
            if (next < 0 || next == '\n')
            {
                break;
            }

            line[length++] = (byte)next;
        }

        if (length < 2 || line[0] != (byte)'#' || line[1] != (byte)'!')
        {
            return null;
        }

        var text = Encoding.UTF8.GetString(line[2..length]).TrimStart(' ', '\t');
        var end = text.IndexOfAny([' ', '\t']);
        return end < 0 ? text : text[..end];
    }

    private async Task ReadStderrAsync()
    {
        try
        {
            // Bytes, not a StreamReader: it can wait for a second read of the pipe before it hands over a line it already holds.
            using var stream = _child.StandardError;
            var decoder = Encoding.UTF8.GetDecoder();
            var bytes = new byte[4096];
            var buffer = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
            var partial = new StringBuilder();
            var shows = false;
            int count;
            while ((count = await stream.ReadAsync(bytes.AsMemory()).ConfigureAwait(false)) > 0)
            {
                var read = decoder.GetChars(bytes, 0, count, buffer, 0, flush: false);
                var start = 0;
                int end;
                while ((end = Array.IndexOf(buffer, '\n', start, read - start)) >= 0)
                {
                    partial.Append(buffer, start, end - start);
                    ReadLine(partial.ToString());
                    partial.Clear();
                    shows = false;
                    start = end + 1;
                }

                partial.Append(buffer, start, read - start);
                shows = shows || !buffer.AsSpan(start, read - start).IsWhiteSpace();
                lock (_gate)
                {
                    _unfinished = partial.Length;
                    _unfinishedShows = shows;
                }
            }

            // The pipe ended: what has no newline is the last line. A read that fails instead leaves it unfinished.
            if (partial.Length > 0)
            {
                ReadLine(partial.ToString());
            }
        }
        catch (Exception error)
            when (error
                    is IOException
                        or ObjectDisposedException
                        or InvalidOperationException
                        or OperationCanceledException
            )
        {
            // The pipe closed under the read: the process is gone.
            System.Diagnostics.Trace.TraceInformation($"Electron stderr read ended: {error.Message}");
        }
    }

    private void ReadLine(string line)
    {
        var address = InspectorListening().Match(line);
        if (address.Success)
        {
            InspectorSeen = true;
            _inspector.TrySetResult(address.Groups[1].Value);
        }

        if (InspectorWaiting().IsMatch(line))
        {
            Action[] handlers;
            lock (_gate)
            {
                handlers = [.. _waitingHandlers];
            }

            foreach (var handler in handlers)
            {
                try
                {
                    handler();
                }
                catch (Exception handlerError)
                {
                    // A handler's failure must not stop the stderr read: the app would stall on a full pipe.
                    System.Diagnostics.Trace.TraceWarning(
                        $"A waiting-for-inspector handler failed: {handlerError.Message}"
                    );
                }
            }
        }

        var trimmed = line.Trim();
        var skipped = trimmed.Length == 0 || InspectorNoise().IsMatch(line);
        lock (_gate)
        {
            // Under one lock with the add, so a failure never quotes a line twice or not at all.
            _unfinished = 0;
            _unfinishedShows = false;
            if (skipped)
            {
                return;
            }

            _stderr.Add(trimmed);
            if (_stderr.Count > StderrLines)
            {
                _stderr.RemoveAt(0);
            }
        }
    }

    private void OnExited()
    {
        if (!_ready)
        {
            // The process ended before the constructor finished: it looks again once it has.
            return;
        }

        int? code = null;
        try
        {
            code = _child.ExitCode;
        }
        catch (InvalidOperationException)
        {
            // Never started, or already disposed.
            code = null;
        }

        Finish(new ProcessExit(code, null));
    }

    private void Finish(ProcessExit exit)
    {
        lock (_gate)
        {
            if (_finishing)
            {
                return;
            }

            _finishing = true;
        }

        // A helper the app started can outlive it, holding the pipes open: the whole group goes, and the pipes with it.
        KillGroup();
        s_running.TryRemove(this, out _);
        if (!OperatingSystem.IsWindows() && _userDataSwitch is not null)
        {
            KillRelaunched(_userDataSwitch);
        }

        // Published only now: upstream's exit handler is one synchronous turn, so no restart starts a replacement, which has the
        // same user-data switch, while the scan above is still looking for it.
        lock (_gate)
        {
            _exit = exit;
        }

        Browser.Close();
        // What the app wrote last is still on its way: its stderr is read to the end, which the killed group cannot hold off.
        _ = Task.Delay(StderrDrainMs)
            .ContinueWith(
                _ =>
                {
                    lock (_gate)
                    {
                        _childDisposed = true;
                        // A helper outside the group can hold stderr open: the read is ended here, as upstream destroys the stream.
                        _child.StandardError.Dispose();

                        _child.Dispose();
                    }

                    _exited.TrySetResult(exit);
                },
                TaskScheduler.Default
            );
    }

    private void KillGroup()
    {
        if (SpawnError is not null)
        {
            return;
        }

        try
        {
            _child.Kill();
        }
        catch (Exception error)
            when (error is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            // The group is gone already.
            System.Diagnostics.Trace.TraceInformation($"Electron kill found the process gone: {error.Message}");
        }
    }

    /// <summary>The child of a process that never started. .NET-only.</summary>
    private sealed class ClosedChild : IElectronChild
    {
        public int? Pid => null;

        public Stream StandardInput => Stream.Null;

        public Stream StandardOutput => Stream.Null;

        public Stream StandardError => Stream.Null;

        public int? ExitCode => null;

        public bool HasExited => true;

        public void Kill() { }

        public void Dispose() { }
    }

    /// <summary>A <see cref="Process"/> as the child of the app, on Linux and macOS. .NET-only.</summary>
    private sealed class ProcessChild(Process process) : IElectronChild
    {
        // Read now, while the process is known: a disposed process no longer names its id, and the id could be another process's by then.
        private readonly int _pid = process.Id;

        public int? Pid => _pid;

        public Stream StandardInput => process.StandardInput.BaseStream;

        public Stream StandardOutput => process.StandardOutput.BaseStream;

        public Stream StandardError => process.StandardError.BaseStream;

        public int? ExitCode => process.ExitCode;

        public bool HasExited => process.HasExited;

        public void Kill()
        {
            // The app leads a process group of its own (see StartUnix): the group gets SIGKILL, as upstream's `process.kill(-pid, 'SIGKILL')`.
            // Where that fails, the group was never the app's own or is gone: the process and its tree are killed.
            if (KillProcessGroup(process.Id, 9) == 0)
            {
                return;
            }

            process.Kill(entireProcessTree: true);
        }

        public void Dispose() => process.Dispose();
    }

    /// <summary>libc's <c>kill</c>: a negative <paramref name="pid"/> names a process group. Returns 0 on success.</summary>
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int KillRaw(int pid, int signal);

    private static int KillProcessGroup(int processGroup, int signal)
    {
        try
        {
            return KillRaw(-processGroup, signal);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return -1;
        }
    }

    /// <summary>The transport of a connection to a process that never started. .NET-only.</summary>
    private sealed class ClosedTransport : ITransport
    {
        public void Send(string message) { }

        public void OnMessage(Action<string> handler) { }

        public void OnClose(Action handler) => handler();

        public void Close() { }
    }
}

/// <summary>.NET-only holder: Node's <c>process.platform</c> names, which upstream's functions take as <c>platform</c>.</summary>
internal static class NodePlatform
{
    /// <summary>This process's platform in Node's names: <c>win32</c>, <c>darwin</c>, or <c>linux</c>.</summary>
    public static string Current { get; } =
        OperatingSystem.IsWindows() ? "win32"
        : OperatingSystem.IsMacOS() ? "darwin"
        : "linux";
}

/// <summary>.NET-only: the process behind an <see cref="ElectronProcess"/>, which differs by OS (see <see cref="ElectronProcess"/>).</summary>
internal interface IElectronChild : IDisposable
{
    /// <summary>Where the engine's commands go (the app's DevTools pipe, read side).</summary>
    Stream StandardInput { get; }

    /// <summary>Where the browser's answers come from.</summary>
    Stream StandardOutput { get; }

    /// <summary>What the app writes to stderr.</summary>
    Stream StandardError { get; }

    /// <summary>The exit code, or null while the process runs or when it is not known.</summary>
    int? ExitCode { get; }

    /// <summary>The id of the process the app started as, or null when no process started.</summary>
    int? Pid { get; }

    /// <summary>Whether the process ended.</summary>
    bool HasExited { get; }

    /// <summary>Kills the process and every process it started.</summary>
    void Kill();
}
