// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Ffmpeg;

/// <summary>Ported from <c>describe('ensureFfmpeg')</c> in upstream's <c>packages/electron/tests/unit/ffmpeg.test.ts</c>.</summary>
[Collection("Ffmpeg statics")]
public sealed class EnsureFfmpegTests : IDisposable
{
    private readonly string _cache = Directory.CreateTempSubdirectory("e2e-electron-ffmpeg-").FullName;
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
        E2E.Electron.Ffmpeg.EncodesVp9 = _ => false;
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

    private sealed class StatusHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));
    }
}
