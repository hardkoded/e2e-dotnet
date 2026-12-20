// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile.Tests.EnginePoolRefusals;

/// <summary>
/// A device agent-device refuses because another session holds it, over a scripted client: in <c>prepare</c>, a local slot moves to
/// the next free device, keeps its device when the refusal ends with its command, or is dropped; a lease and a slot no device was
/// found for are never moved. Upstream's <c>describe('a device another agent-device session holds')</c> of
/// <c>engine-pool-refusals.test.ts</c>.
/// </summary>
public sealed class ADeviceAnotherAgentDeviceSessionHoldsTests
{
    private const string NoneFree =
        "no other ios device in the pool is free for worker slot 0: boot another one, or name a free device";

    /// <summary>The same, for a device a session the user opened holds, which a run can attach to.</summary>
    private const string NoneFreeAttach =
        "no other ios device in the pool is free for worker slot 0: boot another one, name a free device, or run inside a holding session with `AGENT_DEVICE_SESSION=<name>`";

    private static readonly JsonArray Free = [Device("A"), Device("B"), Device("C")];

    private static JsonObject Device(string id, bool booted = true, string? claimedBy = null)
    {
        var device = new JsonObject
        {
            ["platform"] = "ios",
            ["id"] = id,
            ["name"] = id,
            ["booted"] = booted,
        };
        if (claimedBy is not null)
        {
            device["claimedBy"] = new JsonObject { ["session"] = claimedBy };
        }

        return device;
    }

    private static JsonObject Opened(string session = "s") =>
        new()
        {
            ["session"] = session,
            ["appName"] = "Settings",
            ["appBundleId"] = "com.apple.Preferences",
            ["identifiers"] = new JsonObject(),
        };

    /// <summary>The devices a run's workers drive, by id, as JSON.</summary>
    private static string Ids(params string[] devices) => JsonSerializer.Serialize(devices);

    // agent-device refuses a device another live session holds in three shapes: a claim names the holder in
    // `owner.session`, a session of the same daemon in `session`, and a workspace session in `session`.
    private static AgentDeviceError Claimed(string id, string session = "e2e-other") =>
        new(
            "DEVICE_IN_USE",
            $"ios device {id} is owned by session \"{session}\" in workspace \"/w\".",
            new Dictionary<string, object?>
            {
                ["reason"] = "DEVICE_CLAIM_LIVE_OWNER",
                ["owner"] = new Dictionary<string, object?> { ["session"] = session, ["workspace"] = "/w" },
                ["dispatched"] = "no",
            }
        );

    private static AgentDeviceError InSession(string id) =>
        new(
            "DEVICE_IN_USE",
            "Device is already in use by session \"e2e-other\".",
            new Dictionary<string, object?>
            {
                ["session"] = "e2e-other",
                ["deviceId"] = id,
                ["dispatched"] = "no",
            }
        );

    private static AgentDeviceError InWorkspace(string id) =>
        new(
            "DEVICE_IN_USE",
            "Device is already in use by workspace session \"e2e-other\".",
            new Dictionary<string, object?>
            {
                ["reason"] = "WORKSPACE_SESSION_SCOPE_CONFLICT",
                ["session"] = "e2e-other",
                ["deviceId"] = id,
                ["dispatched"] = "no",
            }
        );

    // One command's own claim (`transient:<command>`), which ends with the command.
    private static AgentDeviceError Transient(string id) =>
        new(
            "DEVICE_IN_USE",
            $"ios device {id} is owned by session \"transient:prepare\" in workspace \"/elsewhere\".",
            new Dictionary<string, object?>
            {
                ["reason"] = "DEVICE_CLAIM_LIVE_OWNER",
                ["owner"] = new Dictionary<string, object?>
                {
                    ["session"] = "transient:prepare",
                    ["workspace"] = "/elsewhere",
                },
                ["dispatched"] = "no",
            }
        );

    private static Func<JsonObject?, JsonNode?> Refuse(
        Func<string, AgentDeviceError> refusal,
        string[] refused,
        Func<JsonNode?>? answer = null
    ) =>
        args =>
        {
            var id = args?["udid"]?.GetValue<string>() ?? "?";
            return refused.Contains(id) ? throw refusal(id) : answer?.Invoke() ?? new JsonObject();
        };

    private sealed class ToyCloud : IDeviceProvider
    {
        public string Name => "toy-cloud";

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(
                new DeviceLease
                {
                    Id = $"lease-{request.Slot}",
                    Daemon = new DeviceDaemon("https://0.example"),
                    DeviceId = "A",
                }
            );

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }

