// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Desktop;

/// <summary>
/// What a desktop worker owns outside its process, and how a later run takes it back: the state directory each worker keeps (its owner file and
/// the record of the app it launched), the sweep that quits an app a killed worker left running and removes its directory, the kill that waits for
/// an app to exit, and the cut of the run's environment the app is given. .NET-only holder name (C# has no free functions): upstream's
/// <c>launch-ownership.ts</c>.
/// </summary>
internal static partial class LaunchOwnership
{
    /// <summary>How often a launch checks whether the app's window can be read yet. Upstream's <c>LAUNCH_POLL_MS</c>.</summary>
    public const int LaunchPollMs = 100;

    /// <summary>The prefix of every worker's private state directory, which a later run sweeps once its worker is gone. Upstream's <c>STATE_PREFIX</c>.</summary>
    public const string StatePrefix = "e2e-desktop-worker-";

    /// <summary>
    /// The file in a state directory that names the process that owns it: its id, and on the next line when it started, which tells it from a later
    /// process the OS gives the same id. Upstream's <c>OWNER_FILE</c>.
    /// </summary>
    public const string OwnerFile = "owner";

    /// <summary>The file in a state directory that names the app the worker launched and its launch token, so a sweep can quit an app a killed worker left running. Upstream's <c>APP_FILE</c>.</summary>
    public const string AppFile = "app.json";

    /// <summary>The prefixes a sweep takes: this engine's, and the agent-desktop engine's before it, whose directories hold the text of fields.</summary>
    private static readonly string[] SweptPrefixes = [StatePrefix, "e2e-agent-desktop-"];

    /// <summary>What the owner file holds once its worker gave the directory up: a later sweep takes it, though the process that wrote it may still run another worker.</summary>
    private const string Abandoned = "abandoned";

    /// <summary>How old a state directory with no owner file must be before a sweep removes it.</summary>
    private static readonly TimeSpan OrphanAge = TimeSpan.FromHours(24);

    /// <summary>
    /// The variables of the run's environment the app under test gets, per platform, and nothing else: the run's secrets, model keys, and CI
    /// tokens never reach a process the runner does not control. On macOS <c>LC_*</c> passes too. Windows names variables in any case, so its
    /// names are kept upper case and compared that way; an app there needs the system's folders (<c>SystemRoot</c>) to start at all. Upstream's
    /// <c>INHERITED_ENV</c>.
    /// </summary>
    private static readonly Dictionary<string, HashSet<string>> InheritedEnvNamesByPlatform = new(
        StringComparer.Ordinal
    )
    {
        ["macos"] = ["HOME", "USER", "LOGNAME", "SHELL", "PATH", "TMPDIR", "LANG", "__CF_USER_TEXT_ENCODING"],
        ["windows"] =
        [
            "SYSTEMROOT",
            "WINDIR",
            "SYSTEMDRIVE",
            "COMSPEC",
            "PATH",
            "PATHEXT",
            "TEMP",
            "TMP",
            "USERPROFILE",
            "USERNAME",
            "USERDOMAIN",
            "HOMEDRIVE",
            "HOMEPATH",
            "APPDATA",
            "LOCALAPPDATA",
            "PROGRAMDATA",
            "ALLUSERSPROFILE",
            "PUBLIC",
            "PROGRAMFILES",
            "PROGRAMFILES(X86)",
            "PROGRAMW6432",
            "COMMONPROGRAMFILES",
            "COMMONPROGRAMFILES(X86)",
            "COMMONPROGRAMW6432",
            "COMPUTERNAME",
            "OS",
            "PROCESSOR_ARCHITECTURE",
            "NUMBER_OF_PROCESSORS",
        ],
    };

