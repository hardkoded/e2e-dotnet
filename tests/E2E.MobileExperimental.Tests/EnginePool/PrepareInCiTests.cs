// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EnginePool.EnginePoolHelpers;

namespace E2E.MobileExperimental.Tests.EnginePool;

/// <summary>Upstream's nested <c>describe('in CI')</c> of <c>engine-pool.test.ts</c>, under <c>describe('prepare')</c>.</summary>
[Collection("EnginePool")]
public sealed class PrepareInCiTests : HarnessTestBase
{
    private Harness InCi()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Ios });
        h.Fake.List(E17, P17);
        return h;
    }

    [Fact]
    public async Task Fails_with_INVALID_CONFIG_when_more_free_booted_devices_match_than_slots()
    {
        using var env = new PoolEnvironment();
        env.Ci("true");
        var h = InCi();
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => h.PrepareAsync());
        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Equal(
            "2 free booted ios device(s) match, but this run only needs 1 worker slot(s) (iPhone 17e (U-17E), iPhone 17 Pro (U-17P)); in CI, set `device` on the target or pass `--device` (`E2E_DEVICE`) to choose one (fewer runnable work units reduce slots below `workers`)",
            refused.Message
        );
        Assert.DoesNotContain("bootDevice", h.Fake.Methods());
    }

    [Fact]
    public async Task Takes_the_one_that_is_free_reserved_for_this_run_or_named_and_all_when_every_slot_needs_one()
    {
        using var env = new PoolEnvironment();
        env.Ci("true");
        var oneFree = InCi();
        oneFree.Fake.HoldElsewhere("U-17E");
        Assert.Equal(["U-17P"], Driven((await oneFree.PrepareAsync()).Resources));
        Assert.Equal(["U-17E", "U-17P"], Driven((await InCi().PrepareAsync(demand: 2)).Resources));
        Assert.Equal(["U-17P"], Driven((await InCi().PrepareAsync(reservedResources: ["U-17E"])).Resources));
        var reserved = InCi();
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            reserved.PrepareAsync(reservedResources: ["U-17E", "U-17P"])
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.DoesNotContain("bootDevice", reserved.Fake.Methods());
        env.Device("iPhone 17 Pro");
        Assert.Equal(["U-17P"], Driven((await InCi().PrepareAsync()).Resources));
    }
}
