// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.DownloadWait;

/// <summary>Ported from <c>describe('electron.waitForDownload with no download')</c> in upstream's <c>packages/electron/tests/unit/download-wait.test.ts</c>.</summary>
public sealed class ElectronWaitForDownloadWithNoDownloadTests
{
    /// <summary>A surface mid-attempt whose app lists its downloads through <paramref name="downloads"/>.</summary>
    private static ElectronSurface SurfaceWith(Func<Task<IReadOnlyList<AppDownload>>> downloads)
    {
        var options = ElectronOptionsResolver.Resolve(null);
        var windows = new E2E.Electron.Windows();
        var dialogs = new DialogRouter();
        var app = new AppProcess(options, windows, dialogs) { DownloadsHook = downloads };
        return new ElectronSurface(options, app, windows, dialogs)
        {
            AttemptForTest = new EngineAttemptContext
            {
                AttemptId = "attempt",
                ArtifactsDir = "/nonexistent",
                ResolveSecret = (_, _) => throw new InvalidOperationException(),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            },
        };
    }

    private static OperationContext Operation(int timeoutMs) =>
        new(OperationOrigin.Test) { Timeout = TimeSpan.FromMilliseconds(timeoutMs) };

    [Fact]
    public async Task Times_out_as_no_download_not_as_an_app_that_did_not_answer_when_the_app_answers_each_read_in_a_few_milliseconds()
    {
        // The last read starts at the deadline, with a millisecond to answer in: fewer than this app takes.
        var surface = SurfaceWith(async () =>
        {
            await Task.Delay(5);
            return [];
        });
        var error = await Assert.ThrowsAsync<TestException>(() =>
            surface.WaitForDownloadAsync(() => Task.CompletedTask, Operation(300))
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Matches(@"^no download finished within 300ms; the trigger resolved after \d+ms\z", error.Message);
    }

    [Fact]
    public async Task Says_the_app_did_not_answer_when_a_read_with_time_left_gets_no_answer()
    {
        var reads = 0;
        // The first read answers; every later one hangs, as a main process stuck in a loop does.
        var surface = SurfaceWith(() =>
            Interlocked.Increment(ref reads) == 1
                ? Task.FromResult<IReadOnlyList<AppDownload>>([])
                : new TaskCompletionSource<IReadOnlyList<AppDownload>>().Task
        );
        var error = await Assert.ThrowsAsync<TestException>(() =>
            surface.WaitForDownloadAsync(() => Task.CompletedTask, Operation(300))
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Equal("no download finished within 300ms: the app's main process did not answer", error.Message);
    }
}
