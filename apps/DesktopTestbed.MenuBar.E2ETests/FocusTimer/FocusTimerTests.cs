// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using DesktopTestbed.E2ETests.Fixtures;
using E2E;
using E2E.Engine;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace DesktopTestbed.MenuBar.E2ETests.FocusTimer;

/// <summary>
/// Upstream's <c>tests-menubar/focus-timer.e2e.ts</c>: FocusTimer, an AppKit app with no Dock icon and no window at launch, read by its status
/// items alone (a titled one with a menu, and an image-only one that shows a popover). All of its tests are outside any <c>describe</c>.
/// </summary>
public sealed class FocusTimerTests : TestbedTest
{
    [Test]
    public async Task Opens_a_menu_bar_app_on_its_status_items_with_no_window()
    {
        await App.OpenAsync();
        Assert.That(await Desktop.WindowsAsync(), Has.Count.EqualTo(0));
        await Expect.That(Screen.GetByRole("menuitem", "Focus")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Focus")).Not.ToBeExpandedAsync();
        // An image-only status item is named by its image's description, and with none by its tooltip.
        await Expect.That(Screen.GetByRole("menuitem", "Reminders")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Quick note")).ToBeVisibleAsync();
        // A closed menu's items are on no screen.
        await Expect.That(Screen.GetByRole("menuitem", "Start focus")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Opens_the_status_item_menu_and_picks_from_it()
    {
        await App.OpenAsync();
        var focus = Screen.GetByRole("menubar").GetByRole("menuitem").First();
        await focus.TapAsync();
        await Expect.That(focus).ToBeExpandedAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Idle")).ToBeDisabledAsync();
        await Screen.GetByRole("menuitem", "Start focus").TapAsync();
        // The pick closed the menu, and the app shows its new state in the status item.
        await Expect.That(Screen.GetByRole("menuitem", "Start focus")).ToBeHiddenAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Focus 25:00")).ToBeVisibleAsync();
        // The menu is built again each time it opens.
        await Screen.GetByRole("menuitem", "Focus 25:00").TapAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Focusing for 25 minutes")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Stop focus")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Closes_the_menu_on_a_second_tap_of_its_status_item()
    {
        await App.OpenAsync();
        var focus = Screen.GetByRole("menuitem", "Focus");
        await focus.TapAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Settings…")).ToBeVisibleAsync();
        await focus.TapAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Settings…")).ToBeHiddenAsync();
        await focus.TapAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Settings…")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Picks_from_a_submenu()
    {
        await App.OpenAsync();
        var focus = Screen.GetByRole("menuitem", "Focus");
        await focus.TapAsync();
        // A submenu's items show once its item is tapped.
        await Expect.That(Screen.GetByRole("menuitem", "50 minutes")).ToBeHiddenAsync();
        await Screen.GetByRole("menuitem", "Duration").TapAsync();
        await Screen.GetByRole("menuitem", "50 minutes").TapAsync();
        await focus.TapAsync();
        await Screen.GetByRole("menuitem", "Start focus").TapAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Focus 50:00")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Follows_the_window_a_menu_item_opens_and_still_reads_the_status_items()
    {
        await App.OpenAsync();
        await Screen.GetByRole("menuitem", "Focus").TapAsync();
        var settings = await Desktop.WaitForWindowAsync(() => Screen.GetByRole("menuitem", "Settings…").TapAsync());
        Assert.That(await settings.TitleAsync(), Is.EqualTo("FocusTimer Settings"));
        await Screen.GetByRole("checkbox", "Play a sound when focus ends").CheckAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Play a sound when focus ends")).ToBeCheckedAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Focus")).ToBeVisibleAsync();
        await settings.CloseAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Play a sound when focus ends")).ToBeHiddenAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Focus")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Reads_and_fills_the_popover_a_status_item_shows()
    {
        await App.OpenAsync();
        var note = Screen.GetByRole("menuitem", "Quick note");
        await note.TapAsync();
        await Screen.GetByRole("textbox", "Note").FillAsync("Ship the menu bar tests");
        await Screen.GetByRole("button", "Save note").TapAsync();
        await Expect.That(Screen.GetByTestId("saved-note")).ToHaveTextAsync("Saved: Ship the menu bar tests");
        await note.TapAsync();
        await Expect.That(Screen.GetByRole("button", "Save note")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Finds_an_item_of_the_popovers_long_list_out_of_view_and_taps_it()
    {
        await App.OpenAsync();
        var note = Screen.GetByRole("menuitem", "Quick note");
        await note.TapAsync();
        // Out of view, the item is still read for a locator by test id, which an observation counts and leaves out.
        var last = Screen.GetByTestId("past-note-150");
        await Expect.That(last).ToHaveTextAsync("Past note 150");
        await Expect.That(last).Not.ToBeVisibleAsync();
        await Screen.ScrollUntilVisibleAsync(last, new ScrollUntilVisibleOptions { Direction = ScrollDirection.Down });
        await Expect.That(last).ToBeVisibleAsync();
        await last.TapAsync();
        await Expect.That(Screen.GetByTestId("saved-note")).ToHaveTextAsync("Opened Past note 150");
        await note.TapAsync();
    }
}

#pragma warning restore CS0618
