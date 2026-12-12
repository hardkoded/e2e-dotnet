// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace E2E.Electron;

/// <summary>
/// Which executable a launch starts: the one <c>electron({ executablePath })</c> names, else the Electron binary of the <c>electron</c>
/// package installed in the project. Port of upstream's <c>executable.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
public static partial class ElectronExecutable
{
    /// <summary>How much of a failed download's output its error quotes, in characters. Upstream's <c>INSTALL_OUTPUT_TAIL</c>.</summary>
    private const int InstallOutputTail = 2000;

    /// <summary>How many <c>.exe</c> files of a folder a hint names. Upstream's <c>NAMED_EXECUTABLES</c>.</summary>
    private const int NamedExecutables = 5;

    private static readonly AsyncLocal<Func<string, bool>?> s_exists = new();

    /// <summary>The version of the project's installed Electron, or null for a packaged app or one not downloaded yet. Upstream's <c>installedVersion</c>.</summary>
    public static string? InstalledVersion(
        string projectRoot,
        string? executablePath,
        IReadOnlyDictionary<string, string?> env,
        string? platform = null
    ) =>
        LocateExecutable(projectRoot, executablePath, env, platform ?? NodePlatform.Current) is Installed installed
            ? installed.Version
            : null;

    /// <summary>The executable a launch starts, checked: an <c>executablePath</c> that runs, or the project's downloaded Electron binary. Upstream's <c>resolveExecutable</c>.</summary>
    public static string ResolveExecutable(
        string projectRoot,
        string? executablePath,
        IReadOnlyDictionary<string, string?> env,
        string? platform = null
    )
    {
        var found = LocateExecutable(projectRoot, executablePath, env, platform ?? NodePlatform.Current);
        return found switch
        {
            Named named => named.File,
            Installed installed => installed.File,
            Misconfigured misconfigured => throw new ConfigurationException("INVALID_CONFIG", misconfigured.Problem),
            Undownloaded undownloaded => throw new InfrastructureException(
                "ELECTRON_INSTALL_FAILED",
                $"electron {undownloaded.Package.Version} is installed at {undownloaded.Package.Directory} without its binary; the engine's prepare step downloads it before the first test"
            ),
            _ => throw new InvalidOperationException(),
        };
    }

    /// <summary>
    /// Downloads the project's Electron binary when it is missing. Nothing to do with <paramref name="executablePath"/>, or with the binary
    /// in place; a wrong path fails here, once for the run rather than once per test. Upstream's <c>ensureElectronBinary</c>.
    /// </summary>
    public static async Task EnsureElectronBinaryAsync(
        string projectRoot,
        string? executablePath,
        IReadOnlyDictionary<string, string?> env,
        Action<string> log,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var found = LocateExecutable(projectRoot, executablePath, env, NodePlatform.Current);
        if (found is Misconfigured misconfigured)
        {
            throw new ConfigurationException("INVALID_CONFIG", misconfigured.Problem);
        }

        if (found is not Undownloaded undownloaded)
        {
            return;
        }

        await DownloadAsync(undownloaded.Package, env, log, cancellationToken).ConfigureAwait(false);
        if (FindElectronPackage(projectRoot, env, NodePlatform.Current)?.Binary is null)
        {
            throw new InfrastructureException(
                "ELECTRON_INSTALL_FAILED",
                $"electron {undownloaded.Package.Version}'s install.js finished, but its binary is still missing at {undownloaded.Package.Directory}"
            );
        }
    }

    /// <summary>For <c>e2e doctor</c>: what a run would start, without downloading anything. Upstream's <c>describeExecutable</c>.</summary>
    public static ExecutableDescription DescribeExecutable(
        string projectRoot,
        string? executablePath,
        IReadOnlyDictionary<string, string?> env,
        string? platform = null
    )
    {
        var found = LocateExecutable(projectRoot, executablePath, env, platform ?? NodePlatform.Current);
        return found switch
        {
            Named named => new("pass", $"starts {named.File}"),
            Installed installed => new("pass", $"electron {installed.Version} at {installed.File}"),
            Undownloaded undownloaded => new(
                "warn",
                $"electron {undownloaded.Package.Version} is installed without its binary; the first run downloads it"
            ),
            Misconfigured misconfigured => new("fail", misconfigured.Problem),
            _ => throw new InvalidOperationException(),
        };
    }

