// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// The `android` command, for the few things no socket does: `install`, `uninstall`, `list`, and `run`. Upstream's
// `android/apksim/cli.rs`.

/// <summary>The command of one machine. Upstream's <c>Cli</c> and the free functions beside it.</summary>
/// <param name="program">The path of the <c>android</c> command.</param>
[UnsupportedOSPlatform("windows")]
internal sealed class Cli(string program)
{
    /// <summary>Turns apksim on in the CLI.</summary>
    private const string Feature = "ANDROID_CLI_APKSIM";

    private static readonly string[] s_arguments = ["--no-metrics", "apksim", "--"];

    public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(10);

    /// <summary>How long an app gets to end by itself.</summary>
    public static readonly TimeSpan Quits = TimeSpan.FromSeconds(2);

    /// <summary>What a killed process still takes to be gone.</summary>
    private static readonly TimeSpan Dies = TimeSpan.FromSeconds(2);

    /// <summary>How long the output of a command that ended may take to end too. What the command left running can hold it open for good.</summary>
    private static readonly TimeSpan Drains = TimeSpan.FromSeconds(1);

    /// <summary>
    /// What an app gets of this process's environment, with every name that starts like one of <see cref="s_passedPrefixes"/>.
    /// The rest can hold the keys of models and of CI, and an app here has no sandbox.
    /// </summary>
    private static readonly string[] s_passed =
    [
        "HOME",
        "PATH",
        "USER",
        "LOGNAME",
        "TMPDIR",
        "TEMP",
        "TMP",
        "LANG",
        "TERM",
        "ANDROID_HOME",
        "ANDROID_SDK_ROOT",
        "ANDROID_USER_HOME",
        "ANDROID_AVD_HOME",
        Feature,
        "JAVA_HOME",
    ];

    private static readonly string[] s_passedPrefixes = ["LC_", "XDG_", "DROIDSIM_"];

    /// <summary>
    /// Runs its arguments, and ends with them. It waits on a pipe from this process, which closes however this process ends,
    /// and then takes the app along: an app nobody sees would hold some 400 MB for good. The engine writes every text that is
    /// typed to its output, so that goes nowhere. Upstream's ends itself alone when the command does, and kills the rest of its
    /// group later: .NET reaps a child as it ends, so the warden takes its whole group along while the id is still its own.
    /// </summary>
    private const string Warden = "exec >/dev/null 2>&1; { \"$@\"; kill -KILL 0; } & read -r _; kill -KILL 0";

    // .NET-only: `Process` cannot set a mask or start a session, which upstream does between fork and exec. The shell takes
    // the program with its arguments as `$@`, and becomes it, so its pid stays the child's and is its group's too. Without a
    // session of its own nothing runs: `kill 0` of the warden would take this process along.
    private const string Apart =
        "umask go-w; "
        + "if command -v perl >/dev/null 2>&1; then exec perl -e 'use POSIX (); defined POSIX::setsid() or die \"setsid: $!\\n\"; exec @ARGV or die \"exec: $!\\n\"' -- \"$@\"; "
        + "elif command -v setsid >/dev/null 2>&1; then exec setsid \"$@\"; "
        + "else echo 'Error: neither perl nor setsid is on PATH' >&2; exit 127; fi";

    private static string? UserHome()
    {
        if (Environment.GetEnvironmentVariable("ANDROID_USER_HOME") is { Length: > 0 } named)
        {
            return named;
        }

        var home = Environment.GetFolderPath(
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify
        );
        return home.Length > 0 ? Path.Combine(home, ".android") : null;
    }

