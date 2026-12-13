// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Mobile;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.Controls;

/// <summary>
/// Upstream's <c>test.describe('control inventory')</c> of <c>controls.e2e.ts</c>, the Fields section's name field and focus fields, the Toggles
/// section and the Gestures section: the app is a MAUI app with those sections so far.
/// </summary>
public sealed class ControlInventoryTests : BenchmarkTest
{
    [SetUp]
    public async Task OpenTheInventory() => await OpenScenarioAsync("Control Inventory");

    /// <summary>Shows one of the scenario's sections; every control of it fits on screen.</summary>
    private async Task ShowSectionAsync(string name) =>
        await Screen.GetByTestId($"tab-{name.ToLowerInvariant()}").TapAsync();

    // Upstream's note: iOS reports a text input twice, as a host view and the field inside it, both carrying the label; a
    // label query answers with the field, the innermost match, as a text query does.
    [Test]
    public async Task A_label_query_resolves_a_labeled_text_field()
    {
        await Expect.That(Screen.GetByLabel("Name field")).ToHaveValueAsync("Ada Lovelace");
        await Expect.That(Screen.GetByLabel(new Regex("^Name"))).ToHaveAccessibleNameAsync("Name field");
    }

    [Test]
    public async Task A_labeled_field_answers_name_display_value_value_reads_fill_and_clear()
    {
        var name = Screen.GetByRole("textbox", "Name field");
        await Expect.That(name).ToHaveValueAsync("Ada Lovelace");
        await Expect.That(Screen.GetByDisplayValue("Ada Lovelace")).ToHaveAccessibleNameAsync("Name field");
        Assert.That(await name.InputValueAsync(), Is.EqualTo("Ada Lovelace"));

        await name.FillAsync("Grace Hopper");
        await Expect.That(name).ToHaveValueAsync("Grace Hopper");
        await Expect.That(Screen.GetByTestId("name-echo")).ToHaveTextAsync("name: Grace Hopper");

        await name.ClearAsync();
        // XCTest reports an empty field's placeholder as its value and flags nothing, so on a host without the simulator's
        // accessibility bridge the echo is what says the field is empty.
        await Expect.That(Screen.GetByTestId("name-echo")).ToHaveTextAsync("name:");
        await name.PressAsync("Enter");
    }

    [Test]
    public async Task A_placeholder_query_and_attribute_reads_find_the_field()
    {
        await Expect.That(Screen.GetByPlaceholder("Type your name")).ToHaveValueAsync("Ada Lovelace");
        await Expect.That(Screen.GetByTestId("name-input")).ToHaveAttributeAsync("placeholder", "Type your name");
        Assert.That(
            await Screen.GetByTestId("name-input").GetAttributeAsync("placeholder"),
            Is.EqualTo("Type your name")
        );
    }

    [Test]
    public async Task GetAttribute_reads_the_label_resource_id_and_class_an_Appium_suite_asks_for()
    {
        var field = Screen.GetByTestId("name-input");
        Assert.That(await field.GetAttributeAsync("resource-id"), Is.EqualTo("name-input"));
        await Expect.That(field).ToHaveAttributeAsync("label", "Name field");
        if (Platform == MobilePlatform.Ios)
        {
            await Expect.That(field).ToHaveAttributeAsync("class", "TextField");
            Assert.That(await field.GetAttributeAsync("content-desc"), Is.Null);
        }
        else
        {
            await Expect.That(field).ToHaveAttributeAsync("class", "android.widget.EditText");
            await Expect.That(field).ToHaveAttributeAsync("content-desc", "Name field");
        }
    }

