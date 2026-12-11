// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Mobile.Tests.EnginePool;

/// <summary>Upstream's <c>describe('prepare')</c> of <c>engine-pool.test.ts</c>: the device pool behind prepare over a scripted client.</summary>
public sealed class PrepareTests
{
    [Fact]
    public async Task Partial_Boots_a_configured_name_the_inventory_lists_no_booted_device_for_once_to_learn_its_id()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        h.Fake.Respond(DeviceMethods.DevicesBoot, args =>
            args?["device"]?.GetValue<string>() == "iPhone 16e"
                ? new JsonObject { ["id"] = "U-16E", ["device"] = "iPhone 16e" }
                : new JsonObject()
        );
        var lines = new List<string>();
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(log: lines.Add), CancellationToken.None);
        Assert.Equal("""[{"deviceId":"U-16E"}]""", result.Env[Harness.PoolVariableIn(result.Env, "IOS")]);
        Assert.Equal(4, h.Sessions.Count);
        Assert.Equal(["e2e-ios-0", "e2e-ios-0"], h.Sessions.Take(2));
        Assert.Matches($"^e2e-{DevicePool.Owner}-boot-[0-9a-f]{{8}}\\z", h.Sessions[2]);
        Assert.Equal("e2e-ios-0", h.Sessions[3]);
        Assert.Equal(
            [
                "devices.list",
                "devices.list",
                "devices.boot",
                "sessions.close",
                "devices.boot",
                "command.prepare",
                "apps.open",
            ],
            h.Fake.Methods()
        );
        var boots = h.Fake.Calls.Where(call => call.Method == "devices.boot").ToList();
        JsonAssert.Args("""{"platform":"ios","device":"iPhone 16e"}""", boots[0].Args);
        JsonAssert.Args("""{"platform":"ios","udid":"U-16E"}""", boots[1].Args);
        Assert.Equal("booting iPhone 16e to learn its id", lines[0]);

        // A daemon that names no id leaves the device as configured.
        var unnamed = Harness.Create(options => options with { Device = "iPhone 16e" });
        var left = await unnamed.Engine.PrepareAsync(unnamed.PrepareInfo(), CancellationToken.None);
        Assert.Equal("""[{"device":"iPhone 16e"}]""", left.Env[Harness.PoolVariableIn(left.Env, "IOS")]);
    }
}
