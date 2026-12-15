// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Bidi.Install;
using E2E.Engine;
using E2E.Reports;
using BrowserName = E2E.Bidi.Install.BrowserName;
using Fake = E2E.Bidi.Tests.FakeBrowserSession;

namespace E2E.Bidi.Tests.Surface;

/// <summary>Ported from <c>describe('Firefox client window sizing')</c> in upstream's <c>packages/bidi/tests/unit/surface.test.ts</c>.</summary>
public sealed class FirefoxClientWindowSizingTests
{
    private static readonly BidiOptions s_firefox = new() { Browser = BrowserName.Firefox };

    private static FakeAnswer Window(long width, long height, bool full = false, string state = "normal") =>
        FakeAnswer.Success(
            full
                ? $"{{\"clientWindow\":\"win-1\",\"state\":\"normal\",\"x\":0,\"y\":0,\"width\":{width},\"height\":{height},\"active\":true}}"
                : $"{{\"clientWindows\":[{{\"active\":true,\"clientWindow\":\"win-1\",\"state\":\"{state}\",\"x\":0,\"y\":0,\"width\":{width},\"height\":{height}}}]}}"
        );

    private static FakeAnswer Resized(JsonElement parameters) =>
        Window(parameters.GetProperty("width").GetInt64(), parameters.GetProperty("height").GetInt64(), full: true);

    private static string[] Sizes(Fake fake) =>
        [
            .. fake.Calls("browser.setClientWindowState")
                .Select(each =>
                    $"{each.Params.GetProperty("clientWindow").GetString()} {each.Params.GetProperty("state").GetString()} {each.Params.GetProperty("width").GetInt64()}x{each.Params.GetProperty("height").GetInt64()}"
                ),
        ];

    [Fact]
    public async Task Grows_the_Firefox_client_window_when_a_viewport_plus_browser_chrome_exceeds_the_window_bounds()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        fake.Answer("browser.getClientWindows", Window(1366, 768, state: "maximized"));
        fake.Answer("browser.setClientWindowState", Resized);
        var surface = await fake.StartedAsync(s_firefox);
        Assert.Equal(["win-1 normal 1366x880"], Sizes(fake));

        // A smaller viewport does not shrink or issue another resize.
        await surface.ResizeAsync(new ViewportSize { Width = 800, Height = 600 }, Fake.Operation());
        Assert.Single(fake.Calls("browser.setClientWindowState"));

