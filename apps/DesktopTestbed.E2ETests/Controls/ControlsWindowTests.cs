// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using DesktopTestbed.E2ETests.Fixtures;
using E2E;
using E2E.Engine;

namespace DesktopTestbed.E2ETests.Controls;

/// <summary>
/// Upstream's <c>describe('controls window')</c> of <c>tests/controls.e2e.ts</c>: one test per capability the sign-in form does not reach,
/// all without physical input. The engine launches the app in the background and the app does not activate itself, so these drive an app
/// that is not in front.
/// </summary>
public sealed class ControlsWindowTests : TestbedTest
{
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(1);

    /// <summary>The Controls window as a screen: <c>Screen</c> stays on the Sign In window. Upstream's <c>controls</c> fixture.</summary>
    private WindowScreen Controls { get; set; } = null!;

    /// <summary>
    /// Upstream's <c>controls</c> fixture, which is <c>auto</c>: the Controls window open and active in every test, and that window as a screen.
    /// </summary>
    [SetUp]
    public async Task OpenTheControlsWindow()
    {
        await App.OpenAsync();
        // Through `desktop`, which makes the window active: `desktop.keyboard` and the window handles below act on the active one.
        await DesktopContext.WaitForScreenAsync(() => Screen.GetByRole("button", "Controls…").TapAsync());
        Controls = (await ScreenContext.ScreensAsync(new ScreenMatcher { Title = "Controls" }))[0];
    }

    [Test]
    public async Task Partial_Reads_the_window_the_trigger_opened_as_the_active_one_and_switches_back_by_title()
    {
        var signIn = await DesktopContext.WaitForScreenAsync(new ScreenMatcher { Title = new Regex("^Sign") });
        var controls = await DesktopContext.WaitForScreenAsync(new ScreenMatcher { Title = "Controls" });
        Assert.That(await DesktopContext.ScreensAsync(), Has.Count.EqualTo(2));
        Assert.That(
            new[] { await controls.IsActiveAsync(), await signIn.IsActiveAsync(), await controls.IsClosedAsync() },
            Is.EqualTo(new[] { true, false, false })
        );
        await signIn.ActivateAsync();
        Assert.That(
            new[] { await controls.IsActiveAsync(), await signIn.IsActiveAsync() },
            Is.EqualTo(new[] { false, true })
        );
        await Expect.That(Screen.GetByRole("button", "Sign in")).ToBeVisibleAsync();
        var missing = await RefusedAsync(() =>
            DesktopContext.WaitForScreenAsync(
                new ScreenMatcher { Title = "Settings" },
                new ActionOptions { Timeout = TimeSpan.FromMilliseconds(500) }
            )
        );
        // Partial: upstream's `desktop.window()` names the open windows in its message, which `waitForScreen` does not.
        Assert.That((missing as E2EException)?.Code, Is.EqualTo("ACTION_FAILED"));
    }

