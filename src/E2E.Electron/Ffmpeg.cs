// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// The ffmpeg that encodes a recording: <c>E2E_FFMPEG_PATH</c>, else the pinned build in the e2e cache, else a system one with VP9, else that
/// pinned build downloaded on the first recording. Port of upstream's <c>ffmpeg.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Ffmpeg
{
    private static readonly Lock Gate = new();

    // `ffmpeg` on the PATH when it encodes VP9, else null; probed once. Upstream's `systemFfmpeg`.
    private static bool s_probed;
    private static string? s_systemFfmpeg;

    // One download per process, shared by attempts that start recording together. Upstream's `downloading`.
    private static Task<string>? s_downloading;

    /// <summary>The probe of an ffmpeg for VP9. .NET-only seam: upstream's test mocks <c>spawnSync</c>.</summary>
    internal static Func<string, bool> EncodesVp9 { get; set; } = DefaultEncodesVp9;

    /// <summary>Forgets the probe of the PATH, as a fresh module has. .NET-only seam: upstream's test gets that from <c>vi.mock</c>.</summary>
    internal static void ResetProbe()
    {
        lock (Gate)
        {
            s_probed = false;
            s_systemFfmpeg = null;
        }
    }

    /// <summary>How long one download may take. Upstream's <c>DOWNLOAD_TIMEOUT_MS</c>. A settable seam: upstream's test mocks <c>AbortSignal.timeout</c>.</summary>
    internal static TimeSpan DownloadTimeout { get; set; } = TimeSpan.FromMilliseconds(300_000);

    /// <summary>The handler downloads go through. .NET-only seam: upstream's test stubs <c>fetch</c>.</summary>
    internal static HttpMessageHandler? DownloadHandler { get; set; }

    /// <summary>
    /// The ffmpeg to encode with, downloaded into the cache when the machine has none. Throws <c>UNSUPPORTED_CAPABILITY</c> on a platform with
    /// no pinned build. Upstream's <c>ensureFfmpeg</c>.
    /// </summary>
    public static async Task<string> EnsureFfmpegAsync(
        IReadOnlyDictionary<string, string?> env,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(env);
        if (env.TryGetValue("E2E_FFMPEG_PATH", out var configured) && !string.IsNullOrEmpty(configured))
        {
            return configured;
        }

        var (cached, platform, pinned) = BrowserCache.PinnedFfmpeg(env);
        if (File.Exists(cached))
        {
            return cached;
        }

        bool probed;
        lock (Gate)
        {
            probed = s_probed;
        }

        if (!probed)
        {
            var found = EncodesVp9("ffmpeg") ? "ffmpeg" : null;
            lock (Gate)
            {
                if (!s_probed)
                {
                    s_systemFfmpeg = found;
                    s_probed = true;
                }
            }
        }

        string? system;
        lock (Gate)
        {
            system = s_systemFfmpeg;
        }

        if (system is not null)
        {
            return system;
        }

        if (pinned is null)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                $"recording video needs an ffmpeg with libvpx-vp9, and none is pinned for {platform}: set E2E_FFMPEG_PATH",
                false
            );
        }

        Task<string> downloading;
        lock (Gate)
        {
            s_downloading ??= DownloadClearingAsync(pinned, cached);
            downloading = s_downloading;
        }

        // Every wait may be cancelled before the download fails: that late failure is absorbed, as upstream's raced promise is.
        _ = downloading.ContinueWith(
            static failed => _ = failed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );

        return await downloading.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> DownloadClearingAsync(FfmpegDownload download, string target)
    {
        try
        {
            // Shared by every caller, so no one caller's cancel may stop it: it is bounded by its own timeout, and each caller's wait is cancellable.
            return await DownloadAsync(download, target, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            lock (Gate)
            {
                s_downloading = null;
            }
        }
    }

    private static bool DefaultEncodesVp9(string executable)
    {
        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            process.StartInfo.ArgumentList.Add("-hide_banner");
            process.StartInfo.ArgumentList.Add("-encoders");
            process.Start();

            // Both streams are read together, so a full pipe never holds the process up.
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10_000))
            {
                process.Kill(entireProcessTree: true);
                return false;
            }

            return process.ExitCode == 0
                && output.GetAwaiter().GetResult().Contains("libvpx-vp9", StringComparison.Ordinal);
        }
        catch (Exception cause) when (cause is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No ffmpeg on the PATH.
            return false;
        }
    }

    private static async Task<string> DownloadAsync(
        FfmpegDownload download,
        string target,
        CancellationToken cancellationToken
    )
    {
        var (url, sha256) = download;
        InfrastructureException Failed(string why, Exception? cause = null)
        {
            var message =
                $"downloading ffmpeg for video recording from {url} failed: {why}; set E2E_FFMPEG_PATH to an ffmpeg with libvpx-vp9";
            return cause is null
                ? new("ELECTRON_INSTALL_FAILED", message)
                : new("ELECTRON_INSTALL_FAILED", message, cause);
        }

        // The shared transfer's own deadline: no caller's token reaches it, so a stalled one must fail and clear the shared download.
        var timeout = DownloadTimeout;
        using var deadline = new CancellationTokenSource(timeout);
        byte[] archive;
        try
        {
            using var client = DownloadHandler is { } handler
                ? new HttpClient(handler, disposeHandler: false)
                : new HttpClient();
            client.Timeout = Timeout.InfiniteTimeSpan;
            using var response = await client.GetAsync(new Uri(url), deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"HTTP {(int)response.StatusCode}");
            }

            archive = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is HttpRequestException or OperationCanceledException)
        {
            throw Failed(
                deadline.IsCancellationRequested
                    ? $"it took longer than {(timeout.TotalMilliseconds / 1000).ToString(CultureInfo.InvariantCulture)} seconds"
                    : cause.Message,
                cause
            );
        }

        var actual = Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();
        if (actual != sha256)
        {
            throw Failed($"its SHA-256 is {actual}, not the pinned {sha256}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        // Written beside the target and renamed over it, so another worker never runs half a file.
        var staged = $"{target}.{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var input = new GZipStream(new MemoryStream(archive), CompressionMode.Decompress))
            using (var output = File.Create(staged))
            {
                await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    staged,
                    UnixFileMode.UserRead
                        | UnixFileMode.UserWrite
                        | UnixFileMode.UserExecute
                        | UnixFileMode.GroupRead
                        | UnixFileMode.GroupExecute
                        | UnixFileMode.OtherRead
                        | UnixFileMode.OtherExecute
                );
            }

            File.Move(staged, target, overwrite: true);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Another process may have put it there first.
            if (!File.Exists(target))
            {
                throw Failed(cause.Message, cause);
            }
        }
        finally
        {
            _ = TryDelete(staged);
        }

        return target;
    }

    /// <summary>Best effort: a leftover temp file is harmless. Says whether the file is gone.</summary>
    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
