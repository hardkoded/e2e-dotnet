// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Mobile.Tests.Engine;

public sealed class LifecycleTests
{
    private static readonly string[] BootRunner = ["devices.boot", "command.prepare"];

    private static JsonArray Inventory(params (string Platform, string Id, string Name, bool Booted)[] devices) =>
        [
            .. devices.Select(device =>
                (JsonNode?)
                    new JsonObject
                    {
                        ["platform"] = device.Platform,
                        ["id"] = device.Id,
                        ["name"] = device.Name,
                        ["booted"] = device.Booted,
                    }
            ),
        ];

    private static List<string> Methods(Harness harness, string method) =>
        [.. harness.Fake.Methods().Where(name => name == method)];

    private static readonly string[] ThreePhones = ["iPhone 17", "iPhone 17 Pro", "iPhone Air"];

    private static JsonArray ThreeBooted() =>
        Inventory(
            ("ios", "U-17", "iPhone 17", true),
            ("ios", "U-17P", "iPhone 17 Pro", true),
            ("ios", "U-AIR", "iPhone Air", true)
        );

    private static async Task<TestWorker> StartedWorker(Harness harness, bool prepared = false)
    {
        MobileResource? resource = null;
        if (prepared)
        {
            var result = await harness.Engine.PrepareAsync(harness.PrepareInfo(1), CancellationToken.None);
            resource = Harness.ResourceOf(result);
        }

        return await TestWorker.StartAsync(harness, resource: resource);
    }

    private static Task<EngineSessionHandle> StartAttempt(
        TestWorker worker,
        string id = "a1",
        CancellationToken signal = default,
        object? overrides = null
    ) => worker.OpenAsync(id, overrides, signal);

