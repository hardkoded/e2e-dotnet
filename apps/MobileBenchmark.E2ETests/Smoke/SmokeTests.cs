// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.Smoke;

/// <summary>Ported from upstream's <c>apps/mobile-benchmark/tests/smoke.e2e.ts</c>: its one test is outside any <c>describe</c>.</summary>
public sealed class SmokeTests : BenchmarkTest
{
    // The home list is the app's first screen; each row's test id is the scenario name and its label joins
    // the name and the description. The two home checks ride in OpenScenarioAsync's launch, as upstream's
    // b161d6d has them, so the app opens once for the checks and the tap: MobileAppTest already launched it
    // fresh before the test, which is upstream's app.open(), and a second open here would relaunch it.
    // This app has no Modal Flow row yet (#2285), so Control Inventory stands in for the second row, and
    // its Login Form button is submit-button, not upstream's login-button.
    [Test]
    [Category("smoke")]
    public async Task Home_lists_the_scenarios_and_opens_one()
    {
        await OpenScenarioAsync("Login Form", async () =>
        {
            await Expect.That(Screen.GetByTestId("Login Form")).ToBeVisibleAsync();
            await Expect.That(Screen.GetByTestId("Control Inventory")).ToBeVisibleAsync();
        });
        await Expect.That(Screen.GetByTestId("submit-button")).ToBeVisibleAsync();

        await MobileContext.BackAsync();
        await Expect.That(Screen.GetByTestId("Login Form")).ToBeVisibleAsync();
    }
}