    /// <summary>The SDK's old <c>tools</c> directory had an <c>android</c> of its own, which is another program.</summary>
    private static bool IsRetired(string directory)
    {
        try
        {
            return File.ReadLines(Path.Combine(directory, "source.properties"))
                .Any(line => line.Replace(" ", "", StringComparison.Ordinal) == "Pkg.Path=tools");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool Runs(string path)
    {
        const UnixFileMode Executable =
            UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        try
        {
            return File.Exists(path) && (File.GetUnixFileMode(path) & Executable) != 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? Program() =>
        Environment
            .GetEnvironmentVariable("PATH")
            ?.Split(Path.PathSeparator)
            .Where(directory => directory.Length > 0 && !IsRetired(directory))
            .Select(directory => Path.GetFullPath(Path.Combine(directory, "android")))
            .FirstOrDefault(Runs);

    /// <summary>The versions of apksim the CLI has downloaded.</summary>
    private static List<string> Packs()
    {
        if (UserHome() is not { } home)
        {
            return [];
        }

        try
        {
            return Directory
                .EnumerateFileSystemEntries(Path.Combine(home, "cli", "packs"))
                .Where(entry => Directory.Exists(Path.Combine(entry, "apksim")))
                .Select(entry => Path.GetFileName(entry))
                .ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The variables of this process that an app gets.</summary>
    public static IEnumerable<KeyValuePair<string, string>> Passed(
        IEnumerable<KeyValuePair<string, string>> variables
    ) =>
        variables.Where(variable =>
            s_passed.Contains(variable.Key, StringComparer.Ordinal)
            || s_passedPrefixes.Any(prefix => variable.Key.StartsWith(prefix, StringComparison.Ordinal))
        );

    /// <summary>
    /// A process with apksim on, none of this one's secrets, a session of its own, and nothing it writes open to other users:
    /// an instance that others can write in is refused.
    /// </summary>
    private static ProcessStartInfo Command(IEnumerable<string> words)
    {
        var command = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var word in (string[])["-c", Apart, "e2e-apksim", .. words])
        {
            command.ArgumentList.Add(word);
        }

        var all = command.Environment.ToDictionary(variable => variable.Key, variable => variable.Value ?? "");
        command.Environment.Clear();
        foreach (var (name, value) in Passed(all))
        {
            command.Environment[name] = value;
        }

        command.Environment[Feature] = "1";
        return command;
    }

    /// <summary>
    /// The CLI fetches apksim when it is first asked for, which is a download nobody asked a test for. So a missing one is a
    /// failure here.
    /// </summary>
    public static Cli Find(Call call)
    {
        var program = Program()
            ?? throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: the `android` command is not on PATH, which apksim comes with")
                    .WithHint("install the Android CLI from https://developer.android.com/tools/agents/android-cli")
            );
        return Packs().Count > 0
            ? new Cli(program)
            : throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: the Android CLI has not downloaded apksim yet")
                    .WithHint("run `ANDROID_CLI_APKSIM=1 android apksim -- instances` once")
            );
    }

    /// <summary>What <c>doctor</c> says of it.</summary>
    public string Describe() => $"{program} has apksim {string.Join(", ", Packs())}";

    private DriverFailure NotRun(string why, Call call) =>
        DriverFailure.Engine($"{call.Label}: could not run {program}: {why}");

    private Process Start(ProcessStartInfo command, Call call)
    {
        // The shell that is started is there whether or not the program is.
        if (!Runs(program))
        {
            throw new DriverFailureException(NotRun("it is no program", call));
        }

        var child = new Process { StartInfo = command };
        try
        {
            child.Start();
            return child;
        }
        catch (Exception error) when (error is Win32Exception or IOException)
        {
            child.Dispose();
            throw new DriverFailureException(NotRun(error.Message, call));
        }
    }

    /// <summary>Kills a process with all that it started.</summary>
    [SlopwatchSuppress("SW003", "As upstream: what came of it shows elsewhere")]
    private static void KillGroup(Process child)
    {
        try
        {
            // .NET reaps a child as it ends, and its id may be another's from then on.
            if (child.HasExited)
            {
                return;
            }

            _ = Posix.Kill(-child.Id, Posix.SigKill);
            // For a child that did not get its own group yet.
            child.Kill(entireProcessTree: true);
            child.WaitForExit(Dies);
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or AggregateException)
        {
            // It is gone.
        }
    }

    /// <summary>What a finished command wrote.</summary>
    private sealed record Said(bool Success, string Output, string Errors)
    {
        /// <summary>The line that says how it went. The rest is the engine's log.</summary>
        public string? Verdict() =>
            AndroidBackend
                .Lines(Output)
                .Concat(AndroidBackend.Lines(Errors))
                .Select(line => line.Trim())
                .FirstOrDefault(line =>
                    line.StartsWith("Failure", StringComparison.Ordinal)
                    || line.StartsWith("Error", StringComparison.Ordinal)
                );
    }

    /// <summary>What a stream says, as it comes. A thread of its own reads it: a busy thread pool would leave it unread.</summary>
    private sealed class Pieces
    {
        private readonly MemoryStream _said = new();
        private readonly Thread _reader;

        public Pieces(Stream stream)
        {
            _reader = new Thread(() => Read(stream)) { IsBackground = true };
            _reader.Start();
        }

        [SlopwatchSuppress("SW003", "As upstream: what came of it shows elsewhere")]
        private void Read(Stream stream)
        {
            var piece = new byte[8 * 1024];
            try
            {
                while (stream.Read(piece, 0, piece.Length) is var count and > 0)
                {
                    lock (_said)
                    {
                        _said.Write(piece, 0, count);
                    }
                }
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException)
            {
                // The stream is over.
            }
        }

        /// <summary>All of a stream, or what there is of it when the call is over.</summary>
        public string Whole(Call call)
        {
            while (!_reader.Join(Poll) && !call.Token.IsCancelled && call.Remaining > TimeSpan.Zero) { }
            lock (_said)
            {
                return Encoding.UTF8.GetString(_said.GetBuffer(), 0, (int)_said.Length);
            }
        }
    }

    private Process Spawn(IReadOnlyList<string> arguments, Instance instance, Call call)
    {
        call.Check();
        var command = Command([program, .. s_arguments, .. arguments, "--instance", instance.Name]);
        command.RedirectStandardInput = true;
        command.RedirectStandardOutput = true;
        command.RedirectStandardError = true;
        var child = Start(command, call);
        child.StandardInput.Close();
        return child;
    }

    /// <summary>Waits for the end of a command. A cancelled one is killed with what it started.</summary>
    private static Said Finish(Process child, Call call)
    {
        var output = new Pieces(child.StandardOutput.BaseStream);
        var errors = new Pieces(child.StandardError.BaseStream);
        try
        {
            while (!child.HasExited)
            {
                call.Wait(Poll);
            }
        }
        catch
        {
            KillGroup(child);
            throw;
        }

        var draining = call.Capped(Drains);
        return new Said(child.ExitCode == 0, output.Whole(draining), errors.Whole(draining));
    }

    /// <summary>Runs a command that changes the instance, which it may have done from its start on.</summary>
    private Said Change(IReadOnlyList<string> arguments, Instance instance, Call call)
    {
        using var child = Spawn(arguments, instance, call);
        try
        {
            return Finish(child, call);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    /// <summary>Installs an APK, and answers with its package.</summary>
    public string Install(string apk, Instance instance, Call call)
    {
        var said = Change(["install", apk], instance, call);
        var package = AndroidBackend
            .Lines(said.Output)
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("Success:", StringComparison.Ordinal))
            .Select(line => line["Success:".Length..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(words => words.Length > 0)
            ?[0];
        if (package is not null && said.Success)
        {
            // The name is about to be a part of a path that is emptied.
            return Instances.IsPackage(package)
                ? package
                : throw new DriverFailureException(
                    DriverFailure
                        .Engine($"{call.Label}: apksim installed {apk}, and did not name its package")
                        .AsDelivered()
                );
        }

        var reason = said.Verdict() ?? "it gave no reason";
        throw new DriverFailureException(
            DriverFailure.Engine($"{call.Label}: apksim did not install {apk}: {reason}").AsDelivered()
        );
    }

    public void Uninstall(string package, Instance instance, Call call)
    {
        var said = Change(["uninstall", package], instance, call);
        if (!said.Success)
        {
            var reason = said.Verdict() ?? "it gave no reason";
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: apksim did not remove {package}: {reason}").AsDelivered()
            );
        }
    }

    /// <summary>What <c>list --json</c> says of an app.</summary>
    private sealed record ListedApp
    {
        [JsonPropertyName("packageName")]
        public required string PackageName { get; init; }

        [JsonPropertyName("versionName")]
        public string? VersionName { get; init; }

        [JsonPropertyName("label")]
        public string? Label { get; init; }
    }

    [SlopwatchSuppress("SW003", "As upstream: what came of it shows elsewhere")]
    public List<InstalledAppInfo> List(Instance instance, Call call)
    {
        using var child = Spawn(["list", "--json"], instance, call);
        var said = Finish(child, call);
        List<ListedApp?>? apps = null;
        try
        {
            apps = JsonSerializer.Deserialize<List<ListedApp?>>(said.Output.Trim());
        }
        catch (JsonException)
        {
            // Said below.
        }

        if (apps is null || apps.Any(app => app?.PackageName is null))
        {
            var reason = said.Verdict() ?? "it gave no reason";
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: apksim did not list its apps: {reason}")
            );
        }

        return apps.OfType<ListedApp>()
            .Select(app => new InstalledAppInfo
            {
                BundleId = app.PackageName,
                Name = app.Label,
                Version = app.VersionName,
                System = false,
            })
            .ToList();
    }

    /// <summary>Starts an app in an engine of its own.</summary>
    public Engine Start(
        string package,
        IReadOnlyList<string> options,
        IReadOnlyList<string> extras,
        Instance instance,
        Call call
    )
    {
        call.Check();
        List<string> words =
        [
            "/bin/sh",
            "-c",
            Warden,
            "e2e-apksim",
            program,
            .. s_arguments,
            "run",
            package,
            "--instance",
            instance.Name,
            "--headless",
            .. options,
        ];
        if (extras.Count > 0)
        {
            words.Add("--");
            words.AddRange(extras);
        }

        var command = Command(words);
        command.RedirectStandardInput = true;
        // Settings of the user's own could open a window or keep a log.
        command.Environment["DROIDSIM_CONFIG"] = "none";
        return new Engine(Start(command, call));
    }

    /// <summary>
    /// An engine this process started: the warden, the CLI, and the app under it. It ends with this value. Upstream's
    /// <c>Engine</c>.
    /// </summary>
    internal sealed class Engine(Process child) : IDisposable
    {
        private bool _disposed;

        /// <summary>The pipe the warden waits on.</summary>
        internal Stream Lifeline => child.StandardInput.BaseStream;

        /// <summary>Whether it ended by itself.</summary>
        public bool HasEnded() => _disposed || child.HasExited;

        /// <summary>
        /// Asks it to end, and kills what is left after a while. Once it ended by itself, whoever answers in the instance is an
        /// app of somebody else's.
        /// </summary>
        [SlopwatchSuppress("SW003", "As upstream: what came of it shows elsewhere")]
        public void Stop(Instance instance, Call call)
        {
            using (this)
            {
                if (HasEnded())
                {
                    return;
                }

                var asked = call.Cleanup(Quits);
                try
                {
                    // The answer may not come, as the engine ends on it.
                    instance.Control().Act("quit", asked);
                }
                catch (DriverFailureException)
                {
                    // Whether it ended says what came of it.
                }

                while (!HasEnded() && asked.Remaining > TimeSpan.Zero)
                {
                    asked.Token.Wait(Poll);
                }
            }
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                KillGroup(child);
                child.Dispose();
            }
        }
    }

    /// <summary>Ends an engine this process did not start. It is asked and never killed: nobody said that it may be lost.</summary>
    [SlopwatchSuppress("SW003", "As upstream: what came of it shows elsewhere")]
    public static void Quit(Instance instance, Call call)
    {
        var control = instance.Control();
        var asked = Call.Now;
        try
        {
            // One that hangs does not answer, and one that ends may not either. Whether it listens says which it was.
            control.Act("quit", call.Capped(Quits));
        }
        catch (DriverFailureException)
        {
            // Said below.
        }

        try
        {
            call.Check();
            while (control.Listens())
            {
                if (Call.Now - asked >= Quits + Dies)
                {
                    throw new DriverFailureException(
                        DriverFailure
                            .Engine(
                                $"{call.Label}: the app that runs in {ApksimBackend.IdOf(instance.Name)} does not end"
                            )
                            .WithHint("something else started it: end it there")
                    );
                }

                call.Wait(Poll);
            }
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }
}
