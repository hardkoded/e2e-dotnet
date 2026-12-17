// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.SignIn;

/// <summary>Upstream's <c>describe('sign-in window')</c> of <c>apps/electron-testbed/tests/sign-in.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class SignInWindowTests : TestbedTest
{
    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await App.OpenAsync();
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private static ActionOptions Within(int milliseconds) => new() { Timeout = Ms(milliseconds) };

    /// <summary>The engine error code under a failed step. Upstream's <c>causeCode</c>.</summary>
    private static string? CauseCode(Exception? error) => (error?.InnerException as E2EException)?.Code;

    [Fact]
    public async Task Partial_Signs_in_through_the_preload_bridge_with_every_control_set()
    {
        var ada = Credentials.User("ada");
        await Expect.That(Screen.GetByRole("status").First()).ToHaveTextAsync("Not signed in");
        await Screen.GetByRole("textbox", "Username").FillAsync(ada.Username);
        await Screen.GetByRole("textbox", "Password").FillAsync(ada.Password);
        await Screen.GetByRole("checkbox", "Remember me").CheckAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Remember me")).ToBeCheckedAsync();
        await Screen.GetByRole("combobox", "Plan").SelectOptionAsync("Team");
        await Expect.That(Screen.GetByRole("combobox", "Plan")).ToHaveValueAsync("Team");
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Signed in as ada on Team, remembered (main process saw 7 characters)");
        var signIns = await ElectronContext.EvaluateAsync("() => globalThis.testbedState.signIns");
        Assert.Equal("""[{"username":"ada","plan":"Team","remember":true}]""", Json(signIns));
        // The function's own error is the test's, whatever it says.
        var thrown = await RefusedAsync(() =>
            ElectronContext.EvaluateAsync("() => { throw new Error('the dialog has been closed by the user'); }")
        );
        Assert.Equal("EVALUATE_FAILED", thrown.Code);
        Assert.Equal(
            "6",
            Json(
                await ElectronContext.EvaluateAsync(
                    "(_main, arg) => arg.times * 2",
                    new Dictionary<string, object?> { ["times"] = 3 }
                )
            )
        );
        Assert.Equal("true", Json(await ElectronContext.EvaluateAsync("({ app: main }) => main.isReady()")));
        // Left out: the two @ts-expect-error lines, which check at compile time that a function taking an argument is given one and that the
        // project's electron package types the module. A function is source text here, so there is no type to refuse.
    }

    [Fact]
    public async Task Reads_controls_by_test_id_and_placeholder_and_refuses_an_empty_password()
    {
        await Screen.GetByPlaceholder("ada").FillAsync("grace");
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("grace");
        await Expect.That(Screen.GetByTestId("username")).Not.ToBeEmptyAsync();
        await Screen.GetByTestId("username").ClearAsync();
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("");
        await Expect.That(Screen.GetByTestId("username")).ToBeEmptyAsync();
        await Expect.That(Screen.GetByTestId("wide-result")).ToBeEmptyAsync();
        await Screen.GetByTestId("sign-in").TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Password is required");
    }

    [Fact]
    public async Task Reads_what_a_control_submits_a_select_its_option_value_a_checkbox_on()
    {
        var region = Screen.GetByTestId("region");
        await Expect.That(region).ToHaveValueAsync("eu-1");
        await region.SelectOptionAsync("America");
        await Expect.That(region).ToHaveValueAsync("us-1");
        Assert.Equal("on", await Screen.GetByRole("checkbox", "Remember me").InputValueAsync());
        await Expect.That(Screen.GetByTestId("due")).ToHaveValueAsync("2026-01-02");
        await Screen.GetByTestId("due").FillAsync("2026-03-04");
        await Expect.That(Screen.GetByTestId("due")).ToHaveValueAsync("2026-03-04");
        var malformed = await RefusedAsync(() => Screen.GetByTestId("due").FillAsync("next week", Within(1000)));
        Assert.Contains("does not take", malformed.ToString(), StringComparison.Ordinal);
        // A refused value leaves the field as it was.
        await Expect.That(Screen.GetByTestId("due")).ToHaveValueAsync("2026-03-04");
        var seats = Screen.GetByTestId("seats");
        var notNumber = await RefusedAsync(() => seats.FillAsync("many", Within(1000)));
        Assert.Contains("does not take", notNumber.ToString(), StringComparison.Ordinal);
        await Expect.That(seats).ToHaveValueAsync("7");
        await seats.FillAsync("12");
        await Expect.That(seats).ToHaveValueAsync("12");
        await Expect.That(Screen.GetByTestId("notes")).ToHaveValueAsync("Bring the badge");
        // A select holds its options' text, so it is not empty, and with no readonly attribute it is editable.
        await Expect.That(region).Not.ToBeEmptyAsync();
        await Expect.That(region).ToBeEditableAsync();
    }

    [Fact]
    public async Task Waits_for_an_option_that_arrives_after_the_page_loads()
    {
        await Screen.GetByTestId("room").SelectOptionAsync("Studio");
        await Expect.That(Screen.GetByTestId("room")).ToHaveValueAsync("Studio");
    }

    [Fact]
    public async Task Refuses_an_option_in_a_disabled_group()
    {
        var refused = await RefusedAsync(() =>
            Screen.GetByRole("combobox", "Plan").SelectOptionAsync("Legacy", Within(2000))
        );
        Assert.Contains("is disabled", refused.ToString(), StringComparison.Ordinal);
        await Expect.That(Screen.GetByRole("combobox", "Plan")).ToHaveValueAsync("Pro");
    }

    [Fact]
    public async Task Submits_with_the_Enter_key_and_types_into_the_focused_field()
    {
        await Screen.GetByTestId("username").TapAsync();
        await Screen.GetByTestId("username").PressSequentiallyAsync("lin");
        await Screen.GetByTestId("password").FillAsync("correct horse");
        await Screen.GetByTestId("password").PressAsync("Enter");
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Signed in as lin on Pro (main process saw 13 characters)");
    }

    [Fact]
    public async Task Refuses_to_type_into_a_field_that_hands_focus_on_to_another()
    {
        var refused = await RefusedAsync(() => Screen.GetByTestId("handoff").FillAsync("typed", Within(2000)));
        Assert.Contains("did not keep keyboard focus", refused.ToString(), StringComparison.Ordinal);
        var typed = await RefusedAsync(() =>
            Screen
                .GetByTestId("handoff")
                .PressSequentiallyAsync("typed", new PressSequentiallyOptions { Timeout = Ms(2000) })
        );
        Assert.Contains("did not keep keyboard focus", typed.ToString(), StringComparison.Ordinal);
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("");
    }

    [Fact]
    public async Task Fills_and_checks_the_control_a_labels_text_names_as_web_does()
    {
        await Screen.GetByText("Invite code").FillAsync("XYZ-1");
        await Expect.That(Screen.GetByTestId("invite")).ToHaveValueAsync("XYZ-1");
        await Screen.GetByText("Remember me").CheckAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Remember me")).ToBeCheckedAsync();
        await Screen.GetByText("Remember me").UncheckAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Remember me")).Not.ToBeCheckedAsync();
    }

    [Fact]
    public async Task Fills_a_field_that_swallows_key_presses_since_fill_sends_none_and_clears_it_with_a_Delete_key_as_web_does()
    {
        var invite = Screen.GetByTestId("invite");
        await invite.FillAsync("ABC-123");
        await Expect.That(invite).ToHaveValueAsync("ABC-123");
        // An empty fill is a Delete key, as Playwright's: a field that swallows keys keeps its text, as on the web.
        await invite.ClearAsync();
        await Expect.That(invite).ToHaveValueAsync("ABC-123");
    }

    [Fact]
    public async Task Sends_no_text_once_a_fill_has_run_out_of_time()
    {
        var refused = await RefusedAsync(() => Screen.GetByTestId("slow").FillAsync("late", Within(1000)));
        // Focus went to the field before the time ran out, so the step may have reached the app and is never retried.
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", CauseCode(refused));
        // The focus handler returns after two seconds; a fill still running then would type now.
        await Task.Delay(2500);
        await Expect.That(Screen.GetByTestId("slow")).ToHaveValueAsync("");
    }

    [Fact]
    public async Task Taps_a_button_wider_than_the_window()
    {
        await Screen.GetByRole("button", "Wide action").TapAsync();
        await Expect.That(Screen.GetByTestId("wide-result")).ToHaveTextAsync("Wide action ran");
    }

    [Fact]
    public async Task Drags_to_a_drop_zone_below_the_edge_of_the_window()
    {
        await Screen.GetByRole("button", "Drag me").DragToAsync(Screen.GetByRole("button", "Drop here"));
        await Expect.That(Screen.GetByTestId("drag-result")).ToHaveTextAsync("Dropped drag-source on the zone");
        // A drop target another element covers is not dropped on.
        var covered = await RefusedAsync(() =>
            Screen.GetByRole("button", "Drag me").DragToAsync(Screen.GetByRole("button", "Covered zone"), Within(1500))
        );
        Assert.Contains("would receive the click", covered.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stops_typing_once_pressSequentially_has_run_out_of_time()
    {
        var laggy = Screen.GetByTestId("laggy");
        var refused = await RefusedAsync(() =>
            laggy.PressSequentiallyAsync("abcdefgh", new PressSequentiallyOptions { Timeout = Ms(1000) })
        );
        // The time runs out between two keys or under one: either way the step says it timed out, and is never retried.
        Assert.Contains(CauseCode(refused), new[] { "OPERATION_TIMEOUT", "ACTION_MAY_HAVE_COMMITTED" });
        // Eight keys take 2.4 seconds; typing that went on past the timeout would finish by now.
        await Task.Delay(3000);
        Assert.True((await laggy.InputValueAsync()).Length < 8);
    }

    [Fact]
    public async Task Refuses_a_key_the_keyboard_has_no_key_for_before_focus_moves()
    {
        var refused = await RefusedAsync(() => Screen.GetByTestId("username").PressAsync("é"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        await Screen.GetByTestId("username").PressAsync("$");
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("$");
    }

    [Fact]
    public async Task Waits_for_enabled_the_way_the_tree_reports_it()
    {
        var locked = Screen.GetByRole("button", "Locked action");
        await Expect.That(locked).ToBeDisabledAsync();
        var refused = await RefusedAsync(() => locked.TapAsync(Within(1000)));
        Assert.Contains("it is disabled", refused.ToString(), StringComparison.Ordinal);
        var field = Screen.GetByTestId("locked-field");
        var notFilled = await RefusedAsync(() => field.FillAsync("typed", Within(1000)));
        Assert.Contains("it is disabled", notFilled.ToString(), StringComparison.Ordinal);
        await Expect.That(field).ToHaveValueAsync("");
        // A nearer aria-disabled="false" enables a control again.
        await Screen.GetByRole("button", "Unlocked action").TapAsync();
        await Expect.That(Screen.GetByTestId("link-result")).ToHaveTextAsync("Unlocked action ran");
        // A disabled fieldset disables its form controls, not a link inside it.
        await Screen.GetByRole("link", "Open archive").TapAsync();
        await Expect.That(Screen.GetByTestId("link-result")).ToHaveTextAsync("Archive opened");
    }

    [Fact]
    public async Task Reads_and_fills_an_editing_host_as_text()
    {
        var rich = Screen.GetByTestId("rich");
        await Expect.That(rich).ToContainTextAsync("Second paragraph");
        await Expect.That(Screen.GetByText("Second paragraph")).ToHaveCountAsync(1);
        await rich.FillAsync("Rewritten");
        await Expect.That(rich).ToHaveTextAsync("Rewritten");
    }

    [Fact]
    public async Task Reads_an_editing_host_with_no_role_as_editable()
    {
        await Expect.That(Screen.GetByTestId("plain-notes")).ToBeEditableAsync();
        await Expect.That(Screen.GetByTestId("rich")).ToBeEditableAsync();
    }

    [Fact]
    public async Task Counts_a_CSS_locator_in_document_order_where_aria_owns_reorders_the_tree()
    {
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("button.ordered").First())
            .ToHaveTextAsync("DOM first");
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("button.ordered").Last())
            .ToHaveTextAsync("DOM second");
    }

    [Fact]
    public async Task Attaches_a_file_by_path_and_refuses_a_path_that_names_nothing()
    {
        var attachment = Screen.GetByTestId("attachment");
        await attachment.SetInputFilesAsync("app/settings.html");
        await Expect.That(Screen.GetByTestId("attachment-name")).ToHaveTextAsync("settings.html");
        var missing = await RefusedAsync(() => attachment.SetInputFilesAsync("app/no-such-file.txt"));
        Assert.Equal("INVALID_ARGUMENT", missing.Code);
        // A directory is no file to an input without webkitdirectory, though the DevTools protocol would attach it as one named after it.
        var directory = await RefusedAsync(() => attachment.SetInputFilesAsync("app"));
        Assert.Equal("INVALID_ARGUMENT", directory.Code);
        Assert.Contains("takes no directory", directory.Message, StringComparison.Ordinal);
        await Expect.That(Screen.GetByTestId("attachment-name")).ToHaveTextAsync("settings.html");
    }

    [Fact]
    public async Task Passes_the_launch_arguments_to_the_app()
    {
        await Expect
            .That(Screen.GetByRole("heading", new RoleOptions { Name = "Hello from e2e", Level = 1 }))
            .ToBeVisibleAsync();
    }

    [Fact]
    public async Task Counts_taps_and_reads_text_a_locator_scopes()
    {
        var counter = Screen.GetByRole("region", "Counter");
        await counter.GetByRole("button", "Add one").TapAsync();
        await counter.GetByRole("button", "Add one").DblClickAsync();
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("3");
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#increment"))
            .ToHaveTextAsync("Add one");
        // Each run of text is found on its own, as on the web, and the line reads as all of them.
        await Expect.That(Screen.GetByText("$10")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByText("Price")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByTestId("price")).ToHaveTextAsync("Price $10");
        // A label wrapping a field is a container Chromium's tree leaves out; a selector still reaches it.
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#sign-in > label").First())
            .ToHaveTextAsync("Username");
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#sign-in > label"))
            .ToHaveCountAsync(4);
        // A web component's content is in an open shadow root.
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator(".badge"))
            .ToHaveTextAsync("Beta");
        // A hidden element is still there for a selector to count.
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#spinner"))
            .ToHaveCountAsync(1);
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#spinner"))
            .ToBeHiddenAsync();
        // A hidden match keeps its place in the document and its text, and a test id finds it too.
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator(".row").First())
            .ToHaveAttributeAsync("id", "row-first");
        Assert.Equal(
            "First row",
            await ElectronContext.Screen.Members<ElectronScreenMembers>().Locator(".row").First().TextContentAsync()
        );
        await Expect.That(Screen.GetByTestId("row")).ToHaveCountAsync(2);
        await Expect
            .That(Screen.GetByTestId("row", new TextMatchOptions { Visible = true }))
            .ToHaveTextAsync("Second row");
        // A hidden password field is still a secure one: its attributes are not read.
        var denied = await RefusedAsync(() =>
            ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#stashed-key").GetAttributeAsync("value")
        );
        Assert.Equal("POLICY_DENIED", denied.Code);
        // Reads at the same time keep their own handles.
        var counts = await Task.WhenAll(
            ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#increment").CountAsync(),
            ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#items li").CountAsync()
        );
        Assert.Equal([1, 40], counts);
    }

    [Fact]
    public async Task Reads_inline_markup_images_and_a_label_the_way_the_web_does()
    {
        // An inline element Chromium leaves out of the tree is visible, and its text is read once.
        await Expect.That(Screen.GetByTestId("inline")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("inline")).Not.ToBeHiddenAsync();
        await Expect.That(Screen.GetByText("inline text")).ToHaveCountAsync(1);
        // A wrapper with no box of its own shows what it holds.
        await Expect.That(Screen.GetByTestId("contents")).ToBeVisibleAsync();
        // Text keeps the white space of its source, and none between inline markup.
        await Expect.That(Screen.GetByTestId("sentence")).ToHaveTextAsync("Signed in as ada.");
        await Expect.That(Screen.GetByText("€20")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByRole("img", "Company logo")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByRole("image", "Company logo")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Chooses_an_option_by_label_before_text_and_waits_for_a_late_state()
    {
        await Screen.GetByTestId("tier").SelectOptionAsync("Pro");
        // The second option's label is Pro; the first only has that text, under another label.
        await Expect
            .That(
                ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("[data-testid=\"tier\"] option:checked")
            )
            .Not.ToHaveAttributeAsync("label", "Basic");
        await Screen.GetByTestId("late-check").CheckAsync();
        await Expect.That(Screen.GetByTestId("late-check")).ToBeCheckedAsync();
    }

    [Fact]
    public async Task Presses_a_key_on_a_node_that_cannot_take_focus_taps_a_slotted_label_and_fails_the_step_after_a_dialog_nothing_answers()
    {
        await Screen.GetByTestId("key-target").PressAsync("Enter");
        await Expect.That(Screen.GetByTestId("key-result")).ToHaveTextAsync("Key Enter");
        await Screen.GetByText("Save", exact: true).TapAsync();
        await Expect.That(Screen.GetByTestId("word-result")).ToHaveTextAsync("Word button clicked");
        await Screen.GetByRole("button", "Ask").TapAsync();
        // The app asked its user something and nothing answered: the next step says so, once.
        var unanswered = await RefusedAsync(() =>
            Expect.That(Screen.GetByTestId("ask-result")).ToHaveTextAsync("confirm returned false")
        );
        // The port's message names its own handlers: context.onDialog(DialogHandler.Accept), where upstream's says 'accept'.
        Assert.Matches(
            @"unhandled confirm dialog: Sure\?; answer it with electron\.onDialog\(",
            (unanswered.InnerException ?? unanswered).ToString()
        );
        await Expect.That(Screen.GetByTestId("ask-result")).ToHaveTextAsync("confirm returned false");
    }

    [Fact]
    public async Task Answers_a_dialog_as_electron_onDialog_says_until_the_handler_is_removed()
    {
        var off = await ElectronContext.OnDialogAsync(DialogHandler.Accept);
        await Screen.GetByRole("button", "Ask").TapAsync();
        await Expect.That(Screen.GetByTestId("ask-result")).ToHaveTextAsync("confirm returned true");
        await off();
        var seen = new List<string>();
        await ElectronContext.OnDialogAsync(
            (Func<Dialog, Task>)(
                async dialog =>
                {
                    seen.Add($"{dialog.Type.ToString().ToLowerInvariant()}: {dialog.Message}");
                    await dialog.DismissAsync();
                }
            )
        );
        await Screen.GetByRole("button", "Ask").TapAsync();
        await Expect.That(Screen.GetByTestId("ask-result")).ToHaveTextAsync("confirm returned false");
        Assert.Equal(["confirm: Sure?"], seen);
    }

    [Fact]
    public async Task Scrolls_a_list_to_an_item_below_its_edge()
    {
        var last = Screen.GetByText("Item 40", exact: true);
        await last.ScrollIntoViewAsync();
        await Expect.That(last).ToBeVisibleAsync();
        await Screen
            .GetByRole("list", "Items")
            .SwipeAsync(new SwipeOptions { Direction = E2E.Engine.ScrollDirection.Up });
        await Expect.That(Screen.GetByRole("listitem").Filter("Item 1").First()).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Starts_every_test_from_a_fresh_launch_with_empty_app_data()
    {
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("");
        await Expect.That(Screen.GetByRole("checkbox", "Remember me")).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByRole("combobox", "Plan")).ToHaveValueAsync("Pro");
        var signIns = await ElectronContext.EvaluateAsync("() => globalThis.testbedState.signIns");
        Assert.Equal("[]", Json(signIns));
    }

    [Fact]
    public async Task Keeps_app_data_across_a_restart_and_empties_it_with_storage_clear()
    {
        await Screen.GetByTestId("username").FillAsync("ada");
        await Screen.GetByTestId("password").FillAsync(Credentials.User("ada").Password);
        await Screen.GetByRole("checkbox", "Remember me").CheckAsync();
        await Screen.GetByTestId("sign-in").TapAsync();
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync(new System.Text.RegularExpressions.Regex("^Signed in as ada"));
        await App.RestartAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Welcome back, ada");
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("ada");
        await Context.Storage.ClearAsync();
        await App.OpenAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("");
    }
}
