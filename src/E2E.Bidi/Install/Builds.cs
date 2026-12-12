// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Frozen;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace E2E.Bidi.Install;

/// <summary>A browser the engine installs a pinned build of. Upstream's <c>BrowserName</c>.</summary>
internal enum BrowserName
{
    Chromium,
    Firefox,
}

/// <summary>
/// A pinned build: a browser, and for Chromium which program. A headless run takes <c>chrome-headless-shell</c>, as Playwright's does:
/// full Chrome runs AppKit even with <c>--headless</c>, and on macOS its main thread is killed (<c>EXC_GUARD</c>) while it posts native
/// accessibility notifications, a few seconds into some launches. Upstream's <c>BuildName</c>.
/// </summary>
internal enum BuildName
{
    Chromium,
    ChromiumHeadlessShell,
    Firefox,
}

/// <summary>How a build's archive is unpacked. Upstream's <c>ArchiveKind</c>.</summary>
internal enum ArchiveKind
{
    Zip,
    TarXz,
    Dmg,
}

/// <summary>One pinned build for one host: where it comes from, its checksum, and where its executable lands. Upstream's <c>BuildRecord</c>.</summary>
internal sealed record BuildRecord
{
    /// <summary>Names its install directory, lock, and leftovers in the cache.</summary>
    public required BuildName Browser { get; init; }

    /// <summary>The product's name as messages print it.</summary>
    public required string Product { get; init; }

    public required string Version { get; init; }

    /// <summary>The upstream platform label, for messages.</summary>
    public required string Platform { get; init; }

    public required string Url { get; init; }

    /// <summary>Lowercase hex SHA-256 of the archive at <see cref="Url"/>.</summary>
    public required string Sha256 { get; init; }

    /// <summary>The archive's size in bytes, for messages.</summary>
    public required long Size { get; init; }

    public required ArchiveKind Archive { get; init; }

    /// <summary>The executable's path inside the install directory, <c>/</c>-separated.</summary>
    public required string Executable { get; init; }

    /// <summary>For a disk image: the app bundle at the image's root that is copied out.</summary>
    public string? Bundle { get; init; }
}

/// <summary>A host's build of a browser, or why this host has none. Upstream's <c>BuildLookup</c>.</summary>
internal sealed record BuildLookup(BuildRecord? Build, string? Unsupported);

/// <summary>What <see cref="Builds.CacheRoot"/> reads of the machine, passed in so tests can name any platform. Upstream's <c>host</c> parameter.</summary>
internal sealed record CacheHost(string Platform, string HomeDirectory, string WorkingDirectory);

