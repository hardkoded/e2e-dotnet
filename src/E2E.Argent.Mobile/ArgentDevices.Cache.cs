// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace E2E.Argent.Mobile;

public sealed partial class ArgentDevices
{
    /// <summary>How this package names itself to Argent Cloud, as <c>E2E.Limrun</c> does to its service: argent-cloud sends it with its own version (upstream's <c>CLIENT</c>).</summary>
    internal static readonly string Client = $"e2e-argent/{PackageVersion()}";

    private const int KeptLogs = 20;

    private static readonly (string Version, string Build, string SdkVersion, string SdkBuild) StandIn = (
        "27.2",
        "27B52",
        "27.2",
        "24B8118"
    );

    /// <summary>The package's version, as argent-cloud is told it: the informational version without its build metadata.</summary>
    internal static string PackageVersion()
    {
        var version = typeof(ArgentDevices)
            .Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()
            ?.InformationalVersion;
        return version is null ? "0.0.0" : version.Split('+')[0];
    }

    /// <summary>Where downloads and failed leases' logs are kept, by the run's environment (upstream's <c>cacheDir</c>).</summary>
    internal static string CacheDir(IReadOnlyDictionary<string, string?> env)
    {
        var home = env.GetValueOrDefault("HOME") is { Length: > 0 } set
            ? set
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(home, "Library", "Caches", "e2e-argent");
        }

