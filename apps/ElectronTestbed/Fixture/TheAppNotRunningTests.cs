// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Fixture;

/// <summary>Upstream's <c>describe('the app not running')</c> of <c>apps/electron-testbed/tests/fixture.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class TheAppNotRunningTests : TestbedTest
{
    [Fact]
    public async Task Refuses_screen_reads_before_app_open()
    {
        var url = await RefusedAsync(() => Screen.Members<ElectronScreenMembers>().UrlAsync());
        Assert.Equal("APP_NOT_OPEN", url.Code);
        Assert.Contains("the app is not running: open it with app.open()", url.Message, StringComparison.Ordinal);
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await RefusedAsync(() => Screen.NavigateAsync("/orders"))).Code);
    }
}
