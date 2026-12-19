// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Electron.Tests.SurfaceWindows.SurfaceWindowsSupport;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.SurfaceWindows;

/// <summary>Ported from <c>describe('screen.activate')</c> in upstream's <c>packages/electron/tests/unit/surface-windows.test.ts</c>.</summary>
public sealed class ScreenActivateTests
{
    [Fact]
    public async Task Keeps_the_active_screen_and_shows_no_window_when_the_wait_is_cancelled_while_the_window_comes_to_the_front()
    {
        var surface = TestSurface(out var windows);
        using var cancel = new CancellationTokenSource();
        var first = OpenWindow(windows, "1");
        var second = OpenWindow(windows, "2", method =>
        {
            if (method == "Page.bringToFront")
            {
                cancel.Cancel();
            }

            return new JsonObject();
        });
        var shown = new List<AppWindow?>();
        windows.OnShown = window => shown.Add(window);

        var cancelled = await Assert.ThrowsAnyAsync<E2EException>(() =>
            surface.ActivateWindowAsync(second, Call(5_000, cancel.Token))
        );
        Assert.Equal("CANCELLED", cancelled.Code);

        var screens = await surface.ScreensAsync(Call());
        Assert.Equal(WindowRegistry.ScreenId(first), screens.Single(screen => screen.Active).Id);
        Assert.Empty(shown);
    }
}
