// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Controls;

/// <summary>Upstream's <c>describe('controls page')</c> of <c>apps/electron-testbed/tests/controls.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ControlsPageTests : TestbedTest
{
    private static ActionOptions Within(int milliseconds) =>
        new() { Timeout = TimeSpan.FromMilliseconds(milliseconds) };

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private static string? Text(object? value) =>
        value switch
        {
            JsonElement { ValueKind: JsonValueKind.String } text => text.GetString(),
            null => null,
            _ => value.ToString(),
        };

    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await App.OpenAsync();
        await ElectronApp.EvaluateAsync("() => globalThis.testbedOpen('controls.html')");
        await Expect.That(Screen.GetByRole("heading", "Controls")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Fills_a_range_past_its_default_bounds_an_input_of_an_unknown_type_and_pickers_as_web_does()
    {
        await Screen.GetByLabel("Budget").FillAsync("750");
        await Expect.That(Screen.GetByTestId("budget")).ToHaveValueAsync("750");
        await Screen.GetByRole("textbox", "Nickname").FillAsync("Ace");
        await Expect.That(Screen.GetByTestId("nickname")).ToHaveValueAsync("Ace");
        await Screen.GetByTestId("tint").FillAsync("#FF8800");
        await Expect.That(Screen.GetByTestId("tint")).ToHaveValueAsync("#ff8800");
        await Screen.GetByTestId("birthday").FillAsync(" 2026-01-02 ");
        await Expect.That(Screen.GetByTestId("birthday")).ToHaveValueAsync("2026-01-02");
        await Expect.That(Screen.GetByRole("textbox", "Birthday")).ToHaveCountAsync(1);
        // The field order follows the OS locale, so the typed digits are checked only for landing in the field.
        await Screen.GetByTestId("birthday").ClearAsync();
        await Screen.GetByTestId("birthday").PressSequentiallyAsync("05172026");
        await Expect.That(Screen.GetByTestId("birthday")).Not.ToHaveValueAsync("");
    }

    [Fact]
    public async Task Reads_an_editing_host_with_no_role_as_a_text_field_as_web_does()
    {
        Assert.Matches(new Regex(@"textbox[^\n]*Bare editor text"), await Screen.TreeAsync());
        await Expect.That(Screen.GetByTestId("bare-editor")).ToHaveRoleAsync("textbox");
    }

    [Fact]
    public async Task Reads_a_heading_tags_level_over_its_aria_level_and_a_progress_elements_value()
    {
        await Expect
            .That(Screen.GetByRole("heading", new RoleOptions { Name = "Levels", Level = 2 }))
            .ToHaveCountAsync(1);
        await Expect.That(Screen.GetByRole("progressbar", "Sync")).ToHaveValueAsync("70");
        // Clamped to its range, as the element's value is; an indeterminate one has no value at all.
        await Expect.That(Screen.GetByRole("progressbar", "Overfull")).ToHaveValueAsync("10");
        Assert.NotNull(
            await FailureAsync(() =>
                Expect.That(Screen.GetByRole("progressbar", "Waiting")).ToHaveValueAsync("", Ms(500))
            )
        );
        Assert.NotNull(
            await FailureAsync(() =>
                Expect.That(Screen.GetByRole("progressbar", "Waiting")).Not.ToHaveValueAsync("", Ms(500))
            )
        );
    }

    [Fact]
    public async Task Clears_a_field_with_a_Delete_key_an_editor_sees_and_focuses_nothing_on_an_element_that_takes_no_focus()
    {
        await Screen.GetByTestId("tracked").ClearAsync();
        await Expect.That(Screen.GetByTestId("tracked")).ToHaveValueAsync("");
        await Expect.That(Screen.GetByTestId("tracked-event")).ToHaveTextAsync("deleteContentForward");
        await Screen.GetByRole("heading", "Levels").FocusAsync();
    }

    [Fact]
    public async Task Leaves_prefers_color_scheme_to_the_apps_nativeTheme()
    {
        await ElectronApp.EvaluateAsync("({ nativeTheme }) => { nativeTheme.themeSource = 'dark'; }");
        await Expect.That(Screen.GetByTestId("scheme")).ToHaveTextAsync("dark");
    }

    [Fact]
    public async Task Checks_a_mixed_checkbox_and_refuses_to_uncheck_a_radio_at_once()
    {
        await Screen.GetByRole("checkbox", "Some files").CheckAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Some files")).ToBeCheckedAsync();
        var started = Stopwatch.StartNew();
        var refused = await RefusedAsync(() => Screen.GetByRole("radio", "Free").UncheckAsync(Within(5000)));
        Assert.Equal("ACTION_FAILED", refused.Code);
        Assert.Contains("select another radio", refused.Message, StringComparison.Ordinal);
        Assert.True(started.ElapsedMilliseconds < 2000);
    }

    [Fact]
    public async Task Clears_a_file_input_with_no_files_and_refuses_two_files_where_one_fits()
    {
        await Screen.GetByTestId("attachment").SetInputFilesAsync("app/settings.html");
        await Expect.That(Screen.GetByTestId("attachment-count")).ToHaveTextAsync("1 files");
        await Screen.GetByTestId("attachment").SetInputFilesAsync(Array.Empty<string>());
        await Expect.That(Screen.GetByTestId("attachment-count")).ToHaveTextAsync("0 files");
        var refused = await RefusedAsync(() =>
            Screen.GetByTestId("attachment").SetInputFilesAsync(new[] { "app/settings.html", "app/settings.html" })
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
    }

    [Fact]
    public async Task Chooses_an_option_by_its_label_only_when_it_has_a_label_attribute_and_refuses_a_select_no_one_can_see()
    {
        await Screen.GetByTestId("size").SelectOptionAsync("Extra large");
        await Expect.That(Screen.GetByTestId("size")).ToHaveValueAsync("xl");
        Assert.Equal(
            "ACTION_FAILED",
            (await RefusedAsync(() => Screen.GetByTestId("size").SelectOptionAsync("XL", Within(1000)))).Code
        );
        Assert.Equal(
            "ACTION_FAILED",
            (await RefusedAsync(() => Screen.GetByTestId("folded-select").SelectOptionAsync("B", Within(1000)))).Code
        );
    }

    [Fact]
    public async Task Reads_table_cells_apart_text_as_rendered_the_label_of_a_closed_selects_option_and_visibility_as_web_does()
    {
        await Expect.That(Screen.GetByTestId("ada-row")).ToHaveTextAsync("Ada 36");
        await Expect.That(Screen.GetByText("SHOUTY TEXT")).ToHaveTextAsync("SHOUTY TEXT");
        await Expect
            .That(Context.Screen.Members<ElectronScreenMembers>().Locator("[data-testid=\"size\"] option[value=\"s\"]"))
            .ToHaveTextAsync("Small");
        await Expect.That(Screen.GetByTestId("invisible")).ToBeHiddenAsync();
        await Expect
            .That(Context.Screen.Members<ElectronScreenMembers>().Locator("[data-testid=\"invisible\"]"))
            .ToBeHiddenAsync();
    }

    [Fact]
    public async Task Refuses_to_scroll_to_an_element_that_is_not_rendered_and_an_invalid_selector_as_a_locator_error()
    {
        Assert.Equal(
            "ACTION_FAILED",
            (await RefusedAsync(() => Screen.GetByTestId("not-rendered").ScrollIntoViewAsync(Within(1000)))).Code
        );
        Assert.Equal(
            "INVALID_LOCATOR",
            (
                await RefusedAsync(() => Context.Screen.Members<ElectronScreenMembers>().Locator("div[[").CountAsync())
            ).Code
        );
    }

    [Fact]
    public async Task Taps_a_button_the_app_renders_anew_while_the_tap_waits()
    {
        await Screen.GetByRole("button", "Start re-render").TapAsync();
        await Screen.GetByRole("button", "Save draft").TapAsync(Within(5000));
        await Expect.That(Screen.GetByTestId("draft-status")).ToHaveTextAsync("Saved");
    }

    [Fact]
    public async Task Taps_a_button_a_sticky_header_covers()
    {
        await Screen.GetByRole("button", "Scroll the target under the header").TapAsync();
        await Screen.GetByRole("button", "Behind the header").TapAsync(Within(5000));
        await Expect.That(Screen.GetByTestId("under-header-status")).ToHaveTextAsync("Tapped");
    }

    [Fact]
    public async Task Checks_a_checkbox_its_label_draws_and_finds_text_by_text_alone_as_web_does()
    {
        // The input has no box: it reads as hidden, as in Playwright, and the click goes to its label.
        var drawn = Screen.GetByRole("checkbox", "Drawn by its label");
        await Expect.That(drawn).ToBeHiddenAsync();
        await drawn.CheckAsync();
        await Expect.That(drawn).ToBeCheckedAsync();
        // A tap on the label's text toggles the checkbox.
        await Screen.GetByText("Drawn by its label").TapAsync();
        await Expect.That(drawn).Not.ToBeCheckedAsync();
        // A label with an empty for names no control: a checkbox with no box and no id stays hidden beside it.
        await Expect.That(Screen.GetByTestId("ghost-box")).ToBeHiddenAsync();
        // Nor does one with an empty for that wraps the control: its for names the control it labels, here none.
        await Expect.That(Screen.GetByTestId("wrapped-ghost")).ToBeHiddenAsync();
        // The field a label names is no second match for the label's words.
        await Expect.That(Screen.GetByText("Tracked")).ToHaveCountAsync(1);
        // A text query scoped to the element that holds the text finds it.
        await Expect.That(Screen.GetByTestId("toast").GetByText("Saved draft")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Reads_ARIA_values_read_only_states_and_levels_as_written_as_web_does()
    {
        await Expect.That(Screen.GetByRole("slider", "Volume")).ToHaveValueAsync("Low");
        await Expect.That(Screen.GetByRole("slider", "Volume")).Not.ToBeEditableAsync();
        await Expect.That(Screen.GetByRole("progressbar", "Upload")).ToHaveValueAsync("40");
        await Expect
            .That(Screen.GetByRole("treeitem", new RoleOptions { Name = "src", Level = 1 }))
            .ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Types_into_a_focused_listbox_as_typeahead_refuses_to_check_a_toggle_button_and_hovers_a_focusable_span()
    {
        await Screen.GetByRole("listbox", "Planet").PressSequentiallyAsync("v");
        await Expect.That(Screen.GetByRole("option", "Venus")).ToBeSelectedAsync();
        Assert.Equal(
            "ACTION_FAILED",
            (await RefusedAsync(() => Screen.GetByRole("button", "Italic").CheckAsync(Within(1000)))).Code
        );
        await Screen.GetByText("Hover for tip").HoverAsync();
        await Expect.That(Screen.GetByTestId("tip")).ToHaveTextAsync("Tip shown");
    }

    [Fact]
    public async Task Saves_a_download_in_the_attempts_own_directory_never_the_users()
    {
        var downloads = Text(await ElectronApp.EvaluateAsync("({ app: main }) => main.getPath('downloads')"))!;
        var userData = Text(await ElectronApp.EvaluateAsync("({ app: main }) => main.getPath('userData')"))!;
        Assert.Equal(
            Path.GetFullPath(new DirectoryInfo(userData).ResolveLinkTarget(true)?.FullName ?? userData),
            Path.GetFullPath(
                new DirectoryInfo(Path.GetDirectoryName(downloads)!).ResolveLinkTarget(true)?.FullName
                    ?? Path.GetDirectoryName(downloads)!
            )
        );
        await Screen.GetByRole("link", "Download note").TapAsync();
        await Expect.Poll(() => File.Exists(Path.Combine(downloads, "note.txt"))).ToBeAsync(true);
        // A second file of the same name is kept beside the first, not over it.
        await Screen.GetByRole("link", "Download note").TapAsync();
        await Expect.Poll(() => File.Exists(Path.Combine(downloads, "note (1).txt"))).ToBeAsync(true);
        // Names are compared without case, as macOS and Windows store them: NOTE.txt is note.txt.
        // Waited to its end: its name is taken as it starts, and the restart below would lose a download still on its way.
        await ElectronContext.WaitForDownloadAsync(() => Screen.GetByRole("link", "Download shouting note").TapAsync());
        Assert.Contains("NOTE (2).txt", Names(downloads));
        // A relaunch in the same attempt keeps what the last launch saved, and numbers past it.
        await App.RestartAsync();
        await ElectronApp.EvaluateAsync("() => globalThis.testbedOpen('controls.html')");
        await Screen.GetByRole("link", "Download note").TapAsync();
        await Expect
            .Poll(() => Names(downloads))
            .ToSatisfyAsync(names => names.Contains("note (3).txt"), "contain note (3).txt");

        static string[] Names(string directory) =>
            Directory.Exists(directory) ? [.. Directory.GetFileSystemEntries(directory).Select(Path.GetFileName)!] : [];
    }

    [Fact]
    public async Task Finds_text_that_inline_markup_splits_and_text_under_aria_hidden_or_inert_as_web_does()
    {
        await Expect.That(Screen.GetByText("Order ABC123", exact: true)).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByText("Order ABC123")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByText("ABC123", exact: true)).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByText("Ref R77", exact: true)).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByText("Unlisted directions", exact: true)).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByText("Background task", exact: true)).ToHaveCountAsync(1);
        // Each element under it is found by its own text, and the one that hides them by all of it.
        await Expect.That(Screen.GetByText("North gate", exact: true)).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByText("North gate", exact: true)).ToHaveAttributeAsync("data-testid", "north");
        await Expect.That(Screen.GetByText("North gate South gate", exact: true)).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Checks_a_box_its_app_replaces_unchecks_a_custom_radio_and_refuses_to_fill_a_field_no_user_reaches()
    {
        await Screen.GetByTestId("replace-box").CheckAsync();
        await Expect.That(Screen.GetByTestId("replace-box")).ToHaveCountAsync(0);
        // The text the app put in its place has no element of its own: it reads as its container's.
        Assert.Matches(new Regex("Saved(?! draft)"), await Screen.TreeAsync());
        await Screen.GetByTestId("aria-radio").UncheckAsync();
        await Expect.That(Screen.GetByTestId("aria-radio")).ToHaveAttributeAsync("aria-checked", "false");
        var hidden = await RefusedAsync(() => Screen.GetByTestId("hidden-date").FillAsync("2026-01-01", Within(500)));
        Assert.Matches(new Regex("it is not visible"), hidden.InnerException?.Message ?? "");
        await Expect.That(Screen.GetByTestId("hidden-date")).ToHaveValueAsync("");
    }

    [Fact]
    public async Task Gives_files_to_the_chooser_a_button_opens()
    {
        await Screen.GetByTestId("upload-button").SetInputFilesAsync("app/settings.html");
        await Expect.That(Screen.GetByTestId("picked-name")).ToHaveTextAsync("settings.html");
        // A button that opens no chooser is no place for a file.
        var refused = await RefusedAsync(() =>
            Screen.GetByRole("button", "Hold").SetInputFilesAsync("app/settings.html", Within(500))
        );
        Assert.Matches(new Regex("opened no file chooser"), refused.InnerException?.Message ?? "");
    }

    [Fact]
    public async Task Withholds_a_window_that_left_the_app_for_a_local_file_from_screenshots_and_observations()
    {
        var outside = Path.Combine(Path.GetTempPath(), $"e2e-electron-outside-{Environment.ProcessId}.txt");
        await File.WriteAllTextAsync(outside, "outside the app");
        try
        {
            await ElectronApp.EvaluateAsync(
                "({ BrowserWindow }, file) => BrowserWindow.getAllWindows()[0]?.loadFile(file)",
                outside
            );
            // A test's own locator still reads what its app shows.
            await Expect.That(Screen.GetByText("outside the app")).ToBeVisibleAsync();
            var refused = await RefusedAsync(() => Screen.ScreenshotAsync("outside"));
            Assert.Equal("POLICY_DENIED", refused.Code);
            Assert.Matches(new Regex(@"left the app's directory"), refused.ToString());
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public async Task Drags_a_draggable_element_onto_a_drop_target_with_the_data_its_dragstart_set()
    {
        await Screen.GetByRole("button", "Card to move").DragToAsync(Screen.GetByRole("region", "Tray"));
        await Expect.That(Screen.GetByTestId("tray-status")).ToHaveTextAsync("Tray holds card");
        // The drag ended with the drop: the pointer is free for the next action.
        await Screen.GetByRole("button", "Hold").TapAsync();
        await Expect.That(Screen.GetByTestId("hold-state")).ToHaveTextAsync("up");
    }

    [Fact]
    public async Task Drops_on_a_target_the_halfway_point_of_the_drag_does_not_reach()
    {
        await Screen.GetByRole("button", "Card to move").DragToAsync(Screen.GetByRole("region", "Far tray"));
        await Expect.That(Screen.GetByTestId("tray-status")).ToHaveTextAsync("Far tray holds card");
    }

    [Fact]
    public async Task Releases_a_long_press_its_timeout_cuts_short_before_the_step_fails()
    {
        var cut = await RefusedAsync(() =>
            Screen
                .GetByRole("button", "Hold")
                .LongPressAsync(
                    new LongPressOptions { Duration = TimeSpan.FromSeconds(3), Timeout = TimeSpan.FromSeconds(1) }
                )
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", (cut.InnerException as E2EException)?.Code);
        await Expect.That(Screen.GetByTestId("hold-state")).ToHaveTextAsync("up", timeout: Ms(100));
    }

    [Fact]
    public async Task Names_a_button_by_its_text_not_its_icon_fonts_glyph_as_web_does()
    {
        await Expect.That(Screen.GetByRole("button", "Scan")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("glyph-button")).ToHaveAccessibleNameAsync("Scan");
    }

    [Fact]
    public async Task Taps_text_where_it_is_not_the_middle_of_the_container_the_tree_folds_it_into()
    {
        await Screen.GetByText("Unselect All").TapAsync();
        await Expect.That(Screen.GetByTestId("unselect-clicks")).ToHaveTextAsync("1");
        await Screen.GetByText("Open row").TapAsync();
        await Expect.That(Screen.GetByTestId("open-row-clicks")).ToHaveTextAsync("1");
        // The query answers with the element that holds the text, as web() does, not the button around it.
        await Expect.That(Screen.GetByText("Wide save")).Not.ToHaveRoleAsync("button");
        await Expect.That(Screen.GetByRole("button", "Wide save")).ToBeDisabledAsync();
    }

    [Fact]
    public async Task Focuses_a_composite_that_hands_focus_to_a_part_of_itself_and_types_there()
    {
        await Screen.GetByTestId("composite-row").FocusAsync();
        await Expect.That(Screen.GetByTestId("row-name")).ToBeFocusedAsync();
        await Screen.GetByTestId("composite-row").PressSequentiallyAsync("abc");
        await Expect.That(Screen.GetByTestId("row-name")).ToHaveValueAsync("abc");
    }

    [Fact]
    public async Task Refuses_a_secret_as_app_evaluates_argument()
    {
        var refused = await RefusedAsync(() =>
            ElectronApp.EvaluateAsync(
                "(_main, arg) => JSON.stringify(arg)",
                new Dictionary<string, object?> { ["password"] = Credentials.User("ada").Password }
            )
        );
        Assert.Equal("POLICY_DENIED", refused.Code);
    }

    [Fact]
    public async Task Says_a_windows_renderer_crashed_and_reads_it_again_once_the_app_reloads_it()
    {
        await ElectronApp.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.forcefullyCrashRenderer()"
        );
        // The crash is known once the OS lets go of the renderer, which a core dump handler holds for over a second.
        var crashed = await RefusedAsync(() =>
            Screen.GetByRole("heading", "Controls").WaitForAsync(new LocatorWaitForOptions { Timeout = Ms(5000) })
        );
        Assert.Equal("APP_NOT_OPEN", crashed.Code);
        Assert.Contains("renderer crashed", crashed.Message, StringComparison.Ordinal);
        // The crashed window is still one of the app's windows; its document cannot answer, so its listing title is the OS window's.
        var windows = await ScreenContext.ScreensAsync();
        var crashedWindow = Assert.Single(windows);
        Assert.True(await crashedWindow.IsActiveAsync());
        _ = Assert.Single(await ScreenContext.ScreensAsync(new ScreenMatcher { Title = "Controls" }));
        var firstTitle = await RefusedAsync(() => ScreenContext.Screen.TitleAsync());
        Assert.Equal("APP_NOT_OPEN", firstTitle.Code);
        Assert.Contains("renderer crashed", firstTitle.Message, StringComparison.Ordinal);
        await ElectronApp.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.reload()"
        );
        await Expect.That(Screen.GetByRole("heading", "Controls")).ToBeVisibleAsync(timeout: Ms(5000));
        Assert.Equal("Controls", await ScreenContext.Screen.TitleAsync());
    }

    [Fact]
    public async Task Restarts_promptly_through_a_beforeunload_guard_and_the_app_runs_its_quit_handlers()
    {
        var userData = Text(
            await ElectronApp.EvaluateAsync(
                "({ app: main }) => { Object.assign(globalThis, { guardedLaunch: true }); return main.getPath('userData'); }"
            )
        )!;
        await Screen.GetByRole("button", "Guard unload").TapAsync();
        var started = Stopwatch.StartNew();
        await App.CloseAsync();
        Assert.True(started.ElapsedMilliseconds < 4000);
        Assert.True(File.Exists(Path.Combine(userData, "quit-handled")));
        await App.OpenAsync();
        Assert.Equal("false", Json(await ElectronApp.EvaluateAsync("() => 'guardedLaunch' in globalThis")));
    }
}