/// <summary>
/// The pinned browser builds, where each one is cached, and how one is downloaded, checked, and unpacked. Internal to the installer:
/// <see cref="BrowserInstall"/> is the surface, and tests reach this class directly to drive a download from a local server with a build
/// record of their own. Port of upstream's <c>packages/bidi/src/install/builds.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Builds
{
    private const string Chrome = "Chrome for Testing";
    private const string HeadlessShell = "Chrome for Testing headless shell";
    private const string Firefox = "Firefox";

    /// <summary>Written into the install directory last, holding the archive's hash: without it the directory is not an install. Upstream's <c>MARKER</c>.</summary>
    private const string Marker = ".complete";

    private const string MacChrome = "Google Chrome for Testing.app/Contents/MacOS/Google Chrome for Testing";

    /// <summary>Pinned versions. A bump re-pins every URL, size, and hash below, the headless shell's too. Upstream's <c>PINNED_VERSIONS</c>.</summary>
    public static IReadOnlyDictionary<BrowserName, string> PinnedVersions { get; } =
        new Dictionary<BrowserName, string>
        {
            [BrowserName.Chromium] = "158.0.8127.107",
            [BrowserName.Firefox] = "161.0.1",
        };

    /// <summary>How long a cancelled unpacking tool may take to stop on SIGTERM before it is killed. Upstream's <c>KILL_GRACE_MS</c>.</summary>
    private static readonly TimeSpan s_killGrace = TimeSpan.FromSeconds(5);

    private static readonly HttpClient s_http = new() { Timeout = Timeout.InfiniteTimeSpan };

    private static readonly BuildRecord s_firefoxMac = new()
    {
        Browser = BuildName.Firefox,
        Product = Firefox,
        Version = PinnedVersions[BrowserName.Firefox],
        Platform = "mac",
        Url =
            $"https://archive.mozilla.org/pub/firefox/releases/{PinnedVersions[BrowserName.Firefox]}/mac/en-US/Firefox%20{PinnedVersions[BrowserName.Firefox]}.dmg",
        Sha256 = "ca0d765e5c4bbf95015aafedafcbfb3a5dfd610cbf3287d84f84e82812e48956",
        Size = 166_986_443,
        Archive = ArchiveKind.Dmg,
        Executable = "Firefox.app/Contents/MacOS/firefox",
        Bundle = "Firefox.app",
    };

    /// <summary>Every pinned build, by name and <c>&lt;platform&gt;-&lt;arch&gt;</c> in Node's spelling.</summary>
    private static readonly FrozenDictionary<BuildName, FrozenDictionary<string, BuildRecord>> s_builds =
        new Dictionary<BuildName, FrozenDictionary<string, BuildRecord>>
        {
            [BuildName.Chromium] = new Dictionary<string, BuildRecord>
            {
                ["darwin-arm64"] = ChromeBuild(
                    "mac-arm64",
                    "e4d6b2ed13ff288fc7500bb6e7398a20c173e74457f8514c0fb930811952f300",
                    200_359_156,
                    MacChrome
                ),
                ["darwin-x64"] = ChromeBuild(
                    "mac-x64",
                    "49db2fdd120d18f9ca856ddffd1c99e4308ae839e52898c44e1652b0b65a686e",
                    213_038_890,
                    MacChrome
                ),
                ["linux-x64"] = ChromeBuild(
                    "linux64",
                    "6cd5523dce2a8fe69e1578f36602afcee2ddda3d89ca8030abe25d60929353f7",
                    208_053_173,
                    "chrome"
                ),
                ["linux-arm64"] = ChromeBuild(
                    "linux-arm64",
                    "18368baabebfa6cef247752a0c2778f431ed03c3940f64befea8b8fe2cee6d10",
                    205_800_827,
                    "chrome"
                ),
                ["win32-x64"] = ChromeBuild(
                    "win64",
                    "d0a7815ae8a34213d3ebf1a212f012b19465d85d2d1518158e3fe27126214337",
                    215_816_316,
                    "chrome.exe"
                ),
            }.ToFrozenDictionary(),
            [BuildName.ChromiumHeadlessShell] = new Dictionary<string, BuildRecord>
            {
                ["darwin-arm64"] = HeadlessShellBuild(
                    "mac-arm64",
                    "9ab7c86e4bee7ad5d0d6ae4eb7f23ebf82392cb404ed1e92664095bd152265e7",
                    105_065_585
                ),
                ["darwin-x64"] = HeadlessShellBuild(
                    "mac-x64",
                    "342b6f94805bc36cfd19118e34991d8416956d79189cf027c6c1fd74d75b91b7",
                    111_826_542
                ),
                ["linux-x64"] = HeadlessShellBuild(
                    "linux64",
                    "a471489f6d63a8bf235009d2a74f4465e9adff3c79eb8620602775a284b999af",
                    132_004_236
                ),
                ["linux-arm64"] = HeadlessShellBuild(
                    "linux-arm64",
                    "efa5fb5763113b9ef27ca815ec53550e20626c033681a59a7f00bbbde7a59bcd",
                    129_988_285
                ),
                ["win32-x64"] = HeadlessShellBuild(
                    "win64",
                    "8d16d67cab7cd6a45a90af8cb56446c02afad7e5d6f2e3741f026054607b7de8",
                    129_064_493,
                    "chrome-headless-shell.exe"
                ),
            }.ToFrozenDictionary(),
            [BuildName.Firefox] = new Dictionary<string, BuildRecord>
            {
                ["darwin-arm64"] = s_firefoxMac,
                ["darwin-x64"] = s_firefoxMac,
                ["linux-x64"] = FirefoxLinux(
                    "linux-x86_64",
                    "9ea2b36e5d7e5d2b73893d632dee3a74a6d3f35216a2f609b938cb1a8f5f91e9",
                    91_149_568
                ),
                ["linux-arm64"] = FirefoxLinux(
                    "linux-aarch64",
                    "8823be72d0b519f73061d3010728d6eaf2be49ab5c28b310c59cd9efbd391a6d",
                    81_525_144
                ),
            }.ToFrozenDictionary(),
        }.ToFrozenDictionary();

    /// <summary>The name a build's directory, lock and leftovers carry, as upstream's string union spells it.</summary>
    public static string Id(BuildName name) =>
        name switch
        {
            BuildName.Chromium => "chromium",
            BuildName.ChromiumHeadlessShell => "chromium-headless-shell",
            _ => "firefox",
        };

    /// <summary>The build a run of <paramref name="browser"/> takes: Chromium's headless shell unless the run is headed. Upstream's <c>buildName</c>.</summary>
    public static BuildName BuildNameFor(BrowserName browser, bool headed) =>
        browser == BrowserName.Chromium && !headed ? BuildName.ChromiumHeadlessShell
        : browser == BrowserName.Chromium ? BuildName.Chromium
        : BuildName.Firefox;

    /// <summary>The pinned build <paramref name="name"/> for a host, or a message saying it has none and what to do instead. Upstream's <c>buildFor</c>.</summary>
    public static BuildLookup BuildFor(BuildName name, string platform, string arch)
    {
        if (s_builds[name].TryGetValue($"{platform}-{arch}", out var build))
        {
            return new BuildLookup(build, null);
        }

        var browser = name == BuildName.Firefox ? BrowserName.Firefox : BrowserName.Chromium;
        var product = name switch
        {
            BuildName.Chromium => Chrome,
            BuildName.ChromiumHeadlessShell => HeadlessShell,
            _ => Firefox,
        };
        var version = PinnedVersions[browser];
        if (browser == BrowserName.Firefox && platform == "win32")
        {
            return new BuildLookup(
                null,
                $"{product} {version} has no build for Windows the engine can install (Mozilla ships Windows Firefox as an installer only); install Firefox and set executablePath to its firefox.exe"
            );
        }

        return new BuildLookup(
            null,
            $"{product} {version} has no pinned build for {platform}-{arch}; install {(browser == BrowserName.Chromium ? "Chromium or Chrome" : "Firefox")} and set executablePath to it"
        );
    }

    /// <summary>
    /// Where pinned builds are cached: <c>E2E_BIDI_BROWSERS_PATH</c> (absolute, or relative to the working directory), else the platform's
    /// per-user cache directory. Upstream's <c>cacheRoot</c>.
    /// </summary>
    public static string CacheRoot(IReadOnlyDictionary<string, string?> env, CacheHost host)
    {
        var pathApi = host.Platform == "win32" ? PathStyle.Windows : PathStyle.Posix;
        var overridePath = Get(env, "E2E_BIDI_BROWSERS_PATH");
        if (!string.IsNullOrEmpty(overridePath))
        {
            return pathApi.Resolve(host.WorkingDirectory, overridePath);
        }

        if (host.Platform == "darwin")
        {
            return pathApi.Join(host.HomeDirectory, "Library", "Caches", "e2e-bidi");
        }

        if (host.Platform == "win32")
        {
            var local = Get(env, "LOCALAPPDATA");
            return pathApi.Join(
                !string.IsNullOrEmpty(local) ? local : pathApi.Join(host.HomeDirectory, "AppData", "Local"),
                "e2e-bidi"
            );
        }

        var xdg = Get(env, "XDG_CACHE_HOME");

        // The XDG spec ignores a relative value.
        return pathApi.Join(
            xdg is not null && pathApi.IsAbsolute(xdg) ? xdg : pathApi.Join(host.HomeDirectory, ".cache"),
            "e2e-bidi"
        );
    }

    /// <summary>The directory one build installs into under <paramref name="root"/>. Upstream's <c>installDir</c>.</summary>
    public static string InstallDir(string root, BuildRecord build) =>
        Path.Combine(root, $"{Id(build.Browser)}-{build.Version}");

    /// <summary>The build's executable under <paramref name="root"/> when its install is complete, else null. Upstream's <c>installedExecutableIn</c>.</summary>
    public static string? InstalledExecutableIn(string root, BuildRecord build)
    {
        var dir = InstallDir(root, build);
        string marker;
        try
        {
            marker = File.ReadAllText(Path.Combine(dir, Marker), Encoding.UTF8).Trim();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var executable = ExecutableIn(dir, build);
        return marker == build.Sha256 && File.Exists(executable) ? executable : null;
    }

    /// <summary>
    /// Downloads <paramref name="build"/> into <paramref name="root"/>, checks its SHA-256, unpacks it into a staging directory, moves
    /// that into place, and writes the marker last. Returns the executable. The caller holds the build's install lock: this removes what
    /// an earlier, killed install of the same build left behind. Upstream's <c>downloadAndExtract</c>.
    /// </summary>
    public static async Task<string> DownloadAndExtractAsync(
        BuildRecord build,
        string root,
        Action<string> log,
        CancellationToken cancellationToken = default
    )
    {
        Directory.CreateDirectory(root);
        var prefix = $"{Id(build.Browser)}-{build.Version}-";
        await RemoveLeftoversAsync(root, prefix, build).ConfigureAwait(false);
        var id = Guid.NewGuid().ToString()[..8];
        var archive = Path.Combine(root, $".download-{prefix}{id}.{ArchiveExtension(build.Archive)}");
        var staging = Path.Combine(root, $".staging-{prefix}{id}");
        var target = InstallDir(root, build);
        try
        {
            log($"downloading {build.Product} {build.Version} ({build.Platform})");
            await DownloadAsync(build, archive, cancellationToken).ConfigureAwait(false);
            Directory.CreateDirectory(staging);
            await UnpackAsync(build, archive, staging, Path.Combine(root, $".mount-{prefix}{id}"), cancellationToken)
                .ConfigureAwait(false);
            if (!File.Exists(ExecutableIn(staging, build)))
            {
                throw new InfrastructureException(
                    "BROWSER_INSTALL_FAILED",
                    $"the archive from {build.Url} has no {build.Executable}"
                );
            }

            if (Directory.Exists(target))
            {
                Directory.Delete(target, true);
            }

            Directory.Move(staging, target);
            File.WriteAllText(Path.Combine(target, Marker), build.Sha256, new UTF8Encoding(false));
            var executable = ExecutableIn(target, build);
            log($"installed {build.Product} {build.Version} at {executable}");
            return executable;
        }
        finally
        {
            try
            {
                File.Delete(archive);
            }
            finally
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }
            }
        }
    }

    /// <summary>A Chrome for Testing <c>chrome</c> build, which a headed run takes, for one upstream platform. Upstream's <c>chromeBuild</c>.</summary>
    private static BuildRecord ChromeBuild(string platform, string sha256, long size, string executable)
    {
        var version = PinnedVersions[BrowserName.Chromium];
        return new BuildRecord
        {
            Browser = BuildName.Chromium,
            Product = Chrome,
            Version = version,
            Platform = platform,
            Url =
                $"https://storage.googleapis.com/chrome-for-testing-public/{version}/{platform}/chrome-{platform}.zip",
            Sha256 = sha256,
            Size = size,
            Archive = ArchiveKind.Zip,
            Executable = $"chrome-{platform}/{executable}",
        };
    }

    /// <summary>The Linux Firefox release tarball for one upstream platform. Upstream's <c>firefoxLinux</c>.</summary>
    private static BuildRecord FirefoxLinux(string platform, string sha256, long size)
    {
        var version = PinnedVersions[BrowserName.Firefox];
        return new BuildRecord
        {
            Browser = BuildName.Firefox,
            Product = Firefox,
            Version = version,
            Platform = platform,
            Url =
                $"https://archive.mozilla.org/pub/firefox/releases/{version}/{platform}/en-US/firefox-{version}.tar.xz",
            Sha256 = sha256,
            Size = size,
            Archive = ArchiveKind.TarXz,
            Executable = "firefox/firefox",
        };
    }

    /// <summary>A Chrome for Testing <c>chrome-headless-shell</c> build, the same version as <c>chrome</c>, for one upstream platform. Upstream's <c>headlessShellBuild</c>.</summary>
    private static BuildRecord HeadlessShellBuild(
        string platform,
        string sha256,
        long size,
        string executable = "chrome-headless-shell"
    )
    {
        var version = PinnedVersions[BrowserName.Chromium];
        return new BuildRecord
        {
            Browser = BuildName.ChromiumHeadlessShell,
            Product = HeadlessShell,
            Version = version,
            Platform = platform,
            Url =
                $"https://storage.googleapis.com/chrome-for-testing-public/{version}/{platform}/chrome-headless-shell-{platform}.zip",
            Sha256 = sha256,
            Size = size,
            Archive = ArchiveKind.Zip,
            Executable = $"chrome-headless-shell-{platform}/{executable}",
        };
    }

    private static string? Get(IReadOnlyDictionary<string, string?> env, string key) =>
        env.TryGetValue(key, out var value) ? value : null;

    private static string ArchiveExtension(ArchiveKind kind) =>
        kind switch
        {
            ArchiveKind.Zip => "zip",
            ArchiveKind.TarXz => "tar.xz",
            _ => "dmg",
        };

    /// <summary>The build's executable inside <paramref name="dir"/>. Upstream's <c>executableIn</c>.</summary>
    private static string ExecutableIn(string dir, BuildRecord build) =>
        Path.Combine([dir, .. build.Executable.Split('/')]);

    /// <summary>Removes the downloads and staging directories a killed install of one build left in <paramref name="root"/>, and detaches the disk images it left attached. Upstream's <c>removeLeftovers</c>.</summary>
    private static async Task RemoveLeftoversAsync(string root, string prefix, BuildRecord build)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(root).ToList())
        {
            var name = Path.GetFileName(entry);
            if (
                name.StartsWith($".download-{prefix}", StringComparison.Ordinal)
                || name.StartsWith($".staging-{prefix}", StringComparison.Ordinal)
            )
            {
                if (Directory.Exists(entry))
                {
                    Directory.Delete(entry, true);
                }
                else
                {
                    File.Delete(entry);
                }
            }
            else if (name.StartsWith($".mount-{prefix}", StringComparison.Ordinal))
            {
                await DetachAsync(entry, build).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Detaches the disk image attached at <paramref name="mountPoint"/>, if one is, and removes the mount point. Never cut short: an image
    /// left attached holds the mount point. One that will not detach is left for the next install to try again, never removed recursively,
    /// which would reach into the image. Upstream's <c>detach</c>.
    /// </summary>
    private static async Task DetachAsync(string mountPoint, BuildRecord build)
    {
        try
        {
            await RunAsync(
                    "hdiutil",
                    ["detach", mountPoint, "-force"],
                    $"unpack {build.Product} {build.Version}",
                    build
                )
                .ConfigureAwait(false);
        }
        catch (InfrastructureException)
        {
            // Not attached, or no hdiutil here.
            return;
        }

        try
        {
            Directory.Delete(mountPoint);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Still attached, or gone already.
            return;
        }
    }

    /// <summary>The error an aborted install throws. Upstream's <c>cancelled</c>.</summary>
    private static InfrastructureException Cancelled(BuildRecord build, Exception? cause = null) =>
        new(
            EngineErrorCodes.Cancelled,
            $"installing {build.Product} {build.Version} was cancelled",
            cause ?? new OperationCanceledException()
        );

    /// <summary>A failed install's error. Upstream's <c>installFailed</c>.</summary>
    private static InfrastructureException InstallFailed(string message, Exception? cause = null) =>
        cause is null ? new("BROWSER_INSTALL_FAILED", message) : new("BROWSER_INSTALL_FAILED", message, cause);

    /// <summary>Streams <c>build.Url</c> to <paramref name="file"/>, hashing as it goes, and rejects when the hash is not the pinned one. Upstream's <c>download</c>.</summary>
    private static async Task DownloadAsync(BuildRecord build, string file, CancellationToken cancellationToken)
    {
        Exception Failed(Exception cause) =>
            cancellationToken.IsCancellationRequested
                ? Cancelled(build, cause)
                : InstallFailed(
                    $"downloading {build.Product} {build.Version} from {build.Url} failed: {ErrorText(cause)}",
                    cause
                );

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            using var response = await s_http
                .GetAsync(build.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw InstallFailed(
                    $"downloading {build.Product} {build.Version} from {build.Url} failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd()
                );
            }

            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                var output = new FileStream(
                    file,
                    new FileStreamOptions
                    {
                        Mode = FileMode.Create,
                        Access = FileAccess.Write,
                        Options = FileOptions.Asynchronous,
                    }
                );
                await using (output.ConfigureAwait(false))
                {
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        hash.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (InfrastructureException)
        {
            throw;
        }
        catch (Exception cause) when (cause is HttpRequestException or IOException or OperationCanceledException)
        {
            throw Failed(cause);
        }

        var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (actual != build.Sha256)
        {
            throw InstallFailed(
                $"{build.Product} {build.Version} from {build.Url} has SHA-256 {actual}, expected {build.Sha256}; the download was corrupted or the file changed upstream"
            );
        }
    }

    /// <summary>Unpacks the checked archive into <paramref name="staging"/>; a disk image is attached at <paramref name="mountPoint"/> while its bundle is copied out. Upstream's <c>unpack</c>.</summary>
    private static async Task UnpackAsync(
        BuildRecord build,
        string archive,
        string staging,
        string mountPoint,
        CancellationToken cancellationToken
    )
    {
        var what = $"unpack {build.Product} {build.Version}";
        if (build.Archive == ArchiveKind.Zip)
        {
            if (OperatingSystem.IsMacOS())
            {
                await RunAsync("ditto", ["-x", "-k", archive, staging], what, build, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (OperatingSystem.IsWindows())
            {
                await RunAsync("tar", ["-xf", archive, "-C", staging], what, build, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                await RunAsync("unzip", ["-q", archive, "-d", staging], what, build, cancellationToken)
                    .ConfigureAwait(false);
            }

            return;
        }

        if (build.Archive == ArchiveKind.TarXz)
        {
            await RunAsync("tar", ["-xJf", archive, "-C", staging], what, build, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var bundle = build.Bundle ?? "";
        Directory.CreateDirectory(mountPoint);
        try
        {
            // The archive's SHA-256 is checked already; hdiutil's own checksum pass would read the image a second time.
            await RunAsync(
                    "hdiutil",
                    [
                        "attach",
                        "-nobrowse",
                        "-readonly",
                        "-noautoopen",
                        "-noverify",
                        "-mountpoint",
                        mountPoint,
                        archive,
                    ],
                    what,
                    build,
                    cancellationToken
                )
                .ConfigureAwait(false);
            await RunAsync(
                    "ditto",
                    [Path.Combine(mountPoint, bundle), Path.Combine(staging, bundle)],
                    what,
                    build,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        finally
        {
            // After a failed or cancelled attach too, which can have attached the image before it ended.
            await DetachAsync(mountPoint, build).ConfigureAwait(false);
        }
    }

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);

    /// <summary>
    /// Runs one system tool to completion, rejecting with its stderr when it fails and naming it when it is not on PATH. Settles only once
    /// the tool has exited, cancelled too, so the caller never removes files the tool is still writing. Upstream's <c>run</c>.
    /// </summary>
    private static async Task RunAsync(
        string command,
        IReadOnlyList<string> args,
        string what,
        BuildRecord build,
        CancellationToken cancellationToken = default
    )
    {
        var start = new ProcessStartInfo(command)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        using var child = new Process { StartInfo = start };
        try
        {
            child.Start();
        }
        catch (Win32Exception cause)
        {
            throw cause.NativeErrorCode == 2
                ? InstallFailed(
                    $"{command} is not on PATH; it is needed to {what}. Install {command}, or set executablePath to a browser on this machine",
                    cause
                )
                : InstallFailed($"{command} could not start to {what}: {cause.Message}", cause);
        }

        // Both streams are read together, so a tool that fills one pipe is never blocked on it.
        var stdout = child.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderrTask = child.StandardError.ReadToEndAsync(CancellationToken.None);

        // A tool that ignores the cancel's SIGTERM is killed after a grace period; the wait below still ends after it exited.
        using var escalation = new CancellationTokenSource();
        await using var registration = cancellationToken
            .Register(() => _ = StopAsync(child, escalation.Token))
            .ConfigureAwait(false);
        await child.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        await escalation.CancelAsync().ConfigureAwait(false);
        _ = await stdout.ConfigureAwait(false);
        var stderr = (await stderrTask.ConfigureAwait(false)).Trim();
        if (stderr.Length > 2000)
        {
            stderr = stderr[^2000..];
        }

        if (cancellationToken.IsCancellationRequested)
        {
            throw Cancelled(build);
        }

        if (child.ExitCode != 0)
        {
            throw InstallFailed(
                $"{command} failed to {what} (exit {child.ExitCode.ToString(CultureInfo.InvariantCulture)}){(stderr.Length == 0 ? "" : $": {stderr}")}"
            );
        }
    }

    /// <summary>Signals a cancelled tool to stop, and kills its process tree when it has not exited after the grace period. Upstream's <c>escalate</c>.</summary>
    private static async Task StopAsync(Process child, CancellationToken exited)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                child.Kill(true);
                return;
            }

            _ = Kill(child.Id, 15);
            await Task.Delay(s_killGrace, exited).ConfigureAwait(false);
            child.Kill(true);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Exited already, or no signal to send: the tool is killed when its grace ends.
            return;
        }
    }

    /// <summary>A thrown value's message, with its cause's when it has one (the network error hides there). Upstream's <c>errorText</c>.</summary>
    private static string ErrorText(Exception cause) =>
        cause.InnerException is { } inner ? $"{cause.Message} ({inner.Message})" : cause.Message;
}
