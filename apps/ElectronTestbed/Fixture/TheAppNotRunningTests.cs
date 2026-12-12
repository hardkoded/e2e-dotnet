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
    public async Task Has_no_active_window_to_hand_out()
    {
        var thrown = await Assert.ThrowsAnyAsync<E2EException>(ActiveScreenAsync);
        Assert.Equal("INVALID_STATE", thrown.Code);
    }
}
