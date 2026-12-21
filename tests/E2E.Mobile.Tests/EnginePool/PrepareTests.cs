// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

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
        Assert.Matches(@"^e2e-h[0-9a-f]{6}-p[1-9][0-9]*-boot-[0-9a-f]{8}$", h.Sessions[0]);
        Assert.Equal(Harness.SessionFor("ios", 0), h.Sessions[1]);
        Assert.Equal(
            ["devices.list", "devices.list", "devices.boot", "sessions.close", "devices.boot", "command.prepare"],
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

    private static JsonObject Booted(string id, string? name = null) =>
        new()
        {
            ["platform"] = "ios",
            ["id"] = id,
            ["name"] = name ?? id,
            ["booted"] = true,
        };

    [Fact]
    public async Task Warms_only_the_requested_device_for_a_dedicated_launch_and_excludes_it_from_later_targets()
    {
        var env = new Dictionary<string, string?> { [DevicePool.DeviceVariable] = "iPhone 17" };
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
            Booted("U-17", "iPhone 17"),
            Booted("U-17P", "iPhone 17 Pro")
        ));
        var overrides = new MobileLaunchOptions { Device = "iPhone 17 Pro" };
        var prepared = await h.Engine.PrepareAsync(
            h.PrepareInfo(env: env, overrides: overrides),
            CancellationToken.None
        );
        Assert.Equal(["U-17P"], prepared.ReservedResources);
        var session = await h.Boot("ios", env: Harness.WorkerEnv(prepared), overrides: overrides);
        Assert.Equal(new DeviceSelection(MobilePlatform.Ios, Udid: "U-17P"), session.Surface.Selection);
        var other = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.Engine.PrepareAsync(
                h.PrepareInfo(
                    targetName: "other",
                    env: env,
                    overrides: overrides,
                    reservedResources: prepared.ReservedResources
                ),
                CancellationToken.None
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", other.Code);
        Assert.Equal(2, h.Fake.Methods().Count(method => method == "devices.boot"));
    }

    [Theory]
    [InlineData(true, "closed", "warm")]
    [InlineData(false, "refused", "warm")]
    // A configured name with no booted match boots first to learn its id; that session reports alike.
    [InlineData(false, "refused", "cold")]
    public async Task Uses_the_post_boot_close_when_prepare_was_cancelled(
        bool earlyRefusal,
        string postBoot,
        string start
    )
    {
        var h = Harness.Create(options => options with { Device = start == "warm" ? null : "iPhone 16e" });
        if (start == "warm")
        {
            h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Booted("A")));
        }

        var boot = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int landed = 0;
        h.Fake.RespondAsync(DeviceMethods.DevicesBoot, async (_, _) =>
        {
            var value = await boot.Task.ConfigureAwait(false);
            Volatile.Write(ref landed, 1);
            return value ?? new JsonObject();
        });
        var closedAfterBoot = new List<bool>();
        var gate = new object();
        h.Fake.Respond(DeviceMethods.SessionsClose, _ =>
        {
            var afterBoot = Volatile.Read(ref landed) == 1;
            lock (gate)
            {
                closedAfterBoot.Add(afterBoot);
            }

            if (!afterBoot && earlyRefusal)
            {
                throw new AgentDeviceError("COMMAND_FAILED", "early close refused");
            }

            if (afterBoot && postBoot == "refused")
            {
                throw new AgentDeviceError("COMMAND_FAILED", "late close refused");
            }

            return new JsonObject();
        });
        using var cancel = new CancellationTokenSource();
        var lines = new List<string>();
        var preparing = h.Engine.PrepareAsync(h.PrepareInfo(1, log: lines.Add), cancel.Token);
        await Eventually(() => h.Fake.Methods().Contains(DeviceMethods.DevicesBoot));
        await cancel.CancelAsync();
        await Eventually(() =>
        {
            lock (gate)
            {
                return closedAfterBoot.SequenceEqual([false]);
            }
        });
        boot.SetResult(new JsonObject());
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => preparing);
        Assert.Contains("cancelled", failure.Message, StringComparison.OrdinalIgnoreCase);
        await Eventually(() =>
        {
            lock (gate)
            {
                return closedAfterBoot.Count == 2;
            }
        });
        lock (gate)
        {
            Assert.Equal([false, true], closedAfterBoot);
        }

        Assert.DoesNotContain("a warmed session did not close: early close refused", lines);
        var rollback = lines
            .Where(line => line.StartsWith("cleanup after failed prepare:", StringComparison.Ordinal))
            .ToList();
        var session =
            start == "warm"
                ? Regex.Escape(Harness.SessionFor("ios", 0))
                : $"e2e-{Regex.Escape(SessionNames.Owner)}-boot-[0-9a-f]{{8}}";
        if (postBoot == "refused")
        {
            Assert.Matches($"\"{session}\" \\(late close refused\\)", Assert.Single(rollback));
        }
        else
        {
            Assert.Empty(rollback);
        }
    }

    /// <summary>Waits for what a stalled call does on another thread, bounded so a test that never gets there fails.</summary>
    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition never held");
            await Task.Delay(5);
        }
    }

    [Theory]
    [InlineData("mine")]
    [InlineData(null)]
    public async Task Names_each_session_still_closing_at_the_30_second_rollback_deadline_once_session_prefix(
        string? session
    )
    {
        string Named(int slot) =>
            session is null ? Harness.SessionFor("ios", slot) : "mine" + Harness.SessionFor("ios", slot)[3..];

        // The two slots warmed first never close; the failed one's close goes through.
        var hung = new[] { Named(0), Named(1) };
        var apart = new Dictionary<string, FakeDeviceClient>(StringComparer.Ordinal);
        foreach (var name in hung)
        {
            var client = new FakeDeviceClient();
            client.Respond(DeviceMethods.DevicesBoot, _ => new JsonObject());
            client.Respond(DeviceMethods.CommandPrepare, _ => new JsonObject());
            client.RespondAsync(DeviceMethods.SessionsClose, (_, _) => new TaskCompletionSource<JsonNode?>().Task);
            apart[name] = client;
        }

        var h = Harness.Create(
            options => options with { Session = session },
            clientFor: name => apart.GetValueOrDefault(name)
        );
        h.Clock.ManualTimers = true;
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Booted("A"), Booted("B"), Booted("C")));
        h.Fake.Respond(DeviceMethods.DevicesBoot, args =>
            args?["udid"]?.GetValue<string>() == "C"
                ? throw new AgentDeviceError("COMMAND_FAILED", "simctl boot failed")
                : new JsonObject()
        );
        var pending = string.Join(
            ", ",
            new[] { 0, 1 }.Select(slot => $"\"{Named(slot)}\" (the close did not finish in time)")
        );
        var recovery = session is null
            ? ". Release each held device with `npx agent-device close --session <name>`"
            : "";
        var detail = $"agent-device could not close session {pending}{recovery}";
        var lines = new List<string>();
        var preparing = h.Engine.PrepareAsync(h.PrepareInfo(3, log: lines.Add), CancellationToken.None);
        await Eventually(() =>
            h.Fake.Methods().Contains(DeviceMethods.SessionsClose)
            && apart.Values.All(client => client.Methods().Contains(DeviceMethods.SessionsClose))
        );
        await Task.Delay(100);
        h.Clock.Spend(TimeSpan.FromSeconds(30));
        var failure = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Equal(
            $"simctl boot failed\n{detail}",
            failure.Message[failure.Message.IndexOf("simctl boot failed", StringComparison.Ordinal)..]
        );
        Assert.Equal(
            [$"cleanup after failed prepare: {detail}"],
            lines.Where(line => line.Contains(Named(0), StringComparison.Ordinal))
        );
    }

    [Fact]
    public async Task Leaves_a_failed_warms_hung_close_to_the_30_second_rollback_deadline_and_names_it()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Booted("A")));
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ =>
            throw new AgentDeviceError("COMMAND_FAILED", "simctl boot failed")
        );
        h.Fake.RespondAsync(DeviceMethods.SessionsClose, (_, _) => new TaskCompletionSource<JsonNode?>().Task);
        var preparing = h.Engine.PrepareAsync(h.PrepareInfo(), CancellationToken.None);
        await Eventually(() => h.Fake.Methods().Contains(DeviceMethods.SessionsClose));
        await Task.Delay(100);
        h.Clock.Spend(TimeSpan.FromMilliseconds(29_000));
        Assert.False(preparing.IsCompleted);
        h.Clock.Spend(TimeSpan.FromMilliseconds(1_000));
        var failure = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Contains(
            $"simctl boot failed\nagent-device could not close session \"{Harness.SessionFor("ios", 0)}\" (the close did not finish in time)",
            failure.Message,
            StringComparison.Ordinal
        );
    }
}