    /// <summary>
    /// .NET-only test seam: what <c>existsSync</c> answers while a lookup reads the package, where a test stands in for a download that
    /// begins between two of the lookup's reads. Flows with the asynchronous call that sets it.
    /// </summary>
    internal static Func<string, bool>? ExistsOverride
    {
        get => s_exists.Value;
        set => s_exists.Value = value;
    }

    /// <summary>
    /// The host and the program of the process that runs <c>install.js</c> under the package's install lock: <c>E2E.Electron.InstallProcess</c>,
    /// run by the <c>dotnet</c> host. .NET-only: upstream's <c>installProcess</c> is the engine's own <c>install-process.js</c>, run by the
    /// engine's Node.
    /// </summary>
    private static (string Host, string Program) InstallProcess()
    {
        var program = Path.Combine(AppContext.BaseDirectory, "E2E.Electron.InstallProcess.dll");
        var current = Environment.ProcessPath;
        var host =
            current is not null
            && Path.GetFileNameWithoutExtension(current).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
                ? current
            : Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } fromSdk ? fromSdk
            : "dotnet";
        return (host, program);
    }

    /// <summary>
    /// Runs the package's own <c>install.js</c> (what its first <c>require</c> would run) in a process that holds the package's install lock,
    /// its output sent to <paramref name="log"/>. Upstream's <c>download</c>.
    /// </summary>
    private static async Task DownloadAsync(
        ElectronPackage installed,
        IReadOnlyDictionary<string, string?> env,
        Action<string> log,
        CancellationToken cancellationToken
    )
    {
        var script = Path.Combine(installed.Directory, "install.js");
        if (!File.Exists(script))
        {
            throw new InfrastructureException(
                "ELECTRON_INSTALL_FAILED",
                $"electron {installed.Version} at {installed.Directory} has no binary and no install.js to download it with; reinstall the electron package"
            );
        }

        log($"downloading the Electron {installed.Version} binary");
        var (host, program) = InstallProcess();
        var info = new ProcessStartInfo(host)
        {
            WorkingDirectory = installed.Directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(program);
        info.ArgumentList.Add(script);
        // The run's own environment, which a host may hand other than this process's own. Started without ELECTRON_OVERRIDE_DIST_PATH:
        // after extraction `install.js` would look for an `electron.d.ts` in the override directory and move it into the package.
        info.Environment.Clear();
        foreach (var (name, value) in env)
        {
            if (value is not null && name != "ELECTRON_OVERRIDE_DIST_PATH")
            {
                info.Environment[name] = value;
            }
        }

        var failure = await RunInstallAsync(info, log, cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            throw new InfrastructureException(
                "ELECTRON_INSTALL_FAILED",
                $"downloading the Electron {installed.Version} binary failed: {failure}"
            );
        }
    }

    /// <summary>Starts the install process and waits for it; why it failed, or null when it exited with 0.</summary>
    private static async Task<string?> RunInstallAsync(
        ProcessStartInfo info,
        Action<string> log,
        CancellationToken cancellationToken
    )
    {
        Process process;
        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException("the install process did not start");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return error.Message;
        }

        using (process)
        {
            var tail = new StringBuilder();
            var tailLock = new object();
            void Read(string? line)
            {
                if (line is null)
                {
                    return;
                }

                lock (tailLock)
                {
                    tail.Append(line).Append('\n');
                    if (tail.Length > InstallOutputTail)
                    {
                        tail.Remove(0, tail.Length - InstallOutputTail);
                    }
                }

                if (line.Trim().Length > 0)
                {
                    log(line.Trim());
                }
            }

            process.OutputDataReceived += (_, data) => Read(data.Data);
            process.ErrorDataReceived += (_, data) => Read(data.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // A cancelled run's process and everything it started go with it, as upstream's spawn `signal` ends its child. Its lock is
                // taken over once it is gone.
                await StopAsync(process).ConfigureAwait(false);
                await process
                    .WaitForExitAsync(CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(10))
                    .ConfigureAwait(false);
                return "The operation was aborted";
            }

            var code = process.ExitCode;
            if (code == 0)
            {
                return null;
            }

            string text;
            lock (tailLock)
            {
                text = tail.ToString().Trim();
            }

            // .NET reports a process killed by a signal as 128 + the signal.
            var signal = OperatingSystem.IsWindows() ? null : SignalName(code - 128);
            return $"install.js {(signal is null ? $"exited with {code}" : $"was killed ({signal})")}{(text.Length == 0 ? "" : $": {text}")}";
        }
    }

    /// <summary>
    /// Ends the install process of a cancelled run: SIGTERM, which lets it end and reap the process that writes (upstream's child is that
    /// process itself), else everything it started. .NET-only.
    /// </summary>
    private static async Task StopAsync(Process process)
    {
        try
        {
            if (!OperatingSystem.IsWindows() && Kill(process.Id, 15) == 0)
            {
                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try
                {
                    await process.WaitForExitAsync(grace.Token).ConfigureAwait(false);
                    return;
                }
                catch (OperationCanceledException)
                {
                    // It did not stop in time.
                    process.Refresh();
                }
            }

            process.Kill(entireProcessTree: true);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Exited meanwhile.
            return;
        }
    }

