// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using E2E.Mobile;
using E2E.NUnit;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.Device;

/// <summary>
/// The tests of upstream's <c>device.e2e.ts</c> that sit outside a <c>describe</c> and drive the Sequential Onboarding
/// scenario: the keyboard that covers Continue, and the <c>Device</c> calls around it.
/// </summary>
public sealed class DeviceTests : BenchmarkTest
{
    // `permissions: 'all'` grants the microphone before the launch, so the request resolves without a system dialog: a
    // dialog left up would keep the scenario on its prompt and fail the check.
    [Test]
    [Category("RealModel")]
    public async Task Permissions_all_grants_the_microphone_without_a_system_dialog()
    {
        // The iOS run of this test fails: the Permission Prompt scenario shows a
        // system dialog instead of the request-permission row.
        Assume.That(
            Platform,
            Is.Not.EqualTo(MobilePlatform.Ios),
            "the iOS run shows a system dialog instead of the request-permission row"
        );
        await MobileContext.SetPermissionAsync(DevicePermission.Microphone, PermissionState.Reset);
        await App.OpenAsync(
            new MobileAppOpenOptions
            {
                App = "dev.e2e.benchmark",
                Restart = true,
                AllPermissions = true,
            }
        );
        await OpenScenarioAsync("Permission Prompt");
        await Screen.GetByTestId("request-permission").TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Microphone enabled");
    }

    // Every step auto-focuses its field and keeps the keyboard up on Return, so the keyboard covers Continue from the
    // start and DismissKeyboardAsync is the way past it: Android hides the keyboard directly, iOS takes a short drag,
    // which the wizard's scroll view turns into a dismissal. The success screen echoes the values, so a stray key press
    // fails it.
    [Test]
    public async Task Sequential_onboarding_echoes_the_exact_values()
    {
        // The iOS run of this test fails: the keyboard has no dismiss key in the
        // Sequential Onboarding scenario and no drag start above it, so
        // DismissKeyboardAsync fails with UNSUPPORTED_CAPABILITY.
        Assume.That(
            Platform,
            Is.Not.EqualTo(MobilePlatform.Ios),
            "the iOS run cannot dismiss the Sequential Onboarding keyboard (the keyboard has no dismiss key)"
        );
        await OpenScenarioAsync("Sequential Onboarding");
        await Screen.GetByTestId("email-input").FillAsync("jane@example.com");
        await Screen.Keyboard.DismissAsync();
        await Screen.GetByTestId("continue-button").TapAsync();

        await Screen.GetByTestId("first-name-input").FillAsync("Jane");
        await Screen.Keyboard.DismissAsync();
        await Screen.GetByTestId("last-name-input").FillAsync("Merchant");
        await Screen.Keyboard.DismissAsync();
        await Screen.GetByTestId("continue-button").TapAsync();

        await Screen.GetByTestId("phone-input").FillAsync("0612435678");
        await Screen.Keyboard.DismissAsync();
        await Screen.GetByTestId("continue-button").TapAsync();

        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Onboarding complete");
        await Expect.That(Screen.GetByTestId("echo-email")).ToHaveTextAsync("jane@example.com");
        await Expect.That(Screen.GetByTestId("echo-name")).ToHaveTextAsync("Jane Merchant");
        await Expect.That(Screen.GetByTestId("echo-phone")).ToHaveTextAsync("0612435678");
    }

