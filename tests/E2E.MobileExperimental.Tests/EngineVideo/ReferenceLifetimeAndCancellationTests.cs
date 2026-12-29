// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.EngineVideo;

/// <summary>
/// Upstream's <c>describe('reference lifetime and cancellation')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-video.test.ts</c>.
/// </summary>
public sealed class ReferenceLifetimeAndCancellationTests : HarnessTestBase
{
    [Fact]
    public async Task Bounds_located_bindings_while_preserving_current_observation_ids()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var observation = await EngineHelpers.Observed(h, "About");
        var expression = new LocatorExpression
        {
            Kind = "custom",
            Type = "selector",
            CustomValue = "id=ABOUT",
        };
        var oldest = (await h.Handle.Locate!(expression, Harness.Operation()))[0];
        var newest = oldest;
        for (var i = 0; i < 2050; i++)
        {
            newest = (await h.Handle.Locate!(expression, Harness.Operation()))[0];
        }

        var stale = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Perform!(oldest.Ref, new LocatorAction.Tap(), Harness.Operation())
        );
        Assert.Equal("NODE_STALE", stale.Code);
        await h.Handle.Perform!(newest.Ref, new LocatorAction.Tap(), Harness.Operation());
        await h.Handle.Perform!(observation.Ref, new LocatorAction.Tap(), Harness.Operation());
    }

    [Fact]
    public async Task Never_dispatches_a_command_or_action_when_its_signal_is_already_aborted()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var node = await EngineHelpers.Observed(h, "About");
        var before = h.Fake.Calls.Count;
        var aborted = new CancellationToken(canceled: true);
        var home = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Surface.Command("home", (driver, call) => driver.Home(call), Harness.Operation(aborted))
        );
        Assert.Equal("CANCELLED", home.Code);
        var tap = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Perform!(node.Ref, new LocatorAction.Tap(), Harness.Operation(aborted))
        );
        Assert.Equal("CANCELLED", tap.Code);
        Assert.Equal(before, h.Fake.Calls.Count);
    }
}
