// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using SharedFfmpeg = E2E.Engine.Ffmpeg;

namespace E2E.Electron.Tests.Ffmpeg;

/// <summary>Ported from <c>describe('ensureFfmpeg')</c> in upstream's <c>packages/electron/tests/unit/ffmpeg.test.ts</c>.</summary>
[Collection("Ffmpeg statics")]
public sealed class EnsureFfmpegTests : IDisposable
{
    private readonly string _cache = Directory.CreateTempSubdirectory("e2e-electron-ffmpeg-").FullName;
    private readonly string _pathExecutable = SharedFfmpeg.PathExecutable;

    public EnsureFfmpegTests()
    {
        // No ffmpeg on the PATH.
        SharedFfmpeg.ResetProbe();
        SharedFfmpeg.PathExecutable = Path.Combine(_cache, "ffmpeg-missing");
        SharedFfmpeg.DownloadHandler = new StatusHandler();
    }

    public void Dispose()
    {
        SharedFfmpeg.DownloadHandler = null;
        SharedFfmpeg.PathExecutable = _pathExecutable;
        SharedFfmpeg.ResetProbe();
        Directory.Delete(_cache, recursive: true);
    }

    [Fact]
    public async Task Fails_a_download_that_failed_with_ELECTRON_INSTALL_FAILED()
    {
        var env = new Dictionary<string, string?> { ["E2E_BROWSERS_PATH"] = _cache };
        var failure = await Assert.ThrowsAsync<InfrastructureException>(() =>
            E2E.Electron.Ffmpeg.EnsureFfmpegAsync(env, CancellationToken.None)
        );
        Assert.Equal("ELECTRON_INSTALL_FAILED", failure.Code);
        Assert.Contains("HTTP 500", failure.Message, StringComparison.Ordinal);
    }

    private sealed class StatusHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));
    }
}
