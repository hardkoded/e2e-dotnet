// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.Controls;

/// <summary>Upstream's <c>describe('forms, controls, locators, and file uploads')</c> of <c>apps/bidi-testbed/tests/controls.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class FormsControlsLocatorsAndFileUploadsTests : TestbedTest
{
    private static ActionOptions Within(int milliseconds) =>
        new() { Timeout = TimeSpan.FromMilliseconds(milliseconds) };

    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/controls");
    }

    [Fact]
    public async Task Fills_clears_focuses_blurs_and_handles_secrets_and_read_only_inputs()
    {
        var displayName = Screen.GetByLabel("Display name");
        var apiKey = Screen.GetByLabel("API key");
        var bio = Screen.GetByPlaceholder("Write a short bio");
        var readonlyCode = Screen.GetByLabel("Read-only code");
        var focusState = Screen.GetByRole("status", "Focus state");

        await displayName.FillAsync("Ada Lovelace");
        await Expect.That(displayName).ToHaveValueAsync("Ada Lovelace");
        await Expect.That(Screen.GetByDisplayValue("Ada Lovelace")).ToBeVisibleAsync();

        await displayName.ClearAsync();
        await Expect.That(displayName).ToHaveValueAsync("");

        await apiKey.FillAsync(Secrets.Get("apiToken"));
        var secretLength = await EvaluateAsync<int>("() => document.getElementById('api-key').value.length");
        Assert.Equal(ApiToken.Length, secretLength);
        Assert.DoesNotContain(ApiToken, await Screen.TreeAsync(), StringComparison.Ordinal);
        await bio.FocusAsync();
        await Expect.That(bio).ToBeFocusedAsync();
        await Expect.That(focusState).ToHaveTextAsync("focused:bio");
        await bio.BlurAsync();
        await Expect.That(bio).Not.ToBeFocusedAsync();
        await Expect.That(focusState).ToHaveTextAsync("blurred:bio");

        await Expect.That(readonlyCode).Not.ToBeEditableAsync();
        var refused = await RefusedAsync(() => readonlyCode.FillAsync("blocked", Within(400)));
        Assert.Equal("ACTION_FAILED", refused.Code);
        Assert.Contains("read-only", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Checks_unchecks_switches_radios_and_selects_options()
    {
        var agree = Screen.GetByLabel("Agree to terms");
        await agree.CheckAsync();
        await Expect.That(agree).ToBeCheckedAsync();
        await agree.UncheckAsync();
        await Expect.That(agree).Not.ToBeCheckedAsync();

        var delayed = Screen.GetByLabel("Delayed opt-in");
        await delayed.CheckAsync();
        await Expect.That(delayed).ToBeCheckedAsync();
        await delayed.UncheckAsync();
        await Expect.That(delayed).Not.ToBeCheckedAsync();

        var darkMode = Screen.GetByRole("switch", "Dark mode");
        await darkMode.CheckAsync();
        await Expect.That(darkMode).ToBeCheckedAsync();
        await darkMode.UncheckAsync();
        await Expect.That(darkMode).Not.ToBeCheckedAsync();

        await Screen.GetByRole("radio", "Medium").CheckAsync();
        await Expect.That(Screen.GetByRole("radio", "Medium")).ToBeCheckedAsync();
        await Expect.That(Screen.GetByRole("radio", "Small")).Not.ToBeCheckedAsync();

        var color = Screen.GetByLabel("Color");
        await color.SelectOptionAsync(new SelectOption { Value = "blue" });
        await Expect.That(color).ToHaveValueAsync("blue");

        var fruit = Screen.GetByLabel("Fruit (no value attr)");
        await fruit.SelectOptionAsync(new SelectOption { Label = "Mango" });
        await Expect.That(fruit).ToHaveValueAsync("Mango");

        var tags = Screen.GetByLabel("Tags (multiple)");
        await tags.SelectOptionAsync(new SelectOption { Index = 1 });
        await Expect.That(Screen.GetByRole("option", "BiDi")).ToBeSelectedAsync();
    }

    [Fact]
    public async Task Handles_delayed_enable_disclosure_tabs_inert_controls_and_locator_filters()
    {
        var publish = Screen.GetByRole("button", "Publish");
        await Expect.That(publish).ToBeDisabledAsync();
        await Screen.GetByRole("button", "Prepare publish").TapAsync();
        await Expect.That(publish).ToBeEnabledAsync();

        var details = Screen.GetByRole("button", "Details");
        await Expect.That(details).Not.ToBeExpandedAsync();
        await Expect.That(Screen.GetByText("Hidden disclosure details revealed.")).ToBeHiddenAsync();
        await details.TapAsync();
        await Expect.That(details).ToBeExpandedAsync();
        await Expect.That(Screen.GetByText("Hidden disclosure details revealed.")).ToBeVisibleAsync();

        await Screen.GetByRole("tab", "Settings").TapAsync();
        await Expect.That(Screen.GetByRole("tab", "Settings")).ToBeSelectedAsync();
        await Expect.That(Screen.GetByRole("status", "Active tab")).ToHaveTextAsync("Settings");

        var inert = await RefusedAsync(() =>
            Screen.GetByLabel("Inert select").SelectOptionAsync(new SelectOption { Value = "two" }, Within(400))
        );
        Assert.Equal("ACTION_FAILED", inert.Code);
        Assert.Contains("inert", inert.Message, StringComparison.Ordinal);

        var banners = Screen.GetByTestId("banner");
        await Expect.That(banners).ToHaveCountAsync(2);
        await Expect
            .That(Screen.GetByTestId("banner", new TextMatchOptions { Visible = true }))
            .ToHaveTextAsync("Visible banner");

        var tickets = Screen.GetByRole("list", "Tickets").GetByRole("listitem");
        await Expect.That(tickets).ToHaveCountAsync(3);
        await Expect.That(tickets.Filter(Screen.GetByText("urgent"))).ToHaveCountAsync(2);
        await Expect
            .That(tickets.Filter(Screen.GetByText("urgent")).Filter(Screen.GetByRole("button")))
            .ToContainTextAsync("Ticket A");

        // CSS and XPath escape hatches
        await Expect.That(ScreenMembers.Locator("#display-name")).ToBeVisibleAsync();
        await Expect.That(ScreenMembers.Locator("xpath=//button[@id=\"details-toggle\"]")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Uploads_single_multiple_cleared_and_chooser_triggered_files_via_setInputFiles()
    {
        var summary = Screen.GetByRole("status", "Uploaded files");

        var single = Screen.GetByLabel("Single attachment");
        await single.SetInputFilesAsync("fixtures/note.txt");
        await Expect.That(summary).ToHaveTextAsync("note.txt:hello from bidi testbed");
        await single.SetInputFilesAsync(Array.Empty<string>());
        await Expect.That(summary).ToHaveTextAsync("none");

        var multi = Screen.GetByLabel("Multiple attachments");
        await multi.SetInputFilesAsync(["fixtures/note.txt", "fixtures/second.txt"]);
        await Expect.That(summary).ToHaveTextAsync("note.txt:hello from bidi testbed | second.txt:second fixture file");

        await Screen.GetByRole("button", "Choose via button").SetInputFilesAsync("fixtures/second.txt");
        await Expect.That(summary).ToHaveTextAsync("second.txt:second fixture file");
    }
}
