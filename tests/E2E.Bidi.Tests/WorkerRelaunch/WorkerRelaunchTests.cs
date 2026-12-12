// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Launch;
using E2E.Engine;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace E2E.Bidi.Tests.WorkerRelaunch;

/// <summary>
/// Ported from <c>describe('worker relaunch')</c> in upstream's <c>packages/bidi/tests/unit/worker-relaunch.test.ts</c>: a worker whose
/// browser went away launches it again once, and no handle opens before the new browser's events are followed. The test files mock
/// <c>launchBrowser</c> upstream; the port's worker takes the launch as a parameter (<c>BidiWorker.StartAsync(..., launch)</c>).
/// </summary>
public sealed class WorkerRelaunchTests
{
    [Fact]
    public async Task Holds_every_open_until_the_relaunched_browser_follows_its_events()
    {
        var first = await FakeBrowserSession.StartAsync();
        var current = first;
        var launches = 0;
        var worker = await BidiWorker.StartAsync(
            FakeBrowserSession.Resolve(),
            FakeBrowserSession.StartOptions(false, CancellationToken.None),
            (_, _) =>
            {
                Interlocked.Increment(ref launches);
                return Task.FromResult(current.Browser);
            }
        );

        // The first browser went away.
        await first.StopAsync();
        var second = await FakeBrowserSession.StartAsync();
        var subscribed = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        second.Stall("session.subscribe", subscribed);
        current = second;

        var a = worker.OpenSurfaceAsync(FakeBrowserSession.Listening());
        await FakeBrowserSession.WaitForAsync(() => second.Calls("session.subscribe").Count == 1);

        // The relaunched browser runs, but its events are not followed yet: a second open must wait too.
        var b = worker.OpenSurfaceAsync(FakeBrowserSession.Listening());
        await Task.Delay(20);
        Assert.Empty(second.Calls("browser.createUserContext"));

        subscribed.SetResult(FakeAnswer.Success("""{"subscription":"subscription"}"""));
        var handles = await Task.WhenAll(a, b);
        Assert.Equal(2, launches);
        Assert.Equal(2, second.Calls("browser.createUserContext").Count);
        await Task.WhenAll(handles.Select(handle => handle.DisposeAsync(FakeBrowserSession.Cleanup)));
        await worker.DisposeAsync(FakeBrowserSession.Cleanup);
    }

    [Fact]
    public async Task Stops_a_relaunch_under_way_when_the_worker_is_disposed_and_closes_a_browser_that_launched_anyway()
    {
        var first = await FakeBrowserSession.StartAsync();
        var second = await FakeBrowserSession.StartAsync();
        var firstLaunch = true;
        CancellationToken? launchSignal = null;
        var worker = await BidiWorker.StartAsync(
            FakeBrowserSession.Resolve(),
            FakeBrowserSession.StartOptions(false, CancellationToken.None),
            (options, signal) =>
            {
                if (firstLaunch)
                {
                    firstLaunch = false;
                    return Task.FromResult(first.Browser);
                }

                // A launch that ignores its abort and hands back a browser all the same.
                launchSignal = signal;
                var launched = new TaskCompletionSource<LaunchedBrowser>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                signal.Register(() =>
                    _ = Task.Delay(10).ContinueWith(_ => launched.TrySetResult(second.Browser), TaskScheduler.Default)
                );
                return launched.Task;
            }
        );
        await first.StopAsync();

        var opening = Assert.ThrowsAnyAsync<Exception>(() => worker.OpenSurfaceAsync(FakeBrowserSession.Listening()));
        await FakeBrowserSession.WaitForAsync(() => launchSignal is not null);
        Assert.False(launchSignal!.Value.IsCancellationRequested);
        await worker.DisposeAsync(FakeBrowserSession.Cleanup);
        Assert.True(launchSignal.Value.IsCancellationRequested);

        // The dispose waited for the relaunch, which closed the browser it got after the worker closed.
        Assert.Equal(1, second.Closed);
        var failure = Assert.IsType<EngineException>(await opening);
        Assert.Equal("INVALID_STATE", failure.Code);
    }
}