        var xdg = env.GetValueOrDefault("XDG_CACHE_HOME");
        return Path.Combine(string.IsNullOrEmpty(xdg) ? Path.Combine(home, ".cache") : xdg, "e2e-argent");
    }

    private static string MakeLeaseDirectory(string root)
    {
        var directory = Path.Combine(root, $"e2e-argent-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4))}");
        Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return directory;
    }

    /// <summary>Keeps a failed lease's agent-device home, daemon state and shim log, and only the newest few of those (upstream's <c>keepLogs</c>).</summary>
    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    private static void KeepLogs(string id, string dir, string cache, Action<string> log)
    {
        var logs = LogsDir(cache);
        var kept = Path.Combine(logs, id);
        var copied = false;
        foreach (var entry in new[] { "home", "state", "shims.log" })
        {
            try
            {
                var source = Path.Combine(dir, entry);
                if (Directory.Exists(source))
                {
                    CopyDirectory(source, Path.Combine(kept, entry));
                    copied = true;
                }
                else if (File.Exists(source))
                {
                    Directory.CreateDirectory(kept);
                    File.Copy(source, Path.Combine(kept, entry), overwrite: true);
                    copied = true;
                }
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // Not copied: it may be gone or unreadable.
                System.Diagnostics.Debug.WriteLine(cause.Message);
            }
        }

        // A lease that failed before its daemon and shims ran has nothing to keep.
        if (!copied)
        {
            return;
        }

        log($"{id}: diagnostic logs in {kept}");

        // Only what leases left: anything else in the directory is not this provider's to remove.
        var entries = Directory
            .EnumerateFileSystemEntries(logs)
            .Where(static entry => Path.GetFileName(entry).StartsWith("e2e-", StringComparison.Ordinal))
            .OrderByDescending(static entry => Directory.GetLastWriteTimeUtc(entry))
            .Skip(KeptLogs);
        foreach (var entry in entries.ToList())
        {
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

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    /// <summary>Lease logs hold device state and command lines: readable by this user only (upstream's <c>logsDir</c>).</summary>
    private static string LogsDir(string cache)
    {
        var logs = Path.Combine(cache, "logs");
        Directory.CreateDirectory(logs, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // Not a link to, or a directory of, someone else: its contents would be changed or pruned there.
        var found = new DirectoryInfo(logs);
        if (found.LinkTarget is not null || OwnerOf(logs) != Posix.Uid())
        {
            throw new InvalidOperationException($"ArgentDevices: {logs} is not a directory of this user; remove it");
        }

        File.SetUnixFileMode(logs, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return logs;
    }

    /// <summary>The user id that owns a file or directory, from <c>stat</c> (.NET has no owner API).</summary>
    private static long? OwnerOf(string path)
    {
        var start = new ProcessStartInfo("stat")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in OperatingSystem.IsMacOS() ? new[] { "-f", "%u", path } : ["-c", "%u", path])
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            process.StandardError.ReadToEnd();
            process.WaitForExit();
            return
                process.ExitCode == 0
                && long.TryParse(output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var uid)
                ? uid
                : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>The first of <paramref name="dir"/> and its ancestors that someone else could change, by the rules agent-device checks a DEVELOPER_DIR with (upstream's <c>openAncestor</c>).</summary>
    private static Task<string?> OpenAncestorAsync(string dir)
    {
        var uid = Posix.Uid();
        for (var current = dir; ; current = Path.GetDirectoryName(current)!)
        {
            if (Directory.Exists(current))
            {
                var mode = File.GetUnixFileMode(current);
                var sticky = (mode & UnixFileMode.StickyBit) != 0;
                var owner = OwnerOf(current);
                if (owner is { } found && found != 0 && found != uid)
                {
                    return Task.FromResult<string?>(current);
                }

                if (!sticky && (mode & UnixFileMode.OtherWrite) != 0)
                {
                    return Task.FromResult<string?>(current);
                }

                if (!sticky && (mode & UnixFileMode.GroupWrite) != 0 && (owner is null || owner == 0 || owner != uid))
                {
                    return Task.FromResult<string?>(current);
                }
            }

            if (Path.GetDirectoryName(current) is null)
            {
                return Task.FromResult<string?>(null);
            }
        }
    }

    /// <summary>
    /// Whether agent-device can read the version files of the Xcode it would use, found as it finds it: DEVELOPER_DIR, then
    /// <c>xcode-select</c>'s link, then /Applications/Xcode.app. A Mac with only the Command Line Tools has none, and then gets the
    /// stand-in Xcode as Linux does (upstream's <c>xcodeReadable</c>).
    /// </summary>
    private static bool XcodeReadable(string? developerDir)
    {
        var selected = !string.IsNullOrWhiteSpace(developerDir)
            ? developerDir.Trim()
            : RealPath("/var/db/xcode_select_link") ?? "/Applications/Xcode.app/Contents/Developer";
        var resolved = RealPath(selected) ?? selected;
        var bundled = Path.Combine(resolved, "Contents", "Developer");
        var developer = Directory.Exists(bundled) ? bundled : resolved;
        var sdk = Path.Combine(
            developer,
            "Platforms",
            "iPhoneSimulator.platform",
            "Developer",
            "SDKs",
            "iPhoneSimulator.sdk"
        );
        return new[]
        {
            Path.Combine(developer, "..", "version.plist"),
            Path.Combine(sdk, "SDKSettings.json"),
            Path.Combine(sdk, "System", "Library", "CoreServices", "SystemVersion.plist"),
        }.All(static file => CanRead(file));
    }

    private static string? RealPath(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists && !Directory.Exists(path))
            {
                return null;
            }

            return (info.ResolveLinkTarget(returnFinalTarget: true) ?? (FileSystemInfo)info).FullName;
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool CanRead(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            return true;
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Off macOS, or on a Mac without Xcode, an Xcode with only the version files agent-device keys its runner cache on. The versions are
    /// those of the Xcode the release runner is built with; nothing else reads them. It lives in the cache: agent-device refuses a
    /// DEVELOPER_DIR on a path others can write to (upstream's <c>standInXcode</c>).
    /// </summary>
    private static string StandInXcode(string cache)
    {
        var developer = Path.Combine(cache, $"xcode-{StandIn.Version}", "Xcode.app", "Contents", "Developer");
        var sdk = Path.Combine(
            developer,
            "Platforms",
            "iPhoneSimulator.platform",
            "Developer",
            "SDKs",
            "iPhoneSimulator.sdk"
        );
        static string Plist(params (string Key, string Value)[] entries) =>
            $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\">\n<dict>\n{string.Concat(entries.Select(static entry => $"\t<key>{entry.Key}</key>\n\t<string>{entry.Value}</string>\n"))}</dict>\n</plist>\n";

        // Shared by parallel leases: a file is replaced whole, never seen half written.
        static void Put(string file, string text)
        {
            if (File.Exists(file) && File.ReadAllText(file) == text)
            {
                return;
            }

            var temp = $"{file}.{Environment.ProcessId}-{Guid.NewGuid():N}";
            File.WriteAllText(temp, text);
            File.Move(temp, file, overwrite: true);
        }

        Directory.CreateDirectory(
            Path.Combine(sdk, "System", "Library", "CoreServices"),
            UnixFileMode.UserRead
                | UnixFileMode.UserWrite
                | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead
                | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead
                | UnixFileMode.OtherExecute
        );
        Put(
            Path.Combine(developer, "..", "version.plist"),
            Plist(("CFBundleShortVersionString", StandIn.Version), ("ProductBuildVersion", StandIn.Build))
        );
        Put(
            Path.Combine(sdk, "SDKSettings.json"),
            JsonSerializer.Serialize(new Dictionary<string, string> { ["Version"] = StandIn.SdkVersion })
        );
        Put(
            Path.Combine(sdk, "System", "Library", "CoreServices", "SystemVersion.plist"),
            Plist(("ProductBuildVersion", StandIn.SdkBuild))
        );
        return developer;
    }

    private static Dictionary<string, string?> DefinedEnv(IReadOnlyDictionary<string, string?> env) =>
        env.Where(static entry => entry.Value is not null)
            .ToDictionary(static entry => entry.Key, static entry => entry.Value, StringComparer.Ordinal);

    /// <summary>No daemon setting from the run may select another daemon, home or connection (upstream's <c>withoutAgentDeviceSettings</c>).</summary>
    private static Dictionary<string, string?> WithoutAgentDeviceSettings(IReadOnlyDictionary<string, string?> env) =>
        env.Where(static entry =>
                entry.Key == "AGENT_DEVICE_DAEMON_POLICY"
                || !entry.Key.StartsWith("AGENT_DEVICE_", StringComparison.Ordinal)
            )
            .ToDictionary(static entry => entry.Key, static entry => entry.Value, StringComparer.Ordinal);

    private static bool IsExecutable(string file) =>
        (
            File.GetUnixFileMode(file)
            & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)
        ) != 0;

    /// <summary>The <c>argent-cloud</c> binary of the package this one installs, for this machine (upstream's <c>packagedClient</c>).</summary>
    private async Task<string> PackagedClientAsync(string cache, CancellationToken cancellationToken)
    {
        try
        {
            return await _host.PackagedClient(cache, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException and not ConfigurationException)
        {
            // No build for this platform, or the platform package was left out of the install.
            throw Invalid($"ArgentDevices has no Argent Cloud client: {cause.Message}");
        }
    }

    /// <summary>The app's bundle id, through the lease's plutil shim: the Mac's plutil or argent-cloud's (upstream's <c>bundleId</c>).</summary>
    private static async Task<string> BundleIdAsync(
        string app,
        IReadOnlyDictionary<string, string?> env,
        string binDir,
        CancellationToken cancellationToken
    )
    {
        var start = new ProcessStartInfo(Path.Combine(binDir, "plutil"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { "-extract", "CFBundleIdentifier", "raw", Path.Combine(app, "Info.plist") })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        foreach (var (key, value) in env)
        {
            if (value is not null)
            {
                start.Environment[key] = value;
            }
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("plutil did not start");
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bound.CancelAfter(TimeSpan.FromSeconds(30));
        var output = process.StandardOutput.ReadToEndAsync(bound.Token);
        var error = process.StandardError.ReadToEndAsync(bound.Token);
        try
        {
            await process.WaitForExitAsync(bound.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        var id = (await output.ConfigureAwait(false)).Trim();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"plutil failed: {(await error.ConfigureAwait(false)).Trim()}");
        }

        return id.Length == 0 ? throw new InvalidOperationException($"{app} has no CFBundleIdentifier") : id;
    }

    /// <summary>One embedded shim, written out as a file; the executable ones are runnable.</summary>
    private static void WriteShimResource(string name, string path, bool executable = false)
    {
        using var resource = typeof(ArgentDevices).Assembly.GetManifestResourceStream($"E2E.Argent.Mobile.Shims.{name}")
            ?? throw new InvalidOperationException($"E2E.Argent.Mobile carries no shim {name}");
        using (var file = File.Create(path))
        {
            resource.CopyTo(file);
        }

        File.SetUnixFileMode(
            path,
            executable
                ? UnixFileMode.UserRead
                    | UnixFileMode.UserWrite
                    | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead
                    | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead
                    | UnixFileMode.OtherExecute
                : UnixFileMode.UserRead | UnixFileMode.UserWrite
        );
    }

    /// <summary>The node the shims run on, found on the run's PATH, else this process's: <c>process.execPath</c> upstream.</summary>
    private static string NodePath(string hostPath)
    {
        foreach (
            var entry in hostPath
                .Split(':', StringSplitOptions.RemoveEmptyEntries)
                .Concat(
                    (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
                )
        )
        {
            var candidate = Path.Combine(entry, "node");
            if (File.Exists(candidate) && IsExecutable(candidate))
            {
                return candidate;
            }
        }

        throw Invalid("ArgentDevices needs Node on PATH: agent-device and the provider's shims run on it");
    }

    /// <summary>
    /// Starts the lease's watchdog, and fails if it cannot be started: a lease without one is not taken (upstream's <c>startWatchdog</c>).
    /// Node starts it detached, in its own process group, from a launcher that exits at once: .NET has no detached start.
    /// </summary>
    private static async Task StartWatchdogAsync(
        string dir,
        string hostPath,
        IReadOnlyDictionary<string, string?> env,
        CancellationToken cancellationToken
    )
    {
        var script = Path.Combine(dir, "lease-watchdog.mjs");
        WriteShimResource("lease-watchdog.mjs", script);
        var start = new ProcessStartInfo(NodePath(hostPath))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (
            var argument in new[]
            {
                "-e",
                "const c=require('node:child_process').spawn(process.execPath,[process.argv[1]],{detached:true,stdio:'ignore',env:process.env});"
                    + "c.once('error',(e)=>{process.stderr.write(e.message);process.exit(1)});c.once('spawn',()=>{c.unref();process.exit(0)})",
                script,
            }
        )
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        foreach (var (key, value) in env)
        {
            if (value is not null)
            {
                start.Environment[key] = value;
            }
        }

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("ArgentDevices cannot start the lease watchdog");
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"ArgentDevices cannot start the lease watchdog: {(await error.ConfigureAwait(false)).Trim()}"
            );
        }
    }
}