    // The keyboard stays up on purpose: Return on a secure field makes iOS offer to save the password, a sheet the next test
    // never sees because every attempt relaunches the app.
    [Test]
    public async Task A_secure_field_takes_a_fill_and_denies_value_reads()
    {
        var passphrase = Screen.GetByTestId("passphrase-input");
        await passphrase.FillAsync("correct horse");
        await Expect.That(Screen.GetByTestId("passphrase-length")).ToHaveTextAsync("passphrase length: 13");
        var denied = await Assert.ThrowsAsync<TestException>(async () => await passphrase.InputValueAsync());
        Assert.That(denied!.Code, Is.EqualTo("POLICY_DENIED"));
        var deniedTexts = await Assert.ThrowsAsync<TestException>(async () => await passphrase.AllTextContentsAsync());
        Assert.That(deniedTexts!.Code, Is.EqualTo("POLICY_DENIED"));
    }

    [Test]
    public async Task Press_sends_a_character_and_Enter_through_the_soft_keyboard()
    {
        var key = Screen.GetByTestId("key-input");
        await key.PressAsync("a");
        await Expect.That(Screen.GetByTestId("key-status")).ToHaveTextAsync("key: a");
        await Expect.That(key).ToHaveValueAsync("a");
        await key.PressAsync("Enter");
        await Expect.That(Screen.GetByTestId("key-status")).ToHaveTextAsync("key: Enter");
    }

    [Test]
    public async Task Device_keyboard_types_into_the_focused_field_and_Backspace_deletes()
    {
        var key = Screen.GetByTestId("key-input");
        await key.TapAsync();
        await MobileContext.Keyboard.TypeAsync("abc");
        await Expect.That(key).ToHaveValueAsync("abc");
        await MobileContext.Keyboard.PressAsync("Backspace");
        await Expect.That(key).ToHaveValueAsync("ab");
        await key.PressAsync("Backspace");
        await Expect.That(key).ToHaveValueAsync("a");
        await MobileContext.Keyboard.PressAsync("Enter");
        await Expect.That(Screen.GetByTestId("key-status")).ToHaveTextAsync("key: Enter");
    }

    [Test]
    public async Task A_field_autofocuses_on_mount_and_focus_moves_the_focus()
    {
        await Screen.GetByRole("button", "Show focus fields").TapAsync();
        var status = Screen.GetByTestId("focus-status");
        await Expect.That(status).ToHaveTextAsync("focus: Autofocus field");

        await Screen.GetByRole("textbox", "Second field").FocusAsync();
        await Expect.That(status).ToHaveTextAsync("focus: Second field");

        await Screen.GetByRole("textbox", "Autofocus field").FocusAsync();
        await Expect.That(status).ToHaveTextAsync("focus: Autofocus field");

        await Screen.GetByRole("textbox", "Autofocus field").PressAsync("Enter");
        await Expect.That(status).ToHaveTextAsync("focus: none");
    }

    [Test]
    public async Task Press_on_a_disabled_field_sends_no_key_to_the_field_that_kept_focus()
    {
        await Screen.GetByRole("button", "Show focus fields").TapAsync();
        var first = Screen.GetByRole("textbox", "Autofocus field");
        await Expect.That(first).ToBeFocusedAsync();
        foreach (var key in new[] { "x", "Enter" })
        {
            var refused = await Assert.ThrowsAsync<TestException>(async () =>
                await Screen.GetByTestId("locked-input").PressAsync(key)
            );
            Assert.That(refused?.Code, Is.EqualTo("ACTION_FAILED"));
        }

        await Expect.That(first).ToHaveValueAsync("");
        await Expect.That(Screen.GetByTestId("focus-status")).ToHaveTextAsync("focus: Autofocus field");
    }

    [Test]
    public async Task ToBeFocused_follows_the_focus()
    {
        await Screen.GetByRole("button", "Show focus fields").TapAsync();
        var first = Screen.GetByRole("textbox", "Autofocus field");
        var second = Screen.GetByRole("textbox", "Second field");
        await Expect.That(first).ToBeFocusedAsync();
        await second.FocusAsync();
        await Expect.That(second).ToBeFocusedAsync();
        await Expect.That(first).Not.ToBeFocusedAsync();
    }

