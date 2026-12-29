// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineDevice.EngineDeviceHelpers;

namespace E2E.MobileExperimental.Tests.EngineDevice;

/// <summary>
/// Upstream's <c>describe('unstable_raw')</c> under <c>describe('context device members')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-device.test.ts</c>.
/// </summary>
public sealed class ContextDeviceMembersUnstableRawTests : HarnessTestBase
{
    private readonly RecordedExtensions _extensions = new();

    [Fact]
    public async Task Exposes_the_open_driver_and_the_device_outside_any_step_honouring_a_custom_session_prefix()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17 Pro"] });
        h.Fake.Respond("openSession", () => FakeDriver.DeviceInfoOf(Platform.Ios, id: Udid, name: "iPhone 17 Pro"));
        await h.OpenHandleAsync();
        var device = _extensions.ContextFor(h);
        var raw = device.UnstableRaw;
        Assert.Equal(Platform.Ios, raw.Platform);
        Assert.Equal($"e2e-run_1-{Harness.IosTarget}-0", raw.Session);
        Assert.Equal(Udid, raw.DeviceId);
        Assert.Equal("iPhone 17 Pro", raw.DeviceName);
        Assert.NotNull(raw.Driver);
        Assert.False(_extensions.Steps.ContainsKey("context.unstable_raw"));
        var before = h.Fake.Calls.Count;
        var answer = await raw.Driver.SetAppearance(Appearance.Dark, new DriverCall(1_000, CancellationToken.None));
        Assert.True(answer.Ok);
        AssertSent(h.Fake, before, """[["setAppearance","dark"]]""");

        var named = NewHarness(new HarnessOptions { Session = "host" });
        await named.OpenHandleAsync();
        Assert.Equal($"host-run_1-{Harness.IosTarget}-0", _extensions.ContextFor(named).UnstableRaw.Session);
    }
}
