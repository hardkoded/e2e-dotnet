// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace ElectronTestbed.E2ETests.Fixture;

/// <summary>Upstream's <c>describe('the app not running')</c> of <c>apps/electron-testbed/tests/fixture.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class TheAppNotRunningTests : TestbedTest
{
    [Fact]
    public void Has_no_active_window_to_hand_out()
    {
        var thrown = Assert.ThrowsAny<E2EException>(() => Electron.ActiveWindow());
        Assert.Equal("INVALID_STATE", thrown.Code);
    }
}

#pragma warning restore CS0618
