// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;
using E2E.NUnit;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.Device;

/// <summary>Upstream's <c>test.describe('permission prompt')</c> of <c>device.e2e.ts</c>: the OS microphone dialog.</summary>
public sealed class PermissionPromptTests : BenchmarkTest
{
    // On the CI Mac the microphone alert makes the iOS runner's main thread overrun its watchdog on `context.alert`, on
    // every run so far, and a wedged runner fails whatever follows; a Mac at a desk passes. In CI both alert tests run on
    // Android only until agent-device's runner takes a system alert on that host.
    private void AssumeAlertPlatform() =>
        Assume.That(
            Environment.GetEnvironmentVariable("CI") != "true" || Platform == MobilePlatform.Android,
            "the iOS runner's main thread overruns its watchdog on a system alert on the CI Mac"
        );

    [SetUp]
    public async Task OpenThePermissionPrompt()
    {
        AssumeAlertPlatform();
        await MobileContext.SetPermissionAsync(DevicePermission.Microphone, PermissionState.Reset);
        await OpenScenarioAsync("Permission Prompt");
    }

    [Test]
    [Category("RealModel")]
    public async Task Allowing_the_system_dialog_enables_the_microphone()
    {
        await Screen.GetByTestId("request-permission").TapAsync();
        await MobileContext.AlertAsync(AlertAction.Accept);
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Microphone enabled");
    }

    // Changing a permission terminates the app on iOS, so the grant made "in settings" is picked up by a fresh visit
    // rather than by Check again.
    [Test]
    [Category("RealModel")]
    public async Task A_denied_prompt_recovers_once_the_permission_is_granted_outside()
    {
        await Screen.GetByTestId("request-permission").TapAsync();
        await MobileContext.AlertAsync(AlertAction.Dismiss);
        await Expect.That(Screen.GetByTestId("denied-banner")).ToBeVisibleAsync();
        await MobileContext.SetPermissionAsync(DevicePermission.Microphone, PermissionState.Grant);
        await MobileContext.OpenAppAsync("dev.e2e.benchmark", new OpenAppOptions { Relaunch = true });
        await OpenScenarioAsync("Permission Prompt");
        await Screen.GetByTestId("request-permission").TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Microphone enabled");
    }
}
