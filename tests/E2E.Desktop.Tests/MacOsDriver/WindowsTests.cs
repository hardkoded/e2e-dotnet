// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/windows.rs</c>.</summary>
public sealed class WindowsTests
{
    [Fact]
    public void Reads_a_window_drawn_into_another_window_s_title_bar_as_part_of_it()
    {
        var window = new Rect(414.0, 329.0, 900.0, 512.0);
        // The Window sharing button macOS 27 draws while the window is recorded.
        Assert.True(Windows.InTitleBar(new Rect(430.0, 345.0, 66.0, 20.0), window));
        // A helper window the app opens over its content (Calculator's mode picker) is a window of its own.
        Assert.False(Windows.InTitleBar(new Rect(500.0, 400.0, 468.0, 101.0), window));
        Assert.False(Windows.InTitleBar(new Rect(430.0, 345.0, 66.0, 60.0), window));
        Assert.False(Windows.InTitleBar(new Rect(1300.0, 345.0, 66.0, 20.0), window));
        // A window shorter than the band, such as a 30-point panel, holds nothing below its own bottom edge.
        var shortWindow = window with { Height = 30.0 };
        Assert.False(Windows.InTitleBar(new Rect(430.0, 365.0, 66.0, 20.0), shortWindow));
        Assert.True(Windows.InTitleBar(new Rect(430.0, 333.0, 66.0, 20.0), shortWindow));
    }

    [Fact]
    public void Counts_only_a_normal_window_over_the_title_bar_of_a_window_on_screen_as_drawn_there()
    {
        static Windows.ServerWindow Server(uint id, long layer, bool onscreen, Rect bounds) =>
            new(id, 7, layer, bounds, onscreen, null);
        var frame = new Rect(414.0, 329.0, 900.0, 512.0);
        var sharing = new Rect(430.0, 345.0, 66.0, 20.0);
        Assert.Equal([sharing], Windows.DrawnOver(7, 1, [Server(1, 0, true, frame), Server(2, 0, true, sharing)], [1]));
        // A menu the app opened in the band sits at the menu level, above the windows.
        Assert.Empty(Windows.DrawnOver(7, 1, [Server(1, 0, true, frame), Server(2, 101, true, sharing)], [1]));
        // A minimized window's remembered frame has no title bar on screen.
        Assert.Empty(Windows.DrawnOver(7, 1, [Server(1, 0, false, frame), Server(2, 0, true, sharing)], [1]));
        // Another app's window is not this app's.
        Assert.Empty(
            Windows.DrawnOver(7, 1, [Server(1, 0, true, frame), Server(2, 0, true, sharing) with { Pid = 8 }], [1])
        );
        // An accessibility list that was not read, or that names a window it gives no id, says nothing.
        Assert.Equal([1u, 2u], Windows.KnownWindows([1u, 2u]));
        Assert.Null(Windows.KnownWindows([]));
        Assert.Null(Windows.KnownWindows([1u, null]));
        // A utility panel of the app's own in the band is one accessibility lists: it is not macOS's.
        Assert.Empty(Windows.DrawnOver(7, 1, [Server(1, 0, true, frame), Server(2, 0, true, sharing)], [1, 2]));
    }

    [Fact]
    public void Leaves_out_only_a_window_in_the_title_bar_of_a_listed_window_on_screen()
    {
        var frame = new Rect(414.0, 329.0, 900.0, 512.0);
        var sharing = new Rect(430.0, 345.0, 66.0, 20.0);
        static RawWindow Window(bool accessible, bool visible, Rect bounds) =>
            new()
            {
                Id = "1",
                Title = null,
                IsFocused = false,
                SheetFocused = false,
                SheetId = null,
                IsMain = false,
                Visible = visible,
                Accessible = accessible,
                Minimized = !visible,
                Pid = 1,
                Bounds = bounds,
                System = false,
            };
        Assert.True(Windows.DrawnInTitleBar(sharing, [Window(true, true, frame)]));
        Assert.False(
            Windows.DrawnInTitleBar(sharing, [Window(true, false, frame)]),
            "a minimized window's frame holds nothing on screen"
        );
        Assert.False(
            Windows.DrawnInTitleBar(sharing, [Window(false, true, frame)]),
            "a window accessibility does not list holds nothing"
        );
        Assert.False(Windows.DrawnInTitleBar(sharing, []));
    }

    [Fact]
    public void Counts_an_entry_whose_role_the_app_did_not_answer_as_a_window()
    {
        Assert.True(Windows.MayBeWindow(AxResult<string?>.Ok("AXWindow")));
        Assert.False(Windows.MayBeWindow(AxResult<string?>.Ok("AXApplication")), "an app's own element in its windows");
        Assert.False(Windows.MayBeWindow(AxResult<string?>.Ok(null)));
        Assert.True(Windows.MayBeWindow(AxResult<string?>.Err(AxError.CannotComplete)), "a stall may hide a window");
        Assert.False(Windows.MayBeWindow(AxResult<string?>.Err(AxError.Failure)), "a role the element does not have");
    }

    [Fact]
    public void Refuses_a_window_list_that_left_out_every_window_it_could_not_name()
    {
        Windows.Complete(0, 0); // an app with no window
        Windows.Complete(2, 1); // another window was listed
        var stall = Assert.Throws<Failure>(() => Windows.Complete(0, 1));
        Assert.Equal(Codes.AppUnresponsive, stall.Code);
        Assert.Equal(true, stall.Details!["retryable"]);
    }

    [Fact]
    public void Tells_siri_from_an_app_dialog()
    {
        Assert.True(Windows.SystemDialog(["siri"]));
        Assert.False(Windows.SystemDialog(["confirm-delete", "ok"]));
        Assert.False(Windows.SystemDialog([]));
    }
}
