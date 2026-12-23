// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Ffmpeg;

/// <summary>Ported from <c>describe('ensureFfmpeg')</c> in upstream's <c>packages/electron/tests/unit/ffmpeg.test.ts</c>.</summary>
[Collection("Ffmpeg statics")]
public sealed class EnsureFfmpegTests : IDisposable
{
    private readonly string _cache = Directory.CreateTempSubdirectory("e2e-electron-ffmpeg-").FullName;
    private readonly Func<string, bool> _encodesVp9 = E2E.Electron.Ffmpeg.EncodesVp9;
    private int _probes;

    public EnsureFfmpegTests()
    {
        // Every probe of the PATH's ffmpeg finds one without VP9, as on a machine with no ffmpeg.
        E2E.Electron.Ffmpeg.ResetProbe();
        E2E.Electron.Ffmpeg.EncodesVp9 = _ =>
        {
            Interlocked.Increment(ref _probes);
            return false;
        };
        E2E.Electron.Ffmpeg.DownloadHandler = new StatusHandler();
    }

    public void Dispose()
    {
        E2E.Electron.Ffmpeg.DownloadHandler = null;
        E2E.Electron.Ffmpeg.DownloadTimeout = TimeSpan.FromMilliseconds(300_000);
        E2E.Electron.Ffmpeg.EncodesVp9 = _encodesVp9;
        E2E.Electron.Ffmpeg.ResetProbe();
        Directory.Delete(_cache, recursive: true);
    }

    [Fact]
    public async Task Checks_the_PATH_for_ffmpeg_once_and_fails_a_download_that_failed_with_ELECTRON_INSTALL_FAILED()
    {
        // An empty cache, so each call reaches the PATH, then the download.
        var env = new Dictionary<string, string?> { ["E2E_BROWSERS_PATH"] = _cache };
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var failure = await Assert.ThrowsAsync<InfrastructureException>(() =>
                E2E.Electron.Ffmpeg.EnsureFfmpegAsync(env, CancellationToken.None)
            );
            Assert.Equal("ELECTRON_INSTALL_FAILED", failure.Code);
            Assert.Contains("HTTP 500", failure.Message, StringComparison.Ordinal);
        }

        Assert.Equal(1, _probes);
    }

    [Fact]
    public async Task Keeps_a_shared_download_running_when_one_caller_cancels()
    {
        var handler = new GateHandler();
        E2E.Electron.Ffmpeg.DownloadHandler = handler;
        var env = new Dictionary<string, string?> { ["E2E_BROWSERS_PATH"] = _cache };
        using var cancelled = new CancellationTokenSource();
        var first = Settle(E2E.Electron.Ffmpeg.EnsureFfmpegAsync(env, cancelled.Token));
        var second = Settle(E2E.Electron.Ffmpeg.EnsureFfmpegAsync(env, CancellationToken.None));
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await cancelled.CancelAsync();
        Assert.IsAssignableFrom<OperationCanceledException>(await first);

        // The one transfer has a deadline of its own, which a caller's cancellation does not reach.
        Assert.Equal(1, handler.Requests);
        Assert.False(handler.Token.IsCancellationRequested);
        handler.Release.SetResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));
        var failure = Assert.IsType<InfrastructureException>(await second);
        Assert.Equal("ELECTRON_INSTALL_FAILED", failure.Code);
        Assert.Contains("HTTP 500", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_a_download_that_outlives_its_own_deadline_so_the_next_caller_starts_a_fresh_one()
    {
        var handler = new GateHandler();
        E2E.Electron.Ffmpeg.DownloadHandler = handler;
        E2E.Electron.Ffmpeg.DownloadTimeout = TimeSpan.FromMilliseconds(300);
        var env = new Dictionary<string, string?> { ["E2E_BROWSERS_PATH"] = _cache };
        var stalled = new[]
        {
            Settle(E2E.Electron.Ffmpeg.EnsureFfmpegAsync(env, CancellationToken.None)),
            Settle(E2E.Electron.Ffmpeg.EnsureFfmpegAsync(env, CancellationToken.None)),
        };
        foreach (var outcome in await Task.WhenAll(stalled))
        {
            var failure = Assert.IsType<InfrastructureException>(outcome);
            Assert.Equal("ELECTRON_INSTALL_FAILED", failure.Code);
            Assert.Contains("took longer than", failure.Message, StringComparison.Ordinal);
        }

        var before = handler.Requests;
        var retry = await Settle(E2E.Electron.Ffmpeg.EnsureFfmpegAsync(env, CancellationToken.None));
        Assert.Equal(before + 1, handler.Requests);
        Assert.Equal("ELECTRON_INSTALL_FAILED", Assert.IsType<InfrastructureException>(retry).Code);
    }

    private static async Task<Exception?> Settle(Task<string> call)
    {
        try
        {
            await call;
            return null;
        }
        catch (Exception cause)
        {
            return cause;
        }
    }

    // A transfer that waits for the test (or for its deadline), as a stalled connection does.
    private sealed class GateHandler : HttpMessageHandler
    {
        private int _requests;

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<HttpResponseMessage> Release { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Requests => Volatile.Read(ref _requests);

        public CancellationToken Token { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Interlocked.Increment(ref _requests);
            Token = cancellationToken;
            Started.TrySetResult();
            return await Release.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class StatusHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));
    }
}
