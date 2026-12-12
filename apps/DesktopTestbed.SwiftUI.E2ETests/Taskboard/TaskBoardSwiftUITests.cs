// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using DesktopTestbed.E2ETests.Fixtures;
using E2E;
using E2E.Engine;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace DesktopTestbed.SwiftUI.E2ETests.Taskboard;

/// <summary>
/// Upstream's <c>test.describe('TaskBoard (SwiftUI)')</c> of <c>tests-swiftui/taskboard.e2e.ts</c>: TaskBoard, a SwiftUI app, driven in the
/// background. No test pins a window before it needs a second one: on macOS 27 a press inside a sheet adds a system dialog window to the
/// app, which must never become the screen.
/// </summary>
public sealed class TaskBoardSwiftUITests : TestbedTest
{
    [SetUp]
    public async Task OpenTheApp() => await App.OpenAsync();

    [Test]
    public async Task Navigates_the_sidebar_and_reads_per_project_lists()
    {
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("2 shown");
        await Screen.GetByRole("tree", "Sidebar").SelectOptionAsync("Work, 2");
        await Expect.That(Screen.GetByRole("checkbox", "Write release notes")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("2 shown");
        await Screen.GetByRole("tree", "Sidebar").SelectOptionAsync("Home, 1");
        await Expect.That(Screen.GetByRole("checkbox", "Water the plants")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Buy milk")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Adds_a_task_through_a_sheet_with_every_kind_of_control()
    {
        await Screen.GetByRole("button", "New Task").TapAsync();
        var save = Screen.GetByRole("button", "Save");
        await Expect.That(save).ToBeDisabledAsync();
        await Screen.GetByTestId("new-title").FillAsync("Ship the desktop engine");
        await Expect.That(save).ToBeEnabledAsync();
        await Screen.GetByRole("radio", "High").TapAsync();
        await Screen.GetByTestId("new-estimate").FillAsync("3");
        await Screen.GetByTestId("new-flagged").CheckAsync();
        await Screen.GetByTestId("new-notes").FillAsync("line one\nline two");
        await save.TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Added Ship the desktop engine (flagged)");
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("3 shown");
        await Expect.That(Screen.GetByRole("checkbox", "Ship the desktop engine")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Checks_a_toggle_and_steps_a_stepper_as_the_first_action_in_a_fresh_sheet()
    {
        // The first press inside a SwiftUI sheet answers with an error although it lands: the driver judges it by the state it led to, so the check passes.
        await Screen.GetByRole("button", "New Task").TapAsync();
        var flagged = Screen.GetByTestId("new-flagged");
        await flagged.CheckAsync();
        await Expect.That(flagged).ToBeCheckedAsync();
        await Screen.GetByRole("button", "Cancel").TapAsync();
        await Screen.GetByRole("button", "New Task").TapAsync();
        await Screen.GetByTestId("new-estimate").FillAsync("5");
        await Expect.That(Screen.GetByTestId("new-estimate")).ToHaveValueAsync("5");
    }

    [Test]
    public async Task Refuses_a_stepper_value_it_cannot_take_and_leaves_the_value_as_it_was()
    {
        await Screen.GetByRole("button", "New Task").TapAsync();
        var estimate = Screen.GetByTestId("new-estimate");
        await estimate.FillAsync("3");
        // 2.5 steps past the value and back. 40 is outside the stepper's range: refused before any step.
        (string Value, string Reason)[] refusals = [("2.5", "goes past the value"), ("40", "outside the range")];
        foreach (var (value, reason) in refusals)
        {
            var error = await RefusedAsync(() =>
                estimate.FillAsync(value, new ActionOptions { Timeout = TimeSpan.FromSeconds(5) })
            );
            Assert.That(error, Is.InstanceOf<E2EException>().With.Property("Code").EqualTo("ACTION_FAILED"), value);
            Assert.That(error.Message, Does.Contain(reason), value);
            await Expect.That(estimate).ToHaveValueAsync("3");
        }
    }

    [Test]
    public async Task Cancels_the_sheet_with_Escape_and_submits_it_with_Enter()
    {
        await Screen.GetByRole("button", "New Task").TapAsync();
        await Screen.GetByTestId("new-title").FillAsync("Throwaway");
        await Screen.GetByTestId("new-title").PressAsync("Escape");
        await Expect.That(Screen.GetByRole("button", "Save")).ToBeHiddenAsync();
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("2 shown");
        await Screen.GetByRole("button", "New Task").TapAsync();
        await Screen.GetByTestId("new-title").PressSequentiallyAsync("Typed by keys");
        await Screen.GetByTestId("new-title").PressAsync("Enter");
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Added Typed by keys");
    }

    [Test]
    public async Task Keeps_reading_the_app_window_a_while_after_a_press_inside_a_sheet()
    {
        // On macOS 27 a system dialog window joins the app a few seconds after such a press; the screen stays the app's.
        await Screen.GetByRole("button", "New Task").TapAsync();
        await Screen.GetByTestId("new-flagged").CheckAsync();
        await Task.Delay(4_000);
        await Screen.GetByTestId("new-title").FillAsync("Still here");
        await Screen.GetByRole("button", "Save").TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Added Still here (flagged)");
    }

    [Test]
    public async Task Completes_a_task_and_deletes_one_through_an_alert()
    {
        var milk = Screen.GetByRole("checkbox", "Buy milk");
        await milk.CheckAsync();
        await Expect.That(milk).ToBeCheckedAsync();
        await Screen.GetByRole("button", "Delete Call the bank").TapAsync();
        await Expect.That(Screen.GetByText("Delete task?")).ToBeVisibleAsync();
        await Screen.GetByRole("button", "Cancel").TapAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Call the bank")).ToBeVisibleAsync();
        await Screen.GetByRole("button", "Delete Call the bank").TapAsync();
        await Screen.GetByRole("button", "Delete").TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Deleted Call the bank");
        await Expect.That(Screen.GetByRole("checkbox", "Call the bank")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Waits_out_an_async_sync()
    {
        await Screen.GetByRole("button", "Sync").TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Syncing…");
        await Expect.That(Screen.GetByRole("button", "Sync")).ToBeDisabledAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Synced 5 open tasks");
        await Expect.That(Screen.GetByRole("button", "Sync")).ToBeEnabledAsync();
    }

    [Test]
    public async Task Filters_with_the_toolbar_search_field()
    {
        // At the window's first size the toolbar has no room for the field, and it collapses into a button that opens it.
        await Screen.GetByRole("button", "Search").TapAsync();
        await Screen.GetByRole("textbox", "Search tasks").FillAsync("bank");
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("1 shown");
        await Expect.That(Screen.GetByRole("checkbox", "Buy milk")).ToBeHiddenAsync();
        await Screen.GetByRole("textbox", "Search tasks").ClearAsync();
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("2 shown");
    }

    [Test]
    public async Task Chooses_from_a_toolbar_menu_button()
    {
        // Work lists "Write release notes" (High) before "Review pull request" (Medium), the order they were added in.
        await Screen.GetByRole("tree", "Sidebar").SelectOptionAsync("Work, 2");
        var firstTask = Screen.GetByTestId("tasks").GetByRole("checkbox").First();
        await Screen.GetByRole("button", "Sort").TapAsync();
        // An open SwiftUI menu lists each of its items twice.
        await Screen.GetByRole("menuitem", "By Title").First().TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Sorted by title");
        await Expect.That(firstTask).ToHaveAccessibleNameAsync("Review pull request");
        await Screen.GetByRole("button", "Sort").TapAsync();
        await Screen.GetByRole("menuitem", "By Priority").First().TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Sorted by priority");
        await Expect.That(firstTask).ToHaveAccessibleNameAsync("Write release notes");
    }

    [Test]
    public async Task Opens_a_popover_and_reads_its_content_as_visible()
    {
        await Screen.GetByRole("button", "Info").TapAsync();
        var info = Screen.GetByTestId("info-text");
        await Expect.That(info).ToBeVisibleAsync();
        await Expect.That(info).ToHaveTextAsync("TaskBoard 1.0, a desktop engine sample");
    }

    [Test]
    public async Task Scrolls_a_lazy_200_row_list_to_its_end_past_a_sidebar_that_does_not_scroll()
    {
        await Screen.GetByRole("tree", "Sidebar").SelectOptionAsync("Archive, 0");
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("200 shown");
        var last = Screen.GetByRole("checkbox", "Archived task 200");
        await Screen.ScrollUntilVisibleAsync(last, new ScrollUntilVisibleOptions { Direction = ScrollDirection.Down });
        await Expect.That(last).ToBeVisibleAsync();
        await Expect.That(last).ToBeCheckedAsync();
    }

    [Test]
    public async Task Selects_a_row_and_expands_its_details()
    {
        await Screen.GetByRole("treeitem").Filter("Buy milk").TapAsync();
        var details = Screen.GetByRole("button", "Details");
        await Expect.That(details).ToBeVisibleAsync();
        await details.TapAsync();
        await Expect.That(details).ToBeExpandedAsync();
        await Expect.That(Screen.GetByTestId("detail-estimate")).ToHaveTextAsync("Estimate: 1 h");
    }

    [Test]
    public async Task Drives_a_second_window_with_tabs_and_sees_its_effect_in_the_first()
    {
        await Screen.GetByRole("checkbox", "Buy milk").CheckAsync();
        var preferences = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Preferences").TapAsync()
        );
        Assert.That(await preferences.TitleAsync(), Is.EqualTo("Preferences"));
        await preferences.GetByRole("checkbox", "Show completed").UncheckAsync();
        await preferences.GetByRole("combobox", "Theme").SelectOptionAsync("Dark");
        await Expect.That(preferences.GetByRole("combobox", "Theme")).ToHaveValueAsync("Dark");
        await preferences.GetByRole("slider", "Font size").FillAsync("18");
        await Expect.That(preferences.GetByTestId("font-size")).ToHaveTextAsync("Font size 18");
        await preferences.GetByRole("tab", "Advanced").TapAsync();
        await preferences.GetByTestId("server").FillAsync("https://staging.test");
        await Expect.That(preferences.GetByTestId("server-echo")).ToHaveTextAsync("Server is https://staging.test");
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("1 shown");
        await Expect.That(Screen.GetByRole("checkbox", "Buy milk")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Sends_keys_to_a_window_with_no_control_that_takes_keyboard_focus()
    {
        var keypad = await Desktop.WaitForWindowAsync(() => Screen.GetByRole("button", "Keypad").TapAsync());
        Assert.That(await keypad.TitleAsync(), Is.EqualTo("Keypad"));
        var keypadScreen = (await ScreenContext.ScreensAsync(new ScreenMatcher { Title = "Keypad" }))[0];
        var display = keypadScreen.GetByTestId("keypad-display");
        await Expect.That(display).ToHaveTextAsync("Empty");
        await DesktopContext.Keyboard.PressAsync("4");
        await DesktopContext.Keyboard.PressAsync("2");
        await Expect.That(display).ToHaveTextAsync("42");
        await DesktopContext.Keyboard.PressAsync("Backspace");
        await Expect.That(display).ToHaveTextAsync("4");
    }

    [Test]
    public async Task Opens_a_row_context_menu_and_chooses_an_item()
    {
        await Screen.GetByRole("checkbox", "Buy milk").SecondaryTapAsync();
        await Screen.GetByRole("menuitem", "Duplicate").TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Duplicated Buy milk");
    }
}

#pragma warning restore CS0618