    /// <summary>One scripted client per session, as agent-device gives each its own, so a finish is read by the sessions it closed.</summary>
    private sealed class Pool
    {
        private readonly List<(string Session, FakeDeviceClient Fake)> _clients = [];
        private readonly MobileEngineAdapter _engine;
        private readonly MobileAppDeclaration _app = new() { BundleId = "Settings" };

        public Pool(Action<FakeDeviceClient, string> script, Func<MobileOptions, MobileOptions>? configure = null)
        {
            var options = new MobileOptions
            {
                Platform = MobilePlatform.Ios,
                TargetName = "ios",
                App = _app,
            };
            options = configure?.Invoke(options) ?? options;
            _engine = new MobileEngineAdapter(options, (session, _) =>
            {
                var fake = new FakeDeviceClient();
                script(fake, session);
                lock (_clients)
                {
                    _clients.Add((session, fake));
                }

                return fake;
            });
        }

        public List<string> Lines { get; } = [];

        /// <summary>The pool the engine serves.</summary>
        public DevicePool DevicePool => _engine.Pool;

        /// <summary>The run's environment prepare left for the workers.</summary>
        public IReadOnlyDictionary<string, string?> Env => _env;

        private IReadOnlyDictionary<string, string?> _env = new Dictionary<string, string?>();

        /// <summary>The ids of the devices the last prepare bound.</summary>
        public List<string> Bound { get; } = [];

        /// <summary>Starts the worker of slot 0 on what prepare left, as upstream's <c>h.start({ worker })</c> does, and gives the <c>devices.boot</c> request it sent.</summary>
        public async Task<JsonObject?> StartWorkerAsync()
        {
            var before = _clients.Count;
            await using var session = await _engine.StartAsync(
                new MobileStartInfo
                {
                    RunId = "run-1",
                    AttemptId = Guid.NewGuid().ToString("n"),
                    TargetName = "ios",
                    WorkerSlot = 0,
                    ProjectRoot = Harness.ProjectRoot,
                    Env = _env,
                    ActionTimeout = E2EDefaults.ActionTimeout,
                },
                CancellationToken.None
            );
            lock (_clients)
            {
                return _clients
                    .Skip(before)
                    .Select(client => client.Fake.LastArgs(DeviceMethods.DevicesBoot))
                    .LastOrDefault(args => args is not null);
            }
        }

        /// <summary>Starts the worker of slot 0 on what prepare left, then a second context beside it, as upstream's <c>h.open()</c> twice does.</summary>
        public async Task<(EngineHandle Root, EngineHandle Second)> StartWithSecondContextAsync()
        {
            async Task<EngineHandle> Started(EngineHandle? parent, string id)
            {
                var handle = parent is null ? MobileEngine.BuildEngine(_engine.Runtime) : parent.Sibling!();
                await handle.Init!(
                    new EngineInitInfo
                    {
                        RunId = "run-1",
                        TargetName = "ios",
                        WorkerSlot = 0,
                        Env = _env,
                        ProjectRoot = Harness.ProjectRoot,
                        Log = Lines.Add,
                    }
                );
                await handle.StartAttempt!(
                    new EngineAttemptContext
                    {
                        AttemptId = id,
                        ArtifactsDir = Path.Combine(Harness.ProjectRoot, "artifacts"),
                        ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
                        AppLog = _ => { },
                        Navigation = _ => { },
                        Environment = _ => { },
                    }
                );
                return handle;
            }

            var root = await Started(null, "a1");
            return (root, await Started(root, "a2"));
        }

        public string? LastBootedUdid()
        {
            lock (_clients)
            {
                return _clients
                    .Select(client => client.Fake.LastArgs(DeviceMethods.DevicesBoot))
                    .LastOrDefault(args => args is not null)
                    ?["udid"]?.GetValue<string>();
            }
        }

        public string LastSession()
        {
            lock (_clients)
            {
                return _clients[^1].Session;
            }
        }

        public async Task<string> PrepareAsync(int maxWorkers = 1, IReadOnlyDictionary<string, string?>? env = null)
        {
            try
            {
                var result = await _engine.PrepareAsync(Info(maxWorkers, env), CancellationToken.None);
                _env = result.Env.ToDictionary(pair => pair.Key, pair => (string?)pair.Value);
                var bound = DeviceBindings.Decode(result.Env.GetValueOrDefault(DeviceBindings.Variable("ios")));
                Bound.Clear();
                Bound.AddRange((bound ?? []).Select(binding => binding.DeviceId ?? binding.Device ?? ""));
                return Ids([.. (bound ?? []).Select(binding => binding.DeviceId ?? binding.Device ?? "")]);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                return $"rejected: {error.Message}";
            }
        }

