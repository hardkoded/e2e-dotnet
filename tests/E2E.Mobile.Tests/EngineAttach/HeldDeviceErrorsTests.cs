// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using static E2E.Mobile.Tests.EngineAttach.AttachFixture;

namespace E2E.Mobile.Tests.EngineAttach;

/// <summary>Upstream's <c>describe('held-device errors')</c> of <c>engine-attach.test.ts</c>.</summary>
public sealed class HeldDeviceErrorsTests
{
    private const string Attach = "`AGENT_DEVICE_SESSION=<name>`";

    private static JsonObject Held(string session) =>
        new()
        {
            ["platform"] = "ios",
            ["id"] = "A",
            ["name"] = "iPhone 17",
            ["booted"] = true,
            ["claimedBy"] = new JsonObject { ["session"] = session },
        };

    [Fact]
    public async Task Point_at_attaching_when_a_session_a_user_opened_holds_every_booted_device_and_not_when_an_e2e_run_does()
    {
        var user = Harness.Create();
        user.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Held("mine")));
        var held = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(user));
        Assert.Equal(
            $"every booted ios device is held by another agent-device session (iPhone 17 (A) by session \"mine\"); boot another one, close a holding session, name the device in the target's `device` option, or run inside a holding session with {Attach}",
            held.Message
        );

        var run = Harness.Create();
        run.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Held(Harness.SessionFor("ios", 0, "run_9"))));
        var refusal = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(run));
        Assert.Matches(
            new Regex("close a holding session, or name the device in the target's `device` option$"),
            refusal.Message
        );
        Assert.DoesNotContain("AGENT_DEVICE_SESSION", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Point_at_attaching_when_a_session_a_user_opened_refuses_the_one_device_left_and_not_when_an_e2e_run_does()
    {
        static Harness Refusing(string session)
        {
            var h = Harness.Create(options => options with { Device = null });
            h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
                new JsonObject
                {
                    ["platform"] = "ios",
                    ["id"] = "A",
                    ["name"] = "A",
                    ["booted"] = true,
                }
            ));
            h.Fake.Respond(DeviceMethods.CommandPrepare, _ => throw new AgentDeviceError(
                    "DEVICE_IN_USE",
                    $"Device is already in use by session \"{session}\".",
                    new Dictionary<string, object?>
                    {
                        ["session"] = session,
                        ["deviceId"] = "A",
                        ["dispatched"] = "no",
                    }
                ));
            return h;
        }

        static Task<MobilePrepareResult> Prepare(Harness h) =>
            h.Engine.PrepareAsync(
                h.PrepareInfo(env: new Dictionary<string, string?> { ["E2E_DEVICE"] = "A" }),
                CancellationToken.None
            );

        var user = await Assert.ThrowsAsync<EngineException>(() => Prepare(Refusing("mine")));
        Assert.Contains($"name a free device, or run inside a holding session with {Attach}", user.Message);
        var own = await Assert.ThrowsAsync<EngineException>(() =>
            Prepare(Refusing(Harness.SessionFor("ios", 0, "run_9")))
        );
        Assert.Matches(new Regex("boot another one, or name a free device$"), own.Message);
    }

    [Fact]
    public async Task Point_at_attaching_when_a_worker_without_provision_finds_no_free_device()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Held("mine")));
        var failure = await Assert.ThrowsAnyAsync<EngineException>(() => StartUnpreparedAsync(h));
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains(Attach, failure.Message, StringComparison.Ordinal);
    }
}