        // A larger viewport grows the window further.
        await surface.ResizeAsync(new ViewportSize { Width = 1440, Height = 900 }, Fake.Operation());
        Assert.Equal(["win-1 normal 1366x880", "win-1 normal 1480x1060"], Sizes(fake));
    }

    [Fact]
    public async Task Serializes_concurrent_Firefox_window_resizes_and_caches_returned_clamped_bounds()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        long winWidth = 1366;
        long winHeight = 768;
        var releaseFirst = new TaskCompletionSource();
        var resizeCount = 0;
        fake.Answer("browser.getClientWindows", _ => Window(Volatile.Read(ref winWidth), Volatile.Read(ref winHeight)));
        fake.Answers["browser.setClientWindowState"] = async parameters =>
        {
            if (Interlocked.Increment(ref resizeCount) == 2)
            {
                await releaseFirst.Task;
            }

            // Simulate an OS clamp on the third resize to verify returned bounds are cached.
            Volatile.Write(ref winWidth, Math.Min(parameters.GetProperty("width").GetInt64(), 1600));
            Volatile.Write(ref winHeight, Math.Min(parameters.GetProperty("height").GetInt64(), 1100));
            return Window(Volatile.Read(ref winWidth), Volatile.Read(ref winHeight), full: true);
        };
        var surface = await fake.StartedAsync(s_firefox);

        var large = surface.ResizeAsync(new ViewportSize { Width = 1440, Height = 900 }, Fake.Operation());
        var medium = surface.ResizeAsync(new ViewportSize { Width = 1300, Height = 800 }, Fake.Operation());
        releaseFirst.SetResult();
        await Task.WhenAll(large, medium);

        // Medium waited behind large and saw the enlarged window, so it issued no shrinking resize.
        Assert.Equal(["win-1 normal 1366x880", "win-1 normal 1480x1060"], Sizes(fake));

        // Requesting larger than the OS clamp (1600x1100) caches the returned clamped size, not the requested size.
        await surface.ResizeAsync(new ViewportSize { Width = 1800, Height = 1200 }, Fake.Operation());
        await surface.ResizeAsync(new ViewportSize { Width = 1700, Height = 1150 }, Fake.Operation());
        Assert.Equal(4, fake.Calls("browser.setClientWindowState").Count);
    }

    [Fact]
    public async Task Does_not_send_setViewport_or_overwrite_viewport_when_a_resize_expires_during_window_sizing()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        var releaseResize = new TaskCompletionSource();
        var resizeCalls = 0;
        fake.Answer("browser.getClientWindows", Window(1366, 768));
        fake.Answers["browser.setClientWindowState"] = async parameters =>
        {
            if (Interlocked.Increment(ref resizeCalls) == 2)
            {
                await releaseResize.Task;
            }

            return Resized(parameters);
        };
        var surface = await fake.StartedAsync(s_firefox);

        var expired = surface.ResizeAsync(new ViewportSize { Width = 1440, Height = 900 }, Fake.Operation(15));
        var failure = await Assert.ThrowsAsync<EngineException>(() => expired);
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);

        // While expired's window sizing resolves late, a smaller resize (no window growth needed) applies its viewport.
        await surface.ResizeAsync(new ViewportSize { Width = 800, Height = 600 }, Fake.Operation());
        releaseResize.SetResult();
        await Task.Delay(50);

        var viewports = fake.Calls("browsingContext.setViewport")
            .Select(each =>
            {
                var viewport = each.Params.GetProperty("viewport");
                return $"{viewport.GetProperty("width").GetInt64()}x{viewport.GetProperty("height").GetInt64()}";
            });
        Assert.Equal(["1280x720", "800x600"], viewports);
    }

    [Fact]
    public async Task Aborts_queued_Firefox_window_growth_when_the_caller_budget_expires_before_its_turn_runs()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        var blockFirst = new TaskCompletionSource();
        var resizeCalls = 0;
        fake.Answer("browser.getClientWindows", Window(1366, 768));
        fake.Answers["browser.setClientWindowState"] = async parameters =>
        {
            if (Interlocked.Increment(ref resizeCalls) == 2)
            {
                await blockFirst.Task;
            }

            return Resized(parameters);
        };
        var surface = await fake.StartedAsync(s_firefox);

        var first = surface.ResizeAsync(new ViewportSize { Width = 1400, Height = 850 }, Fake.Operation());
        var queuedExpired = surface.ResizeAsync(new ViewportSize { Width = 1920, Height = 1200 }, Fake.Operation(15));
        var failure = await Assert.ThrowsAsync<EngineException>(() => queuedExpired);
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);

        blockFirst.SetResult();
        await first;
        await Task.Delay(50);

        // Only the initial open (1280x720) and `first` (1400x850) should have resized the window; `queuedExpired` must not.
        Assert.Equal(2, fake.Calls("browser.setClientWindowState").Count);
    }

    [Fact]
    public async Task Starts_Firefox_window_sizing_during_worker_startup_without_blocking_launch_and_awaits_it_on_first_open()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        var blockResize = new TaskCompletionSource();
        fake.Answer("browser.getClientWindows", Window(1366, 768));
        fake.Answers["browser.setClientWindowState"] = async parameters =>
        {
            await blockResize.Task;
            return Resized(parameters);
        };
        var worker = await fake.StartedWorkerAsync(s_firefox);

        // Worker launch completed while initial window sizing is still in flight.
        await Fake.WaitForAsync(() => fake.Calls("browser.setClientWindowState").Count == 1);

        var opening = worker.OpenSurfaceAsync(Fake.Listening());
        await Task.Delay(50);
        Assert.False(opening.IsCompleted);

        blockResize.SetResult();
        var handle = await opening;
        Assert.Single(fake.Calls("browser.setClientWindowState"));
        await handle.DisposeAsync(Fake.Cleanup);
        await worker.DisposeAsync(Fake.Cleanup);
    }
}
