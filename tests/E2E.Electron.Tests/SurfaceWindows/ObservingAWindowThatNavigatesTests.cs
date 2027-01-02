// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;
using static E2E.Electron.Tests.SurfaceWindows.SurfaceWindowsSupport;

namespace E2E.Electron.Tests.SurfaceWindows;

/// <summary>Ported from <c>describe('observing a window that navigates')</c> in upstream's <c>packages/electron/tests/unit/surface-windows.test.ts</c>.</summary>
public sealed class ObservingAWindowThatNavigatesTests
{
    private static (ElectronSurface Surface, AppWindow Window) NavigatingWindow(
        int navigations,
        int readMs = 0,
        int torn = 0,
        CountingTimeProvider? clock = null
    )
    {
        var surface = TestSurface(out var windows, clock);
        var reads = 0;
        var refused = 0;
        AppWindow? window = null;
        window = OpenWindow(windows, "1", method =>
        {
            if (method == "Runtime.evaluate")
            {
                return JsonNode.Parse("""{"result":{"objectId":"reader"}}""");
            }

            if (method != "Runtime.callFunctionOn")
            {
                return new JsonObject();
            }

            if (refused < torn)
            {
                refused++;
                throw new InvalidOperationException("Inspected target navigated or closed");
            }

            reads++;
            // A read takes no real time: it moves the clock the budget reads, as upstream's <c>vi.setSystemTime</c> does.
            clock?.Advance(TimeSpan.FromMilliseconds(readMs));

            if (reads <= navigations)
            {
                window!.Page.DocumentChanged();
            }

            return ReadAnswer($"document {reads}");
        });
        return (surface, window);
    }

    [Fact]
    public async Task Reads_the_document_the_window_loaded_when_a_navigation_lands_during_the_read()
    {
        var (surface, _) = NavigatingWindow(2);

        var snapshot = await surface.ObserveAsync(Call(5_000), null);

        Assert.Equal("document 3", snapshot.Root.Name);
    }

    [Fact]
    public async Task Reads_again_when_the_target_navigated_away_before_the_window_reported_the_new_document()
    {
        var (surface, _) = NavigatingWindow(0, 0, 2);

        var snapshot = await surface.ObserveAsync(Call(5_000), null);

        Assert.Equal("document 1", snapshot.Root.Name);
    }

    [Fact]
    public async Task Fails_at_once_when_touchscreen_emulation_failed_with_a_navigated_target_error()
    {
        var (surface, window) = NavigatingWindow(0);
        var failure = DevTools.TouchEmulationError(
            TouchEmulationScope.Window,
            new InvalidOperationException("Inspected target navigated or closed")
        );
        window.Page.FailTouchEmulation(TouchEmulationScope.Window, failure);
        var started = Stopwatch.StartNew();

        var thrown = await Assert.ThrowsAsync<EngineException>(() => surface.ObserveAsync(Call(5_000), null));

        Assert.Same(failure, thrown);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Reads_again_until_the_call_runs_out_of_time_while_the_window_keeps_navigating_then_fails_stale()
    {
        var clock = new CountingTimeProvider();
        var (surface, _) = NavigatingWindow(int.MaxValue, 20, clock: clock);
        var started = clock.GetUtcNow();

        var failed = await Assert.ThrowsAnyAsync<E2EException>(() => surface.ObserveAsync(Call(200), null));

        Assert.Equal("NODE_STALE", failed.Code);
        var elapsed = clock.GetUtcNow() - started;
        Assert.True(elapsed >= TimeSpan.FromMilliseconds(180), elapsed.ToString());
    }
}