        /// <summary>The sessions the finish closed, sorted: each warm-up a slot abandoned was closed when it moved.</summary>
        public async Task<List<string>> ClosedAsync()
        {
            await _engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
            lock (_clients)
            {
                return
                [
                    .. _clients
                        .SelectMany(client =>
                            client
                                .Fake.Methods()
                                .Where(method => method == DeviceMethods.SessionsClose)
                                .Select(_ => client.Session)
                        )
                        .Order(StringComparer.Ordinal),
                ];
            }
        }

        public int Calls(string method)
        {
            lock (_clients)
            {
                return _clients.Sum(client => client.Fake.Methods().Count(name => name == method));
            }
        }

        public async Task<string> PrepareReservedAsync(int maxWorkers, IEnumerable<string> reservedResources)
        {
            var result = await _engine.PrepareAsync(
                Info(maxWorkers) with
                {
                    ReservedDevices = DevicePool.Reservations(reservedResources),
                },
                CancellationToken.None
            );
            _env = result.Env.ToDictionary(pair => pair.Key, pair => (string?)pair.Value);
            var bound = DeviceBindings.Decode(result.Env.GetValueOrDefault(DeviceBindings.Variable("ios")));
            Bound.Clear();
            Bound.AddRange((bound ?? []).Select(binding => binding.DeviceId ?? binding.Device ?? ""));
            return Ids([.. Bound]);
        }

        private MobilePrepareInfo Info(int maxWorkers, IReadOnlyDictionary<string, string?>? env = null) =>
            new()
            {
                RunId = "run-1",
                TargetName = "ios",
                ProjectRoot = Harness.ProjectRoot,
                Slots = maxWorkers,
                Env = env ?? new Dictionary<string, string?>(),
                App = _app,
                Log = Lines.Add,
            };
    }

