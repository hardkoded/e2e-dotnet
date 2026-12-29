// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineObservation.EngineObservationHelpers;

namespace E2E.MobileExperimental.Tests.EngineObservation;

/// <summary>Upstream's <c>describe('the trace')</c> of <c>engine-observation.test.ts</c>.</summary>
public sealed class TheTraceTests : HarnessTestBase
{
    [Fact]
    public async Task Emits_a_snapshot_event_on_locate_only_when_traced_with_no_extra_snapshot_and_reports_device_info()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 16"] });
        h.Fake.Respond("openSession", () =>
            FakeDriver.DeviceInfoOf(Platform.Ios, id: FakeDriver.IPhoneId, name: "iPhone 16")
        );
        await h.StartAsync();
        await h.OpenAsync(traced: true);
        await h.Handle.OpenApp!(null, Harness.Operation());
        var info = await h.Handle.Info!(Harness.Operation());
        Assert.Equal(2, info.Count);
        Assert.Equal("ios", info["platform"]);
        Assert.Equal("iPhone 16", info["device"]);

        List<EngineSnapshot> Screens() => [.. h.Events.OfType<EngineEvent.Snapshot>().Select(item => item.Screen)];

        await Observe(h);
        var snapshots = h.Fake.Calls.Count(call => call.Method == "snapshot");
        await LocateNodes(h, RoleQuery("button"));
        Assert.Equal(snapshots + 1, h.Fake.Calls.Count(call => call.Method == "snapshot"));
        Assert.Single(Screens());
        var screen = Screens()[0];
        Assert.Equal("button", EngineHelpers.Named(screen.Root, "Back").Role);
        Assert.Equal("app / General", screen.Location);

        var untraced = NewHarness();
        await untraced.OpenHandleAsync();
        await LocateNodes(untraced, RoleQuery("button"));
        Assert.Empty(untraced.Events);
    }
}
