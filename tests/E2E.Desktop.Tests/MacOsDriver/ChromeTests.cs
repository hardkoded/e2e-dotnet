// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/snapshot/chrome.rs</c>.</summary>
public sealed class ChromeTests
{
    [Fact]
    public void Reads_a_menu_button_in_the_title_bar_band_as_chrome_only_under_a_window_drawn_over_it()
    {
        Rect? at = new Rect(0.0, 3.0, 10.0, 16.0);
        (double, double)? band = (5.0, 17.0);
        var drawn = new List<Rect> { new(0.0, 0.0, 12.0, 20.0) };
        static List<Rect> Unreachable() => throw new InvalidOperationException("the window list was asked for");
        Assert.True(Snapshot.SystemTitleBarControl(true, "AXMenuButton", at, band, () => drawn));
        // An app's own menu button has no window drawn over it, and one drawn elsewhere says nothing about it.
        Assert.False(Snapshot.SystemTitleBarControl(true, "AXMenuButton", at, band, () => []));
        Assert.False(
            Snapshot.SystemTitleBarControl(true, "AXMenuButton", at, band, () => [new Rect(600.0, 1.0, 34.0, 20.0)])
        );
        // A menu button deeper in the window, in a unified toolbar, is the app's own even with a window drawn over it.
        Assert.False(Snapshot.SystemTitleBarControl(false, "AXMenuButton", at, band, Unreachable));
        // Only a menu button in the band asks for the window list.
        Assert.False(Snapshot.SystemTitleBarControl(true, "AXButton", at, band, Unreachable));
        Assert.False(Snapshot.SystemTitleBarControl(true, "AXMenuButton", at, null, Unreachable));
        Assert.False(Snapshot.SystemTitleBarControl(true, "AXMenuButton", at, (40.0, 60.0), Unreachable));
    }
}
