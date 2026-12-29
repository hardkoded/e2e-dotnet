// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace E2E.Engine;

/// <summary>Where to download a pinned ffmpeg build, and the SHA-256 of the download. Upstream's <c>FfmpegDownload</c>.</summary>
internal sealed record FfmpegDownload(string Url, string Sha256);

/// <summary>The ffmpeg build that browser engines pin for video recording on this host. Upstream's <c>PinnedFfmpeg</c>.</summary>
internal sealed record PinnedFfmpegBuild(string Executable, string Platform, FfmpegDownload? Download);

/// <summary>Port of upstream's <c>dom/src/browser-cache.ts</c>. .NET-only holder name: C# has no free functions.</summary>
internal static class BrowserCache
{
    // The pinned `eugeneware/ffmpeg-static` release. Upstream's `FFMPEG_BUILD`.
    private const string FfmpegBuild = "b6.1.1";

    // The SHA-256 of each platform's `.gz` asset. Upstream's `FFMPEG_SHA256`.
    private static readonly Dictionary<string, string> s_ffmpegSha256 = new(StringComparer.Ordinal)
    {
        ["darwin-arm64"] = "8923876afa8db5585022d7860ec7e589af192f441c56793971276d450ed3bbfa",
        ["darwin-x64"] = "929b375c1182d956c51f7ac25e0b2b0411fb01f6f407aa15c9758efeb4242106",
        ["linux-x64"] = "bfe8a8fc511530457b528c48d77b5737527b504a3797a9bc4866aeca69c2dffa",
        ["linux-arm64"] = "754a678672298bc68156adff58aa7385a592c2b30b1d0ae8750c45c915c4bac0",
        ["win32-x64"] = "8883a3dffbd0a16cf4ef95206ea05283f78908dbfb118f73c83f4951dcc06d77",
    };

    /// <summary>
    /// The directory where browser engines cache downloaded browsers and tools: <c>E2E_BROWSERS_PATH</c>, or the system cache directory.
    /// Upstream's <c>browserCacheDirectory</c>.
    /// </summary>
    public static string BrowserCacheDirectory(IReadOnlyDictionary<string, string?> env)
    {
        string? Get(string name) => env.TryGetValue(name, out var value) && !string.IsNullOrEmpty(value) ? value : null;

        if (Get("E2E_BROWSERS_PATH") is { } configured)
        {
            return Path.GetFullPath(configured);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Get("LOCALAPPDATA") ?? Path.Combine(home, "AppData", "Local"), "e2e", "browsers");
        }

        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(home, "Library", "Caches", "e2e", "browsers");
        }

        return Path.Combine(Get("XDG_CACHE_HOME") ?? Path.Combine(home, ".cache"), "e2e", "browsers");
    }

    /// <summary>
    /// Locates the cached ffmpeg build that browser engines pin for video recording, and where to download it when one is pinned for this
    /// host. Upstream's <c>pinnedFfmpeg</c>.
    /// </summary>
    public static PinnedFfmpegBuild PinnedFfmpeg(IReadOnlyDictionary<string, string?> env)
    {
        // Windows on Arm runs the x64 build.
        var platform = OperatingSystem.IsWindows() ? "win32-x64" : $"{PlatformName()}-{ArchitectureName()}";
        var executable = Path.Combine(
            BrowserCacheDirectory(env),
            $"ffmpeg-{FfmpegBuild}",
            OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg"
        );
        var download = s_ffmpegSha256.TryGetValue(platform, out var sha256)
            ? new FfmpegDownload(
                $"https://github.com/eugeneware/ffmpeg-static/releases/download/{FfmpegBuild}/ffmpeg-{platform}.gz",
                sha256
            )
            : null;
        return new PinnedFfmpegBuild(executable, platform, download);
    }

    /// <summary>Node's <c>process.platform</c>.</summary>
    private static string PlatformName() =>
        OperatingSystem.IsWindows() ? "win32"
        : OperatingSystem.IsMacOS() ? "darwin"
        : OperatingSystem.IsLinux() ? "linux"
        : "other";

    /// <summary>Node's <c>process.arch</c>.</summary>
    private static string ArchitectureName() =>
        RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "ia32",
            Architecture.Arm => "arm",
            var other => other.ToString().ToLowerInvariant(),
        };
}