    // The Android emulator in CI draws no soft keyboard, even for a tapped field, so the keyboard reads run where one
    // comes up. The email field autofocuses, and the keyboard slides in and out, so both reads poll.
    [Test]
    public async Task IsKeyboardShown_follows_the_keyboard_up_and_through_a_dismissal()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "the Android emulator in CI draws no soft keyboard");
        await OpenScenarioAsync("Sequential Onboarding");
        await Screen.GetByTestId("email-input").FillAsync("jane@example.com");
        await Expect.Poll(() => ((MobileKeyboard)Screen.Keyboard).IsShownAsync()).ToBeAsync(true);
        // Dismissing an iOS keyboard whose screen has no free drag point waits for e2e-inc/e2e#3352 (#4001).
        Assume.That(false, "iOS keyboard dismissal waits for e2e-inc/e2e#3352 (#4001)");
        await Screen.Keyboard.DismissAsync();
        await Expect.Poll(() => ((MobileKeyboard)Screen.Keyboard).IsShownAsync()).ToBeAsync(false);
    }

    // With the keyboard up, Continue sits in the keyboard's band, so it reads as hidden, and a tap on it is refused before
    // anything is sent: an action failure, and no key is pressed in its place, so the email stays as typed. Once the
    // keyboard is gone the same button reads and taps.
    // iOS only, for the same reason as the test above.
    [Test]
    public async Task A_control_under_the_keyboard_reads_hidden_and_refuses_a_tap_until_the_keyboard_is_dismissed()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "the Android emulator in CI draws no soft keyboard");
        await OpenScenarioAsync("Sequential Onboarding");
        await Screen.GetByTestId("email-input").FillAsync("jane@example.com");
        var continueButton = Screen.GetByTestId("continue-button");
        await Expect.That(continueButton).ToBeHiddenAsync();
        var error = await Assert.ThrowsAsync<TestException>(async () => await continueButton.TapAsync());
        Assert.That(error?.Code, Is.EqualTo("ACTION_FAILED"));
        Assert.That(error?.Message, Does.Contain("keyboard"));
        await Expect.That(Screen.GetByTestId("email-input")).ToHaveValueAsync("jane@example.com");
        await Expect.That(Screen.GetByTestId("onboarding-step-email")).ToBeVisibleAsync();

        // Dismissing the keyboard after the refusal waits for e2e-inc/e2e#3352 (#4001).
        Assume.That(false, "iOS keyboard dismissal waits for e2e-inc/e2e#3352 (#4001)");
        await Screen.Keyboard.DismissAsync();
        await Expect.That(continueButton).ToBeVisibleAsync();
        await continueButton.TapAsync();
        await Expect.That(Screen.GetByTestId("first-name-input")).ToBeVisibleAsync();
    }

    // lock and unlock each return only once the device reports the new state, so passing both is the round trip, and the
    // screen read afterwards shows the app reads again. A lock that fails after it took effect still gets an unlock, so
    // the tests after this one do not start locked; the test then fails with the lock's error, and the unlock's own error
    // stays on its step. isLocked reads each state without changing it. Android only: CI's iPhone 17 Pro simulator has
    // an always-on display, where the unlock can leave the display off, and on its iOS 26.5 runtime every later fill on
    // that simulator then fails its read-back.
    [Test]
    public async Task A_lock_and_an_unlock_both_complete_isLocked_reads_each_state_and_the_app_stays_readable()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Android), "the iOS simulator's always-on display");
        await OpenScenarioAsync("Sequential Onboarding");
        Assert.False(await MobileContext.IsLockedAsync());
        try
        {
            await MobileContext.LockAsync();
            Assert.True(await MobileContext.IsLockedAsync());
        }
        catch (Exception error)
        {
            // The lock may have taken effect, so the device still gets its unlock; the lock's error is the one reported.
            await MobileContext.UnlockAsync().ContinueWith(_ => { }, TaskScheduler.Default);
            ExceptionDispatchInfo.Capture(error).Throw();
        }

        await MobileContext.UnlockAsync();
        Assert.False(await MobileContext.IsLockedAsync());
        await Expect.That(Screen.GetByTestId("email-input")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Onboarding_rejects_a_malformed_email_before_advancing()
    {
        // The iOS run of this test fails: dismissing the Sequential Onboarding keyboard waits for
        // e2e-inc/e2e#3352 (#4001).
        Assume.That(
            Platform,
            Is.Not.EqualTo(MobilePlatform.Ios),
            "iOS keyboard dismissal waits for e2e-inc/e2e#3352 (#4001)"
        );
        await OpenScenarioAsync("Sequential Onboarding");
        await Screen.GetByTestId("email-input").FillAsync("jane");
        await Screen.Keyboard.DismissAsync();
        await Screen.GetByTestId("continue-button").TapAsync();
        await Expect.That(Screen.GetByTestId("step-error")).ToHaveTextAsync("Enter a valid email address");
        await Expect.That(Screen.GetByTestId("onboarding-step-email")).ToBeVisibleAsync();
    }
}
