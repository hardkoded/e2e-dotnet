// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Controls;

/// <summary>Upstream's <c>describe('the app not running')</c> of <c>apps/electron-testbed/tests/controls.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class TheAppNotRunningTests : TestbedTest
{
    [Fact]
    public async Task A_locator_says_the_app_is_not_open_rather_than_waiting_out_its_timeout()
    {
        var started = Stopwatch.StartNew();
        var failure = await RefusedAsync(() =>
            Screen.GetByRole("button", "Sign in").TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(5) })
        );
        Assert.Equal("APP_NOT_OPEN", failure.Code);
        Assert.True(started.ElapsedMilliseconds < 2000);
    }
}
