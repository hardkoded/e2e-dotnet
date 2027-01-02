// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

namespace E2E.Engine;

/// <summary>Builds the error an engine reports when it cannot download ffmpeg, so each engine keeps its own documented error code. Upstream's <c>FfmpegInstallFailure</c>.</summary>
internal delegate Exception FfmpegInstallFailure(string message, Exception? cause);

/// <summary>
/// Finds or downloads the VP9-capable ffmpeg that encodes video recordings. Callers share one PATH check and one download per cached
/// build. Port of upstream's <c>Ffmpeg</c> (<c>dom/src/ffmpeg.ts</c>).
/// </summary>
internal sealed class Ffmpeg(FfmpegInstallFailure installFailure) : IDisposable
{
    // Upstream's `DOWNLOAD_TIMEOUT_MS`.
    private static readonly TimeSpan DownloadLimit = TimeSpan.FromMilliseconds(300_000);
    private static readonly TimeSpan ProbeLimit = TimeSpan.FromMilliseconds(10_000);

    // Guards `s_probe`, `s_downloads` and each download's owners.
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, Download> s_downloads = new(StringComparer.Ordinal);
    private static Probe? s_probe;

    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>The ffmpeg the PATH check runs. .NET-only seam: upstream's test prepends a fake one to <c>PATH</c>.</summary>
    internal static string PathExecutable { get; set; } = "ffmpeg";

    /// <summary>The deadline of one download. .NET-only seam: upstream's test mocks <c>AbortSignal.timeout</c>.</summary>
    internal static Func<CancellationTokenSource> DownloadDeadline { get; set; } =
        static () => new CancellationTokenSource(DownloadLimit);

    /// <summary>The handler downloads go through. .NET-only seam: upstream's test stubs <c>fetch</c>.</summary>
    internal static HttpMessageHandler? DownloadHandler { get; set; }

    /// <summary>Forgets the PATH check. .NET-only seam: upstream's test gets that from <c>vi.resetModules</c>.</summary>
    internal static void ResetProbe()
    {
        lock (Gate)
        {
            s_probe = null;
        }
    }

