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
        private readonly MobileApp _app = new() { BundleId = "Settings" };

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
                fake.Respond(DeviceMethods.AppsOpen, _ => Opened(session));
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

    // Partial port of upstream's `it('opens a second context on the next device another session does not hold')`: the port has no
    // worker that opens a second handle beside the first, so only the pool's `acquire` it calls is checked, and the "B is held by agent-device session" log line (a worker's) is not (#3243).
    [Fact]
    public async Task Partial_Opens_a_second_context_on_the_next_device_another_session_does_not_hold()
    {
        var pool = new Pool(
            (fake, _) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ => Free.DeepClone());
                fake.Respond(DeviceMethods.DevicesBoot, Refuse(id => Claimed(id), ["B"]));
            },
            options => options with { Devices = ["A", "B", "C"] }
        );
        Assert.Equal(Ids("A"), await pool.PrepareAsync());
        var owner = new SessionOwner("ios");
        var session = pool.DevicePool.ContextSessionFor(Harness.SessionFor("ios", 0));
        Assert.Matches($"^{Regex.Escape(Harness.SessionFor("ios", 0))}-ctx-[0-9a-f]{{8}}\\z", session);

        // The worker drives A, and the slots' own devices are reserved for it.
        Assert.Equal(["A"], pool.DevicePool.ReservedDevices(owner, pool.Env));
        var next = await pool.DevicePool.AcquireAsync(
            owner,
            pool.Env,
            session,
            new HashSet<string> { "A" },
            null,
            _ => { },
            CancellationToken.None
        );
        Assert.Equal("B", next?.DeviceId);

        // B refused the boot, so the caller skips it, and the pool offers C.
        next = await pool.DevicePool.AcquireAsync(
            owner,
            pool.Env,
            session,
            new HashSet<string> { "A", "B" },
            null,
            _ => { },
            CancellationToken.None
        );
        Assert.Equal("C", next?.DeviceId);

        // A device an acquire beside this one reserved is passed over.
        var reserved = new List<string>();
        next = await pool.DevicePool.AcquireAsync(
            owner,
            pool.Env,
            session,
            new HashSet<string> { "A" },
            new AcquireOptions { Reserve = device => device != "B" && Reserved(reserved, device) },
            _ => { },
            CancellationToken.None
        );
        Assert.Equal("C", next?.DeviceId);
        Assert.Equal(["C"], reserved);

        // A device another session holds is never offered.
        var held = new Pool(
            (fake, _) =>
                fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
                    Device("A"),
                    Device("B", claimedBy: "e2e-other"),
                    Device("C")
                )),
            options => options with { Devices = ["A", "B", "C"] }
        );
        next = await held.DevicePool.AcquireAsync(
            owner,
            held.Env,
            session,
            new HashSet<string> { "A" },
            null,
            _ => { },
            CancellationToken.None
        );
        Assert.Equal("C", next?.DeviceId);

        // Nothing is free once every device is skipped, and a leased pool has no other device to take.
        Assert.Null(
            await held.DevicePool.AcquireAsync(
                owner,
                held.Env,
                session,
                new HashSet<string> { "A", "B", "C" },
                null,
                _ => { },
                CancellationToken.None
            )
        );
        var leased = new Pool((_, _) => { }, options => options with { Provider = new ToyCloud() });
        Assert.Null(
            await leased.DevicePool.AcquireAsync(
                owner,
                leased.Env,
                session,
                new HashSet<string>(),
                null,
                _ => { },
                CancellationToken.None
            )
        );
    }

    private static bool Reserved(List<string> reserved, string device)
    {
        reserved.Add(device);
        return true;
    }

    [Fact]
    public async Task Moves_a_local_slot_refused_at_the_boot_the_runner_start_or_the_open_to_a_free_device_and_closes_every_session_it_warmed()
    {
        foreach (
            var (method, refusal) in new (string, Func<string, AgentDeviceError>)[]
            {
                (DeviceMethods.DevicesBoot, id => Claimed(id)),
                (DeviceMethods.CommandPrepare, InSession),
                (DeviceMethods.AppsOpen, InSession),
                (DeviceMethods.AppsOpen, InWorkspace),
            }
        )
        {
            var pool = new Pool(
                (fake, session) =>
                {
                    // B is claimed by another session, so the slot passes over it to C without trying it.
                    fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
                        Device("A"),
                        Device("B", claimedBy: "e2e-elsewhere-0"),
                        Device("C")
                    ));
                    fake.Respond(
                        method,
                        Refuse(refusal, ["A"], method == DeviceMethods.AppsOpen ? () => Opened(session) : null)
                    );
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
            (DeviceMethods.AppsOpen, [Device("A")], 1, Ids("A")),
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
                    fake.Respond(
                        method,
                        Refuse(Transient, ["A"], method == DeviceMethods.AppsOpen ? () => Opened() : null)
                    );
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

        // No inventory to learn an id from: a refused open or runner start is left to the first test.
        foreach (
            var (method, left) in new[]
            {
                (DeviceMethods.AppsOpen, "did not open (open Settings failed: Device is already in use"),
                (DeviceMethods.CommandPrepare, "automation runner not prepared ("),
            }
        )
        {
            var h = Harness.Create(options => options with { Device = "A" });
            h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray());
            h.Fake.Respond(method, _ => throw InSession("A"));
            var lines = new List<string>();
            var result = await h.Engine.PrepareAsync(h.PrepareInfo(log: lines.Add), CancellationToken.None);
            var bound = DeviceBindings.Decode(result.Env[DeviceBindings.Variable("ios")]);
            Assert.Equal(["A"], bound!.Select(binding => binding.DeviceId ?? binding.Device));
            Assert.True(
                lines.Any(line => line.Contains(left, StringComparison.Ordinal)),
                $"{method}: {string.Join(" | ", lines)}"
            );
        }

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
            (fake, session) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ =>
                    Interlocked.Increment(ref inventories) > 1
                        ? throw new AgentDeviceError("COMMAND_FAILED", "simctl list failed")
                        : new JsonArray(Device("A"), Device("B"))
                );
                fake.Respond(DeviceMethods.AppsOpen, Refuse(InSession, ["A"], () => Opened(session)));
            }
        );
        Assert.Matches("^rejected: .*simctl list failed", await blind.PrepareAsync(2));

        // E2E_DEVICE pins one device: refused, there is nowhere to move, so the refusal is the error.
        var pinned = new Pool(
            (fake, _) =>
            {
                fake.Respond(DeviceMethods.DevicesList, _ => Free.DeepClone());
                fake.Respond(DeviceMethods.AppsOpen, Refuse(InSession, ["A"], () => Opened()));
            }
        );
        Assert.Equal(
            $"rejected: open Settings failed: Device is already in use by session \"e2e-other\"; {NoneFree}",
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
                $"boot failed: ios device {last} is owned by session \"e2e-other\" in workspace \"/w\"; {NoneFree}",
                error.Message
            );
            Assert.StartsWith($"boot failed: ios device {last} is owned by", error.InnerException?.Message);
        }
    }
}