    /// <summary>Milliseconds on a clock that is the same for every caller: upstream's <c>Date.now()</c>.</summary>
    public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>Waits <paramref name="ms"/>, or until the token is cancelled, whichever is first; neither throws. Upstream's <c>sleep</c>.</summary>
    public static async Task SleepAsync(int ms, CancellationToken signal, TimeProvider? clock = null)
    {
        if (ms <= 0 || signal.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(ms), clock ?? TimeProvider.System, signal).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A cancelled wait ends at once, as upstream's does: the caller reads the signal.
        }
    }

    /// <summary>
    /// What <c>init</c> needs of a target's <c>appPath</c> on this OS: a <c>.app</c> bundle on macOS (<see cref="CheckBundleAsync"/>), an <c>.exe</c>
    /// on Windows (<see cref="CheckExecutable"/>). Answers the label the engine names the app by until it reports its own name. Upstream's
    /// <c>checkAppPath</c>.
    /// </summary>
    public static async Task<BundleCheck> CheckAppPathAsync(
        string appPath,
        string? bundleId,
        string platform,
        CancellationToken signal
    )
    {
        var executable = ExecutableSuffix().IsMatch(appPath);
        if (platform == "windows")
        {
            return executable
                ? CheckExecutable(appPath, bundleId)
                : BundleCheck.Failed($"app.appPath {appPath} is not a Windows .exe; a .app bundle runs on macOS only");
        }

        return executable
            ? BundleCheck.Failed($"app.appPath {appPath} is a Windows .exe; on macOS name a .app bundle")
            : await CheckBundleAsync(appPath, bundleId, signal).ConfigureAwait(false);
    }

    /// <summary>
    /// What <c>init</c> needs of an <c>appPath</c> on Windows: a file, which Windows runs. A <c>bundleId</c> set too must name the same
    /// executable, with or without <c>.exe</c>, in any case. Upstream's <c>checkExecutable</c>.
    /// </summary>
    private static BundleCheck CheckExecutable(string file, string? bundleId)
    {
        if (!File.Exists(file))
        {
            return BundleCheck.Failed($"app.appPath {file} is not a file. Build the app first");
        }

        var basename = file[(Math.Max(file.LastIndexOf('/'), file.LastIndexOf('\\')) + 1)..];
        var name = ExecutableSuffix().Replace(basename, "");
        if (
            bundleId is not null
            && !string.Equals(ExecutableSuffix().Replace(bundleId, ""), name, StringComparison.OrdinalIgnoreCase)
        )
        {
            return BundleCheck.Failed(
                $"app.bundleId \"{bundleId}\" is not the executable \"{basename}\" of app.appPath; the build at appPath is what app.open() launches"
            );
        }

        return BundleCheck.Ok(name);
    }

    /// <summary>
    /// What <c>init</c> needs of an <c>appPath</c> bundle: an <c>Info.plist</c> naming the bundle id, which is the target's <c>bundleId</c> when that is
    /// set too, and the executable macOS launches, present and runnable by this user. Upstream's <c>checkBundle</c>.
    /// </summary>
    public static async Task<BundleCheck> CheckBundleAsync(string bundle, string? bundleId, CancellationToken signal)
    {
        var plist = Path.Combine(bundle, "Contents", "Info.plist");
        if (!File.Exists(plist))
        {
            return BundleCheck.Failed(
                $"app.appPath {bundle} is not an app bundle: it has no Contents/Info.plist. Build the app first"
            );
        }

        // plutil exits with an error when the key is missing or the file is no plist.
        async Task<string> Read(string key) =>
            (await RunAsync("plutil", ["-extract", key, "raw", "-o", "-", plist], signal).ConfigureAwait(false)).Trim();

        var declared = await Read("CFBundleIdentifier").ConfigureAwait(false);
        if (declared.Length == 0)
        {
            return BundleCheck.Failed($"{plist} declares no CFBundleIdentifier");
        }

        if (bundleId is not null && bundleId != declared)
        {
            return BundleCheck.Failed(
                $"app.bundleId \"{bundleId}\" is not the CFBundleIdentifier \"{declared}\" of app.appPath {bundle}; the build at appPath is what app.open() launches"
            );
        }

        // A build cut short can leave the plist without the binary it names, and a copy can drop its execute bits: macOS
        // refuses to launch either. With no CFBundleExecutable, macOS runs the binary named after the bundle: the bundle a
        // symlinked appPath leads to, which is what app.open() launches.
        var executable = await Read("CFBundleExecutable").ConfigureAwait(false);
        if (executable.Length == 0)
        {
            executable = Path.GetFileNameWithoutExtension(RealPath(bundle).TrimEnd(Path.DirectorySeparatorChar));
        }

        var binary = Path.Combine(bundle, "Contents", "MacOS", executable);
        if (!File.Exists(binary))
        {
            return BundleCheck.Failed(
                $"app.appPath {bundle} has no executable Contents/MacOS/{executable}. Build the app first"
            );
        }

        return IsRunnable(binary)
            ? BundleCheck.Ok(declared)
            : BundleCheck.Failed(
                $"{binary} is not an executable file, so macOS cannot launch app.appPath {bundle}; rebuild it, or restore its execute permission"
            );
    }

    /// <summary>A regular file this user can execute: upstream's <c>stat().isFile()</c> and <c>access(X_OK)</c>. .NET-only helper.</summary>
    private static bool IsRunnable(string binary) =>
        OperatingSystem.IsWindows() ? File.Exists(binary) : Posix.IsExecutableFile(binary);

    /// <summary>
    /// The path with every symbolic link in it resolved, as Node's <c>fs.realpath</c> gives it (upstream's <c>init</c> launches the real path of
    /// the bundle). .NET-only helper: <see cref="FileSystemInfo.ResolveLinkTarget"/> resolves only a link at the end of a path, so each
    /// component is resolved in turn. A path that does not exist is returned as it is.
    /// </summary>
    public static string RealPath(string path)
    {
        var resolved = Path.GetFullPath(path);
        // A link can point at another link or through one: bounded, as the OS bounds it, so a loop ends.
        for (var round = 0; round < 40; round++)
        {
            var root = Path.GetPathRoot(resolved) ?? "";
            var current = root;
            var changed = false;
            var parts = resolved[root.Length..]
                .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            for (var index = 0; index < parts.Length; index++)
            {
                current = Path.Combine(current, parts[index]);
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.LinkTarget is null)
                {
                    continue;
                }

                FileSystemInfo? target;
                try
                {
                    target = info.ResolveLinkTarget(returnFinalTarget: false);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return resolved;
                }

                if (target is null)
                {
                    return resolved;
                }

                resolved = Path.GetFullPath(Path.Combine(target.FullName, Path.Combine(parts[(index + 1)..])));
                changed = true;
                break;
            }

            if (!changed)
            {
                return resolved;
            }
        }

        // Node's fs.realpath fails with ELOOP here: a loop is no real path.
        throw new IOException($"too many levels of symbolic links: {path}");
    }

    /// <summary>The run's environment cut to the variables the app may see on macOS: upstream's <c>inheritedEnv(env, 'macos')</c>. .NET-only overload, kept for callers that drive a Mac.</summary>
    public static IReadOnlyDictionary<string, string> InheritedEnv(IReadOnlyDictionary<string, string?> env) =>
        InheritedEnv(env, "macos");

    /// <summary>
    /// The run's environment cut to the variables the app may see on <paramref name="platform"/> (<c>INHERITED_ENV</c>, and <c>LC_*</c> on
    /// macOS). Upstream's <c>inheritedEnv</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, string> InheritedEnv(
        IReadOnlyDictionary<string, string?> env,
        string platform
    )
    {
        ArgumentNullException.ThrowIfNull(env);
        var names = InheritedEnvNamesByPlatform[platform == "windows" ? "windows" : "macos"];
        var kept = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in env)
        {
            if (value is null)
            {
                continue;
            }

            var inherited =
                platform == "windows"
                    ? names.Contains(name.ToUpperInvariant())
                    : names.Contains(name) || name.StartsWith("LC_", StringComparison.Ordinal);
            if (inherited)
            {
                kept[name] = value;
            }
        }

        return kept;
    }

    [GeneratedRegex(
        @"\.exe\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ExecutableSuffix();

    /// <summary>
    /// Removes the state directories workers left behind, and quits the app such a worker launched and left running: every process whose
    /// environment carries the token its launch record names, and the process the record names when it is still the one that started then. A
    /// directory goes once the process its owner file names is gone, or, with no owner file, once it is a day old. One still in use is never
    /// touched. A process shown to be the launch's by neither is left alone. When the processes cannot be looked up, or one does not exit, the
    /// record stays for the next run to try again. The agent-desktop engine's directories, which hold the text of fields, are swept the same way.
    /// Upstream's <c>sweepStateDirectories</c>.
    /// </summary>
    public static async Task SweepStateDirectoriesAsync(IDesktopDriver driver)
    {
        ArgumentNullException.ThrowIfNull(driver);
        var root = Path.GetTempPath();
        string[] entries;
        try
        {
            entries = [.. Directory.EnumerateFileSystemEntries(root).Select(Path.GetFileName).OfType<string>()];
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var entry in entries)
        {
            if (!SweptPrefixes.Any(prefix => entry.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            var directory = Path.Combine(root, entry);
            // A shared temporary directory (`/tmp` when TMPDIR is unset) holds other users' entries too: a record this user did not write names no
            // launch of its own, and its process id must not be killed with this user's rights.
            if (!OwnDirectory(directory))
            {
                continue;
            }

            var ownerText = (await ReadTextAsync(Path.Combine(directory, OwnerFile)).ConfigureAwait(false)).Trim();
            var lines = ownerText.Split('\n');
            var ownerId = lines[0];
            var ownerStarted = lines.Length > 1 ? lines[1] : null;
            var owned =
                int.TryParse(ownerId, NumberStyles.None, CultureInfo.InvariantCulture, out var owner) && owner > 0;
            var stale =
                ownerText == Abandoned
                || (
                    owned
                        ? !OwnerRuns(driver, owner, ownerStarted)
                        : DateTime.UtcNow - Directory.GetLastWriteTimeUtc(directory) > OrphanAge
                );
            if (!stale)
            {
                continue;
            }

            // A record cut short by the kill that left it names no process: the directory still goes.
            JsonNode? parsed = null;
            try
            {
                parsed = JsonNode.Parse(await ReadTextAsync(Path.Combine(directory, AppFile)).ConfigureAwait(false));
            }
            catch (JsonException)
            {
                // No record, or a half-written one.
            }

            var launched = parsed as JsonObject;
            var pids = new List<int>();
            var known = true;
            if (
                launched?["token"] is JsonValue tokenValue
                && tokenValue.TryGetValue<string>(out var token)
                && token != ""
            )
            {
                var carriers = await driver.ProcessesCarryingAsync(token).ConfigureAwait(false);
                if (carriers is null)
                {
                    known = false;
                }
                else
                {
                    pids.AddRange(carriers);
                }
            }

            if (
                launched?["pid"] is JsonValue pidValue
                && pidValue.TryGetValue<int>(out var pid)
                && launched["started"] is JsonValue startedValue
                && Recorded(startedValue) is { } started
                && Alive(pid)
            )
            {
                var now = driver.ProcessStarted(pid);
                bool? same = now is null ? null : SameStart(started, now.Value);
                // Running, but when it started cannot be read or matched: whether it is the launch's process is unknown.
                if (same is null)
                {
                    known = false;
                }
                else if (same == true && !pids.Contains(pid))
                {
                    pids.Add(pid);
                }
            }

            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var settled = known && await KilledAsync(pids, Now() + 2_000, budget.Token).ConfigureAwait(false);
            try
            {
                if (settled)
                {
                    Directory.Delete(directory, recursive: true);
                }
                else
                {
                    KeepOnlyRecord(directory);
                }
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // The next run's sweep tries again.
            }
        }
    }

    /// <summary>
    /// Whether the worker process an owner file names still runs: one with its id that started when the file says, in this engine's form or the
    /// agent-desktop engine's (<see cref="SameStart"/>). A start time that cannot be read or compared counts as the same process, so a directory
    /// in use is never taken.
    /// </summary>
    private static bool OwnerRuns(IDesktopDriver driver, int pid, string? started)
    {
        if (!Alive(pid))
        {
            return false;
        }

        if (started is null)
        {
            return true;
        }

        var now = driver.ProcessStarted(pid);
        if (now is null)
        {
            return true;
        }

        var recorded = long.TryParse(started, NumberStyles.None, CultureInfo.InvariantCulture, out var micros)
            ? new RecordedStart(micros, null)
            : new RecordedStart(null, started);
        return SameStart(recorded, now.Value) ?? true;
    }

    /// <summary>A start time as a launch record or owner file keeps it: this engine's microseconds, or the agent-desktop engine's <c>ps</c> text.</summary>
    private readonly record struct RecordedStart(long? Micros, string? Text);

    private static RecordedStart? Recorded(JsonValue value)
    {
        if (value.TryGetValue<long>(out var micros))
        {
            return new RecordedStart(micros, null);
        }

        return value.TryGetValue<string>(out var text) ? new RecordedStart(null, text) : null;
    }

    /// <summary>
    /// Whether a recorded start time names the process that started at <paramref name="now"/> (microseconds since the epoch). This engine records
    /// the microseconds; the agent-desktop engine before it recorded <c>ps -o lstart=</c> printed in UTC, to the second. Null for a record in
    /// neither form. Upstream's <c>sameStart</c>.
    /// </summary>
    private static bool? SameStart(RecordedStart recorded, long now)
    {
        if (recorded.Micros is { } micros)
        {
            return micros == now;
        }

        // `ps -o lstart=` pads a single-digit day with a space ("Thu Nov  6 10:00:00 2026"), which the format's single `d` reads once whitespace is folded.
        if (
            !DateTimeOffset.TryParseExact(
                string.Join(' ', (recorded.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)),
                "ddd MMM d HH:mm:ss yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var at
            )
        )
        {
            return null;
        }

        return now / 1_000_000 == at.ToUnixTimeSeconds();
    }

    /// <summary>Whether <paramref name="directory"/> is a real directory (not a symlink) that belongs to the user this process runs as.</summary>
    private static bool OwnDirectory(string directory)
    {
        var info = new DirectoryInfo(directory);
        if (!info.Exists || info.LinkTarget is not null)
        {
            return false;
        }

        return Posix.OwnerOf(directory) is not { } owner || owner == Posix.EffectiveUserId();
    }

    /// <summary>
    /// Gives up a state directory whose launch record still names an app: only the record stays, and the owner file says the directory has no
    /// worker any more, so the next sweep takes it even while this process runs on, as a program that opens one host after another does. Upstream's <c>abandon</c>.
    /// </summary>
    public static async Task AbandonAsync(string directory)
    {
        KeepOnlyRecord(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, OwnerFile), Abandoned).ConfigureAwait(false);
    }

    /// <summary>Removes everything in a state directory but its owner file and launch record.</summary>
    private static void KeepOnlyRecord(string directory)
    {
        IEnumerable<string> entries;
        try
        {
            entries = [.. Directory.EnumerateFileSystemEntries(directory)];
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var entry in entries)
        {
            var name = Path.GetFileName(entry);
            if (name is OwnerFile or AppFile)
            {
                continue;
            }

            if (Directory.Exists(entry))
            {
                Directory.Delete(entry, recursive: true);
            }
            else
            {
                File.Delete(entry);
            }
        }
    }

    /// <summary>
    /// Kills each process and waits until all of them exited; false when one still runs at <paramref name="until"/>. A quit cancelled, or out of
    /// time, before the kill sends none: the caller gave the app up as running, and keeps it to quit again. Upstream's <c>killed</c>.
    /// </summary>
    public static async Task<bool> KilledAsync(
        IReadOnlyCollection<int> pids,
        long until,
        CancellationToken signal,
        CancellationToken timeoutSignal = default
    )
    {
        if (pids.Count > 0 && signal.IsCancellationRequested)
        {
            throw DesktopDriverCalls.AbortError(signal, timeoutSignal, "quitting the app before it was killed");
        }

        if (pids.Count > 0 && Now() >= until)
        {
            throw new EngineException(
                "OPERATION_TIMEOUT",
                "quitting the app ran out of time before it was killed",
                retryable: false
            );
        }

        foreach (var pid in pids)
        {
            Posix.Kill(pid, Posix.SigKill);
        }

        while (pids.Any(Alive))
        {
            if (signal.IsCancellationRequested || Now() >= until)
            {
                return false;
            }

            await SleepAsync(LaunchPollMs, signal).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Whether a process still runs: it answers signal 0, or exists but belongs to another user. Upstream's <c>alive</c>.</summary>
    public static bool Alive(int pid) =>
        Posix.Kill(pid, 0) == 0
        || (!OperatingSystem.IsWindows() && Marshal.GetLastPInvokeError() == Posix.NotPermitted);

    private static async Task<string> ReadTextAsync(string file)
    {
        try
        {
            return await File.ReadAllTextAsync(file).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>Runs a tool and returns its standard output; empty when it fails or is cancelled. Arguments go through <c>ArgumentList</c>, stderr is read beside stdout, and the process tree is killed on cancel.</summary>
    private static async Task<string> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken signal)
    {
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return "";
            }

            var output = process.StandardOutput.ReadToEndAsync(signal);
            var error = process.StandardError.ReadToEndAsync(signal);
            try
            {
                await process.WaitForExitAsync(signal).ConfigureAwait(false);
                var text = await output.ConfigureAwait(false);
                _ = await error.ConfigureAwait(false);
                return process.ExitCode == 0 ? text : "";
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return "";
            }
        }
        catch (Exception cause) when (cause is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return "";
        }
    }
}

/// <summary>What <see cref="LaunchOwnership.CheckBundleAsync"/> found: the bundle id, or the problem. Upstream's <c>{ bundleId } | { problem }</c>.</summary>
internal sealed record BundleCheck
{
    public string? BundleId { get; init; }

    public string? Problem { get; init; }

    public static BundleCheck Ok(string bundleId) => new() { BundleId = bundleId };

    public static BundleCheck Failed(string problem) => new() { Problem = problem };
}

/// <summary>The few POSIX calls the launch ownership needs, which .NET has no managed form of.</summary>
internal static partial class Posix
{
    public const int SigKill = 9;

    /// <summary><c>EPERM</c>.</summary>
    public const int NotPermitted = 1;

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static partial int KillNative(int pid, int signal);

    [LibraryImport("libc", EntryPoint = "geteuid")]
    private static partial uint GetEffectiveUserId();

    [LibraryImport("libc", EntryPoint = "lstat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LStat(string path, Span<byte> buffer);

    [LibraryImport("libc", EntryPoint = "stat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Stat(string path, Span<byte> buffer);

    [LibraryImport("libc", EntryPoint = "access", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Access(string path, int mode);

    /// <summary>
    /// Whether <paramref name="path"/>, with symbolic links followed, is a regular file this user can execute: <c>stat().isFile()</c> and
    /// <c>access(X_OK)</c>, as upstream's <c>checkBundle</c> asks. False when the file cannot be read or libc is missing.
    /// </summary>
    public static bool IsExecutableFile(string path)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
        {
            return false;
        }

        try
        {
            Span<byte> buffer = stackalloc byte[256];
            if (Stat(path, buffer) != 0)
            {
                return false;
            }

            // st_mode: a 16-bit field at offset 4 on macOS; a 32-bit field at 24 on Linux x64 and 16 on Linux arm64.
            var mode =
                OperatingSystem.IsMacOS() ? BitConverter.ToUInt16(buffer[4..])
                : RuntimeInformation.ProcessArchitecture == Architecture.X64 ? BitConverter.ToUInt32(buffer[24..])
                : BitConverter.ToUInt32(buffer[16..]);
            const uint FileTypeMask = 0xF000;
            const uint RegularFile = 0x8000;
            const int ExecuteOk = 1;
            return (mode & FileTypeMask) == RegularFile && Access(path, ExecuteOk) == 0;
        }
        catch (Exception cause) when (cause is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Sends <paramref name="signal"/> to <paramref name="pid"/>; 0 on success. Never throws. Windows has no signals: 0 asks whether the process
    /// runs and any other one ends it, as Node's <c>process.kill</c> does there.
    /// </summary>
    public static int Kill(int pid, int signal)
    {
        if (OperatingSystem.IsWindows())
        {
            return KillWindows(pid, signal);
        }

        try
        {
            return KillNative(pid, signal);
        }
        catch (Exception cause) when (cause is DllNotFoundException or EntryPointNotFoundException)
        {
            return -1;
        }
    }

    private static int KillWindows(int pid, int signal)
    {
        if (pid <= 0)
        {
            return -1;
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            if (signal != 0)
            {
                process.Kill();
            }

            return 0;
        }
        catch (Exception cause)
            when (cause is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return -1;
        }
    }

    public static uint EffectiveUserId()
    {
        try
        {
            return GetEffectiveUserId();
        }
        catch (Exception cause) when (cause is DllNotFoundException or EntryPointNotFoundException)
        {
            return uint.MaxValue;
        }
    }

    /// <summary>The user id that owns <paramref name="path"/> (<c>st_uid</c>, at offset 16 on macOS and 24 on Linux); null when it cannot be read.</summary>
    public static uint? OwnerOf(string path)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
        {
            return null;
        }

        try
        {
            Span<byte> buffer = stackalloc byte[256];
            if (LStat(path, buffer) != 0)
            {
                return null;
            }

            var offset =
                OperatingSystem.IsMacOS() ? 16
                : RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 28
                : 24;
            return BitConverter.ToUInt32(buffer[offset..]);
        }
        catch (Exception cause) when (cause is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }
}
