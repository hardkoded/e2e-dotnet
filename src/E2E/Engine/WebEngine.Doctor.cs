// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace E2E.Engine;

/// <summary>
/// The doctor half of the engine (upstream <c>surface.ts</c> <c>doctor</c>, <c>install.ts</c> <c>browserCheck</c>, and
/// <c>init-scripts.ts</c> <c>doctor</c>): the checks <c>e2e doctor</c> asks for, without starting a browser.
/// </summary>
public sealed partial class WebEngineAdapter : IDoctorEngine
{
    private const string BrowsersPathVariable = "PLAYWRIGHT_BROWSERS_PATH";

    /// <summary>Upstream's bound on the sandbox probe.</summary>
    private static readonly TimeSpan SandboxProbeTimeout = TimeSpan.FromSeconds(10);

    private static readonly Lock s_browsersPathLock = new();

    // What ProjectEnv last wrote to the process, and the relative path it came from, so another project resolves its own.
    private static (string Declared, string Resolved)? s_browsersPath;

    /// <summary>
    /// The checks of <c>e2e doctor</c>: the init scripts a start reads, and the browser, which only a local launch needs on this machine.
    /// </summary>
    public async Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(
        EngineDoctorInfo info,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(info);
        var scripts = await InitScriptsCheckAsync(info.ProjectRoot, cancellationToken).ConfigureAwait(false);
        if (_leases is not null)
        {
            return
            [
                .. scripts,
                new EngineDoctorCheck(
                    "browser",
                    EngineDoctorStatus.Skip,
                    $"browsers come from the \"{_leases.Name}\" provider"
                ),
            ];
        }

        if (_options.Connect is not null)
        {
            return
            [
                .. scripts,
                new EngineDoctorCheck("browser", EngineDoctorStatus.Skip, "the browser is attached over CDP"),
            ];
        }

        return
        [
            .. scripts,
            .. await BrowserCheckAsync(
                    _options.BrowserName,
                    ProjectEnv(info.ProjectRoot, info.Env),
                    info.Headed || !_headless,
                    _options.ChromiumSandbox ?? BrowserConnection.DefaultChromiumSandbox(),
                    platform: HostPlatform,
                    uid: HostUid,
                    cancellationToken: cancellationToken
                )
                .ConfigureAwait(false),
        ];
    }

    /// <summary>The <c>init-scripts</c> check of <c>e2e doctor</c>: none without scripts, else whether every file reads (upstream's <c>ConfiguredInitScripts.doctor</c>).</summary>
    private async Task<IReadOnlyList<EngineDoctorCheck>> InitScriptsCheckAsync(
        string projectRoot,
        CancellationToken cancellationToken
    )
    {
        var count = _options.InitScripts?.Count ?? 0;
        if (count == 0)
        {
            return [];
        }

        try
        {
            await ReadInitScriptsAsync(projectRoot, cancellationToken).ConfigureAwait(false);
        }
        catch (EngineException ex)
        {
            return [new EngineDoctorCheck("init-scripts", EngineDoctorStatus.Fail, ex.Message)];
        }

        return
        [
            new EngineDoctorCheck(
                "init-scripts",
                EngineDoctorStatus.Pass,
                count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + (count == 1 ? " script reads" : " scripts read")
            ),
        ];
    }