    [Test]
    public async Task Closes_the_active_window_and_reads_the_focused_one_again()
    {
        var controls = await DesktopContext.WaitForScreenAsync(new ScreenMatcher { Title = "Controls" });
        await controls.CloseAsync();
        Assert.That(await controls.IsClosedAsync(), Is.True);
        var refused = await RefusedAsync(() => controls.ActivateAsync());
        Assert.That(refused, Is.InstanceOf<E2EException>().With.Property("Code").EqualTo("ACTION_FAILED"));
        Assert.That(refused.Message, Does.Match("the window has closed"));
        await Expect.That(Screen.GetByRole("button", "Sign in")).ToBeVisibleAsync();
        Assert.That(
            await (
                await DesktopContext.WaitForScreenAsync(new ScreenMatcher { Title = new Regex("^Sign") })
            ).IsActiveAsync(),
            Is.True
        );
        Assert.That(await DesktopContext.ScreensAsync(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Types_into_the_focused_field_through_the_desktop_keyboard()
    {
        var note = Controls.GetByRole("textbox", "Note");
        await note.FocusAsync();
        await DesktopContext.Keyboard.TypeAsync("ada");
        await Expect.That(note).ToHaveValueAsync("ada");
    }

    [Test]
    public async Task Scrolls_a_list_until_an_item_shows_and_selects_it()
    {
        var last = Controls.GetByText("Item 40");
        await Expect.That(last).ToBeHiddenAsync();
        await Controls.ScrollUntilVisibleAsync(
            last,
            new ScrollUntilVisibleOptions { Direction = ScrollDirection.Down }
        );
        await Expect.That(last).ToBeVisibleAsync();
        await Controls.GetByRole("table", "Items").SelectOptionAsync("Item 40");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Selected Item 40");
    }

    [Test]
    public async Task Finds_a_row_and_a_cell_by_the_text_inside_them_and_selects_a_row_by_tapping_its_cell()
    {
        await Expect.That(Controls.GetByRole("row", "Item 1")).ToBeVisibleAsync();
        await Expect.That(Controls.GetByRole("cell", "Item 2")).ToBeVisibleAsync();
        await Controls.GetByRole("cell", "Item 2").TapAsync();
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Selected Item 2");
        // A row takes a tap too: the table selects it, though the row offers no press of its own.
        await Controls.GetByRole("row", "Item 3").TapAsync();
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Selected Item 3");
    }

    [Test]
    public async Task Selects_a_row_of_a_two_column_table_by_all_its_text_and_refuses_a_label_two_rows_show()
    {
        var accounts = Controls.GetByRole("table", "Accounts");
        await accounts.SelectOptionAsync("Checking USD");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Selected account 1: Checking USD");
        var refused = await RefusedAsync(() =>
            accounts.SelectOptionAsync("Savings EUR", new ActionOptions { Timeout = Short })
        );
        Assert.That(refused.ToString(), Does.Match("more than one option"));
        // Neither alike row was chosen: the status still shows the first choice.
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Selected account 1: Checking USD");
    }

    [Test]
    public async Task Keeps_a_content_button_with_the_close_button_subrole_and_leaves_out_the_windows_own_title_bar_buttons()
    {
        await Expect.That(Controls.GetByTestId("close-tab")).ToBeVisibleAsync();
        // The window names its title-bar buttons, and only those are window chrome: none of them is read as a button.
        await Expect.That(Controls.GetByRole("button", "Close")).ToHaveCountAsync(0);
        await Expect.That(Controls.GetByRole("button", "Minimize")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Presses_keys_into_a_field_of_an_app_in_the_background_and_types_into_it()
    {
        // The keys go into the app's own event queue: it must not be the app in front, before or after.
        Assert.That(Frontmost.Bundle(), Is.Not.EqualTo(Frontmost.TestbedApp));
        var note = Controls.GetByRole("textbox", "Note");
        await note.FillAsync("hello");
        await note.PressAsync("Enter");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Submitted: hello");
        // Return can leave the text selected, so a second entry starts from an empty field and is checked whole.
        await note.ClearAsync();
        await note.PressSequentiallyAsync("typed");
        await note.PressAsync("Enter");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Submitted: typed");
        Assert.That(Frontmost.Bundle(), Is.Not.EqualTo(Frontmost.TestbedApp));
    }

    [Test]
    public async Task Presses_a_key_into_a_look_alike_field_that_grows_as_it_takes_the_keyboard()
    {
        // Nothing names the two Tag fields apart, and the press focuses the first, which makes it wider than it was read.
        var tag = Controls.GetByRole("textbox", "Tag").First();
        await tag.PressAsync("x");
        await Expect.That(tag).ToHaveValueAsync("x");
        await tag.PressAsync("Enter");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Submitted: x");
    }

    [Test]
    public async Task Sends_no_key_to_a_field_that_gave_the_keyboard_away_as_it_was_focused()
    {
        // The field hands focus to Note: the key must not follow it there.
        var refused = await RefusedAsync(() => Controls.GetByRole("textbox", "Hands off").PressAsync("x"));
        Assert.That(refused.ToString(), Does.Match("did not take keyboard focus|lost keyboard focus"));
        await Expect.That(Controls.GetByRole("textbox", "Note")).ToHaveValueAsync("");
    }

    [Test]
    public async Task Stops_typing_when_a_key_opens_another_window_so_the_rest_of_the_text_does_not_follow_the_keyboard_there()
    {
        var opener = Controls.GetByRole("textbox", "Opener");
        // The first character opens the Popup window and moves the keyboard into its field.
        var failure = await RefusedAsync(() => opener.PressSequentiallyAsync("xyz"));
        Assert.That(failure.ToString(), Does.Match("typing stopped"));
        await Expect.That(opener).ToHaveValueAsync("x");
        await DesktopContext.WaitForScreenAsync(new ScreenMatcher { Title = "Popup" });
        var popup = (await ScreenContext.ScreensAsync(new ScreenMatcher { Title = "Popup" }))[0];
        await Expect.That(popup.GetByRole("textbox", "Popup field")).ToHaveValueAsync("");
    }

    [Test]
    public async Task Stops_typing_when_a_key_after_a_Tab_opens_another_window()
    {
        // The Tab takes the keyboard from the Note to the Opener, whose first character opens the Popup.
        var failure = await RefusedAsync(() => Controls.GetByRole("textbox", "Note").PressSequentiallyAsync("ab\txyz"));
        Assert.That(failure.ToString(), Does.Match("typing stopped"));
        await Expect.That(Controls.GetByRole("textbox", "Opener")).ToHaveValueAsync("x");
        await DesktopContext.WaitForScreenAsync(new ScreenMatcher { Title = "Popup" });
        var popup = (await ScreenContext.ScreensAsync(new ScreenMatcher { Title = "Popup" }))[0];
        await Expect.That(popup.GetByRole("textbox", "Popup field")).ToHaveValueAsync("");
    }

    [Test]
    public async Task Reads_native_tabs_as_tabs_the_active_one_selected_and_switches_between_them()
    {
        var first = Controls.GetByRole("tab", "First");
        var second = Controls.GetByRole("tab", "Second");
        await Expect.That(first).ToBeSelectedAsync();
        await Expect.That(second).Not.ToBeSelectedAsync();
        await second.TapAsync();
        await Expect.That(second).ToBeSelectedAsync();
        await Expect.That(first).Not.ToBeSelectedAsync();
        // A tab list selects by label too, and checks the tab shows it is selected.
        await Controls.GetByRole("tablist").SelectOptionAsync("First");
        await Expect.That(first).ToBeSelectedAsync();
        // Its options are its tabs alone: the first tab's page holds a radio button "Third" and a text "Second".
        var missing = await RefusedAsync(() => Controls.GetByRole("tablist").SelectOptionAsync("Third"));
        Assert.That(missing.ToString(), Does.Match("no option \"Third\""));
        await Controls.GetByRole("tablist").SelectOptionAsync("Second");
        await Expect.That(second).ToBeSelectedAsync();
    }

    [Test]
    public async Task Types_text_whose_characters_take_two_UTF_16_units_each_whole()
    {
        var note = Controls.GetByRole("textbox", "Note");
        // One key event per character, a surrogate pair in one. AppKit would rejoin a split pair, so this checks such text
        // types whole, not how the driver cuts it, which its unit tests cover.
        const string text = "123456789012345😀 café 👍🏽";
        await note.PressSequentiallyAsync(text);
        await Expect.That(note).ToHaveValueAsync(text);
    }

    [Test]
    public async Task Opens_a_context_menu_and_chooses_one_of_its_items()
    {
        await Controls.GetByRole("button", "Options").SecondaryTapAsync();
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Context menu opened");
        await Controls.GetByRole("menuitem", "Copy").TapAsync();
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Chose Copy");
    }

    [Test]
    public async Task Sets_a_slider_and_reads_a_disabled_button()
    {
        await Controls.GetByRole("slider", "Volume").FillAsync("40");
        await Expect.That(Controls.GetByRole("slider", "Volume")).ToHaveValueAsync("40");
        // A value set through accessibility does not always fire the control's action: the status line shows the app saw it.
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Volume 40");
        await Expect.That(Controls.GetByRole("button", "Disabled")).ToBeDisabledAsync();
        // AppKit acknowledges a press on a disabled button and ignores it: the tap waits for it to be enabled, then fails.
        var refused = await RefusedAsync(() =>
            Controls.GetByRole("button", "Disabled").TapAsync(new ActionOptions { Timeout = Short })
        );
        Assert.That(refused.ToString(), Does.Match("disabled"));
    }

    [TestCase("Cancel", "Kept the draft")]
    [TestCase("Delete", "Deleted the draft")]
    public async Task Taps_a_button_in_a_SwiftUI_alert_which_closes_it(string button, string effect)
    {
        await Controls.GetByRole("button", "Delete draft…").TapAsync();
        await Expect.That(Controls.GetByText("Delete draft?")).ToBeVisibleAsync();
        // SwiftUI answers the press with an error once it closed the alert: the tap still passes, as it landed.
        await Controls.GetByRole("button", button).TapAsync();
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync(effect);
        await Expect.That(Controls.GetByText("Delete draft?")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Finds_a_label_by_its_text_and_the_value_it_names_by_its_own_text_or_by_that_label()
    {
        await Expect.That(Controls.GetByText("Words")).ToHaveTextAsync("Words");
        await Expect.That(Controls.GetByText("5")).ToHaveAccessibleNameAsync("Words");
        await Expect.That(Controls.GetByLabel("Words")).ToHaveCountAsync(2);
    }

    [Test]
    public async Task Waits_for_a_disabled_list_to_be_enabled_before_it_selects_an_option()
    {
        await Expect.That(Controls.GetByRole("combobox", "Size")).ToBeDisabledAsync();
        // The app enables the list half a second after this tap: the select starts while it is still disabled.
        await Controls.GetByRole("button", "Enable later").TapAsync();
        await Controls.GetByRole("combobox", "Size").SelectOptionAsync("Large");
        await Expect.That(Controls.GetByRole("combobox", "Size")).ToHaveValueAsync("Large");
    }

    [Test]
    public async Task Waits_for_a_disabled_box_to_be_enabled_before_it_checks_it()
    {
        await Expect.That(Controls.GetByRole("checkbox", "Agree")).ToBeDisabledAsync();
        await Controls.GetByRole("button", "Enable later").TapAsync();
        await Controls.GetByRole("checkbox", "Agree").CheckAsync();
        await Expect.That(Controls.GetByRole("checkbox", "Agree")).ToBeCheckedAsync();
    }
}