    [Fact]
    public async Task Names_a_session_the_rollback_could_not_close_once_beside_the_boot_refusal_with_the_recovery()
    {
        var pool = new Pool(
            (fake, _) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Device("A")));
                fake.Respond(DeviceMethods.DevicesBoot, Refuse(id => Claimed(id), ["A"]));
                fake.Respond(DeviceMethods.SessionsClose, _ =>
                    throw new AgentDeviceError("COMMAND_FAILED", "close refused")
                );
            }
        );
        var session = Harness.SessionFor("ios", 0);
        var text = await pool.PrepareAsync();
        Assert.Matches("^rejected: boot failed: ios device A is owned by session", text);
        Assert.Contains(
            $"\nagent-device could not close session \"{session}\" (close refused). Release each held device with `npx agent-device close --session <name>`",
            text,
            StringComparison.Ordinal
        );
        Assert.Equal(2, text.Split(session).Length);
    }

    [Fact]
    public async Task Opens_a_second_context_on_the_next_device_another_session_does_not_hold()
    {
        var pool = new Pool(
            (fake, _) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ => Free.DeepClone());
                fake.Respond(DeviceMethods.DevicesBoot, args =>
                    args?["udid"]?.GetValue<string>() == "B"
                        ? throw Claimed("B")
                        : new JsonObject { ["id"] = args?["udid"]?.GetValue<string>(), ["device"] = "iPhone" }
                );
            },
            options => options with { Devices = ["A", "B", "C"] }
        );
        Assert.Equal(Ids("A"), await pool.PrepareAsync());
        var (root, second) = await pool.StartWithSecondContextAsync();
        Assert.Contains("B is held by agent-device session \"e2e-other\"; trying the next free device", pool.Lines);
        Assert.Equal("C", pool.LastBootedUdid());
        Assert.Matches($"^{Regex.Escape(Harness.SessionFor("ios", 0))}-ctx-[0-9a-f]{{8}}\\z", pool.LastSession());
        await second.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
        await root.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
    }

    private static bool Reserved(List<string> reserved, string device)
    {
        reserved.Add(device);
        return true;
    }

    [Fact]
    public async Task Moves_a_local_slot_refused_at_the_boot_or_the_runner_start_to_a_free_device_and_closes_every_session_it_warmed()
    {
        foreach (
            var (method, refusal) in new (string, Func<string, AgentDeviceError>)[]
            {
                (DeviceMethods.DevicesBoot, id => Claimed(id)),
                (DeviceMethods.CommandPrepare, InSession),
                (DeviceMethods.CommandPrepare, InWorkspace),
            }
        )
        {
            var pool = new Pool(
                (fake, _) =>
                {
                    // B is claimed by another session, so the slot passes over it to C without trying it.
                    fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
                        Device("A"),
                        Device("B", claimedBy: "e2e-elsewhere-0"),
                        Device("C")
                    ));
                    fake.Respond(method, Refuse(refusal, ["A"]));
                }
            );
            Assert.Equal(Ids("C"), await pool.PrepareAsync());
            Assert.Contains("A is held by agent-device session \"e2e-other\"; trying the next free device", pool.Lines);
            Assert.Contains("slot 0 drives C instead", pool.Lines);

            // The slot's session is named after the target and the slot, on A and then on C; each warm-up is closed.
            Assert.Equal([Harness.SessionFor("ios", 0), Harness.SessionFor("ios", 0)], await pool.ClosedAsync());
        }

        // A configured pool moves to its next entry too, a device no other slot drives.
        var configured = new Pool(
            (fake, _) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ => Free.DeepClone());
                fake.Respond(DeviceMethods.DevicesBoot, Refuse(id => Claimed(id), ["B"]));
            },
            options => options with { Devices = ["A", "B", "C"] }
        );
        Assert.Equal(Ids("A", "C"), await configured.PrepareAsync(2));
    }

    [Fact]
    public async Task Keeps_a_device_a_short_lived_command_refused_after_the_boot_when_none_other_is_free_and_drops_a_slot_whose_boot_was_refused()
    {
        var cases = new (string Method, JsonArray Devices, int MaxWorkers, string Expected)[]
        {
            (DeviceMethods.CommandPrepare, [Device("A")], 1, Ids("A")),
            (DeviceMethods.CommandPrepare, [Device("A"), Device("B")], 1, Ids("B")),
            (DeviceMethods.CommandPrepare, [Device("A"), Device("B")], 2, Ids("A", "B")),
            (DeviceMethods.DevicesBoot, [Device("A"), Device("B")], 1, Ids("B")),
            (DeviceMethods.DevicesBoot, [Device("A"), Device("B")], 2, Ids("B")),
            (
                DeviceMethods.DevicesBoot,
                [Device("A"), Device("Z", booted: false)],
                1,
                $"rejected: boot failed: ios device A is owned by session \"transient:prepare\" in workspace \"/elsewhere\"; {NoneFree}"
            ),
        };
        string actual;
        foreach (var (method, devices, maxWorkers, expected) in cases)
        {
            var pool = new Pool(
                (fake, _) =>
                {
                    fake.Respond(DeviceMethods.DevicesList, _ => devices.DeepClone());
                    fake.Respond(method, Refuse(Transient, ["A"]));
                }
            );
            var label =
                $"{method} on {string.Join(",", devices.Select(device => device!["id"]))} with {maxWorkers} slot(s)";
            Assert.True(expected == (actual = await pool.PrepareAsync(maxWorkers)), $"{label}: {actual}");

            // The worker starts on the device its slot kept or moved to.
            if (pool.Bound.Count == 1)
            {
                var boot = await pool.StartWorkerAsync();
                Assert.True(boot?["udid"]?.GetValue<string>() == pool.Bound[0], label);
            }
        }

        // A short-lived refusal skips a free device reserved by another target and keeps the slot's own device.
        var reserved = new Pool(
            (fake, _) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(Device("A"), Device("B")));
                fake.Respond(DeviceMethods.CommandPrepare, Refuse(Transient, ["A"]));
            }
        );
        Assert.Equal(Ids("A"), await reserved.PrepareReservedAsync(1, ["B"]));
        var kept = await reserved.StartWorkerAsync();
        Assert.Equal("A", kept?["udid"]?.GetValue<string>());
    }

    [Fact]
    public async Task Never_moves_a_leased_device_or_a_slot_no_device_was_found_for_nor_on_a_failure_that_is_no_live_claim()
    {
        var leased = Harness.Create(options => options with { Provider = new ToyCloud() });
        leased.Fake.Respond(DeviceMethods.DevicesBoot, _ => throw Claimed("A"));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            leased.Engine.PrepareAsync(leased.PrepareInfo(), CancellationToken.None)
        );
        Assert.Matches("^boot failed: ios device A is owned by session", failure.Message);

        // No inventory to learn an id from: a refused runner start is left to the first test.
        var unlisted = Harness.Create(options => options with { Device = "A" });
        unlisted.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray());
        unlisted.Fake.Respond(DeviceMethods.CommandPrepare, _ => throw InSession("A"));
        var lines = new List<string>();
        var result = await unlisted.Engine.PrepareAsync(unlisted.PrepareInfo(log: lines.Add), CancellationToken.None);
        var bound = DeviceBindings.Decode(result.Env[DeviceBindings.Variable("ios")]);
        Assert.Equal(["A"], bound!.Select(binding => binding.DeviceId ?? binding.Device));
        Assert.True(
            lines.Any(line => Regex.IsMatch(line, @"automation runner not prepared \(.*Device is already in use")),
            string.Join(" | ", lines)
        );

        // A claim awaiting recovery or one agent-device cannot verify, and any other boot failure, keep their own error.
        var failures = new AgentDeviceError[]
        {
            new(
                "DEVICE_IN_USE",
                "ios device A is owned by session \"e2e-gone\" in workspace \"/w\".",
                new Dictionary<string, object?>
                {
                    ["reason"] = "DEVICE_CLAIM_RECOVERY_PENDING",
                    ["owner"] = new Dictionary<string, object?> { ["session"] = "e2e-gone" },
                    ["dispatched"] = "no",
                }
            ),
            new(
                "DEVICE_IN_USE",
                "ios device A is owned by session \"e2e-gone\" in workspace \"/w\".",
                new Dictionary<string, object?>
                {
                    ["reason"] = "DEVICE_CLAIM_OWNER_UNCERTAIN",
                    ["owner"] = new Dictionary<string, object?> { ["session"] = "e2e-gone" },
                    ["dispatched"] = "no",
                }
            ),
            new("COMMAND_FAILED", "simctl boot failed"),
        };
        foreach (var other in failures)
        {
            var h = Harness.Create();
            h.Fake.Respond(DeviceMethods.DevicesList, _ => Free.DeepClone());
            h.Fake.Respond(DeviceMethods.DevicesBoot, _ => throw other);
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                h.Engine.PrepareAsync(h.PrepareInfo(), CancellationToken.None)
            );
            Assert.Equal($"boot failed: {other.Message}", error.Message);
            Assert.Single(h.Fake.Methods(), method => method == DeviceMethods.DevicesList);
        }
    }

    [Fact]
    public async Task Fails_with_the_last_refusal_when_no_device_is_left_and_never_reads_a_failed_inventory_as_nothing_free()
    {
        var inventories = 0;
        var blind = new Pool(
            (fake, _) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ =>
                    Interlocked.Increment(ref inventories) > 1
                        ? throw new AgentDeviceError("COMMAND_FAILED", "simctl list failed")
                        : new JsonArray(Device("A"), Device("B"))
                );
                fake.Respond(DeviceMethods.CommandPrepare, Refuse(InSession, ["A"]));
            }
        );
        Assert.Matches("^rejected: .*simctl list failed", await blind.PrepareAsync(2));

        // E2E_DEVICE pins one device: refused, there is nowhere to move, so the refusal is the error.
        var pinned = new Pool(
            (fake, _) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ => Free.DeepClone());
                fake.Respond(DeviceMethods.CommandPrepare, Refuse(InSession, ["A"]));
            }
        );
        Assert.Equal(
            $"rejected: prepare ios-runner failed: Device is already in use by session \"e2e-other\"; {NoneFreeAttach}",
            await pinned.PrepareAsync(env: new Dictionary<string, string?> { ["E2E_DEVICE"] = "A" })
        );

        foreach (var after in new[] { Free, [] })
        {
            var lists = 0;
            var h = Harness.Create();
            h.Fake.Respond(DeviceMethods.DevicesList, _ => (++lists == 1 ? Free : after).DeepClone());
            h.Fake.Respond(DeviceMethods.DevicesBoot, args => throw Claimed(args?["udid"]?.GetValue<string>() ?? "?"));
            var last = after.Count == 0 ? "A" : "C";
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                h.Engine.PrepareAsync(h.PrepareInfo(), CancellationToken.None)
            );
            Assert.Equal(EngineErrorCodes.EngineFailure, error.Code);
            Assert.Equal(
                $"boot failed: ios device {last} is owned by session \"e2e-other\" in workspace \"/w\"; {NoneFreeAttach}",
                error.Message
            );
            Assert.StartsWith($"boot failed: ios device {last} is owned by", error.InnerException?.Message);
        }
    }
}
