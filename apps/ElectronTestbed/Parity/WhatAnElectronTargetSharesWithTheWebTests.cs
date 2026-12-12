// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using ElectronTestbed.E2ETests.Fixtures;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace ElectronTestbed.E2ETests.Parity;

/// <summary>Upstream's <c>describe('what an Electron target shares with the web')</c> of <c>apps/electron-testbed/tests/parity.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class WhatAnElectronTargetSharesWithTheWebTests : TestbedTest
{
    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await App.OpenAsync();
        await ElectronContext.EvaluateAsync("() => globalThis.testbedOpen('controls.html')");
        await Expect.That(Screen.GetByRole("heading", "Controls")).ToBeVisibleAsync();
    }

    private static ActionOptions Within(int milliseconds) =>
        new() { Timeout = TimeSpan.FromMilliseconds(milliseconds) };

    private async Task<string> FilesOfAsync(string selector) =>
        Json(
            await Electron
                .ActiveWindow()
                .EvaluateAsync(
                    "(at) => Array.from(document.querySelector(at).files, (file) => `${file.name} ${file.type}`)",
                    selector
                )
        );

    [Fact]
    public async Task Attaches_a_file_from_memory_which_the_page_reads_by_its_name_type_and_content()
    {
        // A type the name does not imply: the page reads the one the test gave.
        await Screen
            .GetByTestId("attachment")
            .SetInputFilesAsync(
                new FilePayload("note.txt", "application/x-note", Encoding.UTF8.GetBytes("written in the test"))
            );
        await Expect.That(Screen.GetByTestId("attachment-count")).ToHaveTextAsync("1 files");
        await Expect.That(Screen.GetByTestId("attachment-text")).ToHaveTextAsync("written in the test");
        // The page's own reading of the input.
        Assert.Equal("""["note.txt application/x-note"]""", await FilesOfAsync("[data-testid=\"attachment\"]"));
        await Screen
            .GetByTestId("upload-button")
            .SetInputFilesAsync(new FilePayload("data.bin", "text/csv", Encoding.UTF8.GetBytes("a,b")));
        await Expect.That(Screen.GetByTestId("picked-name")).ToHaveTextAsync("data.bin");
        Assert.Equal("""["data.bin text/csv"]""", await FilesOfAsync("#picked"));
    }

    [Fact]
    public async Task Says_whether_an_element_is_in_the_viewport_before_and_after_scrolling_to_it()
    {
        await Expect.That(Screen.GetByRole("heading", "Controls")).ToBeInViewportAsync();
        await Expect.That(Screen.GetByTestId("far-below")).Not.ToBeInViewportAsync();
        await Screen.GetByTestId("far-below").ScrollIntoViewAsync();
        await Expect.That(Screen.GetByTestId("far-below")).ToBeInViewportAsync();
        await Expect.That(Screen.GetByRole("heading", "Controls")).Not.ToBeInViewportAsync();
    }

    [Fact]
    public async Task Goes_back_to_the_page_the_window_showed_before_and_says_when_there_is_none()
    {
        await App.BackAsync();
        await Expect
            .That(Screen.GetByRole("heading", new RoleOptions { Name = "Hello from e2e", Level = 1 }))
            .ToBeVisibleAsync();
        var refused = await RefusedAsync(() => App.BackAsync());
        Assert.Equal("NOT_ACTIONABLE", (refused.InnerException as E2EException)?.Code);
        Assert.Matches("no page to go back to", refused.Message);
    }

    [Fact]
    public async Task Records_a_video_of_the_window_through_a_relaunch()
    {
        await App.StartRecordingAsync(new RecordingOptions { Name = "relaunch" });
        await Screen.GetByLabel("Budget").FillAsync("750");
        await App.RestartAsync();
        await Expect
            .That(Screen.GetByRole("heading", new RoleOptions { Name = "Hello from e2e", Level = 1 }))
            .ToBeVisibleAsync();
        var videos = await App.StopRecordingAsync();
        var video = Assert.Single(videos);
        var file = Assert.IsType<RecordedVideoFile>(video);
        Assert.Matches(@"recordings[\\/]001-relaunch\.webm$", file.Path);
        Assert.True(File.Exists(file.Path));
        Assert.True(new FileInfo(file.Path).Length > 1000);
    }

    [Fact]
    public async Task Waits_for_a_download_and_keeps_the_file_with_the_attempt_and_says_when_none_starts()
    {
        var file = await ElectronContext.WaitForDownloadAsync(() =>
            Screen.GetByRole("link", "Download note").TapAsync()
        );
        Assert.Equal("note.txt", file.SuggestedFilename);
        Assert.Equal(file.AbsolutePath, file.Path);
        Assert.Matches(@"[\\/]note\.txt$", file.AbsolutePath);
        Assert.Equal("downloaded note", await File.ReadAllTextAsync(file.AbsolutePath));
        // A second leaves a loaded machine's main process time to answer the read before the trigger.
        var none = await RefusedAsync(() =>
            ElectronContext.WaitForDownloadAsync(() => Task.CompletedTask, TimeSpan.FromMilliseconds(1000))
        );
        Assert.Equal("ACTION_FAILED", none.Code);
        Assert.Matches(@"^no download finished within 1000ms; the trigger resolved after \d+ms$", none.Message);
        // The wait includes the trigger's own time: one still running when it is out fails the wait then, not when it returns.
        var started = DateTime.UtcNow;
        var slow = await RefusedAsync(() =>
            ElectronContext.WaitForDownloadAsync(() => Task.Delay(3000), TimeSpan.FromMilliseconds(500))
        );
        // The read before the trigger shares that half second, so a loaded machine can end the wait there too.
        Assert.Equal("ACTION_FAILED", slow.Code);
        Assert.Matches(
            @"^(electron\.waitForDownload exceeded its timeout of 500ms while its trigger ran|no download finished within 500ms: the app's main process did not answer)$",
            slow.Message
        );
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromMilliseconds(2500));
    }

    [Fact]
    public async Task Says_the_app_did_not_answer_when_its_main_process_is_too_busy_to_list_its_downloads()
    {
        // The main process loops for two seconds once this call has returned.
        await ElectronContext.EvaluateAsync(
            "() => { setTimeout(() => { const until = Date.now() + 2000; while (Date.now() < until); }, 0); }"
        );
        var blocked = await RefusedAsync(() =>
            ElectronContext.WaitForDownloadAsync(() => Task.CompletedTask, TimeSpan.FromMilliseconds(500))
        );
        Assert.Equal("ACTION_FAILED", blocked.Code);
        Assert.Equal("no download finished within 500ms: the app's main process did not answer", blocked.Message);
    }

    [Fact]
    public async Task Refuses_a_tap_on_a_link_another_element_covers_though_both_sit_in_a_checkbox_label()
    {
        var refused = await RefusedAsync(() => Screen.GetByTestId("more-info").TapAsync(Within(800)));
        Assert.Equal("ACTION_FAILED", refused.Code);
        await Expect.That(Screen.GetByTestId("chosen")).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByTestId("more-clicks")).ToHaveTextAsync("0");
        // The label still presses the checkbox it names.
        await Screen.GetByTestId("chosen").CheckAsync();
        await Expect.That(Screen.GetByTestId("chosen")).ToBeCheckedAsync();
    }

    [Fact]
    public async Task Clears_a_file_through_the_chooser_a_button_opens()
    {
        await Screen.GetByTestId("upload-button").SetInputFilesAsync("app/settings.html");
        await Expect.That(Screen.GetByTestId("picked-name")).ToHaveTextAsync("settings.html");
        await Screen.GetByTestId("upload-button").SetInputFilesAsync(Array.Empty<string>());
        await Expect.That(Screen.GetByTestId("picked-name")).ToHaveTextAsync("No file");
    }

    [Fact]
    public async Task Refuses_a_tap_on_a_button_whose_shadow_host_is_aria_disabled()
    {
        var button = Screen.GetByRole("button", "Hosted action");
        await Expect.That(button).ToBeDisabledAsync();
        Assert.Equal("ACTION_FAILED", (await RefusedAsync(() => button.TapAsync(Within(800)))).Code);
        await Expect.That(Screen.GetByTestId("host-clicks")).ToHaveTextAsync("0");
    }

    [Fact]
    public async Task Reads_the_native_state_of_a_control_the_accessibility_tree_leaves_out()
    {
        var hidden = Screen.GetByTestId("hidden-check");
        await Expect.That(hidden).ToBeDisabledAsync();
        await Expect.That(hidden).ToBeCheckedAsync();
        await Expect.That(hidden).Not.ToBeEnabledAsync();
    }

    [Fact]
    public async Task Refuses_to_fill_a_read_only_editor_and_to_choose_in_an_inert_select()
    {
        var editor = Screen.GetByTestId("locked-editor");
        await Expect.That(editor).Not.ToBeEditableAsync();
        Assert.Equal("ACTION_FAILED", (await RefusedAsync(() => editor.FillAsync("New", Within(800)))).Code);
        await Expect.That(editor).ToHaveTextAsync("Original");
        var choice = Screen.GetByTestId("inert-select");
        Assert.Equal("ACTION_FAILED", (await RefusedAsync(() => choice.SelectOptionAsync("Second", Within(800)))).Code);
        await Expect.That(choice).ToHaveValueAsync("First");
    }

    [Fact]
    public async Task Reads_a_selects_value_as_the_app_does_when_its_option_has_no_value_attribute()
    {
        var place = Screen.GetByTestId("place");
        Assert.Equal("City Center", await place.InputValueAsync());
        await place.SelectOptionAsync(new SelectOption { Index = 1 });
        Assert.Equal("New York", await place.InputValueAsync());
    }

    [Fact]
    public async Task Captures_a_window_the_app_keeps_hidden()
    {
        await ElectronContext.EvaluateAsync("({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.hide()");
        Assert.True(new FileInfo(await App.ScreenshotAsync("hidden")).Length > 1000);
    }
}

#pragma warning restore CS0618
