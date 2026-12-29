// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineObservation.EngineObservationHelpers;
using CoreRect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EngineObservation;

/// <summary>Upstream's <c>describe('location')</c> of <c>engine-observation.test.ts</c>.</summary>
public sealed class LocationTests : HarnessTestBase
{
    [Fact]
    public async Task Locates_against_a_fresh_snapshot_and_keeps_observation_ids_valid()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var about = await EngineHelpers.Observed(h, "About");
        var located = await LocateNodes(h, RoleQuery("button"));
        var back = located[0];
        Assert.Equal("Back", back.Name);
        await Perform(h, back.Ref, new LocatorAction.Tap());
        await Perform(h, about.Ref, new LocatorAction.Tap());
        Assert.Equal(["Back", "About"], Tapped(h));
    }

    [Fact]
    public async Task Answers_whether_a_located_node_is_on_the_screen_and_refuses_for_one_with_no_bounds()
    {
        var h = NewHarness();
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Nodes =
                [
                    .. ScreenHelpers.SettingsNodes,
                    new Node("button")
                    {
                        Depth = 1,
                        Label = "Unplaced",
                        Rect = Nowhere,
                    },
                    new Node("button")
                    {
                        Depth = 1,
                        Label = "Lower",
                        Rect = new CoreRect(10, 600, 100, 40),
                    },
                ] });
        await h.OpenHandleAsync();

        async Task<ViewportIntersection> Measure(string label)
        {
            var located = await LocateNodes(h, TextQuery(label));
            var node = located[0];
            var issued = h.Fake.Calls.Count;
            try
            {
                return await h.Handle.MeasureViewportIntersection!(node.Ref, Harness.Operation());
            }
            finally
            {
                Assert.Equal(issued, h.Fake.Calls.Count);
            }
        }

        Assert.Equal(new ViewportIntersection(true), await Measure("About"));
        Assert.Equal(new ViewportIntersection(true), await Measure("Lower"));
        Assert.Equal(new ViewportIntersection(true), await Measure("Password"));
        Assert.Equal(new ViewportIntersection(false), await Measure("Hidden"));
        var unplaced = await Assert.ThrowsAsync<EngineException>(() => Measure("Unplaced"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", unplaced.Code);
    }

    [Fact]
    public async Task Reports_a_located_field_empty_while_its_hint_shows_and_a_container_by_the_text_below_it()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        await h.OpenHandleAsync();
        h.Fake.Respond("snapshot", () => ScreenHelpers.AndroidIdSnapshot);
        var name = (await LocateNodes(h, EngineHelpers.TestIdQuery("name")))[0];
        var form = (await LocateNodes(h, EngineHelpers.TestIdQuery("form")))[0];
        Assert.Equal(true, name.States?.Empty);
        Assert.Equal(false, form.States?.Empty);
    }
}
