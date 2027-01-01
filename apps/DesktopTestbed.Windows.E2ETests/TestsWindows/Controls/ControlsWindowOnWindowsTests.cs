// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using DesktopTestbed.Windows.E2ETests.Fixtures;
using E2E.Engine;

namespace DesktopTestbed.Windows.E2ETests.TestsWindows.Controls;

/// <summary>
/// Upstream's <c>describe('controls window on Windows')</c> of <c>tests-windows/controls.e2e.ts</c>: the Windows Forms controls window, the
/// capabilities the sign-in form does not reach, as <c>tests/controls.e2e.ts</c> checks them on macOS, all without physical input, with the app in
/// the background. <c>test</c> has the Controls window open and active in every test, and <c>controls</c>, that window as a screen: <c>Screen</c>
/// stays on the Sign In window.
/// </summary>
public sealed class ControlsWindowOnWindowsTests : TestbedTest
{
    /// <summary>The Controls window as a screen. Upstream's <c>controls</c> fixture.</summary>
    private WindowScreen Controls { get; set; } = null!;

    /// <summary>Upstream's <c>controls</c> fixture, which is <c>auto</c>: the Controls window open and active in every test, and that window as a screen.</summary>
    [SetUp]
    public async Task OpenTheControlsWindow()
    {
        await App.OpenAsync();
        // The keyboard and the window handles below act on the active window.
        await WindowContext.WaitForScreenAsync(() => Screen.GetByRole("button", "Controls…").TapAsync());
        Controls = (await ScreenContext.ScreensAsync(new ScreenMatcher { Title = "Controls" }))[0];
        // The removed `desktop.waitForWindow` made the window active, which `waitForScreen` does not.
        await Controls.ActivateAsync();
    }

    [Test]
    public async Task Reads_the_window_the_trigger_opened_as_the_active_one_and_switches_back_by_title()
    {
        var signIn = await WindowContext.WaitForScreenAsync(new ScreenMatcher { Title = new Regex("^Sign") });
        var controls = await WindowContext.WaitForScreenAsync(new ScreenMatcher { Title = "Controls" });
        Assert.That(await WindowContext.ScreensAsync(), Has.Count.EqualTo(2));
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
    }

    [Test]
    public async Task Closes_the_active_window_and_reads_the_focused_one_again()
    {
        var controls = await WindowContext.WaitForScreenAsync(new ScreenMatcher { Title = "Controls" });
        await controls.CloseAsync();
        Assert.That(await controls.IsClosedAsync(), Is.True);
        await Expect.That(Screen.GetByRole("button", "Sign in")).ToBeVisibleAsync();
        Assert.That(await WindowContext.ScreensAsync(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Types_into_the_focused_field_through_the_desktop_keyboard()
    {
        var note = Controls.GetByRole("textbox", "Note");
        await note.FocusAsync();
        await Controls.Keyboard.TypeAsync("ada");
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
        await Controls.GetByRole("listbox", "Items").SelectOptionAsync("Item 40");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Selected Item 40");
    }

    [Test]
    public async Task Scrolls_a_list_half_a_view_per_swipe_so_two_swipes_move_it_one_view()
    {
        var list = Controls.GetByRole("listbox", "Items");
        Locator Item(int index) => Controls.GetByText($"Item {index}", true);
        // The list shows Item 1 to Item `shown` at the top.
        var shown = 0;
        while (await Item(shown + 1).IsVisibleAsync())
        {
            shown++;
        }

        Assert.That(shown, Is.GreaterThan(2));
        await list.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
        await list.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
        // One view down, the item after the last one shown is at the top.
        await Expect.That(Item(shown)).ToBeHiddenAsync();
        await Expect.That(Item(shown + 1)).ToBeVisibleAsync();
        await Expect.That(Item(2 * shown)).ToBeVisibleAsync();
    }

    [Test]
    public async Task Presses_keys_into_a_field_of_an_app_in_the_background_and_types_into_it()
    {
        // The keys go into the app's own message queue: it must not be the app in front, before or after.
        Assert.That(Frontmost.Bundle(), Is.Not.EqualTo(Frontmost.TestbedApp));
        var note = Controls.GetByRole("textbox", "Note");
        await note.FillAsync("hello");
        await note.PressAsync("Enter");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Submitted: hello");
        await note.ClearAsync();
        await note.PressSequentiallyAsync("typed");
        await note.PressAsync("Enter");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Submitted: typed");
        Assert.That(Frontmost.Bundle(), Is.Not.EqualTo(Frontmost.TestbedApp));
    }

    [Test]
    public async Task Types_text_whose_characters_take_two_UTF_16_units_each_whole()
    {
        var note = Controls.GetByRole("textbox", "Note");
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
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Volume 40");
        await Expect.That(Controls.GetByRole("button", "Disabled")).ToBeDisabledAsync();
        var refused = await RefusedAsync(() =>
            Controls.GetByRole("button", "Disabled").TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.That(refused.ToString(), Does.Match("disabled"));
    }

    [Test]
    public async Task Selects_preset_options_on_editable_and_read_only_combo_boxes_and_lists_available_options_on_miss()
    {
        var fontSize = Controls.GetByRole("combobox", "Font size");
        await fontSize.SelectOptionAsync("24");
        await Expect.That(fontSize).ToHaveValueAsync("24");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Font size 24");

        var missingEditable = await RefusedAsync(() => fontSize.SelectOptionAsync("15"));
        Assert.That((missingEditable as E2EException)?.Code, Is.EqualTo("ACTION_FAILED"));
        Assert.That(missingEditable.Message, Does.Match("no option \"15\""));
        await Expect.That(fontSize).ToHaveValueAsync("24");

        var missingPlan = await RefusedAsync(() => Screen.GetByRole("combobox", "Plan").SelectOptionAsync("Platinum"));
        Assert.That((missingPlan as E2EException)?.Code, Is.EqualTo("ACTION_FAILED"));
        Assert.That(
            missingPlan.Message,
            Does.Match("no option \"Platinum\" \\(available: \"Free\", \"Pro\", \"Team\", \"Enterprise\"\\)")
        );
    }
}