    /// <summary>
    /// The ffmpeg executable: <c>E2E_FFMPEG_PATH</c>, the cached pinned build, a VP9-capable <c>ffmpeg</c> on <c>PATH</c>, or a
    /// fresh download of the pinned build. Upstream's <c>ensure</c>.
    /// </summary>
    public async Task<string> EnsureAsync(IReadOnlyDictionary<string, string?> env, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        cancellationToken.ThrowIfCancellationRequested();
        if (_lifetime.IsCancellationRequested)
        {
            throw new EngineException(EngineErrorCodes.InvalidState, "the worker was disposed", false);
        }

        if (env.TryGetValue("E2E_FFMPEG_PATH", out var configured) && !string.IsNullOrEmpty(configured))
        {
            return configured;
        }

        var (cached, platform, pinned) = BrowserCache.PinnedFfmpeg(env);
        if (File.Exists(cached))
        {
            return cached;
        }

        using var active = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        var available = await SystemFfmpegAsync(active.Token).ConfigureAwait(false);
        active.Token.ThrowIfCancellationRequested();
        if (available)
        {
            return "ffmpeg";
        }

        if (pinned is null)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                $"recording video needs an ffmpeg with libvpx-vp9, and none is pinned for {platform}: set E2E_FFMPEG_PATH",
                false
            );
        }

        Download? pending;
        lock (Gate)
        {
            // Checked again under the lock: a concurrent Dispose has already swept the downloads.
            active.Token.ThrowIfCancellationRequested();
            if (!s_downloads.TryGetValue(cached, out pending))
            {
                pending = new Download();
                s_downloads[cached] = pending;
                var started = pending;

                // Runs off the lock, so the entry is stored before it can be removed.
                pending.Result = Task.Run(() => DownloadClearingAsync(started, pinned, cached), CancellationToken.None);
            }

            pending.Owners.Add(this);
        }

        var outcome = await pending.Result.WaitAsync(active.Token).ConfigureAwait(false);
        return outcome.Executable
            ?? throw installFailure(
                $"downloading ffmpeg for video recording from {pinned.Url} failed: {outcome.Failure}; set E2E_FFMPEG_PATH to an ffmpeg with libvpx-vp9",
                outcome.Cause
            );
    }

    /// <summary>Cancels the downloads that only this instance still waits for, and refuses later calls. Upstream's <c>dispose</c>.</summary>
    public void Dispose()
    {
        // The source holds no timer or handle to release, and a later call still reads it.
        _lifetime.Cancel();
        List<Download> abandoned = [];
        lock (Gate)
        {
            foreach (var (cached, pending) in s_downloads.ToArray())
            {
                if (pending.Owners.Remove(this) && pending.Owners.Count == 0)
                {
                    s_downloads.Remove(cached);
                    abandoned.Add(pending);
                }
            }
        }

        // Outside the lock: cancelling runs the transfer's continuations, which take it.
        foreach (var pending in abandoned)
        {
            pending.Controller.Cancel();
        }
    }

    private static async Task<bool> SystemFfmpegAsync(CancellationToken cancellationToken)
    {
        Probe active;
        lock (Gate)
        {
            if (s_probe is null)
            {
                s_probe = new Probe();
                var token = s_probe.Controller.Token;
                s_probe.Result = Task.Run(() => EncodesVp9Async(token), CancellationToken.None);
            }

            active = s_probe;
            active.Waiters++;
        }

        try
        {
            return await active.Result.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            bool abandoned;
            lock (Gate)
            {
                abandoned = --active.Waiters == 0 && cancellationToken.IsCancellationRequested;
                if (abandoned && s_probe == active)
                {
                    s_probe = null;
                }
            }

            if (abandoned)
            {
                await active.Controller.CancelAsync().ConfigureAwait(false);
            }
        }
    }

    // Never throws: a missing, stuck or cancelled ffmpeg is one that does not encode VP9.
    private static async Task<bool> EncodesVp9Async(CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(ProbeLimit);
        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo(PathExecutable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            process.StartInfo.ArgumentList.Add("-hide_banner");
            process.StartInfo.ArgumentList.Add("-encoders");
            process.Start();
            try
            {
                // Both streams are read together, so a full pipe never holds the process up. The exit is awaited first: a
                // pending pipe read may not observe the deadline on Windows.
                var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
                var error = process.StandardError.ReadToEndAsync(deadline.Token);
                await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
                await Task.WhenAll(output, error).WaitAsync(deadline.Token).ConfigureAwait(false);
                return process.ExitCode == 0
                    && (await output.ConfigureAwait(false)).Contains("libvpx-vp9", StringComparison.Ordinal);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
        }
        catch (Exception cause)
            when (cause
                    is OperationCanceledException
                        or Win32Exception
                        or InvalidOperationException
                        or IOException
                        or AggregateException
            )
        {
            // No ffmpeg on the PATH, or one that did not answer.
            return false;
        }
    }

    // Shared by every caller, so no one caller's cancel stops it: its own deadline does, or the disposal of every owner.
    private static async Task<Downloaded> DownloadClearingAsync(
        Download pending,
        FfmpegDownload download,
        string target
    )
    {
        try
        {
            return await DownloadAsync(download, target, pending.Controller.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (Gate)
            {
                if (s_downloads.TryGetValue(target, out var current) && current == pending)
                {
                    s_downloads.Remove(target);
                }
            }
        }
    }

    private static async Task<Downloaded> DownloadAsync(
        FfmpegDownload download,
        string target,
        CancellationToken cancellationToken
    )
    {
        var (url, sha256) = download;
        using var deadline = DownloadDeadline();
        using var transfer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        byte[] archive;
        try
        {
            using var client = DownloadHandler is { } handler
                ? new HttpClient(handler, disposeHandler: false)
                : new HttpClient();
            client.Timeout = Timeout.InfiniteTimeSpan;
            using var response = await client.GetAsync(new Uri(url), transfer.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"HTTP {(int)response.StatusCode}");
            }

            archive = await response.Content.ReadAsByteArrayAsync(transfer.Token).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is HttpRequestException or IOException or OperationCanceledException)
        {
            return Downloaded.Failed(
                deadline.IsCancellationRequested
                    ? $"it took longer than {DownloadLimit.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds"
                    : cause.Message,
                cause
            );
        }

        var actual = Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();
        if (actual != sha256)
        {
            return Downloaded.Failed($"its SHA-256 is {actual}, not the pinned {sha256}", null);
        }

        // Written beside the target and renamed over it, so another worker never runs half a file.
        var staged = $"{target}.{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (var input = new GZipStream(new MemoryStream(archive), CompressionMode.Decompress))
            using (var output = File.Create(staged))
            {
                await input.CopyToAsync(output, CancellationToken.None).ConfigureAwait(false);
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
                return Downloaded.Failed(cause.Message, cause);
            }
        }
        finally
        {
            _ = TryDelete(staged);
        }

        return new Downloaded(target, null, null);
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

    // Upstream's `Probe`. Its source is never disposed: it has no timer, and a late cancel must not throw.
    private sealed class Probe
    {
        public CancellationTokenSource Controller { get; } = new();

        public Task<bool> Result { get; set; } = null!;

        public int Waiters { get; set; }
    }

    // Upstream's `Download`.
    private sealed class Download
    {
        public CancellationTokenSource Controller { get; } = new();

        public HashSet<Ffmpeg> Owners { get; } = [];

        public Task<Downloaded> Result { get; set; } = null!;
    }

    // Upstream's `Downloaded`: a failure is a value, so each waiter raises its own engine's error.
    private sealed record Downloaded(string? Executable, string? Failure, Exception? Cause)
    {
        public static Downloaded Failed(string failure, Exception? cause) => new(null, failure, cause);
    }
}