    [Test]
    public async Task A_switch_checks_unchecks_and_reports_its_state()
    {
        await ShowSectionAsync("Toggles");
        var wifi = Screen.GetByTestId("wifi-switch");
        await Expect.That(wifi).ToHaveAccessibleNameAsync("Wi-Fi switch");
        Assert.That(await wifi.IsCheckedAsync(), Is.False);
        await Expect.That(wifi).Not.ToBeCheckedAsync();

        await wifi.CheckAsync();
        await Expect.That(wifi).ToBeCheckedAsync();
        Assert.That(await wifi.IsCheckedAsync(), Is.True);
        await Expect.That(Screen.GetByTestId("wifi-status")).ToHaveTextAsync("wifi: on");
        // Already on: a second check sends nothing and leaves it on.
        await wifi.CheckAsync();
        await Expect.That(Screen.GetByTestId("wifi-status")).ToHaveTextAsync("wifi: on");

        await wifi.UncheckAsync();
        await Expect.That(wifi).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByTestId("wifi-status")).ToHaveTextAsync("wifi: off");
    }

    // React Native gives the checkbox and radio roles no UIKit trait and spells them into the accessibility value instead
    // ("checkbox, unchecked"); the engine reads the role back, so a role query finds them on both platforms.
    [Test]
    public async Task Checkbox_and_radio_roles_answer_GetByRole_and_a_checkbox_toggles_by_tap()
    {
        await ShowSectionAsync("Toggles");
        await Expect.That(Screen.GetByRole("radio")).ToHaveCountAsync(3);
        await Expect.That(Screen.GetByRole("radio", "Medium")).ToBeVisibleAsync();
        var newsletter = Screen.GetByRole("checkbox", "Newsletter");
        await Expect.That(newsletter).ToBeVisibleAsync();
        await Expect.That(Screen.GetByRole("checkbox")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByLabel("Newsletter")).ToHaveAccessibleNameAsync("Newsletter");

        await newsletter.TapAsync();
        await Expect.That(Screen.GetByTestId("newsletter-status")).ToHaveTextAsync("newsletter: on");
        await newsletter.TapAsync();
        await Expect.That(Screen.GetByTestId("newsletter-status")).ToHaveTextAsync("newsletter: off");
    }

    // The state words after the role ("checked", "unchecked") are the checked state on iOS.
    [Test]
    public async Task Checkbox_and_radio_roles_check_uncheck_and_report_their_state()
    {
        await ShowSectionAsync("Toggles");
        var newsletter = Screen.GetByRole("checkbox", "Newsletter");
        await Expect.That(newsletter).Not.ToBeCheckedAsync();
        Assert.That(await newsletter.IsCheckedAsync(), Is.False);

        await newsletter.CheckAsync();
        await Expect.That(newsletter).ToBeCheckedAsync();
        Assert.That(await newsletter.IsCheckedAsync(), Is.True);
        await Expect.That(Screen.GetByTestId("newsletter-status")).ToHaveTextAsync("newsletter: on");
        // Already on: a second check sends nothing and leaves it on.
        await newsletter.CheckAsync();
        await Expect.That(Screen.GetByTestId("newsletter-status")).ToHaveTextAsync("newsletter: on");

        await newsletter.UncheckAsync();
        await Expect.That(newsletter).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByTestId("newsletter-status")).ToHaveTextAsync("newsletter: off");

        var small = Screen.GetByRole("radio", "Small");
        var medium = Screen.GetByRole("radio", "Medium");
        await Expect.That(small).ToBeCheckedAsync();
        await Expect.That(medium).Not.ToBeCheckedAsync();
        await medium.CheckAsync();
        await Expect.That(medium).ToBeCheckedAsync();
        await Expect.That(small).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByTestId("size-status")).ToHaveTextAsync("size: Medium");
    }

    // React Native 0.86 gives the tab role no UIKit trait and, unlike checkbox and radio, spells nothing into the accessibility
    // value on the new architecture, so an iOS tab is an Other carrying only the selected trait. On Android it is a plain View
    // whose role description (`Tab`) agent-device 0.21.14 carries and the engine reads.
    [Test]
    public async Task A_tab_role_answers_GetByRole()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Android), "iOS reports no tab role.");
        await Expect.That(Screen.GetByRole("tab")).ToHaveCountAsync(4);
    }

    // A radio's state is `checked`: React Native spells it into the iOS value. The `selected` trait beside it only reaches the
    // tree through the simulator's accessibility bridge, which a CI Mac does not always provide, so it is not what a radio is
    // read by.
    [Test]
    public async Task A_radio_group_reports_the_checked_option()
    {
        await ShowSectionAsync("Toggles");
        var sizes = Screen.GetByLabel(new Regex("^(Small|Medium|Large)$"));
        await Expect.That(sizes).ToHaveCountAsync(3);
        await Expect.That(Screen.GetByTestId("size-small")).ToBeCheckedAsync();
        await Expect.That(Screen.GetByTestId("size-medium")).Not.ToBeCheckedAsync();

        await Screen.GetByTestId("size-medium").TapAsync();
        await Expect.That(Screen.GetByTestId("size-medium")).ToBeCheckedAsync();
        await Expect.That(Screen.GetByTestId("size-small")).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByTestId("size-status")).ToHaveTextAsync("size: Medium");
    }

    [Test]
    public async Task Buttons_report_disabled_enabled_and_a_state_that_arrives_later()
    {
        await ShowSectionAsync("Toggles");
        var locked = Screen.GetByRole("button", "Locked");
        await Expect.That(locked).ToBeDisabledAsync();
        Assert.That(await locked.IsDisabledAsync(), Is.True);
        Assert.That(await locked.IsEnabledAsync(), Is.False);

        var delayed = Screen.GetByRole("button", "Delayed");
        await Expect.That(delayed).ToBeEnabledAsync();
        Assert.That(await delayed.IsEnabledAsync(), Is.True);
        await Expect.That(Screen.GetByTestId("delayed-status")).ToHaveTextAsync("delayed: ready");
        await delayed.TapAsync();
        await Expect.That(Screen.GetByTestId("delayed-status")).ToHaveTextAsync("delayed: pressed");
    }

    // iOS leaves a `display: none` view out of the accessibility tree rather than marking it hidden, so the ghost is absent
    // (count 0, not attached) and its twin the one match.
    [Test]
    public async Task A_display_none_element_is_absent_rather_than_hidden_its_visible_twin_attached()
    {
        await ShowSectionAsync("Toggles");
        var ghost = Screen.GetByTestId("ghost-text");
        await Expect.That(ghost).ToBeHiddenAsync();
        Assert.That(await ghost.IsHiddenAsync(), Is.True);
        await Expect.That(ghost).Not.ToBeAttachedAsync();
        await Expect.That(ghost).ToHaveCountAsync(0);

        var twin = Screen.GetByTestId("twin-text");
        await Expect.That(twin).ToBeAttachedAsync();
        await Expect.That(twin).ToBeVisibleAsync();
        await Expect
            .That(Screen.GetByText("Now you see me", new TextMatchOptions { Visible = true }))
            .ToHaveTextAsync("Now you see me");
        await Expect.That(Screen.GetByText("Now you see me")).ToHaveCountAsync(1);
        await Expect
            .That(Screen.GetByTestId("ghost-text", new TextMatchOptions { Visible = true }))
            .ToHaveCountAsync(0);
    }

    [Test]
    public async Task A_header_answers_its_accessible_name()
    {
        await Expect.That(Screen.GetByTestId("inventory-header")).ToHaveAccessibleNameAsync("Inventory heading");
        await Expect.That(Screen.GetByTestId("inventory-header")).ToHaveAccessibleNameAsync(new Regex("heading$"));
    }

    [Test]
    public async Task A_long_press_lands_as_one()
    {
        await ShowSectionAsync("Gestures");
        await Screen
            .GetByRole("button", "Hold me")
            .LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(800) });
        await Expect.That(Screen.GetByTestId("gesture-status")).ToHaveTextAsync("gesture: long press");
    }

    // The engine sends a double tap as two presses, since agent-device's own double-tap gesture reaches a Pressable as
    // one press. The app prints how many taps arrived and how far apart, so a pair that missed the window shows what
    // the device delivered. agent-device's iOS runner lands two presses 284 to 285 ms apart, so on iOS the scenario's
    // 300 ms window has no margin: this test runs on Android only, as upstream's does.
    [Test]
    public async Task A_double_tap_lands_inside_the_300_ms_window()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Android), "iOS lands the pair about 285 ms apart.");
        await ShowSectionAsync("Gestures");
        await Screen.GetByRole("button", "Double-tap me").DoubleTapAsync();
        await Expect.That(Screen.GetByTestId("tap-count")).ToContainTextAsync("2 taps");
        await Expect.That(Screen.GetByTestId("gesture-status")).ToHaveTextAsync("gesture: double tap");
    }

    // tap({ count: 3 }) is agent-device's press with count 3: three presses at the double-tap cadence. The scenario
    // counts what arrives; the 300 ms window is left alone, since iOS lands presses about 285 ms apart.
    [Test]
    public async Task Tap_count_3_lands_three_presses()
    {
        await ShowSectionAsync("Gestures");
        await Screen.GetByRole("button", "Double-tap me").TapAsync(new TapOptions { Count = 3 });
        await Expect.That(Screen.GetByTestId("tap-count")).ToContainTextAsync("3 taps");
    }

    // Both are cut from the device's screenshot at its own density, so a still header comes out the same bytes. Right
    // after the scenario opens, its push transition can still move and repaint the header, so each round measures it again.
    [Test]
    public async Task A_clip_cuts_the_screen_as_a_locator_screenshot_cuts_its_match_and_a_full_page_is_refused()
    {
        var header = Screen.GetByTestId("inventory-header");
        await Expect
            .Poll(
                async () =>
                {
                    if (await header.BoundingBoxAsync() is not { } box)
                    {
                        return false;
                    }

                    var clipped = await App.ScreenshotAsync(
                        "header-clip",
                        new AppScreenshotOptions { Clip = new ScreenshotClip(box.X, box.Y, box.Width, box.Height) }
                    );
                    var matched = await header.ScreenshotAsync("header-match");
                    var clippedBytes = await File.ReadAllBytesAsync(clipped);
                    var matchedBytes = await File.ReadAllBytesAsync(matched);
                    return clippedBytes.SequenceEqual(matchedBytes);
                },
                new PollOptions { Timeout = TimeSpan.FromSeconds(15) }
            )
            .ToBeAsync(true);
        var outside = await Assert.ThrowsAsync<TestException>(async () =>
            await App.ScreenshotAsync(new AppScreenshotOptions { Clip = new ScreenshotClip(0, 100_000, 10, 10) })
        );
        Assert.That(outside?.Code, Is.EqualTo("INVALID_ARGUMENT"));

        // A device screen has no page past it to capture.
        var appFullPage = await Assert.ThrowsAsync<TestException>(async () =>
            await App.ScreenshotAsync(new AppScreenshotOptions { FullPage = true })
        );
        Assert.That(appFullPage?.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
        var assertedFullPage = await Assert.ThrowsAsync<TestException>(async () =>
            await Expect
                .That(Screen)
                .ToHaveScreenshotAsync("inventory-page", new ScreenScreenshotOptions { FullPage = true })
        );
        Assert.That(assertedFullPage?.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
    }
}