    /// <summary>
    /// The <c>browser</c> check of <c>e2e doctor</c>: a <c>fail</c> when this host cannot run the local launch (a headed browser on Linux
    /// with no display server, or a Chromium whose sandbox cannot start with <paramref name="chromiumSandbox"/> on), else whether the build
    /// a run launches is on disk, a <c>warn</c> when the first run will download it (a <c>fail</c> when the download host is no URL), or none
    /// when <paramref name="env"/> points at another browser cache than this process loaded (upstream's <c>browserCheck</c>).
    /// <paramref name="isInstalled"/>, <paramref name="platform"/>, and <paramref name="uid"/> are test seams.
    /// </summary>
    internal static async Task<IReadOnlyList<EngineDoctorCheck>> BrowserCheckAsync(
        BrowserName name,
        IReadOnlyDictionary<string, string?> env,
        bool headed,
        bool chromiumSandbox,
        Func<BrowserName, bool?>? isInstalled = null,
        OSPlatform? platform = null,
        int? uid = null,
        CancellationToken cancellationToken = default
    )
    {
        var browserName = BrowserConnection.NameOf(name);
        if (LaunchSupportProblem(name, headed, platform, uid) is { } problem)
        {
            return [BrowserFailure(problem)];
        }

        var linux = (platform ?? BrowserConnection.CurrentPlatform()) == OSPlatform.Linux;
        if (headed && linux && !HasDisplayServer(env))
        {
            return
            [
                BrowserFailure(
                    $"headed {browserName} needs a display server on Linux, but DISPLAY and WAYLAND_DISPLAY are unset; run headless or under xvfb-run"
                ),
            ];
        }

        var installed = (isInstalled ?? (browser => IsBrowserInstalled(browser, env, headed)))(name);
        if (installed is null)
        {
            return [];
        }

        if (installed is false)
        {
            if (DownloadHostProblem(name, env) is { } downloadHost)
            {
                return [BrowserFailure(downloadHost)];
            }

            return
            [
                new EngineDoctorCheck(
                    "browser",
                    EngineDoctorStatus.Warn,
                    $"{browserName} is not installed; the first run downloads it, or run \"e2e install {browserName}\" now"
                ),
            ];
        }

        if (
            name == BrowserName.Chromium
            && chromiumSandbox
            && linux
            && await ChromiumSandboxProblemAsync(env, headed, cancellationToken).ConfigureAwait(false) is { } sandbox
        )
        {
            return [BrowserFailure(sandbox)];
        }

        return [new EngineDoctorCheck("browser", EngineDoctorStatus.Pass, browserName + " is installed")];
    }

    private static EngineDoctorCheck BrowserFailure(string message) => new("browser", EngineDoctorStatus.Fail, message);

