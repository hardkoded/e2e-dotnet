// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.Forms;

/// <summary>Upstream's <c>describe('advanced forms and input edge cases')</c> of <c>apps/bidi-testbed/tests/forms.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class AdvancedFormsAndInputEdgeCasesTests : TestbedTest
{
    private static ActionOptions Within(int milliseconds) =>
        new() { Timeout = TimeSpan.FromMilliseconds(milliseconds) };

    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/forms");
    }

    private static async Task ExpectActionFailedAsync(Func<Task> step, string? message = null)
    {
        var refused = await RefusedAsync(step);
        Assert.Equal("ACTION_FAILED", refused.Code);
        if (message is not null)
        {
            Assert.Contains(message, refused.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Fills_special_HTML5_input_types_number_date_time_datetime_local_color_range_and_rejects_invalid_values()
    {
        var num = Screen.GetByLabel("Quantity");
        await num.FillAsync("-42.5");
        await Expect.That(num).ToHaveValueAsync("-42.5");
        await num.ClearAsync();
        await Expect.That(num).ToHaveValueAsync("");
        await ExpectActionFailedAsync(() => num.FillAsync("not-a-number", Within(400)));

        var date = Screen.GetByLabel("Start date");
        await date.FillAsync("2026-05-15");
        await Expect.That(date).ToHaveValueAsync("2026-05-15");
        await ExpectActionFailedAsync(() => date.FillAsync("not-a-date", Within(400)));

        var time = Screen.GetByLabel("Alarm time");
        await time.FillAsync("14:30");
        await Expect.That(time).ToHaveValueAsync("14:30");

        var dt = Screen.GetByLabel("Meeting datetime");
        await dt.FillAsync("2026-05-15T14:30");
        await Expect.That(dt).ToHaveValueAsync("2026-05-15T14:30");

        var color = Screen.GetByLabel("Accent color");
        await color.FillAsync("#ff3366");
        await Expect.That(color).ToHaveValueAsync("#ff3366");
        await ExpectActionFailedAsync(() => color.FillAsync("red", Within(400)));

        var range = Screen.GetByLabel("Volume");
        await range.FillAsync("75");
        await Expect.That(range).ToHaveValueAsync("75");
    }

    [Fact]
    public async Task Handles_multiline_textarea_rich_contenteditable_replace_clear_and_Unicode_emoji_input()
    {
        var bio = Screen.GetByLabel("Multiline bio");
        await bio.FillAsync("line 1\nline 2\nline 3");
        await Expect.That(bio).ToHaveValueAsync("line 1\nline 2\nline 3");
        await bio.ClearAsync();
        await Expect.That(bio).ToHaveValueAsync("");

        var unicode = Screen.GetByLabel("Unicode field");
        await unicode.FillAsync("안녕하세요 🎉 café");
        await Expect.That(unicode).ToHaveValueAsync("안녕하세요 🎉 café");

        await unicode.ClearAsync();
        await unicode.FocusAsync();
        await Screen.Keyboard.TypeAsync("한글 🚀");
        await Expect.That(unicode).ToHaveValueAsync("한글 🚀");

        await unicode.ClearAsync();
        await unicode.FocusAsync();
        await Screen.Keyboard.TypeAsync("Hello, 世界!");
        await Expect.That(unicode).ToHaveValueAsync("Hello, 世界!");

        var editor = Screen.GetByRole("textbox", "Rich editor");
        await editor.FillAsync("Clean plain text");
        await Expect.That(editor).ToHaveTextAsync("Clean plain text");
        await editor.ClearAsync();
        await Expect.That(Screen.GetByRole("status", "Rich editor length")).ToHaveTextAsync("0");
    }

    [Fact]
    public async Task Checks_and_unchecks_visually_hidden_checkboxes_display_none_sr_only_wrapped_and_mixed_ARIA_checkbox()
    {
        var status = Screen.GetByRole("status", "Hidden checkboxes status");

        var cbDisplayNone = ScreenMembers.Locator("#cb-display-none");
        await cbDisplayNone.CheckAsync();
        await Expect.That(cbDisplayNone).ToBeCheckedAsync();
        await Expect.That(status).ToHaveTextAsync("1,0,0,mixed");

        var cbSrWrapped = ScreenMembers.Locator("#cb-sr-wrapped");
        await cbSrWrapped.CheckAsync();
        await Expect.That(cbSrWrapped).ToBeCheckedAsync();
        await Expect.That(status).ToHaveTextAsync("1,0,1,mixed");

        var mixed = Screen.GetByRole("checkbox", "Select all items");
        await mixed.CheckAsync();
        await Expect.That(mixed).ToBeCheckedAsync();
        await Expect.That(status).ToHaveTextAsync("1,0,1,true");

        await cbDisplayNone.UncheckAsync();
        await cbSrWrapped.UncheckAsync();
        await mixed.UncheckAsync();
        await Expect.That(status).ToHaveTextAsync("0,0,0,false");
    }

    [Fact]
    public async Task Supports_optgroups_async_select_options_disabled_fieldset_rules_and_aria_disabled_overrides()
    {
        var region = Screen.GetByLabel("Region");
        await region.SelectOptionAsync("US");
        await Expect.That(region).ToHaveValueAsync("us");
        await region.SelectOptionAsync("Canada");
        await Expect.That(region).ToHaveValueAsync("ca");
        await ExpectActionFailedAsync(() => region.SelectOptionAsync("Mars Colony", Within(400)), "disabled");

        // Async option waits until the option arrives.
        var asyncSelect = Screen.GetByLabel("Async choices");
        await Screen.GetByRole("button", "Load options").TapAsync();
        await asyncSelect.SelectOptionAsync("Pro Plan");
        await Expect.That(asyncSelect).ToHaveValueAsync("pro");

        // Disabled fieldset disables form controls inside it, but NOT links.
        await ExpectActionFailedAsync(
            () => Screen.GetByLabel("Locked input").FillAsync("nope", Within(400)),
            "disabled"
        );
        await ExpectActionFailedAsync(
            () => Screen.GetByRole("button", "Locked button").TapAsync(Within(400)),
            "disabled"
        );
        await Screen.GetByRole("link", "Billing help link").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Fieldset status")).ToHaveTextAsync("link-clicked");

        // aria-disabled="true" ancestor is overridden by nearer aria-disabled="false".
        await ExpectActionFailedAsync(
            () => Screen.GetByRole("button", "Inherited disabled").TapAsync(Within(400)),
            "disabled"
        );
        await Screen.GetByRole("button", "Re-enabled child").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Fieldset status")).ToHaveTextAsync("override-clicked");
    }

    [Fact]
    public async Task Submits_form_with_Enter_key_and_respects_native_HTML5_validation()
    {
        var email = Screen.GetByLabel("Work email");
        var code = Screen.GetByLabel("Invite code");
        var status = Screen.GetByRole("status", "Signup status");

        await email.FillAsync("not-an-email");
        await code.FillAsync("ab");
        await code.PressAsync("Enter");
        await Expect.That(status).ToHaveTextAsync("idle");

        await email.FillAsync("ada@example.test");
        await code.FillAsync("BETA42");
        await code.PressAsync("Enter");
        await Expect.That(status).ToHaveTextAsync("submitted:ada@example.test:BETA42");
    }

    [Fact]
    public async Task Handles_file_uploads_via_label_chooser_button_chooser_replace_clear_and_Shadow_DOM_file_input()
    {
        // Label-triggered file chooser
        await Screen.GetByText("Upload via label").SetInputFilesAsync("fixtures/note.txt");
        await Expect.That(Screen.GetByRole("status", "Label file status")).ToHaveTextAsync("note.txt");

        // Button-triggered chooser: upload -> replace -> clear with []
        var pickBtn = Screen.GetByRole("button", "Pick via button");
        var chooser = Screen.GetByRole("status", "Chooser file status");
        await pickBtn.SetInputFilesAsync("fixtures/note.txt");
        await Expect.That(chooser).ToHaveTextAsync("note.txt");
        await pickBtn.SetInputFilesAsync("fixtures/second.txt");
        await Expect.That(chooser).ToHaveTextAsync("second.txt");
        await pickBtn.SetInputFilesAsync(Array.Empty<string>());
        await Expect.That(chooser).ToHaveTextAsync("empty");

        // Shadow DOM file input
        await Screen.GetByLabel("Shadow file").SetInputFilesAsync("fixtures/note.txt");
        await Expect.That(Screen.GetByRole("status", "Shadow file status")).ToHaveTextAsync("note.txt");
    }
}
