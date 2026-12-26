// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.Engine;

/// <summary>
/// .NET-only: upstream's worker owns its own surface, so two preparations of one target on one engine keep separate workers and a finish
/// closes only what its own preparation held. The port's runtime keeps a device worker per target, host, and slot until its worker is
/// disposed, so the registry and a preparation's finish stay scoped to the host that prepared them.
/// </summary>
public sealed class HostedWorkerTests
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

    private static async Task<(EnginePrepareResult<MobileWorkerData> Prepared, MobileWorkerData Worker)> PrepareHost(
        Engine<MobileWorkerData> engine,
        Harness harness,
        string runId,
        string device
    )
    {
        var prepared = await engine.Prepare!(
            new EnginePrepareOptions
            {
                RunId = runId,
                TargetName = "ios",
                ProjectRoot = harness.Root,
                App = new EngineAppInfo { BundleId = "Settings" },
                MaxWorkers = 1,
                Overrides = new MobileLaunchOptions { Device = device },
                OnNotice = _ => { },
            }
        );
        return (prepared, Assert.Single(prepared.Workers!));
    }

    private static Task<EngineWorker> StartWorker(
        Engine<MobileWorkerData> engine,
        Harness harness,
        MobileWorkerData worker
    ) =>
        engine.Start!(
            new EngineStartOptions<MobileWorkerData>
            {
                ProjectRoot = harness.Root,
                Worker = worker,
                OnNotice = _ => { },
            }
        );

    private static EngineDisposeOptions Cleanup() =>
        new() { Signal = CancellationToken.None, Timeout = TimeSpan.FromSeconds(5) };

    private static EngineCall Call() => new(CancellationToken.None, TimeSpan.FromSeconds(5), OperationOrigin.Test);

    private static async Task DisposeAllAsync(List<Func<Task>> cleanups)
    {
        List<Exception> failures = [];
        for (var index = cleanups.Count - 1; index >= 0; index--)
        {
            try
            {
                await cleanups[index]();
            }
            catch (Exception cause)
            {
                failures.Add(cause);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(failures);
        }
    }

    private static (Harness Harness, Engine<MobileWorkerData> Engine) TwoHosts()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory());
        h.Fake.Respond(DeviceMethods.DevicesBoot, args =>
        {
            var id = args?["udid"]?.GetValue<string>() ?? "";
            return new JsonObject { ["id"] = id, ["device"] = id == "U-17" ? "iPhone 17" : "iPhone 17 Pro" };
        });
        return (h, MobileEngine.BuildEngine(h.Engine.Runtime));
    }

    [Fact]
    public async Task Keeps_each_hosts_retained_worker_so_a_second_hosts_open_boots_its_own_device_and_session()
    {
        var (h, engine) = TwoHosts();
        var cleanups = new List<Func<Task>>();
        try
        {
            var first = await PrepareHost(engine, h, "run-a", "iPhone 17");
            var second = await PrepareHost(engine, h, "run-b", "iPhone 17 Pro");
            cleanups.Add(() => first.Prepared.Dispose!(Cleanup()));
            cleanups.Add(() => second.Prepared.Dispose!(Cleanup()));
            Assert.NotEqual(first.Worker.HostId, second.Worker.HostId);

            // The first host's attempt ends and keeps its worker booted for the next attempt on its slot.
            var workerA = await StartWorker(engine, h, first.Worker);
            cleanups.Add(() => workerA.Dispose(Cleanup()));
            var handleA = await workerA.Open(new EngineOpenOptions { AttemptId = "a1" });
            Assert.Equal(
                new BoundDevice(Harness.SessionFor("ios", 0, "run-a"), "U-17", "iPhone 17"),
                Assert.Single(h.Engine.ActiveSurfaces).BoundDevice
            );
            await handleA.Dispose!(Cleanup());
            Assert.Empty(h.Engine.ActiveSurfaces);
            Assert.True(h.Engine.Runtime.HasWorker("ios", first.Worker.HostId, 0));

            // The second host's open drives its own prepared device and session, never the first host's retained worker.
            var workerB = await StartWorker(engine, h, second.Worker);
            cleanups.Add(() => workerB.Dispose(Cleanup()));
            var handleB = await workerB.Open(new EngineOpenOptions { AttemptId = "b1" });
            cleanups.Add(() => handleB.Dispose!(Cleanup()));
            var active = Assert.Single(h.Engine.ActiveSurfaces);
            Assert.Equal(Harness.SessionFor("ios", 0, "run-b"), active.SessionName);
            Assert.Equal(
                new BoundDevice(Harness.SessionFor("ios", 0, "run-b"), "U-17P", "iPhone 17 Pro"),
                active.BoundDevice
            );
            Assert.True(h.Engine.Runtime.HasWorker("ios", second.Worker.HostId, 0));
        }
        finally
        {
            await DisposeAllAsync(cleanups);
        }
    }

    [Fact]
    public async Task Finishes_one_hosts_preparation_without_disposing_another_hosts_worker_or_active_attempt()
    {
        var (h, engine) = TwoHosts();
        var cleanups = new List<Func<Task>>();
        try
        {
            var first = await PrepareHost(engine, h, "run-a", "iPhone 17");
            var second = await PrepareHost(engine, h, "run-b", "iPhone 17 Pro");
            var finishFirst = true;
            var finishSecond = true;
            cleanups.Add(async () =>
            {
                if (finishFirst)
                {
                    await first.Prepared.Dispose!(Cleanup());
                }
            });
            cleanups.Add(async () =>
            {
                if (finishSecond)
                {
                    await second.Prepared.Dispose!(Cleanup());
                }
            });

            // Host A has a retained worker; host B has an active attempt on its own device.
            var workerA = await StartWorker(engine, h, first.Worker);
            cleanups.Add(() => workerA.Dispose(Cleanup()));
            var handleA = await workerA.Open(new EngineOpenOptions { AttemptId = "a1" });
            await handleA.Dispose!(Cleanup());
            var workerB = await StartWorker(engine, h, second.Worker);
            cleanups.Add(() => workerB.Dispose(Cleanup()));
            var handleB = await workerB.Open(new EngineOpenOptions { AttemptId = "b1" });
            cleanups.Add(() => handleB.Dispose!(Cleanup()));
            var activeB = Assert.Single(h.Engine.ActiveSurfaces);
            Assert.True(h.Engine.Runtime.HasWorker("ios", first.Worker.HostId, 0));
            Assert.True(h.Engine.Runtime.HasWorker("ios", second.Worker.HostId, 0));

            // Finishing host A's preparation sweeps only host A's worker: host B's worker, session, and attempt stay live.
            await first.Prepared.Dispose!(Cleanup());
            finishFirst = false;
            Assert.False(h.Engine.Runtime.HasWorker("ios", first.Worker.HostId, 0));
            Assert.True(h.Engine.Runtime.HasWorker("ios", second.Worker.HostId, 0));
            Assert.Same(activeB, Assert.Single(h.Engine.ActiveSurfaces));
            Assert.Equal(Harness.SessionFor("ios", 0, "run-b"), activeB.SessionName);
            await handleB.Restart!(Call());
            Assert.NotNull(await handleB.Observe!(null, Call()));
        }
        finally
        {
            await DisposeAllAsync(cleanups);
        }
    }
}