    private static Task EndAttempt(EngineSessionHandle handle) =>
        handle.Dispose!(new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) });

    [Fact]
    public async Task Names_each_slots_session_after_the_run_the_target_and_the_slot_or_after_the_session_option()
    {
        var pool = Harness.Create().Engine.Runtime.Pool;
        Assert.Matches(
            $"^e2e-{SessionNames.Owner}-0193a5b2_7c4d_7e8f_9a0b_1c2d3e4f5a6b-t[0-9a-f]{{8}}-1$",
            pool.SessionFor("0193a5b2-7c4d-7e8f-9a0b-1c2d3e4f5a6b", 1, "ios")
        );

        // A run id with characters a session name cannot carry, `-` among them, is sanitized.
        Assert.Matches($"^e2e-{SessionNames.Owner}-run_1_a-t[0-9a-f]{{8}}-0$", pool.SessionFor("run:1/a", 0, "ios"));

        // Two mobile targets of one run never share a session.
        Assert.NotEqual(pool.SessionFor("run-1", 0, "ios"), pool.SessionFor("run-1", 0, "android"));
        Assert.Matches($"^e2e-{SessionNames.Owner}-run_1-t[0-9a-f]{{8}}-0$", pool.SessionFor("run-1", 0, "android"));
        var h = Harness.Create(options => options with { Devices = ["iPhone 17", "iPhone 17 Pro"], Session = "qa" });
        await h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None);
        Assert.Equal(
            [Harness.SessionFor("ios", 0, prefix: "qa"), Harness.SessionFor("ios", 1, prefix: "qa")],
            h.Sessions.Where(session => session != "qa" && !session.Contains("-boot-", StringComparison.Ordinal))
                .Distinct()
        );
    }

    [Fact]
    public async Task Starts_each_worker_on_the_device_prepare_bound_it_under_its_slots_session()
    {
        var h = Harness.Create(options => options with { Devices = ["iPhone 17", "iPhone 17 Pro"], Session = "qa" });
        h.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17", "iPhone 17", true), ("ios", "U-17P", "iPhone 17 Pro", true))
        );
        var prepared = await h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None);
        Assert.Equal(
            [Harness.SessionFor("ios", 0, prefix: "qa"), Harness.SessionFor("ios", 1, prefix: "qa")],
            (prepared.Resources ?? []).Select(resource => resource.Session)
        );

        // The worker started from slot 1's resource drives slot 1's device, under slot 1's session.
        var second = Harness.Create(options =>
            options with
            {
                Devices = ["iPhone 17", "iPhone 17 Pro"],
                Session = "qa",
            }
        );
        var session = await second.Boot("ios", 1, Harness.BindingOf(prepared, 1));
        Assert.Equal([Harness.SessionFor("ios", 1, prefix: "qa")], second.Sessions);
        JsonAssert.Args("""{"platform":"ios","udid":"U-17P"}""", second.Fake.LastArgs(DeviceMethods.DevicesBoot));
        await session.RestartAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","udid":"U-17P","relaunch":true}""",
            second.Fake.LastArgs(DeviceMethods.AppsOpen)
        );
        await session.DisposeAsync();
    }

    [Fact]
    public async Task Names_a_second_contexts_session_after_the_workers_own_process_so_a_run_reclaims_it_when_the_worker_dies()
    {
        var h = Harness.Create(options => options with { Devices = ["iPhone 17", "iPhone 17 Pro"] });
        h.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17", "iPhone 17", true), ("ios", "U-17P", "iPhone 17 Pro", true))
        );
        var root = await StartedWorker(h, prepared: true);
        var first = await StartAttempt(root);
        var second = await StartAttempt(root, "a2");
        Assert.Matches(
            $"^{System.Text.RegularExpressions.Regex.Escape(Harness.SessionFor("ios", 0))}-ctx-[0-9a-f]{{8}}$",
            h.Sessions[^1]
        );

        // A session of a process that is gone is one a later run closes; this process's own never is.
        Assert.False(SessionNames.IsDeadOwnedSession(h.Sessions[^1], "e2e"));
        var dead = h.Sessions[^1].Replace($"-p{Environment.ProcessId}-", "-p2000000000-", StringComparison.Ordinal);
        Assert.True(SessionNames.IsDeadOwnedSession(dead, "e2e"));
        await EndAttempt(second);
        await EndAttempt(first);
    }

    [Fact]
    public async Task Never_lets_a_stale_handle_disposed_again_close_the_handle_that_replaced_it_on_the_workers_device()
    {
        var h = Harness.Create();
        var engine = MobileEngine.BuildEngine(h.Engine.Runtime);
        var worker = await StartWorker(engine, h);
        var first = await worker.Open(new EngineOpenOptions { AttemptId = "a1" });
        await first.Dispose!(Cleanup());
        var second = await worker.Open(new EngineOpenOptions { AttemptId = "a2" });
        var primary = Assert.Single(h.Engine.ActiveSurfaces);
        await first.Dispose!(Cleanup());

        // The replacement still holds the worker's device, and the stale handle reaches it no more.
        Assert.Same(primary, Assert.Single(h.Engine.ActiveSurfaces));
        var stale = await Assert.ThrowsAsync<EngineException>(() => first.Observe!(null, Call()));
        Assert.Equal("INVALID_STATE", stale.Code);
        Assert.Equal("this mobile handle was disposed", stale.Message);
        await second.Dispose!(Cleanup());
        Assert.Empty(h.Engine.ActiveSurfaces);
        await worker.Dispose(Cleanup());
    }

    [Fact]
    public async Task Reports_extra_context_cleanup_failures_after_disposing_every_device()
    {
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var extras = new List<string>();
        var clients = new Dictionary<string, FakeDeviceClient>();
        FakeDeviceClient Scripted(Func<CancellationToken, Task<JsonNode?>> close)
        {
            var client = new FakeDeviceClient();
            client.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
            client.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["session"] = "s", ["appName"] = "Settings" });
            client.RespondAsync(DeviceMethods.SessionsClose, (_, token) => close(token));
            client.Respond(DeviceMethods.DevicesList, _ =>
                Inventory(
                    ("ios", "U-17", "iPhone 17", true),
                    ("ios", "U-17P", "iPhone 17 Pro", true),
                    ("ios", "U-16", "iPhone 16", true)
                )
            );
            return client;
        }

        var h = Harness.Create(
            options => options with { Devices = ["iPhone 17", "iPhone 17 Pro", "iPhone 16"] },
            clientFor: session =>
            {
                if (!session.Contains("-ctx-", StringComparison.Ordinal))
                {
                    return null;
                }

                lock (extras)
                {
                    if (!clients.TryGetValue(session, out var client))
                    {
                        // The second context's close waits until the test lets it finish.
                        extras.Add(session);
                        clients[session] = client =
                            extras.Count == 1
                                ? Scripted(_ => Task.FromResult<JsonNode?>(new JsonObject()))
                                : Scripted(async token =>
                                {
                                    await finish.Task.WaitAsync(token);
                                    return new JsonObject();
                                });
                    }

                    return client;
                }
            }
        );
        h.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(
                ("ios", "U-17", "iPhone 17", true),
                ("ios", "U-17P", "iPhone 17 Pro", true),
                ("ios", "U-16", "iPhone 16", true)
            )
        );
        var engine = MobileEngine.BuildEngine(h.Engine.Runtime);
        var worker = await StartWorker(engine, h);
        await worker.Open(new EngineOpenOptions { AttemptId = "a1" });
        await worker.Open(new EngineOpenOptions { AttemptId = "a2" });
        await worker.Open(new EngineOpenOptions { AttemptId = "a3" });
        // The first context's dispose fails: the locale it changed cannot be put back. The port's session close absorbs a failed
        // sessions.close (the cleanup budget), so the failure upstream's test scripts on a surface's dispose is a failed restore here.
        var second = h.Engine.ActiveSurfaces.Single(surface => surface.SessionName == extras[0]);
        await second.Device.SetLocaleAsync("fr-FR");
        clients[extras[0]]
            .Respond(DeviceMethods.SettingsUpdate, _ => throw new InvalidOperationException("scrub failed"));
        var closes = Methods(h, "sessions.close").Count;

        var disposal = worker.Dispose(Cleanup());
        try
        {
            // One device is still closing: the dispose waits for it.
            await Task.Delay(100);
            Assert.False(disposal.IsCompleted);
        }
        finally
        {
            finish.SetResult();
        }

        var failure = await Assert.ThrowsAnyAsync<Exception>(() => disposal);
        Assert.Contains("scrub failed", failure.Message, StringComparison.Ordinal);
        Assert.Equal(closes + 1, Methods(h, "sessions.close").Count);
    }

    [Fact]
    public async Task Opens_a_second_handle_on_another_free_device_of_the_pool_and_refuses_one_when_none_is_free()
    {
        var cleanups = new List<Func<Task>>();
        try
        {
            var h = Harness.Create(options => options with { Devices = ["iPhone 17", "iPhone 17 Pro"] });
            h.Fake.Respond(DeviceMethods.DevicesList, _ =>
                Inventory(("ios", "U-17", "iPhone 17", true), ("ios", "U-17P", "iPhone 17 Pro", true))
            );
            var engine = MobileEngine.BuildEngine(h.Engine.Runtime);
            var root = await StartWorker(engine, h);
            var first = await root.Open(new EngineOpenOptions { AttemptId = "a1" });
            cleanups.Add(() => first.Dispose!(Cleanup()));
            cleanups.Add(() => root.Dispose(Cleanup()));
            var second = await root.Open(new EngineOpenOptions { AttemptId = "a2" });

            // A session of its own, named after the worker's, so it never resumes another worker's or run's.
            Assert.Matches("-ctx-[0-9a-f]{8}$", h.Sessions[^1]);
            Assert.Contains(h.Fake.Calls, call =>
                call.Method == "devices.boot" && call.Args?["udid"]?.GetValue<string>() == "U-17P"
            );
            var closes = h.Fake.Methods().Count(method => method == "sessions.close");

            // Closing it ends its session, which frees the device; the first handle stays open.
            await second.Dispose!(Cleanup());
            Assert.Equal(closes + 1, h.Fake.Methods().Count(method => method == "sessions.close"));
            var again = await root.Open(new EngineOpenOptions { AttemptId = "a3" });
            await again.Dispose!(Cleanup());

            // One device, already driven: another context has nowhere to run.
            var single = Harness.Create(options => options with { Device = "iPhone 17" });
            single.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "U-17", "iPhone 17", true)));
            var onlyEngine = MobileEngine.BuildEngine(single.Engine.Runtime);
            var only = await StartWorker(onlyEngine, single);
            cleanups.Add(() => only.Dispose(Cleanup()));
            var onlyHandle = await only.Open(new EngineOpenOptions { AttemptId = "a1" });
            cleanups.Add(() => onlyHandle.Dispose!(Cleanup()));
            var refused = await Assert.ThrowsAsync<EngineException>(async () =>
                await only.Open(new EngineOpenOptions { AttemptId = "a2" })
            );
            Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
            Assert.Contains("another context needs another ios device", refused.Message, StringComparison.Ordinal);

            // A provider's lease is the only device a worker may drive, and it never queries local reservations.
            var leased = Harness.Create(options => options with { Provider = EngineAttach.AttachFixture.Farm() });
            var leasedEngine = MobileEngine.BuildEngine(leased.Engine.Runtime);
            var preparedLease = await leasedEngine.Prepare!(
                new EnginePrepareOptions
                {
                    RunId = "run-1",
                    TargetName = "ios",
                    ProjectRoot = leased.Root,
                    App = new EngineAppInfo { BundleId = "Settings" },
                    MaxWorkers = 1,
                    OnEvent = _ => { },
                }
            );
            var leasedWorker = await leasedEngine.Start!(
                new EngineStartOptions<MobileResource>
                {
                    ProjectRoot = leased.Root,
                    Worker = Assert.Single(preparedLease.Workers!),
                    GetReservedResources = _ =>
                        throw new InvalidOperationException("leased devices never query local reservations"),
                    OnEvent = _ => { },
                }
            );
            cleanups.Add(() => leasedWorker.Dispose(Cleanup()));
            cleanups.Add(() => preparedLease.Dispose!(Cleanup()));
            var leasedHandle = await leasedWorker.Open(new EngineOpenOptions { AttemptId = "a1" });
            cleanups.Add(() => leasedHandle.Dispose!(Cleanup()));
            var leaseRefused = await Assert.ThrowsAsync<EngineException>(async () =>
                await leasedWorker.Open(new EngineOpenOptions { AttemptId = "a2" })
            );
            Assert.Equal("UNSUPPORTED_CAPABILITY", leaseRefused.Code);
        }
        finally
        {
            await DisposeAllAsync(cleanups);
        }
    }

    [Fact]
    public async Task Never_hands_two_contexts_opened_at_once_the_same_free_device()
    {
        var h = Harness.Create(options => options with { Devices = ThreePhones });
        h.Fake.Respond(DeviceMethods.DevicesList, _ => ThreeBooted());
        var root = await StartedWorker(h);
        var first = await StartAttempt(root);
        var both = await Task.WhenAll(StartAttempt(root, "a2"), StartAttempt(root, "a3"));
        var (second, third) = (both[0], both[1]);
        var driven = h
            .Fake.Calls.Where(call => call.Method == "devices.boot")
            .Select(call => call.Args?["udid"]?.GetValue<string>() ?? call.Args?["device"]?.GetValue<string>())
            .ToList();
        Assert.Contains("U-17P", driven);
        Assert.Contains("U-AIR", driven);
        await EndAttempt(second);
        await EndAttempt(third);
        await EndAttempt(first);
    }

    [Fact]
    public async Task Never_hands_a_second_context_the_device_the_first_one_drives_under_the_session_option()
    {
        var h = Harness.Create(options => options with { Session = "qa" });
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "A", "A", true)));
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ => new JsonObject { ["id"] = "A", ["device"] = "A" });
        var root = await StartedWorker(h, prepared: true);
        var first = await StartAttempt(root);

        // A is still the device under the worker's session: no second context on it, under any session name.
        var refused = await Assert.ThrowsAsync<EngineException>(async () => await StartAttempt(root, "a2"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);

        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "A", "A", true), ("ios", "B", "B", true)));
        var second = await StartAttempt(root, "a3");
        Assert.Matches(
            $"^{System.Text.RegularExpressions.Regex.Escape(Harness.SessionFor("ios", 0, prefix: "qa"))}-ctx-[0-9a-f]{{8}}$",
            h.Sessions[^1]
        );
        await EndAttempt(second);
        await EndAttempt(first);
    }

    [Fact]
    public async Task Keeps_worker_slots_reserved_and_rechecks_dedicated_clients_before_each_device_acquisition()
    {
        var h = Harness.Create(options => options with { Device = null, Devices = null });
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "A", "A", true), ("ios", "B", "B", true)));
        var prepared = await h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None);
        var worker0 = Harness.Create(options => options with { Device = null, Devices = null });
        worker0.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "A", "A", true), ("ios", "B", "B", true), ("ios", "C", "C", true))
        );
        var held = new List<string>([.. prepared.ReservedResources!, "C"]);

        var root = await TestWorker.StartAsync(
            worker0,
            resource: Harness.ResourceOf(prepared),
            getReservedResources: () => Task.FromResult<IReadOnlyList<string>>([.. held])
        );
        var first = await StartAttempt(root);

        Task<EngineSessionHandle> StartSiblingAsync(string id, object? overrides = null) =>
            StartAttempt(root, id, overrides: overrides);

        // Even if slot 1's device B appears unclaimed while slot 1 recycles, slot 0's context.create() skips it.
        var refused = await Assert.ThrowsAsync<EngineException>(() => StartSiblingAsync("a2"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);

        // A launch naming a reserved device refuses it.
        var reserved = await Assert.ThrowsAsync<EngineException>(() =>
            StartSiblingAsync("a2", new MobileLaunchOptions { Device = "C" })
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", reserved.Code);

        // The reservations change: C is free, D is now held.
        held.Remove("C");
        held.Add("D");
        worker0.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "D", "D", true), ("ios", "E", "E", true), ("ios", "C", "C", true))
        );
        var newlyReserved = await Assert.ThrowsAsync<EngineException>(() =>
            StartSiblingAsync("a2", new MobileLaunchOptions { Device = "D" })
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", newlyReserved.Code);

        // C is free again: the launch naming it takes it.
        var opened = await StartSiblingAsync("a2", new MobileLaunchOptions { Device = "C" });
        Assert.Equal(
            new DeviceSelection(MobilePlatform.Ios, Udid: "C"),
            Assert.Single(worker0.Engine.ActiveSurfaces, session => session.Selection.Udid == "C").Selection
        );
        await EndAttempt(opened);
        await EndAttempt(first);
    }

    /// <summary>Runs every cleanup, the last registered first, whatever one of them throws; the failures come out together.</summary>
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

    private static EngineCall Call() => new(CancellationToken.None, TimeSpan.FromSeconds(5), OperationOrigin.Test);

    private static EngineDisposeOptions Cleanup() =>
        new() { Signal = CancellationToken.None, Timeout = TimeSpan.FromSeconds(5) };

    private static Task<EngineWorker> StartWorker(
        Engine<MobileResource> engine,
        Harness harness,
        MobileResource? worker = null
    ) =>
        engine.Start!(
            new EngineStartOptions<MobileResource>
            {
                ProjectRoot = harness.Root,
                Worker = worker,
                OnEvent = _ => { },
            }
        );

    [Fact]
    // Partial: upstream hands the worker a resource and asserts the exact session list; the port's worker gets its session from prepare, which warms and
    // closes a session of its own, so the list leaves out the warm ones.
    public async Task Partial_Boots_once_per_worker_under_the_session_it_was_handed_launches_the_app_only_when_asked_and_closes_on_dispose()
    {
        var h = Harness.Create();
        var engine = MobileEngine.BuildEngine(h.Engine.Runtime);
        var prepared = await engine.Prepare!(
            new EnginePrepareOptions
            {
                RunId = "run-1",
                TargetName = "ios-simulator",
                ProjectRoot = h.Root,
                App = new EngineAppInfo { BundleId = "Settings" },
                MaxWorkers = 1,
                OnEvent = _ => { },
            }
        );
        var warmed = h.Fake.Methods().Count;
        var worker = await StartWorker(engine, h, Assert.Single(prepared.Workers!));
        var handle = await worker.Open(new EngineOpenOptions { AttemptId = "a1" });
        await handle.Restart!(Call());
        Assert.Equal(
            [Harness.SessionFor("ios-simulator", 0)],
            h.Sessions.Where(session => !session.Contains("-boot-", StringComparison.Ordinal)).Distinct()
        );
        Assert.Equal(["devices.boot", "apps.open", "capture.snapshot"], h.Fake.Methods().Skip(warmed));
        JsonAssert.Args("""{"platform":"ios","pick":"newest"}""", h.Fake.LastArgs("devices.boot"));
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","relaunch":true}""",
            h.Fake.LastArgs("apps.open")
        );

        await handle.Dispose!(Cleanup());
        await handle.Dispose!(Cleanup());

        // A handle launches nothing on its own: the app is where the last test left it.
        handle = await worker.Open(new EngineOpenOptions { AttemptId = "a2" });
        Assert.Single(Methods(h, "apps.open"));
        await handle.Dispose!(Cleanup());

        var closed = Methods(h, "sessions.close").Count;
        await worker.Dispose(Cleanup());
        Assert.Equal("sessions.close", h.Fake.Methods()[^1]);
        Assert.Equal(closed + 1, Methods(h, "sessions.close").Count);
        await worker.Dispose(Cleanup());
        Assert.Equal(closed + 1, Methods(h, "sessions.close").Count);

        // Another worker of the same engine boots again: the config-held engine outlives a worker.
        var preparedSecond = await engine.Prepare!(
            new EnginePrepareOptions
            {
                RunId = "run-1",
                TargetName = "second",
                ProjectRoot = h.Root,
                App = new EngineAppInfo { BundleId = "Settings" },
                MaxWorkers = 1,
                OnEvent = _ => { },
            }
        );
        var second = await StartWorker(engine, h, Assert.Single(preparedSecond.Workers!));
        var again = await second.Open(new EngineOpenOptions { AttemptId = "a3" });
        await again.Restart!(Call());
        Assert.Equal(
            [Harness.SessionFor("ios-simulator", 0), Harness.SessionFor("second", 0)],
            h.Sessions.Where(session => !session.Contains("-boot-", StringComparison.Ordinal)).Distinct()
        );
        await again.Dispose!(Cleanup());
        await second.Dispose(Cleanup());
    }

    [Fact]
    public async Task Opens_another_app_for_one_call_and_guards_launch_options_per_app()
    {
        var h = Harness.Create();
        // As a device does, the session and its captures name the app that was opened last.
        var opened = "Settings";
        h.Fake.Respond(DeviceMethods.AppsOpen, args =>
        {
            opened = (string)args!["app"]!;
            return new JsonObject { ["session"] = "s", ["appBundleId"] = opened };
        });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var snapshot = FakeDeviceClient.SettingsSnapshot();
            snapshot["appBundleId"] = opened;
            return snapshot;
        });
        var session = await h.Boot();
        const string app = "com.example.other";
        Task Open(MobileAppOpenOptions options) =>
            session.OpenRequestedAppAsync(options, OperationContext.Test, CancellationToken.None);
        void Sent(string method, params (string Key, string Value)[] expected)
        {
            var args = h.Fake.LastArgs(method)!;
            foreach (var (key, value) in expected)
            {
                Assert.Equal(value, args[key]?.ToJsonString());
            }
        }

        await Open(new MobileAppOpenOptions());
        await Open(new MobileAppOpenOptions { App = app });
        Sent("apps.open", ("app", "\"com.example.other\""), ("relaunch", "true"));
        var permissions = await Assert.ThrowsAsync<TestException>(() =>
            Open(new MobileAppOpenOptions { App = app, AllPermissions = true })
        );
        Assert.Equal("INVALID_ARGUMENT", permissions.Code);
        var arguments = await Assert.ThrowsAsync<TestException>(() =>
            Open(new MobileAppOpenOptions { App = app, LaunchArguments = ["-flag"] })
        );
        Assert.Equal("INVALID_ARGUMENT", arguments.Code);
        await Open(
            new MobileAppOpenOptions
            {
                App = app,
                Restart = true,
                AllPermissions = true,
                LaunchArguments = ["-flag"],
            }
        );
        Sent("settings.update", ("app", "\"com.example.other\""), ("permission", "\"all\""), ("state", "\"grant\""));
        Sent("apps.open", ("app", "\"com.example.other\""), ("relaunch", "true"), ("launchArgs", "[\"-flag\"]"));
        await session.Device.CloseAppAsync();
        Sent("apps.close", ("app", "\"Settings\""));
        await Open(new MobileAppOpenOptions());
        Sent("apps.open", ("app", "\"Settings\""), ("relaunch", "true"));
        await Open(new MobileAppOpenOptions { App = app });
        await session.ClearStateAsync(CancellationToken.None);
        var reset = h.Fake.Calls.TakeLast(2).Select(call => call.Args!).ToList();
        Assert.Equal("clear-app-state", reset[0]["setting"]!.GetValue<string>());
        Assert.Equal("Settings", reset[0]["app"]!.GetValue<string>());
        Assert.Equal("permission", reset[1]["setting"]!.GetValue<string>());
        Assert.Equal("all", reset[1]["permission"]!.GetValue<string>());
        Assert.Equal("reset", reset[1]["state"]!.GetValue<string>());
        Assert.Equal("Settings", reset[1]["app"]!.GetValue<string>());
        await session.DisposeAsync();
    }

    [Fact]
    public async Task Leaves_the_app_closed_after_a_storage_clear_so_app_open_launches_it_fresh_again()
    {
        var h = Harness.Create();
        var session = await h.Boot();
        await session.RestartAsync(CancellationToken.None);
        await session.ClearStateAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"platform":"ios","setting":"permission","permission":"all","state":"reset","app":"Settings"}""",
            h.Fake.LastArgs("settings.update")
        );
        var closed = await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(CancellationToken.None));
        Assert.Equal("INVALID_STATE", closed.Code);
        // The clear launches nothing: what follows reads a closed app until the test opens it.
        Assert.Single(Methods(h, "apps.open"));
        await session.RestartAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","relaunch":true}""",
            h.Fake.LastArgs("apps.open")
        );
    }

    [Fact]
    public async Task Screen_navigate_starts_an_app_that_has_launch_arguments_before_it_sends_the_first_link()
    {
        var h = Harness.Create(app: app => app with { LaunchArguments = ["--fresh"] });
        var worker = await StartedWorker(h);
        var handle = await StartAttempt(worker);

        await handle.Navigate!(new EngineNavigateOptions("myapp://orders/42", null), TestWorker.Call);

        var opens = h.Fake.Calls.Where(call => call.Method == "apps.open").ToList();
        Assert.Equal(2, opens.Count);
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","relaunch":true,"launchArgs":["--fresh"]}""",
            opens[0].Args
        );
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","url":"myapp://orders/42"}""",
            opens[1].Args
        );
        await EndAttempt(handle);
    }

    [Fact]
    public async Task Screen_navigate_starts_a_closed_pinned_app_with_its_first_link_and_permissions_then_delivers_links_to_it_as_it_runs()
    {
        var h = Harness.Create(app: app =>
            app with
            {
                Permissions = new Dictionary<DevicePermission, PermissionState>
                {
                    [DevicePermission.Camera] = PermissionState.Grant,
                },
            }
        );
        var worker = await StartedWorker(h);
        var handle = await StartAttempt(worker);
        Task Navigate(string url, object? options = null) =>
            handle.Navigate!(new EngineNavigateOptions(url, options), TestWorker.Call);

        await Navigate("myapp://orders/42");
        Assert.Contains("settings.update", h.Fake.Methods());
        Assert.Contains("apps.open", h.Fake.Methods());
        Assert.DoesNotContain("capture.snapshot", h.Fake.Methods());
        await Navigate("https://example.com/verify");
        var opens = h.Fake.Calls.Where(call => call.Method == "apps.open").ToList();
        Assert.Equal(2, opens.Count);
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","url":"myapp://orders/42","relaunch":true}""",
            opens[0].Args
        );
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","url":"https://example.com/verify"}""",
            opens[1].Args
        );
        foreach (
            var refused in new[]
            {
                "file:///etc/passwd",
                "intent://scan#Intent;end",
                "content://contacts/people/1",
                "javascript:alert(1)",
            }
        )
        {
            Assert.Equal(
                "POLICY_DENIED",
                (await Assert.ThrowsAsync<ConfigurationException>(() => Navigate(refused))).Code
            );
        }

        Assert.Equal(
            "APP_URL_REQUIRED",
            (await Assert.ThrowsAsync<ConfigurationException>(() => Navigate("/orders/42"))).Code
        );
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await Assert.ThrowsAsync<TestException>(() => Navigate("myapp://x", new BogusNavigateOptions()))).Code
        );
        await EndAttempt(handle);
    }

    private sealed class BogusNavigateOptions : ActionOptions
    {
        public bool Bogus { get; init; } = true;
    }

    [Fact]
    public async Task Honours_an_explicit_session_and_device_and_does_not_open_anything_without_a_pinned_app()
    {
        var h = Harness.Create(options => options with { Session = "qa-run", Device = "iPhone 16e" }, pinned: false);
        await h.Boot();
        Assert.Equal([Harness.SessionFor("ios-simulator", 0, prefix: "qa-run")], h.Sessions);
        Assert.Equal(["devices.boot"], h.Fake.Methods());
        JsonAssert.Args("""{"platform":"ios","device":"iPhone 16e"}""", h.Fake.LastArgs("devices.boot"));
    }

    [Fact]
    public async Task Hands_each_worker_slot_its_own_device_from_a_pool_under_a_slot_suffixed_session()
    {
        string[] pool = ["iPhone 17", "iPhone 17 Pro"];
        var first = Harness.Create(options => options with { Devices = pool });
        var firstSession = await first.Boot("ios", 0);
        Assert.Equal([Harness.SessionFor("ios", 0)], first.Sessions);
        JsonAssert.Args("""{"platform":"ios","device":"iPhone 17"}""", first.Fake.LastArgs("devices.boot"));
        await firstSession.RestartAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","device":"iPhone 17","relaunch":true}""",
            first.Fake.LastArgs("apps.open")
        );

        var second = Harness.Create(options => options with { Devices = pool, Session = "qa" });
        await second.Boot("ios", 1);
        Assert.Equal([Harness.SessionFor("ios", 1, prefix: "qa")], second.Sessions);
        JsonAssert.Args("""{"platform":"ios","device":"iPhone 17 Pro"}""", second.Fake.LastArgs("devices.boot"));

        var third = Harness.Create(options => options with { Devices = pool });
        var outside = await Assert.ThrowsAsync<EngineException>(() => third.Boot("ios", 2));
        Assert.Equal("ENGINE_FAILURE", outside.Code);
        Assert.Contains("worker slot 2 is outside a device pool of 2", outside.Message, StringComparison.Ordinal);
        Assert.Empty(third.Fake.Methods());
    }

    [Fact]
    public async Task Binds_one_device_per_slot_the_run_uses_from_a_configured_pool_by_the_id_the_inventory_lists_and_warms_each_boot_and_runner_never_the_app()
    {
        string[] pool = ["iPhone 17", "iPhone 17 Pro", "iPhone Air"];
        var h = Harness.Create(options => options with { Devices = pool });
        Assert.Equal(3, h.Engine.Pool.Size);
        h.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(
                ("ios", "U-17", "iPhone 17", true),
                ("ios", "U-17P", "iPhone 17 Pro", true),
                ("ios", "U-AIR", "iPhone Air", true)
            )
        );
        var lines = new List<string>();
        var prepared = await h.Engine.PrepareAsync(h.PrepareInfo(2, log: lines.Add), CancellationToken.None);
        // Both slots share the one receipt directory prepare made.
        Assert.False(string.IsNullOrEmpty(prepared.ReceiptDir));
        var bound = (prepared.Resources ?? []).Select(resource => resource.Binding!).ToList();
        Assert.Equal(["U-17", "U-17P"], bound.Select(binding => binding.DeviceId));
        // The inventory is read through a session of its own, which the harness leaves out; each slot warms its own.
        Assert.Equal([Harness.SessionFor("ios", 0), Harness.SessionFor("ios", 1)], h.Sessions);
        Assert.Equal(
            [
                "devices.list",
                "devices.list",
                "devices.boot",
                "command.prepare",
                "devices.list",
                "devices.boot",
                "command.prepare",
            ],
            h.Fake.Methods()
        );
        JsonAssert.Args("""{"platform":"ios","udid":"U-17"}""", h.Fake.Calls[2].Args);
        JsonAssert.Args("""{"action":"ios-runner","platform":"ios","udid":"U-17"}""", h.Fake.Calls[3].Args);
        JsonAssert.Args("""{"platform":"ios","udid":"U-17P"}""", h.Fake.Calls[5].Args);
        // One line of step times per slot, after its `booting` line.
        Assert.Equal(4, lines.Count);
        Assert.Equal("booting U-17 (1 of 2)", lines[0]);
        Assert.Matches(@"^U-17: boot \d+\.\ds, iOS runner \d+\.\ds$", lines[1]);
        Assert.Equal("booting U-17P (2 of 2)", lines[2]);
        Assert.Matches(@"^U-17P: boot \d+\.\ds, iOS runner \d+\.\ds$", lines[3]);

        var single = Harness.Create(options => options with { Device = "iPhone 16e", Session = "qa" });
        Assert.Equal(1, single.Engine.Pool.Size);
        single.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "U-16E", "iPhone 16e", true)));
        await single.Engine.PrepareAsync(single.PrepareInfo(1), CancellationToken.None);
        Assert.Equal(["qa", "qa", Harness.SessionFor("ios", 0, prefix: "qa")], single.Sessions);
        JsonAssert.Args("""{"platform":"ios","udid":"U-16E"}""", single.Fake.LastArgs("devices.boot"));
    }

    [Fact]
    public async Task Boots_and_starts_the_runner_without_opening_the_app_whether_one_is_pinned_none_is_or_the_suite_installs_the_build()
    {
        string[] warmOnly =
        [
            "devices.list",
            "devices.list",
            "devices.boot",
            "sessions.close",
            "devices.boot",
            "command.prepare",
        ];
        (Func<MobileAppDeclaration, MobileAppDeclaration> App, bool Pinned)[] cases =
        [
            (app => app, true),
            (app => app, false),
            (app => app with { AppPath = "build/App.app" }, false),
            (app => app with { AppPath = "build/App.app" }, true),
        ];
        foreach (var (app, pinned) in cases)
        {
            var h = Harness.Create(options => options with { Device = "iPhone 16e" }, pinned: pinned, app: app);
            h.Fake.Respond(DeviceMethods.DevicesBoot, args =>
                args?["device"]?.GetValue<string>() == "iPhone 16e"
                    ? new JsonObject { ["id"] = "U-16E", ["device"] = "iPhone 16e" }
                    : new JsonObject()
            );
            var lines = new List<string>();
            await h.Engine.PrepareAsync(h.PrepareInfo(1, log: lines.Add), CancellationToken.None);
            Assert.Equal(warmOnly, h.Fake.Methods());
            Assert.Matches(@"^U-16E: boot \d+\.\ds, iOS runner \d+\.\ds$", lines[^1]);
        }
    }

    [Fact]
    public async Task Leaves_the_app_to_the_workers_first_fresh_launch_which_carries_the_launch_arguments_and_permissions()
    {
        var h = Harness.Create(
            options => options with { Device = "iPhone 16e" },
            app: app =>
                app with
                {
                    LaunchArguments = ["-e2e", "YES"],
                    Permissions = new Dictionary<DevicePermission, PermissionState>
                    {
                        [DevicePermission.Camera] = PermissionState.Grant,
                    },
                }
        );
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "U-16E", "iPhone 16e", true)));
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None);
        Assert.Equal(["devices.list", "devices.list", .. BootRunner], h.Fake.Methods());
        Assert.DoesNotContain("apps.open", h.Fake.Methods());
        Assert.Equal("U-16E", Harness.BindingOf(result).DeviceId);

        // The worker's first fresh launch presets the permissions on the app by name, with no open first.
        var session = await h.Boot("ios", 0, Harness.BindingOf(result));
        var before = h.Fake.Calls.Count;
        await session.RestartAsync(CancellationToken.None);
        var after = h.Fake.Calls.Skip(before).ToList();
        Assert.Equal(["settings.update", "apps.open", "capture.snapshot"], after.Select(call => call.Method));
        JsonAssert.Args(
            """{"setting":"permission","permission":"camera","state":"grant","platform":"ios","udid":"U-16E","app":"Settings"}""",
            after[0].Args
        );
        JsonAssert.Args(
            """{"snapshot":false,"app":"Settings","platform":"ios","udid":"U-16E","relaunch":true,"launchArgs":["-e2e","YES"]}""",
            after[1].Args
        );
    }

    [Fact]
    public async Task Starts_the_iOS_runner_in_prepare_leaves_one_that_does_not_start_to_the_first_attempt_and_ends_the_run_on_a_wedged_one()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        h.Fake.Respond(DeviceMethods.CommandPrepare, _ => throw new InvalidOperationException("runner still building"));
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "U-16E", "iPhone 16e", true)));
        var lines = new List<string>();
        await h.Engine.PrepareAsync(h.PrepareInfo(1, log: lines.Add), CancellationToken.None);
        Assert.Matches(@"runner not prepared.*runner still building", lines[1]);

        h.Fake.Respond(DeviceMethods.CommandPrepare, _ =>
            throw new AgentDeviceError("RUNNER_BUSY", "the runner is still finishing a command")
        );
        var busy = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(1, log: lines.Add), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", busy.Code);

        // Android has no XCTest runner to start.
        var android = Harness.Create(options =>
            options with
            {
                Device = "emulator-5556",
                Platform = MobilePlatform.Android,
            }
        );
        var androidLines = new List<string>();
        await android.Engine.PrepareAsync(
            android.PrepareInfo(1, targetName: "android", log: androidLines.Add),
            CancellationToken.None
        );
        Assert.Equal(["devices.boot"], android.Fake.Methods());
        Assert.Matches(@"^emulator-5556: boot \d+\.\ds$", androidLines[1]);
    }

    [Fact]
    public async Task Fails_an_Android_prepare_on_a_daemon_without_dp_coordinates_as_a_configuration_error_and_sends_no_close_for_the_session_it_never_opened()
    {
        var h = Harness.Create(options => options with { Device = "emulator-5556", Platform = MobilePlatform.Android });
        JsonNode? Refusal() =>
            throw new AgentDeviceError(
                "UNSUPPORTED_OPERATION",
                "the daemon does not support dp coordinates",
                new Dictionary<string, object?> { ["reason"] = "dp_coordinates_unsupported" }
            )
            {
                Reported = true,
            };
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ => Refusal());
        h.Fake.Respond(DeviceMethods.SessionsClose, _ => Refusal());
        var lines = new List<string>();

        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(targetName: "android", log: lines.Add), CancellationToken.None)
        );

        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains(
            "Upgrade the daemon to agent-device 0.21.47 or newer",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(lines, line => line.Contains("did not close", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Logs_a_runner_prepare_a_provider_owned_device_does_not_support_instead_of_failing_the_run()
    {
        // A cloud device runs its own automation, so agent-device refuses to prepare a runner on it. Upstream's prepareRunner
        // treats that like any failure that is not a busy or wedged runner: logged, the slot left to the first attempt.
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        h.Fake.Respond(DeviceMethods.CommandPrepare, _ =>
            throw new AgentDeviceError(
                "UNSUPPORTED_OPERATION",
                "prepare is not supported on this device",
                new Dictionary<string, object?>
                {
                    ["reason"] = "unsupported-provider-mode",
                    ["hint"] = "Apple runner preparation is unavailable for Limrun-owned devices.",
                }
            )
        );
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "U-16E", "iPhone 16e", true)));
        var lines = new List<string>();
        await h.Engine.PrepareAsync(h.PrepareInfo(1, log: lines.Add), CancellationToken.None);
        Assert.Matches(@"runner not prepared.*prepare is not supported on this device", lines[1]);
        Assert.Equal(["devices.list", "devices.list", "devices.boot", "command.prepare"], h.Fake.Methods());
    }

    [Fact]
    public async Task Discovers_every_booted_device_of_the_platform_when_no_device_is_named_boots_as_many_as_the_run_has_slots_and_reports_the_pool()
    {
        var inventory = Inventory(
            ("android", "Pixel_9", "Pixel 9", true),
            ("ios", "2BBF3F07-AF66-4F95-82AB-BF442506FC89", "iPhone 16e", true),
            ("ios", "8A2DC8D6-7B20-44FA-ADBB-47D3EAE6E8F3", "iPhone 17", true),
            ("ios", "CAB49ABB-4A25-48B3-99C9-949153F95902", "iPhone 17 Pro Max", false)
        );
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.DevicesList, _ => inventory);
        Assert.Null(h.Engine.Pool.Size);
        var lines = new List<string>();
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(4, log: lines.Add), CancellationToken.None);
        Assert.Equal(2, result.Workers);
        JsonAssert.Args("""{"platform":"ios"}""", h.Fake.LastArgs("devices.list"));

        // Both booted iPhones, by UDID, under slot sessions. The Android device and the shut-down iPhone are not the pool's.
        var boots = h.Fake.Calls.Where(call => call.Method == "devices.boot").ToList();
        Assert.Equal(2, boots.Count);
        JsonAssert.Args("""{"platform":"ios","udid":"2BBF3F07-AF66-4F95-82AB-BF442506FC89"}""", boots[0].Args);
        JsonAssert.Args("""{"platform":"ios","udid":"8A2DC8D6-7B20-44FA-ADBB-47D3EAE6E8F3"}""", boots[1].Args);
        Assert.Equal([Harness.SessionFor("ios", 0), Harness.SessionFor("ios", 1)], h.Sessions);
        Assert.Equal(
            "2 booted ios device(s); driving 2: iPhone 16e (2BBF3F07-AF66-4F95-82AB-BF442506FC89), iPhone 17 (8A2DC8D6-7B20-44FA-ADBB-47D3EAE6E8F3)",
            lines[0]
        );

        // The workers read the pool prepare bound, never a second inventory.
        Assert.Equal(
            ["2BBF3F07-AF66-4F95-82AB-BF442506FC89", "8A2DC8D6-7B20-44FA-ADBB-47D3EAE6E8F3"],
            (result.Resources ?? []).Select(resource => resource.Binding!.DeviceId!).ToArray()
        );
        var worker = Harness.Create();
        await worker.Boot("ios", 1, Harness.BindingOf(result, 1));
        Assert.Equal(["devices.boot"], worker.Fake.Methods());
        JsonAssert.Args(
            """{"platform":"ios","udid":"8A2DC8D6-7B20-44FA-ADBB-47D3EAE6E8F3"}""",
            worker.Fake.LastArgs("devices.boot")
        );
        Assert.Equal([Harness.SessionFor("ios", 1)], worker.Sessions);
    }

    [Fact]
    public async Task With_fewer_slots_than_booted_devices_drives_only_that_many_with_none_booted_one_slot_boots_a_shut_down_device_agent_device_picks()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "A", "A", true), ("ios", "B", "B", true)));
        var first = await h.Engine.PrepareAsync(h.PrepareInfo(1, targetName: "ios"), CancellationToken.None);
        Assert.Equal(1, first.Workers);
        var boots = h.Fake.Calls.Where(call => call.Method == "devices.boot").ToList();
        Assert.Single(boots);
        JsonAssert.Args("""{"platform":"ios","udid":"A"}""", boots[0].Args);
        Assert.Equal("A", Harness.BindingOf(first).DeviceId);

        // The same engine prepared again, for another target, discovers afresh and binds that target's own device.
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "C", "C", true)));
        var second = await h.Engine.PrepareAsync(h.PrepareInfo(1, targetName: "ios.a"), CancellationToken.None);
        Assert.Equal(2, Methods(h, "devices.list").Count);
        Assert.Equal("C", Harness.BindingOf(second).DeviceId);

        // Targets whose names differ only in punctuation keep their own sessions.
        var third = await h.Engine.PrepareAsync(h.PrepareInfo(1, targetName: "ios-a"), CancellationToken.None);
        Assert.NotEqual(Harness.ResourceOf(second).Session, Harness.ResourceOf(third).Session);

        var cold = Harness.Create();
        cold.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray());
        var coldResult = await cold.Engine.PrepareAsync(cold.PrepareInfo(1, targetName: "ios"), CancellationToken.None);
        Assert.Equal(1, coldResult.Workers);
        JsonAssert.Args("""{"platform":"ios","pick":"newest"}""", cold.Fake.LastArgs("devices.boot"));

        // One slot bound to no device in particular: agent-device picks.
        Assert.Null(Harness.BindingOf(coldResult).DeviceId);
        Assert.Null(Harness.BindingOf(coldResult).Device);
    }

    private static IReadOnlyDictionary<string, string?> Ci(string value) =>
        new Dictionary<string, string?> { ["CI"] = value };

    private static List<string?> Driven(MobilePrepareResult result) =>
        [.. (result.Resources ?? []).Select(resource => resource.Binding!.DeviceId)];

    [Fact]
    public async Task Locally_logs_selected_device_ids_and_lists_other_free_booted_devices_when_more_are_booted_than_slots()
    {
        foreach (var ci in new[] { "", "0", "false", "False" })
        {
            var h = Harness.Create();
            h.Fake.Respond(DeviceMethods.DevicesList, _ =>
                Inventory(("ios", "U-17E", "iPhone 17e", true), ("ios", "U-17P", "iPhone 17 Pro", true))
            );
            var lines = new List<string>();
            var result = await h.Engine.PrepareAsync(
                h.PrepareInfo(1, log: lines.Add, env: Ci(ci)),
                CancellationToken.None
            );
            Assert.True(Driven(result).SequenceEqual(["U-17E"]), $"CI={ci}");
            Assert.True(
                lines[0]
                    == "2 booted ios device(s); driving 1: iPhone 17e (U-17E) (other free booted device(s): iPhone 17 Pro (U-17P); set `device` or pass `--device` to choose one)",
                $"CI={ci}"
            );
        }

        var both = Harness.Create();
        both.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-16E", "iPhone 16e", true), ("ios", "U-17", "iPhone 17", true))
        );
        var bothLines = new List<string>();
        var bothResult = await both.Engine.PrepareAsync(
            both.PrepareInfo(2, log: bothLines.Add),
            CancellationToken.None
        );
        Assert.Equal(["U-16E", "U-17"], Driven(bothResult));
        Assert.Equal("2 booted ios device(s); driving 2: iPhone 16e (U-16E), iPhone 17 (U-17)", bothLines[0]);
    }

    [Fact]
    public async Task In_CI_fails_with_INVALID_CONFIG_when_more_free_booted_devices_match_than_slots_unless_device_or_E2E_DEVICE_chooses_one()
    {
        var ambiguous = Harness.Create();
        ambiguous.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17E", "iPhone 17e", true), ("ios", "U-17P", "iPhone 17 Pro", true))
        );
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            ambiguous.Engine.PrepareAsync(ambiguous.PrepareInfo(1, env: Ci("true")), CancellationToken.None)
        );
        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Equal(
            "2 free booted ios device(s) match, but this run only needs 1 worker slot(s) (iPhone 17e (U-17E), iPhone 17 Pro (U-17P)); in CI, set `device` on the target or pass `--device` (`E2E_DEVICE`) to choose one (fewer runnable work units reduce slots below `workers`)",
            refused.Message
        );
        Assert.DoesNotContain("devices.boot", ambiguous.Fake.Methods());

        // Only one free device matches when another session holds the second: no arbitrary choice.
        var oneFree = Harness.Create();
        oneFree.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
            Claimed("U-17E", "t3-holder", "/elsewhere"),
            new JsonObject
            {
                ["platform"] = "ios",
                ["id"] = "U-17P",
                ["name"] = "iPhone 17 Pro",
                ["booted"] = true,
            }
        ));
        Assert.Equal(
            ["U-17P"],
            Driven(await oneFree.Engine.PrepareAsync(oneFree.PrepareInfo(1, env: Ci("true")), CancellationToken.None))
        );

        // All free devices are used when slots match their count: no arbitrary choice.
        var allSlots = Harness.Create();
        allSlots.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17E", "iPhone 17e", true), ("ios", "U-17P", "iPhone 17 Pro", true))
        );
        Assert.Equal(
            ["U-17E", "U-17P"],
            Driven(await allSlots.Engine.PrepareAsync(allSlots.PrepareInfo(2, env: Ci("true")), CancellationToken.None))
        );

        // Reserved devices are excluded from the CI ambiguity count and selection notice, so one eligible device still provisions cleanly.
        var oneReserved = Harness.Create();
        oneReserved.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17E", "iPhone 17e", true), ("ios", "U-17P", "iPhone 17 Pro", true))
        );
        var oneReservedLines = new List<string>();
        Assert.Equal(
            ["U-17P"],
            Driven(
                await oneReserved.Engine.PrepareAsync(
                    oneReserved.PrepareInfo(
                        1,
                        log: oneReservedLines.Add,
                        env: Ci("true"),
                        reservedResources: ["U-17E"]
                    ),
                    CancellationToken.None
                )
            )
        );
        Assert.Equal("2 booted ios device(s); driving 1: iPhone 17 Pro (U-17P)", oneReservedLines[0]);

        // If every free booted device is reserved, keep the refusal instead of cold-booting a shut-down device, without logging a misleading "driving" notice.
        var allReserved = Harness.Create();
        allReserved.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17E", "iPhone 17e", true), ("ios", "U-17P", "iPhone 17 Pro", true))
        );
        var allReservedLines = new List<string>();
        var refusal = await Assert.ThrowsAsync<EngineException>(() =>
            allReserved.Engine.PrepareAsync(
                allReserved.PrepareInfo(
                    1,
                    log: allReservedLines.Add,
                    env: Ci("true"),
                    reservedResources: ["U-17E", "U-17P"]
                ),
                CancellationToken.None
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", Assert.IsType<ConfigurationException>(refusal.InnerException).Code);
        Assert.DoesNotContain(allReservedLines, line => line.Contains("driving"));
        Assert.DoesNotContain("devices.boot", allReserved.Fake.Methods());

        // E2E_DEVICE (`--device`) pins the target to one device in CI.
        var pinned = Harness.Create();
        pinned.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17E", "iPhone 17e", true), ("ios", "U-17P", "iPhone 17 Pro", true))
        );
        var pinnedEnv = new Dictionary<string, string?> { ["CI"] = "true", ["E2E_DEVICE"] = "iPhone 17 Pro" };
        Assert.Equal(
            ["U-17P"],
            Driven(await pinned.Engine.PrepareAsync(pinned.PrepareInfo(1, env: pinnedEnv), CancellationToken.None))
        );
    }

    private static JsonObject Claimed(string id, string session, string workspace) =>
        new()
        {
            ["platform"] = "ios",
            ["id"] = id,
            ["name"] = id,
            ["booted"] = true,
            ["claimedBy"] = new JsonObject { ["session"] = session, ["workspace"] = workspace },
        };

    [Fact]
    public async Task Skips_a_booted_device_another_agent_device_session_holds_keeps_one_its_own_slot_session_holds_and_fails_when_every_booted_one_is_held()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
            Claimed("A", "t3-holder", "/elsewhere"),
            new JsonObject
            {
                ["platform"] = "ios",
                ["id"] = "B",
                ["name"] = "B",
                ["booted"] = true,
            },
            Claimed("C", Harness.SessionFor("ios", 1), "/project"),
            Claimed("D", Harness.SessionFor("ios", 2), "/project")
        ));
        var lines = new List<string>();
        var result = await h.Engine.PrepareAsync(
            h.PrepareInfo(2, targetName: "ios", log: lines.Add),
            CancellationToken.None
        );

        // e2e-ios-2 is no slot of a two-slot run, so its device is as foreign as another tool's.
        Assert.Equal(2, result.Workers);
        var boots = h.Fake.Calls.Where(call => call.Method == "devices.boot").ToList();
        Assert.Equal(2, boots.Count);
        JsonAssert.Args("""{"platform":"ios","udid":"B"}""", boots[0].Args);
        JsonAssert.Args("""{"platform":"ios","udid":"C"}""", boots[1].Args);
        Assert.Equal(
            $"4 booted ios device(s), skipping 2 held by another agent-device session (A by session \"t3-holder\", D by session \"{Harness.SessionFor("ios", 2)}\"); driving 2: B, C",
            lines[0]
        );

        var held = Harness.Create();
        held.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Claimed("A", "t3-holder", "/elsewhere")));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            held.Engine.PrepareAsync(held.PrepareInfo(1, targetName: "ios"), CancellationToken.None)
        );
        Assert.Equal(EngineErrorCodes.EngineFailure, failure.Code);
        Assert.False(failure.Retryable);
        Assert.Matches(
            @"every booted ios device is held by another agent-device session \(A by session ""t3-holder""\)",
            failure.Message
        );
        Assert.DoesNotContain("devices.boot", held.Fake.Methods());
    }

    private static JsonArray Booted(params JsonObject[] extra) =>
        [
            .. extra.Length > 0
                ? extra
                :
                [
                    new JsonObject
                    {
                        ["platform"] = "ios",
                        ["id"] = "B",
                        ["name"] = "B",
                        ["booted"] = true,
                    },
                ],
        ];

    [Fact]
    public async Task Hands_a_launch_hosts_own_binding_to_its_worker_so_a_host_inside_a_run_never_reads_the_runs()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Booted());
        var host = await h.Engine.PrepareAsync(
            h.PrepareInfo(1, targetName: "ios", hostId: "abc123"),
            CancellationToken.None
        );

        // The run's own preparation of the same target name holds device A, which the host's preparation must not read.
        var run = Harness.Create();
        run.Fake.Respond(DeviceMethods.DevicesList, _ => Booted(
                new JsonObject
                {
                    ["platform"] = "ios",
                    ["id"] = "A",
                    ["name"] = "A",
                    ["booted"] = true,
                }
            ));
        var inherited = await run.Engine.PrepareAsync(run.PrepareInfo(1, targetName: "ios"), CancellationToken.None);
        Assert.Equal("A", Harness.BindingOf(inherited).DeviceId);
        Assert.Equal("B", Harness.BindingOf(host).DeviceId);

        // A worker started from the host's data drives the host's device, not the run's.
        var worker = Harness.Create();
        await worker.Boot("ios", 0, Harness.BindingOf(host), hostId: "abc123");
        JsonAssert.Args("""{"platform":"ios","udid":"B"}""", worker.Fake.LastArgs("devices.boot"));
    }

    [Fact]
    public async Task Drives_a_discovered_Android_emulator_by_its_serial_and_reads_a_configured_serial_UDID_or_name_as_agent_device_does()
    {
        var h = Harness.Create(options => options with { Platform = MobilePlatform.Android });
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("android", "emulator-5554", "test", true)));
        var lines = new List<string>();
        var result = await h.Engine.PrepareAsync(
            h.PrepareInfo(1, targetName: "android", log: lines.Add),
            CancellationToken.None
        );

        // The inventory names the device. The boot selects it by the id agent-device lists it under, an adb serial.
        Assert.Equal("1 booted android device(s); driving 1: test (emulator-5554)", lines[0]);
        JsonAssert.Args("""{"platform":"android","serial":"emulator-5554"}""", h.Fake.LastArgs("devices.boot"));
        Assert.Equal("emulator-5554", Harness.BindingOf(result).DeviceId);
        var worker = Harness.Create(options => options with { Platform = MobilePlatform.Android });
        await worker.Boot("android", 0, Harness.BindingOf(result));
        JsonAssert.Args("""{"platform":"android","serial":"emulator-5554"}""", worker.Fake.LastArgs("devices.boot"));

        var bySerial = Harness.Create(options =>
            options with
            {
                Device = "emulator-5556",
                Platform = MobilePlatform.Android,
            }
        );
        await bySerial.Boot("android");
        JsonAssert.Args("""{"platform":"android","serial":"emulator-5556"}""", bySerial.Fake.LastArgs("devices.boot"));
        var byName = Harness.Create(options => options with { Device = "Pixel_9", Platform = MobilePlatform.Android });
        await byName.Boot("android");
        JsonAssert.Args("""{"platform":"android","device":"Pixel_9"}""", byName.Fake.LastArgs("devices.boot"));
        var byUdid = Harness.Create(options => options with { Device = "2BBF3F07-AF66-4F95-82AB-BF442506FC89" });
        await byUdid.Boot();
        JsonAssert.Args(
            """{"platform":"ios","udid":"2BBF3F07-AF66-4F95-82AB-BF442506FC89"}""",
            byUdid.Fake.LastArgs("devices.boot")
        );
    }

    [Fact]
    public async Task Binds_a_configured_name_that_is_a_listed_device_id_as_that_id_on_both_platforms_case_aside_and_keeps_every_other_entry_a_name()
    {
        var listed = Inventory(
            ("android", "R58M12ABCDE", "Pixel 8", true),
            ("android", "1A2B3C4D", "Pixel 8", true),
            ("ios", "Pixel_9", "not android", true)
        );
        var h = Harness.Create(options =>
            options with
            {
                Devices = ["R58M12ABCDE", "1A2B3C4D", "Pixel_9"],
                Platform = MobilePlatform.Android,
            }
        );
        h.Fake.Respond(DeviceMethods.DevicesList, _ => listed);
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(3, targetName: "android"), CancellationToken.None);
        JsonAssert.Args("""{"platform":"android"}""", h.Fake.LastArgs("devices.list"));
        var bound = (result.Resources ?? []).Select(resource => resource.Binding!).ToList();
        Assert.Equal(3, bound.Count);
        Assert.Equal("R58M12ABCDE", bound[0].DeviceId);
        Assert.Null(bound[0].Device);
        Assert.Equal("1A2B3C4D", bound[1].DeviceId);
        Assert.Null(bound[1].Device);
        Assert.Equal("Pixel_9", bound[2].Device);
        Assert.Null(bound[2].DeviceId);
        var boots = h.Fake.Calls.Where(call => call.Method == "devices.boot").ToList();
        // Pixel_9 is no Android device's id, so it boots by name, once to learn the id it never reports.
        Assert.Equal(4, boots.Count);
        JsonAssert.Args("""{"platform":"android","serial":"R58M12ABCDE"}""", boots[0].Args);
        JsonAssert.Args("""{"platform":"android","serial":"1A2B3C4D"}""", boots[1].Args);
        JsonAssert.Args("""{"platform":"android","device":"Pixel_9"}""", boots[2].Args);
        JsonAssert.Args("""{"platform":"android","device":"Pixel_9"}""", boots[3].Args);

        // E2E_DEVICE takes a serial the same way.
        var flag = Harness.Create(options => options with { Platform = MobilePlatform.Android });
        flag.Fake.Respond(DeviceMethods.DevicesList, _ => listed);
        await flag.Engine.PrepareAsync(
            flag.PrepareInfo(
                1,
                targetName: "android",
                env: new Dictionary<string, string?> { [DevicePool.DeviceVariable] = "1A2B3C4D" }
            ),
            CancellationToken.None
        );
        JsonAssert.Args("""{"platform":"android","serial":"1A2B3C4D"}""", flag.Fake.LastArgs("devices.boot"));

        // agent-device lists a shut-down AVD under its AVD name, which is no serial: it boots by name.
        var avd = Harness.Create(options => options with { Device = "Pixel_8_Pro", Platform = MobilePlatform.Android });
        avd.Fake.Respond(DeviceMethods.DevicesList, _ =>
        {
            var withAvd = Inventory(("android", "Pixel_8_Pro", "Pixel_8_Pro", false));
            foreach (var device in listed)
            {
                withAvd.Insert(0, device!.DeepClone());
            }

            return withAvd;
        });
        await avd.Engine.PrepareAsync(avd.PrepareInfo(3, targetName: "android"), CancellationToken.None);
        JsonAssert.Args("""{"platform":"android","device":"Pixel_8_Pro"}""", avd.Fake.LastArgs("devices.boot"));

        // A physical iPhone is listed under its hardware UDID, in the current or the pre-2018 form, matched case aside.
        var physical = Harness.Create(options =>
            options with
            {
                Devices = ["00008030-001a2b3c0e12802e", "A1B2C3D4E5F60718293A4B5C6D7E8F9012345678", "iPhone"],
            }
        );
        physical.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(
                ("ios", "00008030-001A2B3C0E12802E", "iPhone", true),
                ("ios", "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678", "iPhone", true)
            )
        );
        await physical.Engine.PrepareAsync(physical.PrepareInfo(3), CancellationToken.None);
        var physicalBoots = physical.Fake.Calls.Where(call => call.Method == "devices.boot").ToList();
        // Two booted devices are named "iPhone", so that name boots once to learn its id, then again to warm.
        Assert.Equal(4, physicalBoots.Count);
        JsonAssert.Args("""{"platform":"ios","udid":"00008030-001A2B3C0E12802E"}""", physicalBoots[0].Args);
        JsonAssert.Args(
            """{"platform":"ios","udid":"a1b2c3d4e5f60718293a4b5c6d7e8f9012345678"}""",
            physicalBoots[1].Args
        );
        JsonAssert.Args("""{"platform":"ios","device":"iPhone"}""", physicalBoots[2].Args);
        JsonAssert.Args("""{"platform":"ios","device":"iPhone"}""", physicalBoots[3].Args);

        // A simulator UDID or an emulator serial needs no listing; a failed listing fails prepare, as discovery does.
        var direct = Harness.Create(options =>
            options with
            {
                Device = "emulator-5556",
                Platform = MobilePlatform.Android,
            }
        );
        await direct.Engine.PrepareAsync(direct.PrepareInfo(1, targetName: "android"), CancellationToken.None);
        Assert.DoesNotContain("devices.list", direct.Fake.Methods());
        var simulator = Harness.Create(options => options with { Device = "2BBF3F07-AF66-4F95-82AB-BF442506FC89" });
        await simulator.Engine.PrepareAsync(simulator.PrepareInfo(1), CancellationToken.None);
        Assert.DoesNotContain("devices.list", simulator.Fake.Methods());
        var offline = Harness.Create(options =>
            options with
            {
                Device = "R58M12ABCDE",
                Platform = MobilePlatform.Android,
            }
        );
        offline.Fake.Respond(DeviceMethods.DevicesList, _ => throw new InvalidOperationException("adb is missing"));
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            offline.Engine.PrepareAsync(offline.PrepareInfo(1, targetName: "android"), CancellationToken.None)
        );
        Assert.Contains("adb is missing", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("devices.boot", offline.Fake.Methods());
    }

    [Fact]
    public async Task Binds_the_one_device_E2E_DEVICE_names_over_a_configured_pool_or_the_booted_devices()
    {
        var env = new Dictionary<string, string?> { [DevicePool.DeviceVariable] = "iPhone 17 Pro" };
        foreach (string[]? configured in new string[]?[] { ["iPhone 16e", "iPad Pro 11-inch"], null })
        {
            var h = Harness.Create(options => configured is null ? options : options with { Devices = configured });
            h.Fake.Respond(DeviceMethods.DevicesList, _ =>
                Inventory(("ios", "U-16E", "iPhone 16e", true), ("ios", "U-17P", "iPhone 17 Pro", true))
            );
            var result = await h.Engine.PrepareAsync(h.PrepareInfo(2, env: env), CancellationToken.None);
            // One named device is one worker, whatever the run planned.
            Assert.Equal(1, result.Workers);
            JsonAssert.Args("""{"platform":"ios","udid":"U-17P"}""", h.Fake.LastArgs("devices.boot"));
        }

        // A blank one names nothing.
        var blank = Harness.Create(options => options with { Device = "iPhone 16e" });
        blank.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "U-16E", "iPhone 16e", true)));
        await blank.Engine.PrepareAsync(
            blank.PrepareInfo(1, env: new Dictionary<string, string?> { [DevicePool.DeviceVariable] = " " }),
            CancellationToken.None
        );
        JsonAssert.Args("""{"platform":"ios","udid":"U-16E"}""", blank.Fake.LastArgs("devices.boot"));
    }

    [Fact]
    public async Task Carries_the_configured_settle_window_on_back_and_none_when_settle_is_false_and_both_budgets_are_non_negative()
    {
        var slow = Harness.Create(options => options with { SettleMilliseconds = 600 });
        var slowSession = await slow.Boot();
        await slowSession.RestartAsync(CancellationToken.None);
        await slowSession.BackAsync(CancellationToken.None);
        JsonAssert.Args("""{"settle":true,"settleQuietMs":600}""", slow.Fake.LastArgs("command.back"));

        var none = Harness.Create(options => options with { Settle = false });
        var noneSession = await none.Boot();
        await noneSession.RestartAsync(CancellationToken.None);
        await noneSession.BackAsync(CancellationToken.None);
        JsonAssert.Args("{}", none.Fake.LastArgs("command.back"));

        Assert.Contains(
            "non-negative integer",
            Assert
                .Throws<ConfigurationException>(() =>
                    Harness.Create(options => options with { SettleMilliseconds = -1 })
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "non-negative integer",
            Assert
                .Throws<ConfigurationException>(() =>
                    Harness.Create(options => options with { TransitionMilliseconds = -5 })
                )
                .Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Rejects_a_blank_device_name_at_config_time()
    {
        Assert.Contains(
            "must not be blank",
            Assert
                .Throws<ConfigurationException>(() => Harness.Create(options => options with { Device = "" }))
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "must not be blank",
            Assert
                .Throws<ConfigurationException>(() =>
                    Harness.Create(options => options with { Devices = ["iPhone 17", " "] })
                )
                .Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Rejects_an_empty_pool_at_config_time()
    {
        Assert.Matches(
            "empty pool",
            Assert
                .Throws<ConfigurationException>(() => Harness.Create(options => options with { Devices = [] }))
                .Message
        );
    }

    [Fact]
    public void Takes_coordinates_on_Android_only_as_dp_or_px()
    {
        foreach (var (coordinates, shown) in new[] { ((MobileCoordinates)7, "7"), ((MobileCoordinates)(-1), "-1") })
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                Harness.Create(options => options with { Platform = MobilePlatform.Android, Coordinates = coordinates })
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Equal($"mobile: `coordinates` must be 'dp' or 'px', got {shown}", error.Message);
        }

        foreach (var coordinates in new[] { MobileCoordinates.Dp, MobileCoordinates.Px })
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                Harness.Create(options => options with { Platform = MobilePlatform.Ios, Coordinates = coordinates })
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Equal(
                "mobile: `coordinates` is Android only; iOS always uses points, so leave it out",
                error.Message
            );
        }
    }

    [Fact]
    public void Rejects_a_link_as_the_bundle_id_at_config_time_before_prepare_could_open_it_on_a_device()
    {
        foreach (
            var link in new[] { "file:///etc/passwd", "https://example.com/verify?token=s3cret", "myapp://orders/42" }
        )
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                MobileEngine.Validate(new MobileAppDeclaration { BundleId = link }, null, false, MobilePlatform.Ios)
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Contains("screen.navigate", error.Message, StringComparison.Ordinal);
        }

        var secret = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(
                new MobileAppDeclaration { BundleId = "https://example.com/verify?token=s3cret" },
                null,
                false,
                MobilePlatform.Ios
            )
        );
        Assert.DoesNotContain("s3cret", secret.Message, StringComparison.Ordinal);
        MobileEngine.Validate(new MobileAppDeclaration { BundleId = "Notes: Pro" }, null, false, MobilePlatform.Ios);
    }

    [Fact]
    public async Task Installs_nothing_on_its_own_device_installApp_with_no_path_installs_the_engine_build_and_pins_what_it_installed()
    {
        using var project = new TempBuilds();
        project.Create("build/App.app");
        project.Create("other/Other.app");
        var build = project.Full("build/App.app");
        var other = project.Full("other/Other.app");
        var h = Harness.Create(
            pinned: false,
            app: app => app with { AppPath = "./build/App.app" },
            projectRoot: project.Root
        );
        h.Fake.Respond(DeviceMethods.AppsInstall, _ => new JsonObject
        {
            ["app"] = build,
            ["appPath"] = build,
            ["platform"] = "ios",
            ["bundleId"] = "com.example.app",
        });
        var session = await h.Boot();
        Assert.Equal(["devices.boot"], h.Fake.Methods());

        Assert.Equal(new InstalledApp("com.example.app", "com.example.app"), await session.InstallAppAsync());
        JsonAssert.Args(
            JsonSerializer.Serialize(new { platform = "ios", appPath = build }),
            h.Fake.LastArgs("apps.install")
        );

        // From here on the installed bundle is the pinned app: app.open() launches it, reset clears it.
        await session.RestartAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"snapshot":false,"app":"com.example.app","platform":"ios","relaunch":true}""",
            h.Fake.LastArgs("apps.open")
        );
        await session.ClearStateAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"platform":"ios","setting":"permission","permission":"all","state":"reset","app":"com.example.app"}""",
            h.Fake.LastArgs("settings.update")
        );
        Assert.Single(Methods(h, "apps.install"));

        // A build named by path that is the engine's own counts the same. Another path pins nothing.
        await session.InstallAppAsync("build/App.app");
        JsonAssert.Args(
            JsonSerializer.Serialize(new { platform = "ios", appPath = build }),
            h.Fake.LastArgs("apps.install")
        );
        await session.InstallAppAsync("other/Other.app");
        JsonAssert.Args(
            JsonSerializer.Serialize(new { platform = "ios", appPath = other }),
            h.Fake.LastArgs("apps.install")
        );
        Assert.Equal("com.example.app", session.PinnedApp);
    }

    [Fact]
    public async Task Unpins_the_build_installApp_pinned_once_uninstallApp_removes_it()
    {
        var h = Harness.Create(pinned: false, app: app => app with { AppPath = "./build/App.app" });
        h.Fake.Respond(DeviceMethods.AppsInstall, _ => new JsonObject
        {
            ["app"] = "./build/App.app",
            ["appPath"] = "/project/build/App.app",
            ["platform"] = "ios",
            ["bundleId"] = "com.example.app",
            ["identifiers"] = new JsonObject(),
        });
        h.Fake.Respond(DeviceMethods.AppsUninstall, _ => new JsonObject
        {
            ["app"] = "com.example.app",
            ["wasInstalled"] = true,
        });
        var session = await h.Boot();
        await session.InstallAppAsync();
        Assert.Equal("com.example.app", session.PinnedApp);
        Assert.True(await session.UninstallAppAsync());
        JsonAssert.Args("""{"platform":"ios","app":"com.example.app"}""", h.Fake.LastArgs("apps.uninstall"));
        Assert.Null(session.PinnedApp);
        var refused = await Assert.ThrowsAsync<EngineException>(() => session.RestartAsync(CancellationToken.None));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("app.install()", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("apps.open", h.Fake.Methods());
    }

    [Fact]
    public async Task Unpins_by_the_id_agent_device_removed_when_uninstallApp_is_given_a_display_name()
    {
        var h = Harness.Create(pinned: false, app: app => app with { AppPath = "./build/App.app" });
        h.Fake.Respond(DeviceMethods.AppsInstall, _ => new JsonObject
        {
            ["app"] = "./build/App.app",
            ["appPath"] = "/project/build/App.app",
            ["platform"] = "ios",
            ["bundleId"] = "com.example.app",
            ["identifiers"] = new JsonObject(),
        });
        h.Fake.Respond(DeviceMethods.AppsUninstall, _ => new JsonObject
        {
            ["app"] = "Example",
            ["appId"] = "com.example.app",
            ["wasInstalled"] = true,
        });
        var session = await h.Boot();
        await session.InstallAppAsync();
        Assert.True(await session.UninstallAppAsync("Example"));
        Assert.Null(session.PinnedApp);
    }

    [Fact]
    public async Task Drops_a_handle_located_before_uninstallApp()
    {
        var h = Harness.Create();
        var session = await Screens.OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        h.Fake.Respond(DeviceMethods.AppsUninstall, _ => new JsonObject
        {
            ["app"] = "Example",
            ["appId"] = "com.apple.Preferences",
            ["wasInstalled"] = true,
        });
        var about = await Screens.Observed(session, "About");
        await session.UninstallAppAsync("Example");
        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None)
        );
        Assert.Equal("NODE_STALE", stale.Code);
    }

    [Fact]
    public async Task Drops_a_handle_when_the_session_knows_the_app_by_display_name_and_uninstallApp_gets_its_id()
    {
        var h = Harness.Create();
        var session = await Screens.OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var snapshot = FakeDeviceClient.SettingsSnapshot();
            snapshot.Remove("appBundleId");
            snapshot["appName"] = "Example";
            return snapshot;
        });
        h.Fake.Respond(DeviceMethods.AppsUninstall, _ => new JsonObject
        {
            ["app"] = "com.example.app",
            ["appId"] = "com.example.app",
            ["wasInstalled"] = true,
        });
        var about = await Screens.Observed(session, "About");
        await session.UninstallAppAsync("com.example.app");
        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None)
        );
        Assert.Equal("NODE_STALE", stale.Code);
        await session.CloseAppAsync();
        var closed = h.Fake.LastArgs("apps.close");
        Assert.NotEqual("Example", closed?["app"]?.GetValue<string>());
    }

    [Fact]
    public async Task Pins_the_package_an_Android_install_reports_and_refuses_the_build_path_as_an_app_id()
    {
        var h = Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            pinned: false,
            app: app => app with { AppPath = "./build/app.apk" }
        );
        h.Fake.Respond(DeviceMethods.AppsInstall, _ => new JsonObject
        {
            ["app"] = "/project/build/app.apk",
            ["appPath"] = "/project/build/app.apk",
            ["platform"] = "android",
            ["appId"] = "dev.example.app",
            ["package"] = "dev.example.app",
        });
        var session = await h.Boot();
        Assert.Equal(new InstalledApp("dev.example.app", "dev.example.app"), await session.InstallAppAsync());
        await session.RestartAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"snapshot":false,"app":"dev.example.app","platform":"android","relaunch":true}""",
            h.Fake.LastArgs("apps.open")
        );

        // agent-device 0.21.18 echoes the path as `app` when it cannot read the package. That path is not something `open` can launch.
        var unnamed = Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            pinned: false,
            app: app => app with { AppPath = "./build/app.apk" }
        );
        unnamed.Fake.Respond(DeviceMethods.AppsInstall, _ => new JsonObject
        {
            ["app"] = "/project/build/app.apk",
            ["appPath"] = "/project/build/app.apk",
            ["platform"] = "android",
        });
        var unnamedSession = await unnamed.Boot();
        var reported = await Assert.ThrowsAsync<EngineException>(() => unnamedSession.InstallAppAsync());
        Assert.Equal("ENGINE_FAILURE", reported.Code);
        Assert.Contains("reported no bundle id or package", reported.Message, StringComparison.Ordinal);
        Assert.Null(unnamedSession.PinnedApp);
        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            unnamedSession.RestartAsync(CancellationToken.None)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("app.install()", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("apps.open", unnamed.Fake.Methods());

        // An `app` passed in is what the build opens by, reported or not.
        Assert.Equal(
            new InstalledApp("dev.example.app"),
            await unnamedSession.InstallAppAsync(null, new InstallAppOptions { App = "dev.example.app" })
        );
        Assert.Equal("dev.example.app", unnamedSession.PinnedApp);
    }

    [Fact]
    public async Task Installs_the_engine_build_under_the_pinned_app_and_device_and_keeps_opening_the_pinned_app()
    {
        var h = Harness.Create(
            options => options with { Platform = MobilePlatform.Android, Device = "Pixel 8" },
            app: app => app with { BundleId = "com.example.app", AppPath = "/builds/app.apk" }
        );
        h.Fake.Respond(DeviceMethods.AppsInstall, _ => new JsonObject
        {
            ["app"] = "com.example.app",
            ["appPath"] = "/builds/app.apk",
            ["platform"] = "android",
        });
        var session = await h.Boot();
        await session.RestartAsync(CancellationToken.None);
        Assert.Equal(["devices.boot", "apps.open", "capture.snapshot"], h.Fake.Methods());
        await session.InstallAppAsync();
        JsonAssert.Args(
            """{"platform":"android","device":"Pixel 8","app":"com.example.app","appPath":"/builds/app.apk"}""",
            h.Fake.LastArgs("apps.install")
        );
        JsonAssert.Args(
            """{"snapshot":false,"app":"com.example.app","platform":"android","device":"Pixel 8","relaunch":true}""",
            h.Fake.LastArgs("apps.open")
        );
    }

    [Fact]
    public async Task Refuses_installApp_without_a_build_and_reports_a_build_that_does_not_install_as_the_install_step()
    {
        var none = Harness.Create();
        var noneSession = await none.Boot();
        var missing = await Assert.ThrowsAsync<EngineException>(() => noneSession.InstallAppAsync());
        Assert.Equal("INVALID_STATE", missing.Code);

        var h = Harness.Create(pinned: false, app: app => app with { AppPath = "./missing.app" });
        h.Fake.Respond(DeviceMethods.AppsInstall, _ =>
            throw new InvalidOperationException("no such file: missing.app")
        );
        var session = await h.Boot();
        var failed = await Assert.ThrowsAsync<EngineException>(() => session.InstallAppAsync());
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        Assert.Equal(["devices.boot", "apps.install"], h.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_a_second_startAttempt_while_one_runs_and_treats_cold_cleanup_as_a_no_op()
    {
        var h = Harness.Create();
        await h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await h.Engine.DisposeAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Empty(h.Fake.Methods());
        var session = await h.Boot();
        var second = await Assert.ThrowsAsync<EngineException>(() => h.Boot());
        Assert.Equal("INVALID_STATE", second.Code);

        // Another worker slot runs its own attempt, and the slot is free again once the attempt ended.
        await using var other = await h.Boot(workerSlot: 1);
        await session.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await using var next = await h.Boot();
    }

    [Fact]
    public async Task Gives_up_on_a_session_close_that_outlives_the_cleanup_budget()
    {
        var h = Harness.Create();
        h.Fake.RespondAsync(DeviceMethods.SessionsClose, (_, _) => new TaskCompletionSource<JsonNode?>().Task);
        var session = await h.Boot();
        using var exhausted = new CancellationTokenSource();
        await exhausted.CancelAsync();
        await session.CloseAsync(TimeSpan.Zero, exhausted.Token);
        Assert.Contains("sessions.close", h.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_an_open_whose_signal_already_aborted_taking_neither_the_workers_device_nor_another_one()
    {
        var h = Harness.Create(options => options with { Devices = ["iPhone 17", "iPhone 17 Pro"] });
        h.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17", "iPhone 17", true), ("ios", "U-17P", "iPhone 17 Pro", true))
        );
        var root = await StartedWorker(h);
        var calls = h.Fake.Calls.Count;
        var refused = await Assert.ThrowsAsync<EngineException>(() => StartAttempt(root, signal: new(true)));
        Assert.Equal("CANCELLED", refused.Code);
        Assert.False(refused.Retryable);
        Assert.Empty(h.Fake.Calls.Skip(calls));

        // The worker's own device is still free for the next open, and a second context beside it.
        var first = await StartAttempt(root);
        var cancelled = await Assert.ThrowsAsync<EngineException>(async () =>
            await StartAttempt(root, "a2", new(true))
        );
        Assert.Equal("CANCELLED", cancelled.Code);
        var second = await StartAttempt(root, "a3");
        Assert.Matches("-ctx-[0-9a-f]{8}$", h.Sessions[^1]);
        await EndAttempt(second);
        await EndAttempt(first);
    }

    [Fact]
    public async Task Boots_each_shut_down_simulator_of_the_pool_once_to_learn_its_id_when_two_contexts_open_at_once()
    {
        var h = Harness.Create(options => options with { Devices = ThreePhones });
        h.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(
                ("ios", "U-17", "iPhone 17", true),
                ("ios", "U-17P", "iPhone 17 Pro", false),
                ("ios", "U-AIR", "iPhone Air", false)
            )
        );
        var root = await StartedWorker(h);
        var first = await StartAttempt(root);
        var calls = h.Fake.Calls.Count;
        var sessions = h.Sessions.Count;
        var both = await Task.WhenAll(StartAttempt(root, "a2"), StartAttempt(root, "a3"));
        var (second, third) = (both[0], both[1]);

        // A name is reserved before its boot, so the second open moves on to the next one instead of booting the same simulator.
        Assert.Equal(2, h.Sessions.Skip(sessions).Count(session => Regex.IsMatch(session, "-boot-[0-9a-f]{8}$")));
        var booted = h
            .Fake.Calls.Skip(calls)
            .Where(call => call.Method == "devices.boot")
            .Select(call => call.Args?["device"]?.GetValue<string>())
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(["iPhone 17 Pro", "iPhone 17 Pro", "iPhone Air", "iPhone Air"], booted);
        await EndAttempt(second);
        await EndAttempt(third);
        await EndAttempt(first);
    }

    [Theory]
    [InlineData(1, true, "the boot that learns its id")]
    [InlineData(2, true, "the new surface's boot")]
    [InlineData(2, false, "the new surface's boot, which never answers")]
    public async Task Stops_a_second_context_opening_when_the_worker_is_disposed_during_what(
        int hung,
        bool answers,
        string what
    )
    {
        Assert.NotEmpty(what);
        var h = Harness.Create(options => options with { Devices = ["iPhone 17", "iPhone 17 Pro"] });
        h.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Inventory(("ios", "U-17", "iPhone 17", true), ("ios", "U-17P", "iPhone 17 Pro", false))
        );
        var root = await StartedWorker(h);
        var first = await StartAttempt(root);
        var boots = 0;
        var reached = new TaskCompletionSource();
        var finish = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);

        // The first boot of iPhone 17 Pro learns its id inside the pool's acquire; the second is the new surface's start.
        h.Fake.RespondAsync(DeviceMethods.DevicesBoot, (args, _) =>
        {
            if (args?["device"]?.GetValue<string>() != "iPhone 17 Pro" || Interlocked.Increment(ref boots) != hung)
            {
                return Task.FromResult<JsonNode?>(new JsonObject());
            }

            reached.TrySetResult();
            return finish.Task;
        });
        var opening = StartAttempt(root, "a2");
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await root.DisposeAsync();
        if (answers)
        {
            finish.TrySetResult(new JsonObject());
        }

        var stopped = await Assert.ThrowsAsync<EngineException>(() => opening);
        Assert.Equal("INVALID_STATE", stopped.Code);
        Assert.Equal("this mobile worker was disposed while a context opened on it", stopped.Message);
        var late = await Assert.ThrowsAsync<EngineException>(async () => await StartAttempt(root, "a3"));
        Assert.Equal("INVALID_STATE", late.Code);
    }

    [Fact]
    public async Task Binds_a_worker_to_the_device_E2E_DEVICE_names_and_a_second_context_to_another_free_one()
    {
        var h = Harness.Create(options => options with { Device = null, Devices = null });
        h.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("ios", "A", "A", true), ("ios", "B", "B", true)));
        h.Fake.Respond(DeviceMethods.DevicesBoot, args => new JsonObject
        {
            ["id"] = args?["udid"]?.GetValue<string>() ?? args?["device"]?.GetValue<string>() ?? "A",
        });
        var root = await TestWorker.StartAsync(
            h,
            env: new Dictionary<string, string?> { [DevicePool.DeviceVariable] = "A" }
        );
        var first = await StartAttempt(root);
        JsonAssert.Args(
            """{"platform":"ios","udid":"A"}""",
            h.Fake.Calls.First(call => call.Method == "devices.boot").Args
        );

        // The variable names the run's device, which the worker holds: a second context takes from the configured pool.
        var second = await StartAttempt(root, "a2");
        Assert.Equal("B", h.Fake.Calls.Last(call => call.Method == "devices.boot").Args?["udid"]?.GetValue<string>());
        await EndAttempt(second);
        await EndAttempt(first);
    }

    [Fact]
    public async Task Starts_a_worker_without_prepare_on_the_first_device_no_other_session_holds_under_a_run_id_of_its_own()
    {
        static JsonObject Booted(string id, string name, string? claimedBy = null)
        {
            var device = new JsonObject
            {
                ["platform"] = "ios",
                ["id"] = id,
                ["name"] = name,
                ["booted"] = true,
            };
            if (claimedBy is not null)
            {
                device["claimedBy"] = new JsonObject { ["session"] = claimedBy };
            }

            return device;
        }

        // A nested launch() or another run holds iPhone 17 under a session of its own.
        var h = Harness.Create(options => options with { Devices = ["iPhone 17", "iPhone 17 Pro"] });
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
            Booted("U-17", "iPhone 17", "e2e-other-0"),
            Booted("U-17P", "iPhone 17 Pro")
        ));
        var worker = await TestWorker.StartAsync(h, runId: "");
        var handle = await StartAttempt(worker);
        Assert.Matches($"^e2e-{SessionNames.Owner}-[0-9a-f_]{{36}}-t[0-9a-f]{{8}}-0$", h.Sessions[^1]);
        JsonAssert.Args("""{"platform":"ios","udid":"U-17P"}""", h.Fake.LastArgs("devices.boot"));
        await EndAttempt(handle);

        var held = Harness.Create(options => options with { Devices = ["iPhone 17", "iPhone 17 Pro"] });
        held.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
            Booted("U-17", "iPhone 17", "e2e-other-0"),
            Booted("U-17P", "iPhone 17 Pro", "e2e-other-1")
        ));
        var none = await TestWorker.StartAsync(held, runId: "");
        var failed = await Assert.ThrowsAsync<EngineException>(() => StartAttempt(none));
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        Assert.Contains("no free ios device for this worker", failed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_context_device_members_kept_past_their_handle_with_INVALID_STATE_instead_of_driving_the_next_handle()
    {
        var h = Harness.Create();
        var first = await h.Boot();
        var device = first.Device;
        await device.HomeAsync();
        await first.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        var next = await h.Boot();
        var homes = h.Fake.Methods().Count(method => method == "command.home");
        var stale = await Assert.ThrowsAsync<EngineException>(() => device.HomeAsync());
        Assert.Equal("INVALID_STATE", stale.Code);
        Assert.Equal("INVALID_STATE", Assert.Throws<EngineException>(() => device.UnstableRaw).Code);
        Assert.Equal(homes, h.Fake.Methods().Count(method => method == "command.home"));

        // The live handle's own device still drives it.
        await next.Device.HomeAsync();
        Assert.Equal(homes + 1, h.Fake.Methods().Count(method => method == "command.home"));
    }

    private static AgentDeviceError NotRunning() =>
        new(
            "COMMAND_FAILED",
            "app 'com.apple.Preferences' is not running",
            new Dictionary<string, object?> { ["runnerErrorCode"] = "APP_NOT_RUNNING" }
        );

    private static JsonObject SparseScreen() =>
        new()
        {
            ["nodes"] = new JsonArray(new JsonObject { ["ref"] = "@e1", ["type"] = "application" }),
            ["snapshotQuality"] = new JsonObject { ["state"] = "sparse" },
        };

    private static OperationContext OpenWithin(TimeSpan timeout, CancellationToken signal = default) =>
        new(OperationOrigin.Test) { Timeout = timeout, Signal = signal };

    [Fact]
    public async Task App_open_fails_at_once_on_a_non_transient_readiness_snapshot_error()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            throw new AgentDeviceError(
                "COMMAND_FAILED",
                "runner unresponsive",
                new Dictionary<string, object?> { ["runnerErrorCode"] = "RUNNER_WEDGED" }
            )
        );
        var session = await h.Boot();
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.RestartAsync(OpenWithin(Time.Unbounded), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("The app is fine", failure.Message, StringComparison.Ordinal);
        Assert.Equal(["devices.boot", "apps.open", "capture.snapshot"], h.Fake.Methods());
    }

    [Theory]
    [InlineData(MobilePlatform.Ios, "ios")]
    [InlineData(MobilePlatform.Android, "android")]
    [InlineData(MobilePlatform.Ios, "presentation")]
    public async Task App_open_retries_transient_startup_snapshot_failures_iOS_APP_NOT_RUNNING_Android_unreadable_presentation_and_clears_launching(
        MobilePlatform platform,
        string kind
    )
    {
        Func<AgentDeviceError> retry = kind switch
        {
            "ios" => NotRunning,
            "android" => () =>
                new AgentDeviceError(
                    "COMMAND_FAILED",
                    "empty helper output",
                    new Dictionary<string, object?> { ["androidSnapshotHelperFailureReason"] = "empty-helper-output" }
                ),
            _ => () =>
                new AgentDeviceError(
                    "IOS_SNAPSHOT_ENGINE_FAILED",
                    "invalid viewport",
                    new Dictionary<string, object?> { ["reason"] = "invalid-viewport" }
                ),
        };
        var h = Harness.Create(options => options with { Platform = platform });
        var snapshots = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            snapshots++;
            return snapshots <= 2 ? throw retry() : FakeDeviceClient.SettingsSnapshot();
        });
        var session = await h.Boot();
        await session.RestartAsync(OpenWithin(TimeSpan.FromSeconds(2)), CancellationToken.None);
        Assert.Equal(3, snapshots);
        JsonAssert.Args("""{"interactiveOnly":true}""", h.Fake.LastArgs(DeviceMethods.CaptureSnapshot));

        // Once app.open() confirmed readability, a later APP_NOT_RUNNING is a real exit, not startup.
        if (kind == "ios")
        {
            h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => throw NotRunning());
            var about = LocatorExpression.For("text", TextMatch.FromString("About"), new TextMatchOptions(), "value");
            var exited = await Assert.ThrowsAsync<EngineException>(() =>
                session.LocateAsync(about, TimeSpan.FromSeconds(5), CancellationToken.None)
            );
            Assert.Equal("ENGINE_FAILURE", exited.Code);
        }

        await session.DisposeAsync();
    }

    [Fact]
    public async Task Retries_an_incomplete_Android_capture_only_while_opening_without_launching_the_app_twice()
    {
        const string errorType =
            "com.callstack.agentdevice.snapshothelper.AccessibilityCaptureStabilizer$IncompleteCaptureException";
        // Instrumentation reports the exception directly. The helper session nests it.
        var shapes = new[]
        {
            new Dictionary<string, object?> { ["errorType"] = errorType },
            new Dictionary<string, object?>
            {
                ["helper"] = new Dictionary<string, object?> { ["errorType"] = errorType },
            },
        };
        foreach (var details in shapes)
        {
            var h = Harness.Create(options => options with { Platform = MobilePlatform.Android });
            var incomplete = new AgentDeviceError(
                "COMMAND_FAILED",
                "Android accessibility capture remained incomplete after 500 ms",
                details
            );
            var reads = 0;
            h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
                ++reads == 2 ? FakeDeviceClient.SettingsSnapshot() : throw incomplete
            );
            var session = await h.Boot();
            await session.RestartAsync(OpenWithin(TimeSpan.FromSeconds(2)), CancellationToken.None);
            Assert.Single(h.Fake.Methods(), method => method == DeviceMethods.AppsOpen);

            // A failed capture must never count as an empty screen for a negative assertion.
            var about = LocatorExpression.For("text", TextMatch.FromString("About"), new TextMatchOptions(), "value");
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                session.LocateAsync(about, TimeSpan.FromSeconds(5), CancellationToken.None)
            );
            Assert.Equal("ENGINE_FAILURE", failure.Code);
            await session.DisposeAsync();
        }
    }

    [Fact]
    public async Task App_open_retries_a_deferred_sparse_snapshot_on_iOS_and_still_opens_a_permanently_sparse_screen()
    {
        var h = Harness.Create();
        var session = await h.Boot();
        var calls = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            ++calls == 1 ? SparseScreen() : FakeDeviceClient.SettingsSnapshot()
        );
        await session.RestartAsync(OpenWithin(TimeSpan.FromSeconds(10)), CancellationToken.None);
        Assert.Equal(2, calls);

        // Permanently sparse screen retries then returns instead of failing app.open().
        var sparseCalls = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            sparseCalls++;
            return SparseScreen();
        });
        await session.RestartAsync(OpenWithin(TimeSpan.FromSeconds(10)), CancellationToken.None);
        Assert.Equal(3, sparseCalls);

        // A transient APP_NOT_RUNNING followed by a sparse capture clears the old error so sparse retry proceeds cleanly.
        var mixedCalls = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => ++mixedCalls switch
            {
                1 => throw NotRunning(),
                2 => SparseScreen(),
                _ => FakeDeviceClient.SettingsSnapshot(),
            });
        await session.RestartAsync(OpenWithin(TimeSpan.FromSeconds(2)), CancellationToken.None);
        Assert.Equal(3, mixedCalls);
    }

    [Fact]
    public async Task App_open_aborts_the_SDK_request_on_a_stalled_capture_so_the_worker_can_open_a_new_handle_cleanly()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        var aborted = false;
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, token) =>
        {
            var stalled = new TaskCompletionSource<JsonNode?>();
            token.Register(() =>
            {
                aborted = true;
                stalled.TrySetCanceled(token);
            });
            sent.TrySetResult();
            return stalled.Task;
        });
        var first = await h.Boot();
        var stalledOpen = first.RestartAsync(OpenWithin(TimeSpan.FromMilliseconds(350)), CancellationToken.None);

        // The budget is spent only once the capture is sent, so a loaded runner cannot run it out before there is a request to abort.
        await sent.Task;
        await h.Clock.SpendUntil(stalledOpen, TimeSpan.FromMilliseconds(20));
        var failure = await Assert.ThrowsAsync<EngineException>(() => stalledOpen);
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains(
            "launched the app, but its screen could not be read before the timeout",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.True(aborted);
        await first.DisposeAsync();

        // Worker reuse succeeds immediately because the timed-out capture left nothing in flight.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        var second = await h.Boot();
        await second.RestartAsync(OperationContext.Test, CancellationToken.None);
    }

    [Fact]
    public async Task App_open_anchors_the_10_s_APP_NOT_RUNNING_cap_at_the_first_failure_and_lets_slow_Android_launch_screens_use_the_full_timeout()
    {
        // A slow 9.8 s first capture ending in APP_NOT_RUNNING still gets retries instead of failing immediately.
        var ios = Harness.Create();
        var iosCalls = 0;
        ios.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (++iosCalls == 1)
            {
                ios.Clock.Spend(TimeSpan.FromMilliseconds(9_800));
                throw NotRunning();
            }

            return FakeDeviceClient.SettingsSnapshot();
        });
        var iosSession = await ios.Boot();
        await iosSession.RestartAsync(OpenWithin(TimeSpan.FromSeconds(25)), CancellationToken.None);
        Assert.Equal(2, iosCalls);
        await iosSession.DisposeAsync();

        // An Android app with content-poor-app-window for 12 s succeeds when app.open({ timeout: 20_000 }) allows it.
        var android = Harness.Create(options => options with { Platform = MobilePlatform.Android });
        var start = android.Clock.GetUtcNow();
        android.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            android.Clock.GetUtcNow() - start < TimeSpan.FromSeconds(12)
                ? throw new AgentDeviceError(
                    "COMMAND_FAILED",
                    "content-poor window",
                    new Dictionary<string, object?>
                    {
                        ["androidSnapshotHelperFailureReason"] = "content-poor-app-window",
                    }
                )
                : FakeDeviceClient.SettingsSnapshot()
        );
        var androidSession = await android.Boot();
        await androidSession.RestartAsync(OpenWithin(TimeSpan.FromSeconds(20)), CancellationToken.None);
        await androidSession.DisposeAsync();
    }

    [Fact]
    public async Task App_open_bounds_a_stalled_first_capture_and_slow_retry_before_a_deadline_bound_signal_aborts()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;

        // The fake answers without a hop, so a read it answers leaves no wait behind for the clock to fire.
        h.Fake.Immediate = true;

        // Stalled first capture outlasts app.open({ timeout: 350 }).
        var stalledRead = new TaskCompletionSource();
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            stalledRead.TrySetResult();
            return new TaskCompletionSource<JsonNode?>().Task;
        });
        await using var session = await h.Boot();
        using (var firstTimeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(350), h.Clock))
        {
            var stalled = session.RestartAsync(
                new OperationContext(OperationOrigin.Test)
                {
                    Signal = firstTimeout.Token,
                    TimeoutSignal = firstTimeout.Token,
                    Timeout = TimeSpan.FromMilliseconds(350),
                },
                firstTimeout.Token
            );
            await h.Clock.FireWaitOn(stalledRead.Task, stalled);
            var first = await Assert.ThrowsAsync<EngineException>(() => stalled);
            Assert.Equal("ENGINE_FAILURE", first.Code);
            Assert.Contains(
                "launched the app, but its screen could not be read before the timeout",
                first.Message,
                StringComparison.Ordinal
            );
        }

        // Transient error followed by a slow retry reports the startup error before the deadline signal aborts.
        var retryCalls = 0;
        var stuckRead = new TaskCompletionSource();
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            if (++retryCalls == 1)
            {
                throw NotRunning();
            }

            stuckRead.TrySetResult();
            return new TaskCompletionSource<JsonNode?>().Task;
        });
        using var retryTimeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(350), h.Clock);
        var stuck = session.RestartAsync(
            new OperationContext(OperationOrigin.Test)
            {
                Signal = retryTimeout.Token,
                TimeoutSignal = retryTimeout.Token,
                Timeout = TimeSpan.FromMilliseconds(350),
            },
            retryTimeout.Token
        );
        await h.Clock.FireWaitOn(stuckRead.Task, stuck);
        var second = await Assert.ThrowsAsync<EngineException>(() => stuck);
        Assert.Equal("ENGINE_FAILURE", second.Code);
        Assert.Contains("launched the app, but its screen stayed unreadable", second.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task App_open_caps_transient_startup_retries_at_10_s_instead_of_burning_a_60_s_test_timeout()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => throw NotRunning());
        var session = await h.Boot();
        var started = h.Clock.GetUtcNow();
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.RestartAsync(OpenWithin(TimeSpan.FromSeconds(60)), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains(
            "launched the app, but its screen stayed unreadable",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.True(h.Clock.GetUtcNow() - started <= TimeSpan.FromSeconds(11));
    }

    [Fact]
    public async Task App_open_does_not_dispatch_a_readiness_snapshot_on_a_new_handle_if_disposed_and_reopened_during_retry_sleep()
    {
        var h = Harness.Create();
        var snapshots = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            ++snapshots == 1 ? throw NotRunning() : FakeDeviceClient.SettingsSnapshot()
        );
        var sleeping = new TaskCompletionSource();
        var wake = new TaskCompletionSource();
        h.Waits.Wait = (_, _) =>
        {
            sleeping.TrySetResult();
            return wake.Task;
        };
        var first = await h.Boot();
        var opening = first.RestartAsync(OpenWithin(TimeSpan.FromSeconds(5)), CancellationToken.None);
        await sleeping.Task;
        await first.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await h.Boot();
        wake.SetResult();
        var failure = await Assert.ThrowsAsync<EngineException>(() => opening);
        Assert.Equal("INVALID_STATE", failure.Code);
        Assert.Equal(1, snapshots);
    }

    [Fact]
    public async Task App_open_stops_retrying_and_stops_taking_snapshots_on_caller_cancellation()
    {
        var h = Harness.Create();
        var snapshots = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            ++snapshots == 1 ? throw NotRunning() : FakeDeviceClient.SettingsSnapshot()
        );
        var sleeping = new TaskCompletionSource();
        h.Waits.Wait = async (_, token) =>
        {
            sleeping.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
        };
        var session = await h.Boot();
        using var controller = new CancellationTokenSource();
        var opening = session.RestartAsync(OpenWithin(TimeSpan.FromSeconds(5), controller.Token), controller.Token);
        await sleeping.Task;
        await controller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
        Assert.Equal(1, snapshots);
    }
}
