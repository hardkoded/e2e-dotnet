// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace E2E.Bidi.Install;

/// <summary>What an install reads and reports to. Upstream's <c>InstallOptions</c>; its <c>signal</c> is the call's <see cref="CancellationToken"/>.</summary>
internal sealed record InstallOptions(IReadOnlyDictionary<string, string?> Env, Action<string> Log);

/// <summary>What <see cref="BrowserInstall.DescribeBrowser"/> tells <c>e2e doctor</c>.</summary>
internal sealed record BrowserDescription(string Status, string Message);

/// <summary>
/// The browsers the engine installs itself: one pinned Chrome for Testing (its headless shell for a headless run) and one pinned Firefox
/// per host, downloaded once into a per-user cache, checked against a pinned SHA-256, and shared by every project and process. Port of
/// upstream's <c>packages/bidi/src/install/index.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class BrowserInstall
{
    private static readonly AsyncLocal<string?> s_platform = new();

    /// <summary>
    /// .NET-only test seam: the platform label (Node's <c>process.platform</c>, such as <c>freebsd</c>) this host reads as. Upstream's test
    /// redefines <c>process.platform</c>. Flows with the asynchronous call that sets it.
    /// </summary>
    internal static string? PlatformOverride
    {
        get => s_platform.Value;
        set => s_platform.Value = value;
    }

    /// <summary>This host's platform in Node's spelling: <c>darwin</c>, <c>linux</c>, or <c>win32</c>.</summary>
    internal static string HostPlatform =>
        PlatformOverride
        ?? (
            OperatingSystem.IsMacOS() ? "darwin"
            : OperatingSystem.IsWindows() ? "win32"
            : OperatingSystem.IsLinux() ? "linux"
            : "freebsd"
        );

    /// <summary>This host's architecture in Node's spelling: <c>x64</c> or <c>arm64</c>.</summary>
    private static string HostArch =>
        RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "ia32",
            var other => other.ToString().ToLowerInvariant(),
        };

    /// <summary>The pinned build's version, e.g. <c>158.0.8127.107</c>. Upstream's <c>pinnedVersion</c>.</summary>
    public static string PinnedVersion(BrowserName browser) => Builds.PinnedVersions[browser];

    /// <summary>Absolute path of the pinned build's executable when installed (complete, verified), else null. Read-only. Upstream's <c>installedExecutable</c>.</summary>
    public static string? InstalledExecutable(
        BrowserName browser,
        bool headed,
        IReadOnlyDictionary<string, string?> env
    )
    {
        var lookup = HostBuild(browser, headed);
        return lookup.Build is { } build ? Builds.InstalledExecutableIn(RootFor(env), build) : null;
    }

    /// <summary>
    /// Installs the pinned build when it is missing and returns its executable. Concurrent callers (processes too) share one download via
    /// a lock file. Upstream's <c>ensureBrowser</c>.
    /// </summary>
    public static async Task<string> EnsureBrowserAsync(
        BrowserName browser,
        bool headed,
        InstallOptions options,
        CancellationToken cancellationToken = default
    )
    {
        var lookup = HostBuild(browser, headed);
        if (lookup.Build is not { } build)
        {
            throw new ConfigurationException("INVALID_CONFIG", lookup.Unsupported!);
        }

        var root = RootFor(options.Env);
        var ready = Builds.InstalledExecutableIn(root, build);
        if (ready is not null)
        {
            return ready;
        }

        Directory.CreateDirectory(root);
        var release = await InstallLock
            .HoldInstallLockAsync(
                Path.Combine(root, $".{Builds.Id(build.Browser)}-{build.Version}.lock"),
                () => options.Log($"waiting for another process to install {build.Product} {build.Version}"),
                cancellationToken
            )
            .ConfigureAwait(false);
        try
        {
            // Another process may have finished it while this one waited.
            return Builds.InstalledExecutableIn(root, build)
                ?? await Builds
                    .DownloadAndExtractAsync(build, root, options.Log, cancellationToken)
                    .ConfigureAwait(false);
        }
        finally
        {
            release();
        }
    }

    /// <summary>
    /// For <c>e2e doctor</c>: read-only; never downloads. <c>pass</c> when installed, <c>warn</c> when it would be downloaded on the first
    /// run, <c>fail</c> when this platform has no pinned build. Upstream's <c>describeBrowser</c>.
    /// </summary>
    public static BrowserDescription DescribeBrowser(
        BrowserName browser,
        bool headed,
        IReadOnlyDictionary<string, string?> env
    )
    {
        var lookup = HostBuild(browser, headed);
        if (lookup.Build is not { } build)
        {
            return new BrowserDescription("fail", lookup.Unsupported!);
        }

        var root = RootFor(env);
        var executable = Builds.InstalledExecutableIn(root, build);
        if (executable is not null)
        {
            return new BrowserDescription("pass", $"{build.Product} {build.Version} is installed at {executable}");
        }

        return new BrowserDescription(
            "warn",
            $"{build.Product} {build.Version} is not installed; the first run downloads it ({build.Platform}, {((long)Math.Round(build.Size / 1_000_000.0, MidpointRounding.AwayFromZero)).ToString(System.Globalization.CultureInfo.InvariantCulture)} MB) into {Builds.InstallDir(root, build)}"
        );
    }

    /// <summary>This host's cache root under <paramref name="env"/>. Upstream's <c>rootFor</c>.</summary>
    internal static string RootFor(IReadOnlyDictionary<string, string?> env) =>
        Builds.CacheRoot(
            env,
            new CacheHost(
                HostPlatform,
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Directory.GetCurrentDirectory()
            )
        );

    /// <summary>This host's pinned build of <paramref name="browser"/> for a headed or headless run, or a message saying it has none. Upstream's <c>hostBuild</c>.</summary>
    private static BuildLookup HostBuild(BrowserName browser, bool headed) =>
        Builds.BuildFor(Builds.BuildNameFor(browser, headed), HostPlatform, HostArch);
}