    /// <summary>
    /// Whether a headed browser on Linux has a display server to open a window on: <c>DISPLAY</c>, <c>WAYLAND_DISPLAY</c>, or, with
    /// <c>WAYLAND_DISPLAY</c> unset, the default <c>wayland-0</c> socket of <c>XDG_RUNTIME_DIR</c> (upstream's <c>hasDisplayServer</c>).
    /// </summary>
    private static bool HasDisplayServer(IReadOnlyDictionary<string, string?> env)
    {
        var wayland = env.GetValueOrDefault("WAYLAND_DISPLAY");
        if (!string.IsNullOrEmpty(env.GetValueOrDefault("DISPLAY")) || !string.IsNullOrEmpty(wayland))
        {
            return true;
        }

        var runtime = env.GetValueOrDefault("XDG_RUNTIME_DIR");
        if (wayland is not null || string.IsNullOrEmpty(runtime))
        {
            return false;
        }

        // .NET has no `isSocket`: only a listening socket accepts the connection.
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)
            {
                Blocking = false,
            };
            socket.Connect(new UnixDomainSocketEndPoint(Path.Combine(runtime, "wayland-0")));
            return true;
        }
        catch (SocketException cause) when (cause.SocketErrorCode == SocketError.WouldBlock)
        {
            // A listener whose backlog is full is still a socket.
            return true;
        }
        catch (Exception cause) when (cause is SocketException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Why the first run cannot download from the download host of <paramref name="name"/>, or null (upstream's check of
    /// <c>downloadUrl</c>, as far as the driver refuses the value too). The driver reads the browser's own variable before
    /// <c>PLAYWRIGHT_DOWNLOAD_HOST</c>. The value is not echoed: it may hold a credential.
    /// </summary>
    private static string? DownloadHostProblem(BrowserName name, IReadOnlyDictionary<string, string?> env)
    {
        var variable = $"PLAYWRIGHT_{BrowserConnection.NameOf(name).ToUpperInvariant()}_DOWNLOAD_HOST";
        if (string.IsNullOrEmpty(env.GetValueOrDefault(variable)))
        {
            variable = DownloadHostVariable;
        }

        var configured = env.GetValueOrDefault(variable);
        return
            string.IsNullOrEmpty(configured)
            || (
                Uri.TryCreate(configured, UriKind.Absolute, out var host)
                && (host.Scheme == Uri.UriSchemeHttp || host.Scheme == Uri.UriSchemeHttps)
            )
            ? null
            : variable + " must be an http:// or https:// URL, such as \"https://mirror.corp.example/playwright\"";
    }

    /// <summary>
    /// Starts the installed Chromium with its sandbox on and reads what it prints: a sandbox this host refuses is named (upstream's
    /// <c>chromiumSandboxProblem</c>). Null when it starts, or when the executable is not where the driver installs it.
    /// </summary>
    private static async Task<string?> ChromiumSandboxProblemAsync(
        IReadOnlyDictionary<string, string?> env,
        bool headed,
        CancellationToken cancellationToken
    )
    {
        if (RunnableExecutable(env, headed) is not var (executable, fullBuild))
        {
            return null;
        }

        var profile = Directory.CreateTempSubdirectory("e2e-chromium-").FullName;
        try
        {
            var start = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add(fullBuild ? "--headless=new" : "--headless");
            start.ArgumentList.Add("--user-data-dir=" + profile);
            start.ArgumentList.Add("--dump-dom");
            start.ArgumentList.Add("about:blank");
            using var process = Process.Start(start)!;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(SandboxProbeTimeout);
            var refused = new StrongBox<bool>();
            try
            {
                var errors = ReadSandboxFailureAsync(process.StandardError, refused, deadline.Token);
                var dom = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, deadline.Token);
                await Task.WhenAll(errors, dom, process.WaitForExitAsync(deadline.Token)).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                // A browser that hangs is judged by what it printed, as upstream's `execFile` timeout is.
                Debug.WriteLine(ex.Message);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    // The profile cannot go while the browser still writes it.
                    using var killed = new CancellationTokenSource(SandboxProbeTimeout);
                    await process.WaitForExitAsync(killed.Token).ConfigureAwait(false);
                }
            }

            return refused.Value ? BrowserConnection.ChromiumSandboxProblem : null;
        }
        catch (Win32Exception)
        {
            // A file that does not start says nothing about the sandbox.
            return null;
        }
        finally
        {
            try
            {
                Directory.Delete(profile, recursive: true);
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // A browser process still writing its profile leaves a temp directory, which fails no check.
                Debug.WriteLine(cause.Message);
            }
        }
    }

    private static async Task ReadSandboxFailureAsync(
        StreamReader reader,
        StrongBox<bool> refused,
        CancellationToken cancellationToken
    )
    {
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            refused.Value |= BrowserConnection.ChromiumSandboxFailure().IsMatch(line);
        }
    }

    /// <summary>The installed Chromium the run launches on Linux, and whether it is the full build; null when it is not found.</summary>
    private static (string Executable, bool FullBuild)? RunnableExecutable(
        IReadOnlyDictionary<string, string?> env,
        bool headed
    )
    {
        var product = headed ? "chromium" : "chromium-headless-shell";
        if (
            BrowsersCache(env.GetValueOrDefault(BrowsersPathVariable)) is not { } cache
            || BrowserRevision(product) is not var (revision, _)
        )
        {
            return null;
        }

        var directory = Path.Combine(cache, product.Replace('-', '_') + "-" + revision);
        string[] candidates = headed
            ? ["chrome-linux64/chrome", "chrome-linux/chrome"]
            : ["chrome-headless-shell-linux64/chrome-headless-shell", "chrome-linux/headless_shell"];
        var executable = candidates.Select(each => Path.Combine(directory, each)).FirstOrDefault(File.Exists);
        return executable is null ? null : (executable, headed);
    }

    /// <summary>
    /// <paramref name="env"/> with a relative <c>PLAYWRIGHT_BROWSERS_PATH</c> resolved against the project root (upstream's <c>projectEnv</c>).
    /// The Playwright driver reads this process's environment, so the resolved path is set there too when it holds the same value.
    /// </summary>
    internal static IReadOnlyDictionary<string, string?> ProjectEnv(
        string? projectRoot,
        IReadOnlyDictionary<string, string?> env
    )
    {
        lock (s_browsersPathLock)
        {
            var value = env.GetValueOrDefault(BrowsersPathVariable);
            var declared = s_browsersPath is var (relative, written) && value == written ? relative : value;
            if (projectRoot is null || string.IsNullOrEmpty(declared) || declared == "0" || Path.IsPathRooted(declared))
            {
                return env;
            }

            var resolved = Path.GetFullPath(declared, Path.GetFullPath(projectRoot));
            if (Environment.GetEnvironmentVariable(BrowsersPathVariable) == value)
            {
                Environment.SetEnvironmentVariable(BrowsersPathVariable, resolved);
                s_browsersPath = (declared, resolved);
            }

            return new Dictionary<string, string?>(env) { [BrowsersPathVariable] = resolved };
        }
    }

    /// <summary>
    /// Whether the build the run launches (the headless shell for headless Chromium, else the full build) finished installing in the
    /// browser cache, or null when <paramref name="env"/> points at another cache than this process loaded, or the cache or the
    /// revision cannot be told (upstream's <c>isBrowserInstalled</c>). The port reads the revision from the driver's <c>browsers.json</c>
    /// instead of asking a driver, which would start a process.
    /// </summary>
    private static bool? IsBrowserInstalled(BrowserName name, IReadOnlyDictionary<string, string?> env, bool headed)
    {
        var declared = env.GetValueOrDefault(BrowsersPathVariable);
        if (
            !string.Equals(declared, Environment.GetEnvironmentVariable(BrowsersPathVariable), StringComparison.Ordinal)
        )
        {
            return null;
        }

        var cache = BrowsersCache(declared);
        var product =
            name == BrowserName.Chromium && !headed ? "chromium-headless-shell" : BrowserConnection.NameOf(name);
        if (cache is null || BrowserRevision(product) is not var (revision, overridden) || revision is null)
        {
            return null;
        }

        // A build with per-platform revision overrides installs under a host-specific name this check does not rebuild: found is a pass, missing is unknown.
        return File.Exists(Path.Combine(cache, product.Replace('-', '_') + "-" + revision, "INSTALLATION_COMPLETE"))
                ? true
            : overridden ? null
            : false;
    }

    /// <summary>Playwright's browser cache: the declared path, else the operating system's default. Null for <c>0</c>, which places it inside the driver.</summary>
    private static string? BrowsersCache(string? declared)
    {
        if (!string.IsNullOrEmpty(declared))
        {
            // A relative path resolves against INIT_CWD (the directory a package manager ran from) else the working directory, as Playwright does.
            var initCwd = Environment.GetEnvironmentVariable("INIT_CWD");
            return declared == "0"
                ? null
                : Path.GetFullPath(
                    declared,
                    string.IsNullOrEmpty(initCwd) ? Directory.GetCurrentDirectory() : Path.GetFullPath(initCwd)
                );
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            return string.IsNullOrEmpty(local) ? null : Path.Combine(local, "ms-playwright");
        }

        if (OperatingSystem.IsMacOS())
        {
            return string.IsNullOrEmpty(home) ? null : Path.Combine(home, "Library", "Caches", "ms-playwright");
        }

        var xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        var root =
            !string.IsNullOrEmpty(xdg) ? xdg
            : string.IsNullOrEmpty(home) ? null
            : Path.Combine(home, ".cache");
        return root is null ? null : Path.Combine(root, "ms-playwright");
    }

    /// <summary>The revision of <paramref name="product"/> in the driver's <c>browsers.json</c>, and whether it has per-platform revision overrides; null when the file does not say.</summary>
    private static (string? Revision, bool Overridden)? BrowserRevision(string product)
    {
        try
        {
            using var document = JsonDocument.Parse(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, ".playwright", "package", "browsers.json"))
            );
            return document
                .RootElement.GetProperty("browsers")
                .EnumerateArray()
                .Where(browser => browser.GetProperty("name").GetString() == product)
                .Select(browser =>
                    ((string? Revision, bool Overridden)?)
                        (
                            browser.GetProperty("revision").GetString(),
                            browser.TryGetProperty("revisionOverrides", out var overrides)
                                && overrides.EnumerateObject().Any()
                        )
                )
                .FirstOrDefault();
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or JsonException
                        or KeyNotFoundException
                        or InvalidOperationException
            )
        {
            return null;
        }
    }
}