#pragma warning disable SYSLIB1054 // Two integers need no marshalling; LibraryImport would need unsafe code enabled.
    [DllImport("libc", EntryPoint = "kill")]
    private static extern int Kill(int pid, int signal);
#pragma warning restore SYSLIB1054

    /// <summary>The name of the signal a process ended with when it was killed by one of those that end a process, else null. .NET-only: Node reports the name itself.</summary>
    private static string? SignalName(int signal) =>
        signal switch
        {
            1 => "SIGHUP",
            2 => "SIGINT",
            3 => "SIGQUIT",
            6 => "SIGABRT",
            9 => "SIGKILL",
            11 => "SIGSEGV",
            13 => "SIGPIPE",
            15 => "SIGTERM",
            _ => null,
        };

    /// <summary>
    /// Why <c>app.appPath</c> names no app Electron can start, or null when it does: a main script, or a directory whose <c>package.json</c>
    /// names an existing <c>main</c> (else Electron runs its <c>index.js</c>). Upstream's <c>appPathProblem</c>.
    /// </summary>
    public static string? AppPathProblem(string projectRoot, string appPath)
    {
        var resolved = FullPath(appPath, projectRoot);
        if (!File.Exists(resolved) && !Directory.Exists(resolved))
        {
            return $"app.appPath names {resolved}, which does not exist";
        }

        if (File.Exists(resolved))
        {
            return null;
        }

        var manifest = Path.Combine(resolved, "package.json");
        var main = "index.js";
        if (File.Exists(manifest))
        {
            try
            {
                // A byte order mark at the start, which an editor on Windows may write, Electron reads past, as Node does.
                var text = File.ReadAllText(manifest, Encoding.UTF8).TrimStart('﻿');
                using var parsed = JsonDocument.Parse(text);
                if (
                    parsed.RootElement.ValueKind == JsonValueKind.Object
                    && parsed.RootElement.TryGetProperty("main", out var mainProperty)
                    && mainProperty.ValueKind == JsonValueKind.String
                    && mainProperty.GetString() is { Length: > 0 } named
                )
                {
                    main = named;
                }
            }
            catch (JsonException)
            {
                return $"app.appPath names {resolved}, whose package.json is not valid JSON";
            }
        }

        var script = FullPath(main, resolved);
        if (!File.Exists(script) && !Directory.Exists(script) && !File.Exists($"{script}.js"))
        {
            return $"app.appPath names {resolved}, and its main script {script} does not exist; set \"main\" in its package.json";
        }

        return null;
    }

    /// <summary>Upstream's <c>existsSync</c>, which a test can stand in for (<see cref="ExistsOverride"/>).</summary>
    private static bool Exists(string path) => s_exists.Value?.Invoke(path) ?? File.Exists(path);

    /// <summary>What the package's <c>path.txt</c> names, empty when there is none: a download removes one left by an earlier download, and writes its own last. Upstream's <c>namedBinary</c>.</summary>
    private static string NamedBinary(string directory)
    {
        try
        {
            return File.ReadAllText(Path.Combine(directory, "path.txt")).Trim();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return "";
        }
    }

    /// <summary>Where a dist directory keeps the binary on <paramref name="platform"/>: what the package's <c>install.js</c> writes to <c>path.txt</c>. Upstream's <c>platformBinary</c>.</summary>
    private static string PlatformBinary(string platform) =>
        platform == "darwin" ? Path.Combine("Electron.app", "Contents", "MacOS", "Electron")
        : platform == "win32" ? "electron.exe"
        : "electron";

    /// <summary>Whether this override points back into the package distribution an install has started writing: the directory is that one, or the binary found in it is really a file inside it. Upstream's <c>usesIncompleteDistribution</c>.</summary>
    private static bool UsesIncompleteDistribution(string directory, string @override, string? binary)
    {
        if (!File.Exists(Path.Combine(directory, InstallLock.IncompleteInstall)))
        {
            return false;
        }

        var dist = Path.Combine(directory, "dist");
        if (Path.GetFullPath(@override) == dist)
        {
            return true;
        }

        try
        {
            var written = RealPath(dist);
            return RealPath(@override) == written
                || (
                    binary is not null
                    && RealPath(binary).StartsWith(written + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                );
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Resolves every link of <paramref name="path"/>, as Node's <c>realpathSync</c> does; throws when it does not exist.</summary>
    internal static string RealPath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (
            var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
        )
        {
            current = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (!info.Exists)
            {
                throw new FileNotFoundException(null, current);
            }

            var target = info.ResolveLinkTarget(true);
            if (target is not null)
            {
                current = target.FullName;
            }
        }

        return current;
    }

    /// <summary>The project's <c>electron</c> package, or null when the project has none. Upstream's <c>electronPackage</c>.</summary>
    private static ElectronPackage? FindElectronPackage(
        string projectRoot,
        IReadOnlyDictionary<string, string?> env,
        string platform
    )
    {
        var manifest = ResolveManifest(projectRoot);
        if (manifest is null)
        {
            return null;
        }

        var directory = Path.GetDirectoryName(manifest)!;
        var version = "unknown";
        using (var parsed = JsonDocument.Parse(File.ReadAllText(manifest)))
        {
            if (
                parsed.RootElement.ValueKind == JsonValueKind.Object
                && parsed.RootElement.TryGetProperty("version", out var versionProperty)
                && versionProperty.ValueKind == JsonValueKind.String
            )
            {
                version = versionProperty.GetString()!;
            }
        }

        var relative = NamedBinary(directory);
        // Electron's own index.js takes the binary from ELECTRON_OVERRIDE_DIST_PATH when it is set (a build of your own, Nix), under the name in `path.txt`, else `electron`. A download removes `path.txt` while it writes, so with none the platform's own name is looked for too.
        env.TryGetValue("ELECTRON_OVERRIDE_DIST_PATH", out var @override);
        if (!string.IsNullOrEmpty(@override))
        {
            string[] names = relative.Length == 0 ? ["electron", PlatformBinary(platform)] : [relative];
            var found = names.Select(name => Path.Combine(@override, name)).FirstOrDefault(Exists);
            // Check after looking for the binary: extraction can start between reading path.txt and finding the new file.
            if (!UsesIncompleteDistribution(directory, @override, found))
            {
                return new ElectronPackage(
                    directory,
                    found,
                    version,
                    found ?? Path.Combine(@override, relative.Length == 0 ? "electron" : relative)
                );
            }
        }

        var binary = relative.Length == 0 ? null : Path.Combine(directory, "dist", relative);
        var ready = binary is not null && Exists(binary) && NamedBinary(directory) == relative;
        return new ElectronPackage(directory, ready ? binary : null, version, null);
    }

    /// <summary>Node's <c>require.resolve('electron/package.json')</c> from a project: the nearest <c>node_modules/electron</c> up the tree, with its links resolved.</summary>
    private static string? ResolveManifest(string projectRoot)
    {
        for (
            var directory = Path.GetFullPath(projectRoot);
            directory is not null;
            directory = Path.GetDirectoryName(directory)
        )
        {
            var candidate = Path.Combine(directory, "node_modules", "electron", "package.json");
            if (File.Exists(candidate))
            {
                return RealPath(candidate);
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a path names a regular file this process may execute: a directory passes the execute-permission check too (search permission),
    /// so it is ruled out first. A packaged macOS app is the binary inside the bundle, <c>MyApp.app/Contents/MacOS/MyApp</c>, not the
    /// <c>.app</c> directory. Windows has no execute permission, and starts only a program image: a file that begins with the <c>MZ</c>
    /// signature, which a shortcut or a script does not. Upstream's <c>isExecutableFile</c>.
    /// </summary>
    private static bool IsExecutableFile(string file, string platform)
    {
        try
        {
            if (!File.Exists(file))
            {
                return false;
            }

            if (platform != "win32")
            {
                // .NET-only: `access(X_OK)` is read off the mode, where any execute bit stands for it.
                return OperatingSystem.IsWindows()
                    || (
                        File.GetUnixFileMode(file)
                        & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)
                    ) != 0;
            }

            using var stream = File.OpenRead(file);
            var signature = new byte[2];
            return stream.Read(signature, 0, 2) == 2 && signature[0] == 'M' && signature[1] == 'Z';
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Node's <c>path.resolve(base, path)</c>: an empty path is the base, and a name no file system takes names nothing. .NET-only: <c>GetFullPath</c> throws for both.</summary>
    private static string FullPath(string path, string basePath)
    {
        try
        {
            return path.Length == 0 ? Path.GetFullPath(basePath) : Path.GetFullPath(path, basePath);
        }
        catch (ArgumentException)
        {
            return Path.Combine(basePath, path);
        }
    }

    /// <summary>The names in a directory, or none when it cannot be read. Upstream's <c>entries</c>.</summary>
    private static List<string> Entries(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName).OfType<string>().ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Where a Squirrel.Windows launcher's app is, when <paramref name="file"/> is one: an installer made with Squirrel (electron-winstaller,
    /// Electron Forge's default) puts the app in <c>app-&lt;version&gt;</c> folders beside <c>Update.exe</c>, and a small launcher of the app's
    /// name next to them. The launcher starts one of the versions and exits, so the engine would be left holding a process that is not the
    /// app. One installed version is named by its path; of several, the launcher's pick is its own rule, so their folders are named.
    /// Upstream's <c>squirrelApp</c>.
    /// </summary>
    private static string? SquirrelApp(string file)
    {
        var directory = Path.GetDirectoryName(file)!;
        var name = Path.GetFileName(file);
        var siblings = Entries(directory);
        if (!siblings.Any(sibling => sibling.Equals("update.exe", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var versions = siblings
            .Where(sibling => AppFolder().IsMatch(sibling) && File.Exists(Path.Combine(directory, sibling, name)))
            .Order(StringComparer.Ordinal)
            .ToList();
        if (versions.Count == 0)
        {
            return null;
        }

        return versions.Count == 1
            ? Path.Combine(directory, versions[0], name)
            : $"{name} in one of the version folders beside it ({string.Join(", ", versions)})";
    }

    /// <summary>What to name instead of an <c>executablePath</c> that is no executable file, for the mistakes each platform invites. Upstream's <c>executableHint</c>.</summary>
    private static string ExecutableHint(string resolved, string platform)
    {
        if (AppBundle().IsMatch(resolved))
        {
            return $"; a macOS app runs as the binary inside its bundle, {Path.Combine(resolved, "Contents", "MacOS", Path.GetFileNameWithoutExtension(resolved.TrimEnd('/', '\\')))}";
        }

        if (platform != "win32")
        {
            return "";
        }

        if (resolved.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return "; it is a shortcut: name the .exe it points to (its Target, under Properties)";
        }

        if (IsExecutableFile($"{resolved}.exe", platform))
        {
            return $"; name the file with its extension, {SquirrelApp($"{resolved}.exe") ?? $"{resolved}.exe"}";
        }

        if (!Directory.Exists(resolved))
        {
            return "";
        }

        var programs = Entries(resolved)
            .Where(name => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
        if (programs.Count == 0)
        {
            return "; name the app's .exe, not a folder";
        }

        // A Squirrel install's own folder: the app is not the launcher at its top.
        var installed = programs
            .Select(name => SquirrelApp(Path.Combine(resolved, name)))
            .FirstOrDefault(app => app is not null);
        if (installed is not null)
        {
            return $"; name the app's .exe, {installed}";
        }

        return $"; name the app's .exe inside the folder (it holds {string.Join(", ", programs.Take(NamedExecutables))}{(programs.Count > NamedExecutables ? ", and more" : "")})";
    }

    /// <summary>Upstream's <c>locateExecutable</c>.</summary>
    private static Executable LocateExecutable(
        string projectRoot,
        string? executablePath,
        IReadOnlyDictionary<string, string?> env,
        string platform
    )
    {
        if (executablePath is not null)
        {
            var resolved = FullPath(executablePath, projectRoot);
            if (!IsExecutableFile(resolved, platform))
            {
                return new Misconfigured(
                    $"electron({{ executablePath }}) names {resolved}, which is not an executable file{ExecutableHint(resolved, platform)}"
                );
            }

            var launched = platform == "win32" ? SquirrelApp(resolved) : null;
            if (launched is not null)
            {
                return new Misconfigured(
                    $"electron({{ executablePath }}) names {resolved}, the launcher its installer left there: it starts the app and exits, so name the app itself, {launched}"
                );
            }

            return new Named(resolved);
        }

        var installed = FindElectronPackage(projectRoot, env, platform);
        if (installed is null)
        {
            return new Misconfigured(
                $"electron() starts the electron package installed in the project, and {projectRoot} has none: install it (npm install --save-dev electron), or name an executable with electron({{ executablePath }})"
            );
        }

        if (installed.Binary is not null)
        {
            return new Installed(installed.Binary, installed.Version);
        }

        // The variable is wrong, and downloading would not help.
        if (installed.Override is not null)
        {
            return new Misconfigured(
                $"ELECTRON_OVERRIDE_DIST_PATH names the directory of the Electron binary, and none is at {installed.Override}; fix the variable or unset it"
            );
        }

        return new Undownloaded(installed);
    }

    [GeneratedRegex(@"^app-\d", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex AppFolder();

    [GeneratedRegex(@"\.app[\\/]?\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex AppBundle();

    /// <summary>The <c>electron</c> package a project installed: its directory and the binary it runs. Upstream's <c>ElectronPackage</c>.</summary>
    private sealed record ElectronPackage(string Directory, string? Binary, string Version, string? Override);

    /// <summary>What a launch would start, or why it has nothing to start. Upstream's <c>Executable</c> union.</summary>
    private abstract record Executable;

    private sealed record Named(string File) : Executable;

    private sealed record Installed(string File, string Version) : Executable;

    private sealed record Undownloaded(ElectronPackage Package) : Executable;

    private sealed record Misconfigured(string Problem) : Executable;
}

/// <summary>What <see cref="ElectronExecutable.DescribeExecutable"/> says: <c>pass</c>, <c>warn</c> or <c>fail</c>, and why.</summary>
public sealed record ExecutableDescription(string Status, string Message);
