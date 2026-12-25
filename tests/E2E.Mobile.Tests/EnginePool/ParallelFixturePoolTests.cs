// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.EnginePool;

/// <summary>
/// .NET-only (upstream's runner owns workers and slots): parallel <c>MobileAppTest</c> engines lease distinct devices from a
/// configured pool, wait while every device is in use, and give the device back when the attempt ends.
/// </summary>
public sealed class ParallelFixturePoolTests
{
    private static JsonArray Inventory() =>
        [
            new JsonObject
            {
                ["platform"] = "ios",
                ["id"] = "U-17",
                ["name"] = "iPhone 17",
                ["booted"] = true,
            },
            new JsonObject
            {
                ["platform"] = "ios",
                ["id"] = "U-17P",
                ["name"] = "iPhone 17 Pro",
                ["booted"] = true,
            },
        ];

    private static Harness Pooled(string[] pool, MobileDevicePoolCoordinator coordinator)
    {
        var harness = Harness.Create(options => options with { Devices = pool });
        harness.Engine.Runtime.DevicePoolCoordinator = coordinator;
        harness.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory());
        harness.Fake.Respond(DeviceMethods.DevicesBoot, args =>
        {
            var id = args?["udid"]?.GetValue<string>() ?? args?["device"]?.GetValue<string>() ?? "";
            var second = id == "iPhone 17 Pro" || id == "U-17P";
            return new JsonObject
            {
                ["id"] = second ? "U-17P" : "U-17",
                ["device"] = second ? "iPhone 17 Pro" : "iPhone 17",
            };
        });
        return harness;
    }

    private static string DeviceOf(MobilePrepareResult prepared) =>
        prepared.Env[Harness.PoolVariableIn(prepared.Env, "IOS")];

    [Fact]
    public async Task Parallel_engines_lease_distinct_devices_and_sessions_from_the_configured_pool()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17", "iPhone 17 Pro"];
        var first = Pooled(pool, coordinator);
        var second = Pooled(pool, coordinator);

        var firstPrepared = await first.Engine.PrepareAsync(first.PrepareInfo(1), CancellationToken.None);
        var secondPrepared = await second.Engine.PrepareAsync(second.PrepareInfo(1), CancellationToken.None);

        Assert.Equal("""[{"deviceId":"U-17"}]""", DeviceOf(firstPrepared));
        Assert.Equal("""[{"deviceId":"U-17P"}]""", DeviceOf(secondPrepared));

        var firstSession = await first.Boot("ios", 0, Harness.WorkerEnv(firstPrepared));
        var secondSession = await second.Boot("ios", 0, Harness.WorkerEnv(secondPrepared));
        Assert.Equal("U-17", firstSession.BoundDevice.DeviceId);
        Assert.Equal("U-17P", secondSession.BoundDevice.DeviceId);
        Assert.Empty(first.Sessions.Intersect(second.Sessions));
        Assert.All(first.Sessions.Concat(second.Sessions), session =>
            Assert.Matches(@"-run_1\.[0-9]+-t[0-9a-f]{8}-0$", session)
        );
        await firstSession.DisposeAsync();
        await secondSession.DisposeAsync();
    }

    [Fact]
    public async Task Waits_while_every_device_of_the_pool_is_leased_and_leaves_a_cancelled_wait_free()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17", "iPhone 17 Pro"];
        using var first = await coordinator.AcquireAsync(pool, CancellationToken.None);
        using var second = await coordinator.AcquireAsync(pool, CancellationToken.None);
        Assert.Equal("iPhone 17", first.Device);
        Assert.Equal("iPhone 17 Pro", second.Device);

        using var cancelled = new CancellationTokenSource();
        var waiting = coordinator.AcquireAsync(pool, cancelled.Token);
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);

        first.Dispose();
        using var next = await coordinator.AcquireAsync(pool, CancellationToken.None);
        Assert.Equal("iPhone 17", next.Device);

        second.Dispose();
        using var other = await coordinator.AcquireAsync(pool, CancellationToken.None);
        Assert.Equal("iPhone 17 Pro", other.Device);
    }

    [Fact]
    public async Task Closing_an_attempt_releases_its_leased_device_for_the_next_fixture()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17"];
        var first = Pooled(pool, coordinator);
        var firstPrepared = await first.Engine.PrepareAsync(first.PrepareInfo(1), CancellationToken.None);
        var firstSession = await first.Boot("ios", 0, Harness.WorkerEnv(firstPrepared));

        var waiting = coordinator.AcquireAsync(pool, CancellationToken.None);
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);

        await firstSession.DisposeAsync();
        // The worker of a lease-less local device is kept at the attempt end, so the device is free only once the engine is disposed.
        await first.Engine.DisposeAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        using var lease = await waiting.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("iPhone 17", lease.Device);
    }

    [Fact]
    public async Task A_failed_prepare_gives_its_leased_device_back()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17"];
        var failing = Pooled(pool, coordinator);
        failing.Fake.Respond(DeviceMethods.DevicesBoot, _ =>
            throw new AgentDeviceError("COMMAND_FAILED", "simctl boot failed")
        );
        await Assert.ThrowsAnyAsync<Exception>(() =>
            failing.Engine.PrepareAsync(failing.PrepareInfo(1), CancellationToken.None)
        );

        var next = Pooled(pool, coordinator);
        var prepared = await next.Engine.PrepareAsync(next.PrepareInfo(1), CancellationToken.None);
        Assert.Equal("""[{"deviceId":"U-17"}]""", DeviceOf(prepared));
    }

    [Fact]
    public async Task Leaves_a_run_environment_device_override_out_of_the_shared_pool()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17", "iPhone 17 Pro"];
        var harness = Pooled(pool, coordinator);
        var env = new Dictionary<string, string?> { [DevicePool.DeviceVariable] = "iPhone 17 Pro" };
        var prepared = await harness.Engine.PrepareAsync(harness.PrepareInfo(1, env: env), CancellationToken.None);
        Assert.Equal("""[{"deviceId":"U-17P"}]""", DeviceOf(prepared));

        using var lease = await coordinator.AcquireAsync(pool, CancellationToken.None);
        Assert.Equal("iPhone 17", lease.Device);
    }

    [Fact]
    public async Task A_pooled_engine_swaps_a_device_another_session_holds_to_the_next_free_pool_entry()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17", "iPhone 17 Pro"];
        var harness = Pooled(pool, coordinator);
        harness.Fake.Respond(DeviceMethods.DevicesBoot, args =>
        {
            var id = args?["udid"]?.GetValue<string>() ?? args?["device"]?.GetValue<string>() ?? "";
            if (id == "U-17")
            {
                throw new AgentDeviceError(
                    "DEVICE_IN_USE",
                    "ios device U-17 is owned by session \"e2e-other\" in workspace \"/w\".",
                    new Dictionary<string, object?>
                    {
                        ["reason"] = "DEVICE_CLAIM_LIVE_OWNER",
                        ["owner"] = new Dictionary<string, object?> { ["session"] = "e2e-other", ["workspace"] = "/w" },
                        ["dispatched"] = "no",
                    }
                );
            }

            return new JsonObject { ["id"] = "U-17P", ["device"] = "iPhone 17 Pro" };
        });
        var lines = new List<string>();
        var prepared = await harness.Engine.PrepareAsync(
            harness.PrepareInfo(1, log: lines.Add),
            CancellationToken.None
        );

        Assert.Equal("""[{"deviceId":"U-17P"}]""", DeviceOf(prepared));
        Assert.Contains("U-17 is held by agent-device session \"e2e-other\"; trying the next free device", lines);
        Assert.Contains("slot 0 drives iPhone 17 Pro instead", lines);

        // The old entry is free again, and the swapped entry is the one the coordinator holds.
        using var old = await coordinator
            .AcquireAsync(["iPhone 17"], CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("iPhone 17", old.Device);
        var held = coordinator.AcquireAsync(["iPhone 17 Pro"], CancellationToken.None);
        await Task.Delay(100);
        Assert.False(held.IsCompleted);

        harness.Engine.Runtime.ReleaseDeviceLease();
        using var next = await held.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("iPhone 17 Pro", next.Device);
    }

    [Fact]
    public async Task A_start_refused_before_a_session_gives_the_leased_device_back()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17"];
        var failing = Pooled(pool, coordinator);
        var prepared = await failing.Engine.PrepareAsync(failing.PrepareInfo(1), CancellationToken.None);

        failing.Fake.Respond(DeviceMethods.DevicesBoot, _ => throw new InvalidOperationException("no simulator"));
        var refused = await Assert.ThrowsAnyAsync<Exception>(() =>
            failing.Boot("ios", env: Harness.WorkerEnv(prepared))
        );
        Assert.Contains("no simulator", refused.Message, StringComparison.Ordinal);
        Assert.Contains(DeviceMethods.SessionsClose, failing.Fake.Methods());

        var next = Pooled(pool, coordinator);
        var nextPrepared = await next
            .Engine.PrepareAsync(next.PrepareInfo(1), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("""[{"deviceId":"U-17"}]""", DeviceOf(nextPrepared));
    }

    [Fact]
    public async Task Replacing_a_lease_wakes_a_fixture_waiting_for_the_returned_entry()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        using var lease = await coordinator.AcquireAsync(["iPhone 17"], CancellationToken.None);
        var waiting = coordinator.AcquireAsync(["iPhone 17"], CancellationToken.None);
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);

        Assert.True(coordinator.TryReplace(lease, "iPhone 17 Pro"));
        using var next = await waiting.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("iPhone 17", next.Device);
    }

    [Fact]
    public async Task A_disposed_lease_cannot_replace_a_new_leases_device()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        var old = await coordinator.AcquireAsync(["iPhone 17"], CancellationToken.None);
        old.Dispose();
        using var current = await coordinator.AcquireAsync(["iPhone 17"], CancellationToken.None);

        Assert.False(coordinator.TryReplace(old, "iPhone 17 Pro"));
        using var cancelled = new CancellationTokenSource();
        var waiting = coordinator.AcquireAsync(["iPhone 17"], cancelled.Token);
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task A_released_pooled_device_is_not_left_reserved_for_the_next_fixture()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17"];
        var engines = new PreparedEngines();
        static PrepareScope Scope() =>
            new()
            {
                RunId = "run-1",
                ProjectRoot = Harness.ProjectRoot,
                Env = new Dictionary<string, string?>(),
                Notice = (_, _, _) => { },
            };

        var first = Pooled(pool, coordinator);
        var firstPrepared = await engines.PrepareAsync(
            first.Engine.Definition.AsDefinition(),
            "ios",
            1,
            Scope(),
            null,
            CancellationToken.None,
            shared: true
        );
        Assert.NotNull(firstPrepared);
        var firstEnv = ((MobileWorkerData)firstPrepared.Workers![0]).Env;
        var firstSession = await first.Boot(
            "ios",
            0,
            firstEnv.ToDictionary(pair => pair.Key, pair => (string?)pair.Value)
        );
        await firstSession.DisposeAsync();
        // The worker of a lease-less local device is kept at the attempt end, so the device is free only once the engine is disposed.
        await first.Engine.DisposeAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        var second = Pooled(pool, coordinator);
        var secondPrepared = await engines
            .PrepareAsync(
                second.Engine.Definition.AsDefinition(),
                "ios",
                1,
                Scope(),
                null,
                CancellationToken.None,
                shared: true
            )
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotNull(secondPrepared);
        var secondEnv = ((MobileWorkerData)secondPrepared.Workers![0]).Env;
        Assert.Equal("""[{"deviceId":"U-17"}]""", secondEnv[Harness.PoolVariableIn(secondEnv, "IOS")]);
        await second.Engine.FinishAsync(Harness.FinishInfo(targetName: "ios"), CancellationToken.None);
    }

    [Fact]
    public async Task Releasing_an_unstarted_attempt_stops_its_pending_prepare_before_giving_the_device_back()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17"];
        var first = Pooled(pool, coordinator);
        var booting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Fake.RespondAsync(DeviceMethods.DevicesBoot, async (_, token) =>
        {
            booting.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new JsonObject();
        });
        var preparing = first.Engine.PrepareAsync(first.PrepareInfo(1), CancellationToken.None);
        await booting.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await first.Engine.Runtime.ReleaseUnstartedAttemptAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => preparing.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.IsNotType<TimeoutException>(failure);

        var second = Pooled(pool, coordinator);
        var prepared = await second
            .Engine.PrepareAsync(second.PrepareInfo(1), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("""[{"deviceId":"U-17"}]""", DeviceOf(prepared));
    }

    [Fact]
    public async Task Cancelling_a_fixture_waiting_for_a_device_keeps_the_device_from_its_cancelled_prepare()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17"];
        using var holder = await coordinator.AcquireAsync(pool, CancellationToken.None);
        var cancelled = Pooled(pool, coordinator);
        var preparing = cancelled.Engine.PrepareAsync(cancelled.PrepareInfo(1), CancellationToken.None);
        await Task.Delay(100);
        Assert.False(preparing.IsCompleted);

        await cancelled.Engine.Runtime.ReleaseUnstartedAttemptAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => preparing.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.IsNotType<TimeoutException>(failure);

        holder.Dispose();
        Assert.DoesNotContain(DeviceMethods.DevicesBoot, cancelled.Fake.Methods());
        var next = Pooled(pool, coordinator);
        var prepared = await next
            .Engine.PrepareAsync(next.PrepareInfo(1), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("""[{"deviceId":"U-17"}]""", DeviceOf(prepared));
    }

    [Fact]
    public async Task A_late_boot_keeps_the_leased_device_until_its_close_settles()
    {
        var coordinator = new MobileDevicePoolCoordinator();
        string[] pool = ["iPhone 17"];
        var first = Pooled(pool, coordinator);
        first.Clock.ManualTimers = true;
        var booted = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Fake.RespondAsync(DeviceMethods.DevicesBoot, (_, _) => booted.Task);
        first.Fake.RespondAsync(DeviceMethods.SessionsClose, (_, _) => closed.Task);
        var preparing = first.Engine.PrepareAsync(first.PrepareInfo(1), CancellationToken.None);
        await Eventually(() => first.Fake.Methods().Contains(DeviceMethods.DevicesBoot));

        var releases = Enumerable
            .Range(0, 8)
            .Select(_ => first.Engine.Runtime.ReleaseUnstartedAttemptAsync())
            .ToArray();
        await Task.Delay(100);
        first.Clock.Spend(TimeSpan.FromSeconds(30));
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => preparing.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.IsNotType<TimeoutException>(failure);
        await Task.WhenAll(releases).WaitAsync(TimeSpan.FromSeconds(10));
        for (var i = 0; i < 4; i++)
        {
            await first.Engine.Runtime.ReleaseUnstartedAttemptAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }

        var waiting = coordinator.AcquireAsync(pool, CancellationToken.None);
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);

        booted.SetResult(new JsonObject());
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);

        closed.SetResult(new JsonObject());
        using var next = await waiting.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("iPhone 17", next.Device);
    }

    [Fact]
    public async Task Releasing_a_preparing_attempt_while_its_token_cancels_does_not_dispose_its_abort_source()
    {
        for (var i = 0; i < 30; i++)
        {
            var coordinator = new MobileDevicePoolCoordinator();
            string[] pool = ["iPhone 17"];
            using var holder = await coordinator.AcquireAsync(pool, CancellationToken.None);
            var engineHarness = Pooled(pool, coordinator);
            using var cancel = new CancellationTokenSource();
            var preparing = engineHarness.Engine.PrepareAsync(engineHarness.PrepareInfo(1), cancel.Token);
            await Task.Delay(5);
            var releasing = engineHarness.Engine.Runtime.ReleaseUnstartedAttemptAsync();
            await cancel.CancelAsync();
            await releasing.WaitAsync(TimeSpan.FromSeconds(10));
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => preparing.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.IsNotType<ObjectDisposedException>(failure);
            Assert.IsNotType<TimeoutException>(failure);
        }
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition never held");
            await Task.Delay(5);
        }
    }
}
