// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Electron.Tests.SurfaceWindows.SurfaceWindowsSupport;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.SurfaceWindows;

/// <summary>Ported from <c>describe('reading a window that closes')</c> in upstream's <c>packages/electron/tests/unit/surface-windows.test.ts</c>.</summary>
public sealed class ReadingAWindowThatClosesTests
{
    // A read can fail on a closed window before the window's close event arrives, as these reads do.
    [Fact]
    public async Task Fails_when_a_named_window_closes_during_a_read_and_reads_no_other_window_in_its_place()
    {
        var surface = TestSurface(out var windows);
        OpenWindow(windows, "1");
        var second = OpenWindow(windows, "2");
        var read = new List<int>();

        var reading = surface.InTargetAsync<string>(
            WindowRegistry.ScreenId(second),
            Timing.WaitDeadline(TimeSpan.FromSeconds(1)),
            async window =>
            {
                read.Add(window.Serial);
                await Task.Yield();
                throw new InvalidOperationException("Target closed");
            }
        );

        var failed = await Assert.ThrowsAsync<TestException>(() => reading!);
        Assert.Equal("ACTION_FAILED", failed.Code);
        Assert.Equal("the screen has closed; context.screens() lists the open ones", failed.Message);
        Assert.Equal([second.Serial], read);
    }

    [Fact]
    public async Task Reads_the_window_shown_in_its_place_when_the_shown_window_closes_during_a_read_that_names_no_window()
    {
        var surface = TestSurface(out var windows);
        var first = OpenWindow(windows, "1");
        OpenWindow(windows, "2");
        var third = OpenWindow(windows, "3");
        windows.Activate(third);
        var read = new List<int>();

        var serial = await surface.InTargetAsync<string>(
            null,
            Timing.WaitDeadline(TimeSpan.FromSeconds(1)),
            async window =>
            {
                read.Add(window.Serial);
                await Task.Yield();
                if (window == third)
                {
                    throw new InvalidOperationException("Target closed");
                }

                return window.Serial.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        );

        Assert.Equal([third.Serial, first.Serial], read);
        Assert.Equal(first.Serial.ToString(System.Globalization.CultureInfo.InvariantCulture), serial);
        var screens = await surface.ScreensAsync(Call());
        Assert.Equal(WindowRegistry.ScreenId(first), screens.Single(screen => screen.Active).Id);
    }
}
