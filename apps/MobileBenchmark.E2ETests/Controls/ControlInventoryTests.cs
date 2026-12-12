// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Mobile;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.Controls;

/// <summary>
/// Upstream's <c>test.describe('control inventory')</c> of <c>controls.e2e.ts</c>, the Fields section's name field and focus fields and the
/// Gestures section: the app is a MAUI app with those sections so far.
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
