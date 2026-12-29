// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EnginePool.EnginePoolHelpers;

namespace E2E.MobileExperimental.Tests.EnginePool;

/// <summary>Upstream's <c>describe('a device another session holds')</c> of <c>engine-pool.test.ts</c>.</summary>
[Collection("EnginePool")]
public sealed class ADeviceAnotherSessionHoldsTests : HarnessTestBase
{
    [Fact]
    public async Task Is_passed_over_for_the_next_free_one_and_the_run_gets_fewer_workers_when_there_is_none()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["A", "B", "C"] });
        h.Fake.List("A", "B", "C");
        h.Fake.HoldElsewhere("B");
        var notices = new Notices();
        var first = await h.PrepareAsync(demand: 2, onEvent: notices.OnEvent);
        Assert.Equal(["A", "C"], Driven(first.Resources));
        await first.Dispose!(Harness.Cleanup());
        Assert.Contains("another session drives B; trying the next free device", notices.Lines);
        Assert.Equal(["A", "C"], Driven((await h.PrepareAsync(demand: 3)).Resources));
    }

    [Fact]
    public async Task Fails_prepare_with_its_refusal_when_no_other_device_is_left()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness();
        h.Fake.List("A", "B");
        h.Fake.HoldElsewhere("A", "B");
        var refused = await Assert.ThrowsAsync<EngineException>(() => h.PrepareAsync());
        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.False(refused.Retryable);
        Assert.Matches(
            @"another session drives the device B; no other ios device in the pool is free: boot another one, end the run or session that holds it, or name a free one",
            refused.Message
        );
        var named = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.PrepareAsync(overrides: new MobileLaunchOptions { Device = "A" })
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", named.Code);
        Assert.Contains("another session drives the device A", named.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Is_left_to_the_run_that_got_it_first_and_the_other_run_takes_the_next_free_one()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["A", "B"] });
        h.Fake.List("A", "B");
        var first = h.PrepareAsync();
        var second = h.PrepareAsync();
        var results = await Task.WhenAll(first, second);
        var owned = results.Select(result => Driven(result.Resources)).ToArray();
        Assert.All(owned, devices => Assert.Single(devices));
        Assert.Equal(["A", "B"], owned.SelectMany(devices => devices).Order(StringComparer.Ordinal));
        var ownerA = results[owned[0][0] == "A" ? 0 : 1];
        var ownerB = results[owned[0][0] == "A" ? 1 : 0];
        await ownerA.Dispose!(Harness.Cleanup());
        Assert.Equal(["A"], Driven((await h.PrepareAsync()).Resources));
        await ownerB.Dispose!(Harness.Cleanup());
    }

    [Fact]
    public async Task Is_passed_over_by_a_second_context_which_says_so_on_its_own_handle()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["A", "B", "C"] });
        h.Fake.List("A", "B", "C");
        h.Fake.HoldElsewhere("B");
        var notices = new Notices();
        await h.StartAsync(new MobileResource(new SlotBinding("A", "A"), "e2e-run-1-0"), onEvent: notices.OnEvent);
        await h.OpenAsync();
        var second = await h.OpenAsync();
        const string message = "another session drives B; trying the next free device";
        Assert.Contains(h.Events, item => item is EngineEvent.Notice { Message: message });
        Assert.DoesNotContain(message, notices.Lines);
        var surface = E2E.MobileExperimental.Handle.SurfaceOf(second);
        Assert.NotNull(surface);
        Assert.Equal("C", surface.BoundDevice.DeviceId);
        Assert.Matches(@"\Ae2e-run-1-0-ctx-[0-9a-f]{8}\z", surface.BoundDevice.Session);
        await second.Dispose!(Harness.Cleanup());
    }
}
