// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;

namespace E2E.Desktop.Win;

/// <summary>
/// Launching an app: always a new process, started with <c>CreateProcessW</c> with exactly the environment the caller gives (and
/// the launch token), never this process's own, so the run's secrets stay behind. An app whose executable hands the launch to
/// another process and exits (a launcher, or a single-instance app) is followed to the process that carries the token. Rust's
/// <c>win/launch.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class Launch
{
    private const uint UnicodeEnvironment = 0x0000_0400;
    private const uint NewProcessGroup = 0x0000_0200;
    private const uint UseShowWindow = 0x0000_0001;
    private const int FileNotFound = 2;
    private const int PathNotFound = 3;
    private const int BadExeFormat = 193;

    /// <summary>What <c>launch</c> was asked to start. Upstream's <c>LaunchRequest</c>.</summary>
    public sealed record Request
    {
        /// <summary>An <c>.exe</c> path, launched as it is.</summary>
        public string? Path { get; init; }

        /// <summary>An installed app: an executable's name, looked up as Windows' Run dialog does (<c>App Paths</c>, then <c>PATH</c>).</summary>
        public string? BundleId { get; init; }

        public required IReadOnlyList<string> Arguments { get; init; }

        /// <summary>The whole environment the app is started with.</summary>
        public required IReadOnlyList<KeyValuePair<string, string>> Environment { get; init; }

        /// <summary>Marks the process the launch starts.</summary>
        public required string Token { get; init; }

        public bool Activate { get; init; }

        /// <summary>The whole launch's budget.</summary>
        public TimeSpan Timeout { get; init; }

        /// <summary>How long the search for the app's process may take once its executable started, within <see cref="Timeout"/>.</summary>
        public TimeSpan Claim { get; init; }

        /// <summary>When the caller asked, which <see cref="Timeout"/> counts from.</summary>
        public Instant Asked { get; init; }

        /// <summary>Names the launch, so <see cref="Runs.CancelInput"/> can stop it before the process starts.</summary>
        public uint? InputId { get; init; }
    }

    /// <summary>
    /// The copies of an app that run now, for a session that attaches to one. Not on Windows yet: the engine refuses <c>attach</c>
    /// there, and a call that reaches the driver anyway is refused rather than answered with a copy it cannot vouch for.
    /// </summary>
    public static IReadOnlyList<RunningCopy> Running(string? path, string? target) =>
        throw Failure.Refused(
            Codes.ActionNotSupported,
            "attaching to a running copy of an app is not supported on Windows"
        );

    /// <summary>Sends a running app the reopen event. Not on Windows, where no session attaches to a running copy.</summary>
    public static Reopened Reopen(int pid, long? started, uint? inputId, Instant deadline) =>
        throw Failure.Refused(
            Codes.ActionNotSupported,
            "reopening a running copy of an app is not supported on Windows"
        );

    /// <summary>A value of the registry, as text; a <c>REG_EXPAND_SZ</c> value reads expanded.</summary>
    private static string? RegistryText(RegistryKey root, string key)
    {
        try
        {
            using var opened = root.OpenSubKey(key);
            return opened?.GetValue(null) is string { Length: > 0 } text ? text.Trim('"') : null;
        }
        catch (Exception error)
            when (error
                    is System.Security.SecurityException
                        or UnauthorizedAccessException
                        or IOException
                        // A name too long to be a key: no app is registered under it.
                        or ArgumentException
            )
        {
            return null;
        }
    }

    /// <summary>
    /// The executable an installed app's name stands for: a registered <c>App Paths</c> entry (<c>msedge</c>, <c>winword</c>), else
    /// the first match on the environment's <c>PATH</c>, as <c>Win</c>+<c>R</c> finds one. A name that is a path is taken as it is,
    /// when it names an <c>.exe</c>: <c>CreateProcessW</c> runs a <c>.bat</c> or <c>.cmd</c> through <c>cmd.exe</c>, which reads the
    /// command line by rules of its own, not the C runtime's ones the arguments are quoted for.
    /// </summary>
    private static string? Installed(string name, IReadOnlyList<KeyValuePair<string, string>> environment)
    {
        if (name.AsSpan().ContainsAny('\\', '/'))
        {
            return File.Exists(name) && IsExe(name) ? name : null;
        }

        var file = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : $"{name}.exe";
        var key = $"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\{file}";
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            if (RegistryText(root, key) is { } registered && File.Exists(registered))
            {
                return registered;
            }
        }

        var path = environment
            .FirstOrDefault(variable => string.Equals(variable.Key, "PATH", StringComparison.OrdinalIgnoreCase))
            .Value;
        // An empty entry is the current directory, as Rust's `split_paths` and `join` read it.
        return path
            ?.Split(';')
            .Select(directory => System.IO.Path.Join(directory.Replace("\"", null, StringComparison.Ordinal), file))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>Whether a path names an <c>.exe</c>, the only file a launch runs.</summary>
    private static bool IsExe(string path) =>
        System.IO.Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>One argument as the C runtime splits a command line back into <c>argv</c>: quoted when it holds a space, a tab, or a quote, or is empty, with the backslashes before a quote doubled.</summary>
    internal static string Quote(string argument)
    {
        if (argument.Length > 0 && !argument.AsSpan().ContainsAny(" \t\"\n"))
        {
            return argument;
        }

        var quoted = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var character in argument)
        {
            switch (character)
            {
                case '\\':
                    backslashes++;
                    break;
                case '"':
                    quoted.Append('\\', backslashes * 2 + 1).Append('"');
                    backslashes = 0;
                    break;
                default:
                    quoted.Append('\\', backslashes).Append(character);
                    backslashes = 0;
                    break;
            }
        }

        return quoted.Append('\\', backslashes * 2).Append('"').ToString();
    }

    /// <summary>The command line of a launch: the executable, then each argument.</summary>
    internal static string CommandLine(string executable, IReadOnlyList<string> arguments) =>
        string.Join(' ', arguments.Prepend(executable).Select(Quote));

    /// <summary>
    /// The environment block of a launch: every variable given and the launch token, one entry per name (Windows reads names in any
    /// case), sorted as Windows keeps a block, each <c>NAME=value</c> NUL-terminated, and one more NUL to end it. A name or a value
    /// with a NUL, or a name with <c>=</c>, is refused: it would end its entry early and start another, or end the block, which
    /// can drop the launch token.
    /// </summary>
    internal static string EnvironmentBlock(IReadOnlyList<KeyValuePair<string, string>> environment, string token)
    {
        foreach (var (name, value) in environment)
        {
            if (name.AsSpan().ContainsAny('\0', '=') || value.Contains('\0', StringComparison.Ordinal))
            {
                var shown = name.Replace("\0", null, StringComparison.Ordinal);
                throw Failure.Refused(
                    Codes.InvalidArgs,
                    $"the environment variable \"{shown}\" has a NUL in its name or value, or a = in its name, which Windows cannot carry"
                );
            }
        }

        var block = new StringBuilder();
        foreach (
            var (name, value) in environment
                .Where(entry =>
                    entry.Key.Length > 0
                    && !string.Equals(entry.Key, ProcessInfo.TokenVariable, StringComparison.OrdinalIgnoreCase)
                )
                .Append(new KeyValuePair<string, string>(ProcessInfo.TokenVariable, token))
                // A stable sort, so the first of the entries of one name is the one kept.
                .OrderBy(entry => entry.Key.ToUpperInvariant(), StringComparer.Ordinal)
                .DistinctBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
        )
        {
            block.Append(name).Append('=').Append(value).Append('\0');
        }

        return block.Append('\0').ToString();
    }

    /// <summary>The failure of a launch none of whose processes carries its token, with the copies that ran before it.</summary>
    private static Failure Unclaimed(string executable, List<int> before) =>
        Failure
            .Unconfirmed(
                Codes.Timeout,
                $"{executable} started and exited, and no process it left carries this launch's token"
            )
            .WithDetails(new Dictionary<string, object?> { ["kind"] = "unclaimed", ["running_before"] = before });

    private static bool Shows(int pid)
    {
        try
        {
            return WindowList.List(pid).Count > 0;
        }
        catch (Failure)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts a new process of the app, with exactly the environment given and the launch token, in the background unless
    /// <c>activate</c>, and answers it once it waits for input. One that exits at once, or a console program, may hand the launch
    /// on: the process that carries the token, and shows a window, is the app. Upstream's <c>launch</c>.
    /// </summary>
    public static Launched Start(Request request)
    {
        var started = request.Asked;
        using var run = Runs.TypingRun.Start(request.InputId);
        string executable;
        if (request.Path is { } path)
        {
            if (!File.Exists(path) || !IsExe(path))
            {
                throw Failure.Refused(Codes.AppNotFound, $"{path} is not an .exe file");
            }

            executable = path;
        }
        else if (request.BundleId is { } name)
        {
            executable = Installed(name, request.Environment)
                ?? throw Failure.Refused(
                    Codes.AppNotFound,
                    name.AsSpan().ContainsAny('\\', '/')
                        ? $"{name} is not an .exe file"
                        : $"no installed app is named \"{name}\": none is registered under App Paths or found on PATH"
                );
        }
        else
        {
            throw Failure.Refused(Codes.InvalidArgs, "a launch needs an executable path or an app name");
        }

        var before = ProcessInfo.RunningImage(executable);
        var command = (Mod.TextArg(CommandLine(executable, request.Arguments), "launch") + "\0").ToCharArray();
        var block = EnvironmentBlock(request.Environment, request.Token);
        var directory = System.IO.Path.GetDirectoryName(executable);
        directory = string.IsNullOrEmpty(directory) ? null : directory;
        var startup = new StartupInfo
        {
            Size = (uint)sizeof(StartupInfo),
            Flags = UseShowWindow,
            // The app's first window shows without taking the keyboard from whoever is at the machine.
            ShowWindow = (ushort)(request.Activate ? Native.SwShowNormal : Native.SwShowNoActivate),
        };
        var information = default(ProcessInformation);
        if (run.Cancelled() || started.Elapsed >= request.Timeout)
        {
            throw Failure.Refused(Codes.Timeout, $"the launch of {executable} was given up before it started");
        }

        bool created;
        fixed (char* application = executable)
        fixed (char* commandLine = command)
        fixed (char* environment = block)
        fixed (char* workingDirectory = directory)
        {
            created = Native.CreateProcess(
                application,
                commandLine,
                0,
                0,
                false,
                UnicodeEnvironment | NewProcessGroup,
                environment,
                workingDirectory,
                &startup,
                &information
            );
        }

        if (!created)
        {
            var code = Marshal.GetLastPInvokeError();
            var failure = code switch
            {
                FileNotFound or PathNotFound => Failure.Refused(Codes.AppNotFound, $"{executable} could not be found"),
                BadExeFormat => Failure.Refused(
                    Codes.ActionFailed,
                    $"{executable} is not a program Windows can run on this machine"
                ),
                _ => Failure.Refused(
                    Codes.ActionFailed,
                    $"Windows could not start {executable}: {Marshal.GetPInvokeErrorMessage(code)}"
                ),
            };
            throw failure.WithDetail("kind", "not_started");
        }

        _ = Native.CloseHandle(information.Thread);
        using var process = new ProcessHandle(information.Process);
        var pid = (int)information.ProcessId;
        var claimUntil = Instant.Min(Instant.Now + request.Claim, started + request.Timeout);
        // Ready once its first thread waits for input and it shows a window. `WaitForInputIdle` answers at once, with no
        // wait, for a program with no message queue (a console program, or a launcher that starts the app and exits before
        // it reads input), so a process that idles is the app only once it also shows a window.
        var wait = (uint)Math.Min(claimUntil.Remaining.TotalMilliseconds, uint.MaxValue);
        var idle = Native.WaitForInputIdle(process.Handle, wait) == 0;
        if (idle && process.Running() && Shows(pid))
        {
            return Launched(pid, executable, before);
        }

        // It exited, shows no window yet, or waits for no input: a launcher, or an app that hands the launch to its running
        // copy, whose own children carry the token. The first process to show a window is the app, the one started ahead
        // of a carrier; once the search's time is up with no window, the app is the process started while it runs, else
        // the first carrier. A launcher whose first window is another program's (an updater, a crash reporter) loses the
        // launch to it: the token cannot tell the two apart.
        while (true)
        {
            if (process.Running() && Shows(pid))
            {
                return Launched(pid, executable, before);
            }

            var carriers = (ProcessInfo.Carrying(request.Token) ?? []).Where(carrier => carrier != pid).ToList();
            var windowed = carriers.FirstOrDefault(Shows);
            if (windowed != 0)
            {
                return Launched(windowed, executable, before);
            }

            if (Instant.Now >= claimUntil)
            {
                if (process.Running())
                {
                    return Launched(pid, executable, before);
                }

                return carriers.Count > 0
                    ? Launched(carriers[0], executable, before)
                    : throw Unclaimed(executable, before);
            }

            Thread.Sleep(50);
        }
    }

    private static Launched Launched(int pid, string executable, List<int> runningBefore) =>
        new(
            pid,
            System.IO.Path.GetFileNameWithoutExtension(executable),
            Started: ProcessInfo.Started(pid),
            RunningBefore: runningBefore
        );
}
