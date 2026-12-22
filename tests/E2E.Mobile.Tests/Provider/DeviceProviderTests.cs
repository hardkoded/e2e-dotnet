// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.Provider;

public sealed class DeviceProviderTests
{
    /// <summary>A scripted provider: leases <c>lease-n</c> against <c>https://n.example</c>, remembering every call.</summary>
    private sealed class ToyCloud(int? failSlot = null, string? installedApp = null, bool failRelease = false)
        : IDeviceProvider
    {
        private readonly TaskCompletionSource _allStarted = new();
        private int _started;

        public string Name => "toy-cloud";

        public List<DeviceRequest> Acquired { get; } = [];

        public List<DeviceLease> Released { get; } = [];

        public List<DeviceReleaseContext> ReleaseContexts { get; } = [];

        /// <summary>The token each release was handed, in order.</summary>
        public List<CancellationToken> ReleaseTokens { get; } = [];

        /// <summary>Replaces the scripted release, as a test whose release must stall or fail in its own way does; the call is still recorded.</summary>
        public Func<DeviceLease, Task>? OnRelease { get; set; }

        /// <summary>Replaces the scripted grant; it is handed the request and the scripted grant itself.</summary>
        public Func<DeviceRequest, Func<Task<DeviceLease>>, Task<DeviceLease>>? OnAcquire { get; set; }

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            OnAcquire is null ? GrantAsync(request) : GrantAsync(request, grant => OnAcquire(request, grant));

        private async Task<DeviceLease> GrantAsync(
            DeviceRequest request,
            Func<Func<Task<DeviceLease>>, Task<DeviceLease>>? custom = null
        )
        {
            Acquired.Add(request);

            // Every slot starts before any lease comes back, as hosted sessions do.
            if (Interlocked.Increment(ref _started) == request.Slots)
            {
                _allStarted.SetResult();
            }

            async Task<DeviceLease> Scripted()
            {
                if (request.Slot == failSlot)
                {
                    throw new InvalidOperationException($"no capacity for slot {request.Slot}");
                }

                request.Log("starting");
                await _allStarted.Task;
                return new DeviceLease
                {
                    Id = $"lease-{request.Slot}",
                    Daemon = new DeviceDaemon($"https://{request.Slot}.example", $"token-{request.Slot}"),
                    Device = $"sim-{request.Slot}",
                    InstalledApp = installedApp,
                };
            }

            return custom is null
                ? await Scripted().ConfigureAwait(false)
                : await custom(Scripted).ConfigureAwait(false);
        }

        public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
        {
            Released.Add(lease);
            ReleaseContexts.Add(context);
            ReleaseTokens.Add(cancellationToken);
            if (OnRelease is { } custom)
            {
                return custom(lease);
            }

            return failRelease ? throw new InvalidOperationException("stop failed") : Task.CompletedTask;
        }
    }

    /// <summary>A provider whose acquire answers whatever a test scripts.</summary>
    private sealed class ScriptedProvider(string name, Func<DeviceRequest, Task<DeviceLease>> acquire) : IDeviceProvider
    {
        public string Name => name;

        public List<DeviceLease> Released { get; } = [];

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            acquire(request);

        public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
        {
            Released.Add(lease);
            return Task.CompletedTask;
        }
    }

    /// <summary>A provider whose acquire awaits its cancellation token, for sibling cancellation and interruption tests.</summary>
    private sealed class CancellingProvider(
        string name,
        Func<DeviceRequest, CancellationToken, Task<DeviceLease>> acquire,
        Action<DeviceLease>? released = null
    ) : IDeviceProvider
    {
        public string Name => name;

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            acquire(request, cancellationToken);

        public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
        {
            released?.Invoke(lease);
            return Task.CompletedTask;
        }
    }

    /// <summary>A provider over another that can replace the acquire call, as upstream's spread of a scripted provider does.</summary>
    private sealed class WrappedProvider(
        IDeviceProvider inner,
        Func<DeviceRequest, CancellationToken, Task<DeviceLease>> acquire
    ) : IDeviceProvider
    {
        public string Name => inner.Name;

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            acquire(request, cancellationToken);

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => inner.ReleaseAsync(lease, context, cancellationToken);
    }

    private static async Task WaitForAbortAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = cancellationToken.Register(() => cancelled.TrySetResult());
        await cancelled.Task.ConfigureAwait(false);
    }

    /// <summary>A lease with extra fields of the provider's own: only the declared ones travel to a worker.</summary>
    private sealed class BookkeepingLease : DeviceLease
    {
        public int LeaseId { get; init; }

        public string Session { get; init; } = "";
    }

    private const string RejectedLease =
        "returned a lease without an id and a daemon baseUrl or JSON client configuration (no `session`, daemon keys, `coordinateUnit`, or `coordinateDensity`, since the coordinates follow `MobileOptions.Coordinates`)";

    private static Harness Over(
        IDeviceProvider provider,
        Func<MobileAppDeclaration, MobileAppDeclaration>? app = null,
        bool pinned = true
    ) => Harness.Create(options => options with { Provider = provider }, pinned, app);

    [Fact]
    public void Rejects_a_provider_without_a_name()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            Over(new ScriptedProvider("", _ => Task.FromResult(new DeviceLease())))
        );
        Assert.Contains("non-empty `name`", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leases_as_usual_when_E2E_DEVICE_names_a_device_since_a_lease_has_no_local_device_to_name()
    {
        var cloud = new ToyCloud();
        var h = Over(cloud);
        var env = new Dictionary<string, string?> { [DevicePool.DeviceVariable] = "iPhone 17" };
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(1, env: env), CancellationToken.None);
        Assert.Equal([0], cloud.Acquired.Select(request => request.Slot));
        Assert.Equal(1, result.Workers);
        Assert.Contains("lease-0", result.Env.Values.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leases_one_device_per_slot_at_prepare_warms_each_through_its_own_daemon_and_hands_the_bindings_to_the_workers()
    {
        var cloud = new ToyCloud();
        var h = Over(cloud);

        // A provider serves as many workers as the run has slots. The cap is only known once leased.
        Assert.Null(h.Engine.Pool.Size);
        var lines = new List<string>();
        var env = new Dictionary<string, string?> { ["DEVICE_SERVICE_TOKEN"] = "t" };

        // Hold slot 0 until slot 1 finishes both steps. The workers must still be in slot order.
        var firstBoot = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // By device, not by call order: the fake yields before it answers, so sim-1's boot can be answered first, and held it would wait
        // on itself.
        h.Fake.RespondAsync(DeviceMethods.DevicesBoot, (args, _) =>
            args?["device"]?.ToString() == "sim-0" ? firstBoot.Task : Task.FromResult<JsonNode?>(new JsonObject())
        );
        var result = await h.Engine.PrepareAsync(
            h.PrepareInfo(
                2,
                log: line =>
                {
                    lines.Add(line);
                    if (line.StartsWith("sim-1: boot", StringComparison.Ordinal))
                    {
                        firstBoot.TrySetResult(new JsonObject());
                    }
                },
                env: env
            ),
            CancellationToken.None
        );
        Assert.Equal(2, result.Workers);
        Assert.Equal(
            [(0, 2, MobilePlatform.Ios, "Settings", (string?)null), (1, 2, MobilePlatform.Ios, "Settings", null)],
            cloud.Acquired.Select(request =>
                (request.Slot, request.Slots, request.Platform, request.App, request.AppPath)
            )
        );
        Assert.Equal("t", cloud.Acquired[0].Env["DEVICE_SERVICE_TOKEN"]);
        Assert.Equal(Harness.ProjectRoot, cloud.Acquired[0].ProjectRoot);

        // The agent-device the package pins, so a provider can start a daemon of the same version.
        Assert.Equal(AgentDeviceVersion.Pinned, cloud.Acquired[0].AgentDeviceVersion);
        Assert.Equal(
            ["leasing 2 ios device(s) from toy-cloud", "toy-cloud (1 of 2): starting", "toy-cloud (2 of 2): starting"],
            lines.Take(3)
        );

        // The leases come back in whatever order the service answers.
        Assert.Equal(
            ["toy-cloud: leased lease-0 (sim-0)", "toy-cloud: leased lease-1 (sim-1)"],
            lines.Skip(3).Take(2).Order()
        );
        var warm = lines.Skip(5).ToList();
        Assert.Equal(4, warm.Count);
        Assert.Equal("booting sim-0 (1 of 2)", warm[0]);
        Assert.Equal("booting sim-1 (2 of 2)", warm[1]);
        Assert.Matches(@"^sim-1: boot \d+\.\ds, iOS runner \d+\.\ds$", warm[2]);
        Assert.Matches(@"^sim-0: boot \d+\.\ds, iOS runner \d+\.\ds$", warm[3]);

        // Warmed like a local device, through the leased daemon: a fresh hosted simulator is the coldest device there is.
        Assert.Equal(
            [new DeviceDaemon("https://0.example", "token-0"), new DeviceDaemon("https://1.example", "token-1")],
            h.Connections.Select(connection => connection?.Daemon)
        );
        Assert.Equal(["devices.boot", "devices.boot", "command.prepare", "command.prepare"], h.Fake.Methods());
        JsonAssert.Args("""{"action":"ios-runner","platform":"ios","device":"sim-0"}""", h.Fake.Calls[3].Args);
        var variable = Harness.PoolVariableIn(result.Env, "IOS");
        JsonAssert.Args(
            """
            [
              {"leaseId":"lease-0","device":"sim-0","daemon":{"baseUrl":"https://0.example","authToken":"token-0"}},
              {"leaseId":"lease-1","device":"sim-1","daemon":{"baseUrl":"https://1.example","authToken":"token-1"}}
            ]
            """,
            JsonNode.Parse(result.Env[variable])
        );

        // A child worker reads its binding from the environment and drives that daemon and device.
        var worker = Over(cloud);
        await worker.Boot("ios", 1, Harness.WorkerEnv(result));
        Assert.Equal(
            [new DeviceDaemon("https://1.example", "token-1")],
            worker.Connections.Select(connection => connection?.Daemon)
        );
        Assert.Equal([Harness.SessionFor("ios", 1)], worker.Sessions);
        JsonAssert.Args("""{"platform":"ios","device":"sim-1"}""", worker.Fake.LastArgs("devices.boot"));

        // The runner-side engine reads its own bindings and releases the leases at finish.
        await h.Boot("ios", 0);
        Assert.Equal(new DeviceDaemon("https://0.example", "token-0"), h.Connections[^1]?.Daemon);
        var finished = new List<string>();
        await h.Engine.FinishAsync(Harness.FinishInfo(finished.Add), CancellationToken.None);
        Assert.Equal(["lease-0", "lease-1"], cloud.Released.Select(lease => lease.Id));
        Assert.Equal(["toy-cloud: released 2 device(s)"], finished);

        // Nothing left: a second finish releases nothing, and no released lease's daemon is handed out again.
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(2, cloud.Released.Count);
        Assert.Null(h.Engine.Pool.Binding(new SessionOwner("ios"), 0, new Dictionary<string, string?>()));
    }

    [Fact]
    public async Task Releases_each_prepared_runs_own_leases_when_two_hosts_share_one_engine_and_target_name()
    {
        var next = -1;
        var provider = new ScriptedProvider("toy-cloud", request =>
        {
            var id = $"lease-{Interlocked.Increment(ref next)}";
            return Task.FromResult(
                new DeviceLease
                {
                    Id = id,
                    Daemon = new DeviceDaemon($"https://{id}.example"),
                    Device = id,
                }
            );
        });
        var h = Over(provider);
        var first = await h.Engine.PrepareAsync(h.PrepareInfo(1, hostId: "host-a"), CancellationToken.None);
        var second = await h.Engine.PrepareAsync(h.PrepareInfo(1, hostId: "host-b"), CancellationToken.None);
        Assert.Contains("lease-0", first.Env.Values.Single(), StringComparison.Ordinal);
        Assert.Contains("lease-1", second.Env.Values.Single(), StringComparison.Ordinal);
        await h.Engine.FinishAsync(Harness.FinishInfo(hostId: "host-a"), CancellationToken.None);
        Assert.Equal(["lease-0"], provider.Released.Select(lease => lease.Id));
        await h.Engine.FinishAsync(Harness.FinishInfo(hostId: "host-b"), CancellationToken.None);
        Assert.Equal(["lease-0", "lease-1"], provider.Released.Select(lease => lease.Id));
    }

    [Fact]
    public async Task Asks_the_provider_for_the_resolved_build_and_leaves_the_install_to_the_suite_when_the_lease_did_not()
    {
        var cloud = new ToyCloud();
        var h = Over(cloud, app => app with { AppPath = "build/App.app" });
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None);
        Assert.Equal(Path.Combine(Harness.ProjectRoot, "build", "App.app"), cloud.Acquired[0].AppPath);

        // The lease installed nothing: the build is not on the device, so warm-up boots and starts the runner only, and the worker installs nothing.
        Assert.Equal(["devices.boot", "command.prepare"], h.Fake.Methods());
        var worker = Over(cloud, app => app with { AppPath = "build/App.app" });
        var session = await worker.Boot("ios", 0, Harness.WorkerEnv(result));
        Assert.Equal(["devices.boot"], worker.Fake.Methods());

        // The suite's context.installApp() installs the build on the leased device.
        await session.Surface.InstallAppAsync(cancellationToken: CancellationToken.None);
        var install = worker.Fake.LastArgs("apps.install");
        Assert.NotNull(install);
        Assert.Equal("sim-0", install["device"]?.GetValue<string>());
        Assert.Equal("Settings", install["app"]?.GetValue<string>());
        Assert.Equal(Path.Combine(Harness.ProjectRoot, "build", "App.app"), install["appPath"]?.GetValue<string>());
    }

    [Fact]
    public async Task Skips_the_build_install_when_the_lease_says_the_provider_installed_it_and_opens_that_app()
    {
        var cloud = new ToyCloud(installedApp: "com.example.app");
        var h = Over(cloud, app => app with { AppPath = "build/App.app" }, pinned: false);
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None);

        Assert.Equal(["devices.boot", "command.prepare"], h.Fake.Methods());
        var session = await h.Boot("ios", 0, Harness.WorkerEnv(result));
        Assert.DoesNotContain("apps.install", h.Fake.Methods());
        await session.RestartAsync(CancellationToken.None);
        var opened = h.Fake.LastArgs("apps.open")!;
        Assert.Equal("com.example.app", opened["app"]!.GetValue<string>());
        Assert.Equal("sim-0", opened["device"]!.GetValue<string>());
        Assert.True(opened["relaunch"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Rejects_a_lease_that_reports_an_installed_app_for_a_request_without_appPath()
    {
        var cloud = new ToyCloud(installedApp: "com.example.app");
        var h = Over(cloud);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None)
        );
        Assert.Contains(
            "reported an installed app for a request without `appPath`",
            failure.Message,
            StringComparison.Ordinal
        );

        // The lease was granted, so it is still released.
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
    }

    [Fact]
    public async Task Rejects_a_lease_whose_installed_app_is_a_link_before_the_pool_opens_it_on_the_device()
    {
        var cloud = new ToyCloud(installedApp: "file:///etc/passwd");
        var h = Over(cloud, app => app with { AppPath = "build/App.app" }, pinned: false);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("reported an installed app that is a link", failure.Message, StringComparison.Ordinal);
        Assert.Empty(h.Fake.Methods());
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
    }

    [Fact]
    public async Task Leases_nothing_for_a_target_with_no_slots()
    {
        var cloud = new ToyCloud();
        var h = Over(cloud);
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(0), CancellationToken.None);
        Assert.Null(result.Workers);
        Assert.Empty(result.Env);
        Assert.Empty(cloud.Acquired);
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Empty(cloud.Released);
    }

    [Fact]
    public async Task Hands_the_workers_only_the_declared_lease_fields_and_gives_release_the_providers_own_object_back()
    {
        var granted = new List<DeviceLease>();
        var bookkeeping = new ScriptedProvider("notes", request =>
        {
            // A provider may keep a `leaseId` of its own on the lease. The worker's comes from `Id`.
            var lease = new BookkeepingLease
            {
                Id = $"l-{request.Slot}",
                LeaseId = 42,
                Daemon = new DeviceDaemon("https://d.example"),
                Session = new string('x', 100),
            };
            granted.Add(lease);
            return Task.FromResult<DeviceLease>(lease);
        });
        var h = Over(bookkeeping);
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None);
        JsonAssert.Args(
            """[{"leaseId":"l-0","daemon":{"baseUrl":"https://d.example"}}]""",
            JsonNode.Parse(result.Env[Harness.PoolVariableIn(result.Env, "IOS")])
        );
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(granted, bookkeeping.Released);
        Assert.Same(granted[0], bookkeeping.Released[0]);
    }

    [Fact]
    public async Task Carries_client_configuration_to_the_worker_next_to_the_daemon_and_accepts_a_lease_with_only_that()
    {
        var scope = new JsonObject
        {
            ["stateDir"] = "/tmp/devices",
            ["tenant"] = "cloud",
            ["runId"] = "run-1",
            ["leaseId"] = "lease-0",
            ["leaseBackend"] = "ios-instance",
            ["leaseProvider"] = "cloud",
        };
        var scoped = new ScriptedProvider("scoped", request => Task.FromResult(
                request.Slot == 0
                    ? new DeviceLease { Id = "l-0", Client = (JsonObject)scope.DeepClone() }
                    : new DeviceLease
                    {
                        Id = "l-1",
                        Daemon = new DeviceDaemon("https://1.example"),
                        Client = new JsonObject { ["providerOsVersion"] = "18.0" },
                    }
            ));
        var h = Over(scoped);
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None);

        // Warm-up already drives each device with its lease's configuration.
        Assert.Equal(["l-0", "l-1"], h.Connections.Cast<SlotBinding>().Select(connection => connection.LeaseId));
        Assert.True(JsonNode.DeepEquals(scope, h.Connections[0]!.Client));
        Assert.Equal(new DeviceDaemon("https://1.example"), h.Connections[1]!.Daemon);
        JsonAssert.Args("""{"providerOsVersion":"18.0"}""", h.Connections[1]!.Client);
        var variable = Harness.PoolVariableIn(result.Env, "IOS");
        var handed = JsonNode.Parse(result.Env[variable])!.AsArray();
        Assert.True(JsonNode.DeepEquals(scope, handed[0]!["client"]));
        var worker = Over(scoped);
        await worker.Boot("ios", 0, Harness.WorkerEnv(result));
        Assert.True(JsonNode.DeepEquals(scope, worker.Connections[0]!.Client));
    }

    [Theory]
    [InlineData(MobilePlatform.Android, "browserstack", false)]
    [InlineData(MobilePlatform.Android, "testmu", false)]
    [InlineData(MobilePlatform.Android, "revyl", false)]
    [InlineData(MobilePlatform.Ios, "browserstack", true)]
    [InlineData(MobilePlatform.Android, "limrun", true)]
    public async Task On_a_platform_Backspace_on_a_device_leased_through_agent_device_sends_the_delete_key_only_where_it_works(
        MobilePlatform platform,
        string leaseProvider,
        bool sends
    )
    {
        var cloud = new ScriptedProvider("cloud", _ => Task.FromResult(
                new DeviceLease
                {
                    Id = "l-0",
                    Client = new JsonObject
                    {
                        ["leaseProvider"] = leaseProvider,
                        ["leaseBackend"] = platform == MobilePlatform.Ios ? "ios-instance" : "android-instance",
                    },
                }
            ));
        var name = platform == MobilePlatform.Ios ? "ios" : "android";
        var h = Harness.Create(options => options with { Provider = cloud, Platform = platform, TargetName = name });
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(1, name), CancellationToken.None);
        var session = await h.Boot(name, 0, Harness.WorkerEnv(result));
        await session.RestartAsync(CancellationToken.None);
        var before = h.Fake.Calls.Count;
        var pressed = session.PressAsync("Backspace", CancellationToken.None);

        // A WebDriver session types the \b as text, so Android refuses it there; Limrun reaches its Android instances over adb,
        // where \b deletes.
        if (sends)
        {
            await pressed;
            JsonAssert.Calls(h.Fake.Calls, before, ("interactions.type", """{"text":"\b"}"""));
        }
        else
        {
            var failure = await Assert.ThrowsAsync<EngineException>(() => pressed);
            Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
            Assert.Contains($"leased from {leaseProvider}", failure.Message, StringComparison.Ordinal);
            Assert.Equal(before, h.Fake.Calls.Count);
        }
    }

    [Fact]
    public async Task Refuses_a_lease_that_names_neither_a_daemon_nor_client_configuration_or_a_client_with_reserved_keys_and_still_releases_it()
    {
        var leases = new[]
        {
            new DeviceLease { Id = "bare" },
            new DeviceLease
            {
                Id = "session",
                Client = new JsonObject { ["session"] = "mine", ["leaseId"] = "x" },
            },
            new DeviceLease
            {
                Id = "daemon-keys",
                Client = new JsonObject { ["daemonBaseUrl"] = "https://d.example" },
            },
            new DeviceLease
            {
                Id = "transport",
                Client = new JsonObject { ["leaseId"] = "x", ["daemonTransport"] = "http" },
            },
            new DeviceLease
            {
                Id = "coordinate-unit",
                Client = new JsonObject { ["leaseId"] = "x", ["coordinateUnit"] = "native" },
            },
            new DeviceLease
            {
                Id = "coordinate-density",
                Client = new JsonObject { ["leaseId"] = "x", ["coordinateDensity"] = 2.625 },
            },
            new DeviceLease
            {
                Id = "nan",
                Client = new JsonObject { ["leaseId"] = "x", ["leaseTtlMs"] = double.NaN },
            },
            new DeviceLease
            {
                Id = "infinity",
                Client = new JsonObject { ["leaseId"] = "x", ["leaseTtlMs"] = double.PositiveInfinity },
            },
            new DeviceLease
            {
                Id = "negative-infinity",
                Client = new JsonObject { ["leaseId"] = "x", ["leaseTtlMs"] = double.NegativeInfinity },
            },
        };
        foreach (var lease in leases)
        {
            var odd = new ScriptedProvider("odd", _ => Task.FromResult(lease));
            var h = Over(odd);
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None)
            );
            Assert.Contains(RejectedLease, failure.Message, StringComparison.Ordinal);

            // The provider allocated a device for it, so it is billed until released: finish hands back the very object.
            await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
            Assert.Same(lease, Assert.Single(odd.Released));
        }
    }

    [Fact]
    public async Task Has_nothing_to_release_for_a_lease_without_an_id()
    {
        var nameless = new ScriptedProvider("nameless", _ =>
            Task.FromResult(new DeviceLease { Daemon = new DeviceDaemon("https://d.example") })
        );
        var h = Over(nameless);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None)
        );
        Assert.Contains(RejectedLease, failure.Message, StringComparison.Ordinal);
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Empty(nameless.Released);
    }

    [Fact]
    public async Task Releases_a_good_lease_and_a_rejected_one_from_the_same_prepare_and_warms_neither()
    {
        var bad = new DeviceLease { Id = "bad" };
        var mixed = new ScriptedProvider("mixed", request => Task.FromResult(
                request.Slot == 0
                    ? new DeviceLease
                    {
                        Id = "lease-0",
                        Daemon = new DeviceDaemon("https://0.example"),
                        Device = "sim-0",
                    }
                    : bad
            ));
        var h = Over(mixed);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains(RejectedLease, failure.Message, StringComparison.Ordinal);

        // The bind failed before the warm-up, so no device was booted or opened, and nothing is left to close.
        Assert.Empty(h.Fake.Methods());
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(["lease-0", "bad"], mixed.Released.Select(lease => lease.Id));
        Assert.Same(bad, mixed.Released[1]);
        Assert.Empty(h.Fake.Methods());
    }

    [Fact]
    public async Task Rejects_bindings_too_large_for_a_worker_environment_by_bytes()
    {
        // Multi-byte characters: the cap is on bytes, not string length.
        var oversized = new ScriptedProvider("huge", request =>
            Task.FromResult(
                new DeviceLease
                {
                    Id = $"l-{request.Slot}",
                    Daemon = new DeviceDaemon("https://d.example", new string('ż', 9_000)),
                }
            )
        );
        var h = Over(oversized);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None)
        );
        Assert.Contains("the worker environment carries at most 16384", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Holds_the_slots_that_leased_when_another_fails_so_finish_releases_them_and_fails_the_run_before_any_test()
    {
        var cloud = new ToyCloud(failSlot: 1);
        var h = Over(cloud);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains(
            "device provider \"toy-cloud\" could not lease a device: no capacity for slot 1",
            failure.Message,
            StringComparison.Ordinal
        );
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));

        // Slots still queued are cancelled: the run fails with the real failure, and a lease granted after the cancel is released.
        var late = new List<DeviceLease>();
        var queued = new CancellingProvider(
            "queued",
            async (request, token) =>
            {
                if (request.Slot == 1)
                {
                    throw new InvalidOperationException("no capacity");
                }

                if (request.Slot == 3)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
                }

                await WaitForAbortAsync(token).ConfigureAwait(false);
                if (request.Slot == 0)
                {
                    throw new InvalidOperationException("could not stop queued session");
                }

                return new DeviceLease { Id = $"q-{request.Slot}", Daemon = new DeviceDaemon("https://d.example") };
            },
            late.Add
        );
        var queuedHarness = Over(queued);
        var lines = new List<string>();
        var preparing = queuedHarness.Engine.PrepareAsync(
            queuedHarness.PrepareInfo(4, log: lines.Add),
            CancellationToken.None
        );
        var queuedFailure = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Contains("could not lease a device: no capacity", queuedFailure.Message, StringComparison.Ordinal);
        Assert.Contains(lines, line => line.Contains("could not stop queued session", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("slot 4", StringComparison.Ordinal));
        Assert.Contains("could not stop queued session", queuedFailure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("slot 4", queuedFailure.Message, StringComparison.Ordinal);
        Assert.Equal(["q-2"], late.Select(lease => lease.Id));
    }

    [Fact]
    public async Task Cancels_a_pending_acquire_on_run_interruption_and_releases_its_late_lease_without_booting()
    {
        var cloud = new ToyCloud();
        var queued = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var device = new WrappedProvider(cloud, async (request, token) =>
        {
            queued.TrySetResult();
            await WaitForAbortAsync(token).ConfigureAwait(false);
            return await cloud.AcquireAsync(request, token).ConfigureAwait(false);
        });
        var h = Over(device);
        using var abort = new CancellationTokenSource();
        var preparing = h.Engine.PrepareAsync(h.PrepareInfo(1), abort.Token);
        await queued.Task;
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preparing);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
        Assert.Empty(h.Fake.Methods());
    }

    [Fact]
    public async Task Treats_an_acquire_that_throws_before_its_first_await_like_any_other_failed_slot()
    {
        var sync = new ScriptedProvider("sync", request =>
            request.Slot == 1
                ? throw new InvalidOperationException("token missing")
                : Task.FromResult(
                    new DeviceLease { Id = $"l-{request.Slot}", Daemon = new DeviceDaemon("https://d.example") }
                )
        );
        var h = Over(sync);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("could not lease a device: token missing", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_a_configuration_error_from_acquire_as_one_with_its_own_code()
    {
        var unconfigured = new ScriptedProvider("unconfigured", _ =>
            throw new ConfigurationException("INVALID_CONFIG", "TOY_API_KEY is not set")
        );
        var h = Over(unconfigured);
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None)
        );
        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Equal(
            "device provider \"unconfigured\" could not lease a device: TOY_API_KEY is not set",
            failure.Message
        );
    }

    [Fact]
    public async Task Names_a_rejected_rollback_release_in_the_acquisition_failure_keeping_its_class_and_code()
    {
        var missing = new ConfigurationException("INVALID_CONFIG", "token missing");
        var cloud = new ToyCloud(failRelease: true)
        {
            OnAcquire = (request, grant) => request.Slot == 1 ? Task.FromException<DeviceLease>(missing) : grant(),
        };
        var h = Over(cloud);
        var lines = new List<string>();
        const string detail = "device provider \"toy-cloud\" could not release device lease-0: stop failed";
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(2, log: lines.Add), CancellationToken.None)
        );
        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Same(missing, failure.InnerException?.InnerException);
        Assert.Equal(
            $"device provider \"toy-cloud\" could not lease a device: token missing\n{detail}",
            failure.Message
        );
        Assert.Contains($"cleanup after failed prepare: {detail}", lines);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
    }

    [Fact]
    public async Task Names_both_unclosed_sessions_and_every_rejected_release_when_a_warm_up_fails()
    {
        // The releases run side by side, so each lease gets its own message: a call-order counter would swap them when lease-1 is first.
        var cloud = new ToyCloud
        {
            OnRelease = lease =>
                Task.FromException(
                    new InvalidOperationException(lease.Id == "lease-0" ? "access denied" : "service unavailable")
                ),
        };
        var h = Over(cloud);
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ => throw new InvalidOperationException("boot refused"));
        h.Fake.Respond(DeviceMethods.SessionsClose, _ => throw new InvalidOperationException("close refused"));
        var detail = string.Join(
            '\n',
            $"agent-device could not close session \"{Harness.SessionFor("ios", 0)}\" (close refused), \"{Harness.SessionFor("ios", 1)}\" (close refused)",
            "device provider \"toy-cloud\" could not release device lease-0: access denied; could not release device lease-1: service unavailable"
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None)
        );
        Assert.Contains($"boot refused\n{detail}", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_first_failure_while_cancelling_a_stalled_sibling_and_closing_its_late_boot()
    {
        var cloud = new ToyCloud();
        var boot = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Slot 0 rides its own scripted client: its boot never answers, and agent-device runs its close after that boot.
        var stalled = new FakeDeviceClient();
        stalled.RespondAsync(DeviceMethods.DevicesBoot, (_, _) => boot.Task);
        stalled.RespondAsync(DeviceMethods.SessionsClose, async (_, _) => await boot.Task);
        var h = Harness.Create(
            options => options with { Provider = cloud },
            clientFor: session => session == Harness.SessionFor("ios", 0) ? stalled : null
        );
        using var abort = new CancellationTokenSource();
        var firstRefused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.DevicesBoot, async (args, token) =>
        {
            if (args?["device"]?.GetValue<string>() == "sim-1")
            {
                firstRefused.SetResult();
                throw new InvalidOperationException("slot 1 refused");
            }

            // Settles once slot 1's failure cancelled it: the first failure is the one kept.
            await firstRefused.Task;
            await Task.Delay(Timeout.Infinite, token).ContinueWith(_ => { }, TaskScheduler.Default);
            throw new InvalidOperationException("slot 2 refused");
        });
        h.Clock.ManualTimers = true;
        var preparing = h.Engine.PrepareAsync(h.PrepareInfo(3, log: line =>
            {
                // The run is cancelled while the abandoned sibling unwinds.
                if (line.StartsWith("sim-0: boot", StringComparison.Ordinal))
                {
                    abort.Cancel();
                }
            }), abort.Token);
        await Eventually(() => abort.IsCancellationRequested);
        await Eventually(() => cloud.Released.Count == 3);
        Assert.Equal(["lease-0", "lease-1", "lease-2"], cloud.Released.Select(lease => lease.Id));
        Assert.Equal(["devices.boot", "sessions.close"], stalled.Methods());

        // The two sessions that refused are closed, and the one a cancelled sibling abandoned may close once more: its boot settled after the cancel.
        Assert.Equal(2, h.Fake.Methods().Count(method => method == "devices.boot"));
        Assert.True(h.Fake.Methods().Count(method => method == "sessions.close") >= 2);

        h.Clock.Spend(TimeSpan.FromSeconds(30));
        var failure = await Assert.ThrowsAsync<EngineException>(() => preparing);

        // Slot 2's abandoned boot closes beside the rollback, so its session may still be listed as unclosed; slot 0's stalled close always is.
        Assert.StartsWith(
            "boot failed: slot 1 refused\nagent-device could not close session ",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            $"\"{Harness.SessionFor("ios", 0)}\" (the close did not finish in time)",
            failure.Message,
            StringComparison.Ordinal
        );
        boot.SetResult(new JsonObject());
        await Eventually(() => stalled.Methods().Count == 3);
        Assert.Equal(["devices.boot", "sessions.close", "sessions.close"], stalled.Methods());
    }

    [Fact]
    public async Task Honors_run_cancellation_before_a_warm_up_throws_and_skips_unstarted_slots()
    {
        var cloud = new ToyCloud();
        var h = Over(cloud);
        using var abort = new CancellationTokenSource();
        var preparing = h.Engine.PrepareAsync(h.PrepareInfo(2, log: line =>
            {
                if (line.StartsWith("booting ", StringComparison.Ordinal))
                {
                    abort.Cancel();
                    throw new InvalidOperationException("late failure");
                }
            }), abort.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preparing);
        Assert.Equal(["sessions.close"], h.Fake.Methods());
        Assert.Equal(["lease-0", "lease-1"], cloud.Released.Select(lease => lease.Id));
    }

    [Fact]
    public async Task Drops_a_refused_close_from_a_warm_up_failure_once_the_rollback_released_the_lease()
    {
        var cloud = new ToyCloud();
        var h = Over(cloud);
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ => throw new InvalidOperationException("boot refused"));
        h.Fake.Respond(DeviceMethods.SessionsClose, _ => throw new InvalidOperationException("close refused"));
        var lines = new List<string>();
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.PrepareAsync(h.PrepareInfo(1, log: lines.Add), CancellationToken.None)
        );
        Assert.Equal("boot failed: boot refused", failure.Message);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
        Assert.DoesNotContain(lines, line => line.StartsWith("cleanup after failed prepare", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Releases_the_leases_at_once_when_a_warm_up_fails_and_names_a_session_whose_close_outlasts_the_30_second_rollback()
    {
        var cloud = new ToyCloud();
        var h = Over(cloud);
        h.Clock.ManualTimers = true;
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ => throw new InvalidOperationException("boot refused"));
        h.Fake.RespondAsync(DeviceMethods.SessionsClose, (_, _) => new TaskCompletionSource<JsonNode?>().Task);
        var lines = new List<string>();
        var preparing = h.Engine.PrepareAsync(h.PrepareInfo(1, log: lines.Add), CancellationToken.None);
        await Eventually(() => cloud.Released.Count == 1);
        // Both the close and the release have started: the close reports 250ms ahead of the deadline, so the rollback can name it.
        await Task.Delay(100);
        h.Clock.Spend(TimeSpan.FromMilliseconds(29_749));
        Assert.False(cloud.ReleaseTokens[0].IsCancellationRequested);
        Assert.False(preparing.IsCompleted);
        h.Clock.Spend(TimeSpan.FromMilliseconds(1));
        var detail =
            $"agent-device could not close session \"{Harness.SessionFor("ios", 0)}\" (the close did not finish in time)";
        var failure = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.EndsWith($"boot refused\n{detail}", failure.Message, StringComparison.Ordinal);
        Assert.Contains($"cleanup after failed prepare: {detail}", lines);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stops_waiting_for_a_prepared_release_once_the_dispose_signal_aborts_close_pending(
        bool closePending
    )
    {
        var cloud = new ToyCloud { OnRelease = _ => new TaskCompletionSource().Task };
        var h = Over(cloud);
        h.Fake.Immediate = true;
        var prepared = await h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None);
        if (closePending)
        {
            h.Fake.RespondAsync(DeviceMethods.SessionsClose, (_, _) => new TaskCompletionSource<JsonNode?>().Task);
        }

        using var abort = new CancellationTokenSource();
        var finishing = h.Engine.FinishAsync(
            Harness.FinishInfo() with
            {
                CleanupTimeout = Timeout.InfiniteTimeSpan,
            },
            abort.Token
        );
        await Eventually(() => cloud.Released.Count == 1);
        // The close answers synchronously here, so by the time the release is asked for, the close has already settled too.
        Assert.Contains(DeviceMethods.SessionsClose, h.Fake.Methods());

        await abort.CancelAsync();
        const string timedOut =
            "device provider \"toy-cloud\" did not release device lease-0 before cleanup was cancelled";
        var failure = await Assert.ThrowsAsync<EngineException>(() => finishing);
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Equal(
            closePending
                ? $"{timedOut}\nagent-device could not close session \"{Harness.SessionFor("ios", 0)}\" (the close did not finish in time)"
                : timedOut,
            failure.Message
        );
        Assert.NotNull(prepared);
    }

    [Fact]
    public async Task Reports_ENGINE_FAILURE_when_a_configuration_error_settles_first_but_another_release_failed_otherwise()
    {
        var cloud = new ToyCloud
        {
            OnRelease = async lease =>
            {
                if (lease.Id == "lease-0")
                {
                    throw new ConfigurationException("INVALID_CONFIG", "TOY_API_KEY was revoked");
                }

                await Task.Delay(10);
                throw new InvalidOperationException("stop failed");
            },
        };
        var h = Over(cloud);
        await h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Equal(
            "device provider \"toy-cloud\" could not release device lease-0: TOY_API_KEY was revoked; could not release device lease-1: stop failed",
            failure.Message
        );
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

    [Fact]
    public async Task Keeps_a_configuration_error_from_release_as_one_once_every_lease_was_tried()
    {
        var cloud = new ReleaseThrows(new ConfigurationException("INVALID_CONFIG", "TOY_API_KEY was revoked"));
        var h = Over(cloud);
        await h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None);
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None)
        );
        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Equal(
            "device provider \"toy-cloud\" could not release device lease-0: TOY_API_KEY was revoked; could not release device lease-1: TOY_API_KEY was revoked",
            failure.Message
        );
        Assert.Equal(["lease-0", "lease-1"], cloud.Released.Select(lease => lease.Id));
    }

    /// <summary>A toy cloud whose release throws after recording the lease.</summary>
    private sealed class ReleaseThrows(Exception error) : IDeviceProvider
    {
        private readonly ToyCloud _inner = new();

        public string Name => _inner.Name;

        public List<DeviceLease> Released => _inner.Released;

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            _inner.AcquireAsync(request, cancellationToken);

        public async Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        )
        {
            await _inner.ReleaseAsync(lease, context, cancellationToken);
            throw error;
        }
    }

    [Fact]
    public async Task Reports_a_release_failure_once_every_lease_was_tried_and_a_slot_outside_the_leases_as_an_engine_defect()
    {
        var cloud = new ToyCloud(failRelease: true);
        var h = Over(cloud);
        await h.Engine.PrepareAsync(h.PrepareInfo(2), CancellationToken.None);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None)
        );
        Assert.Contains("could not release device lease-0: stop failed", failure.Message, StringComparison.Ordinal);
        Assert.Equal(["lease-0", "lease-1"], cloud.Released.Select(lease => lease.Id));

        var again = Over(cloud);
        await again.Engine.PrepareAsync(again.PrepareInfo(1), CancellationToken.None);
        var outside = await Assert.ThrowsAsync<EngineException>(() => again.Boot("ios", 1));
        Assert.Contains("worker slot 1 is outside a device pool of 1", outside.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_prepared_lease_a_provider_backed_worker_falls_back_to_the_local_daemon_and_finish_has_nothing_to_release()
    {
        var cloud = new ToyCloud();
        var h = Over(cloud);
        await h.Boot("ios", 0);
        Assert.Equal([null], h.Connections);
        JsonAssert.Args("""{"platform":"ios","pick":"newest"}""", h.Fake.LastArgs("devices.boot"));
        await h.Engine.DisposeAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Equal([DeviceMethods.DevicesBoot, DeviceMethods.SessionsClose], h.Fake.Methods());
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Empty(cloud.Released);
    }

    [Fact]
    public async Task Releases_the_provider_lease_while_a_retained_session_close_is_pending()
    {
        var cloud = new ToyCloud();
        var runner = Over(cloud);
        await runner.Engine.PrepareAsync(runner.PrepareInfo(1), CancellationToken.None);
        var closing = new TaskCompletionSource();
        var closed = new TaskCompletionSource<JsonNode?>();
        runner.Fake.RespondAsync(DeviceMethods.SessionsClose, (_, _) =>
        {
            closing.TrySetResult();
            return closed.Task;
        });
        var finishing = runner.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        try
        {
            await closing.Task;
            Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
        }
        finally
        {
            closed.SetResult(new JsonObject());
            await finishing;
        }

        Assert.Equal(DeviceMethods.SessionsClose, runner.Fake.Methods()[^1]);
    }

    [Fact]
    public async Task Keeps_a_leased_session_for_a_replacement_worker_until_the_run_finishes()
    {
        var cloud = new ToyCloud();
        var runner = Over(cloud);
        var prepared = await runner.Engine.PrepareAsync(runner.PrepareInfo(1), CancellationToken.None);
        var env = Harness.WorkerEnv(prepared);
        using var reuse = new CancellationTokenSource();
        var retired = Over(cloud);
        await retired.Boot("ios", 0, env);
        await retired.Engine.DisposeAsync(TimeSpan.FromSeconds(5), reuse.Token, CancellationToken.None);
        Assert.Equal([DeviceMethods.DevicesBoot], retired.Fake.Methods());

        var replacement = Over(cloud);
        await replacement.Boot("ios", 0, env);
        Assert.Equal([Harness.SessionFor("ios", 0)], retired.Sessions);
        Assert.Equal([Harness.SessionFor("ios", 0)], replacement.Sessions);
        var connection = Assert.IsType<SlotBinding>(Assert.Single(replacement.Connections));
        Assert.Equal(
            ("lease-0", "sim-0", new DeviceDaemon("https://0.example", "token-0")),
            (connection.LeaseId, connection.Device, connection.Daemon)
        );
        Assert.Equal([DeviceMethods.DevicesBoot], replacement.Fake.Methods());
        await replacement.Engine.DisposeAsync(TimeSpan.FromSeconds(5), reuse.Token, CancellationToken.None);
        Assert.Equal([DeviceMethods.DevicesBoot], replacement.Fake.Methods());

        await runner.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(
            [DeviceMethods.DevicesBoot, DeviceMethods.CommandPrepare, DeviceMethods.SessionsClose],
            runner.Fake.Methods()
        );
        Assert.Equal([0], cloud.Acquired.Select(request => request.Slot));
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
        Assert.Equal([TimeSpan.FromSeconds(5)], cloud.ReleaseContexts.Select(context => context.Timeout));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("revoked")]
    public async Task Closes_a_leased_session_when_reuse_permission_is_missing_or_revoked(string permission)
    {
        var cloud = new ToyCloud();
        var runner = Over(cloud);
        var prepared = await runner.Engine.PrepareAsync(runner.PrepareInfo(1), CancellationToken.None);
        var worker = Over(cloud);
        await worker.Boot("ios", 0, Harness.WorkerEnv(prepared));
        using var reuse = new CancellationTokenSource();
        if (permission == "revoked")
        {
            reuse.Cancel();
        }

        CancellationToken? reuseSignal = permission == "revoked" ? reuse.Token : null;
        await worker.Engine.DisposeAsync(TimeSpan.FromSeconds(5), reuseSignal, CancellationToken.None);
        Assert.Equal([DeviceMethods.DevicesBoot, DeviceMethods.SessionsClose], worker.Fake.Methods());
        Assert.Empty(cloud.Released);

        await runner.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
    }

    [Fact]
    public async Task Closes_a_leased_session_it_was_allowed_to_keep_and_fails_the_dispose_when_a_device_locale_cannot_be_put_back()
    {
        var cloud = new ToyCloud();
        var runner = Over(cloud);
        var prepared = await runner.Engine.PrepareAsync(runner.PrepareInfo(1), CancellationToken.None);
        var worker = Over(cloud);
        worker.Fake.Respond(DeviceMethods.SettingsUpdate, args =>
        {
            if (args?["state"]?.GetValue<string>() == "en-GB")
            {
                throw new AgentDeviceError("COMMAND_FAILED", "simctl spawn failed");
            }

            return new JsonObject { ["locale"] = args?["state"]?.DeepClone(), ["previousLocale"] = "en-GB" };
        });
        var session = await worker.Boot("ios", 0, Harness.WorkerEnv(prepared));
        await session.Device.SetLocaleAsync("fr-FR");
        await Assert.ThrowsAsync<EngineException>(() =>
            worker.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None)
        );
        using var reuse = new CancellationTokenSource();
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            worker.Engine.DisposeAsync(TimeSpan.FromSeconds(5), reuse.Token, CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);

        // The replacement cannot take the restore over, so it gets no session that looks clean.
        Assert.Equal(
            [
                "devices.boot:",
                "settings.update:fr-FR",
                "settings.update:en-GB",
                "settings.update:en-GB",
                "sessions.close:",
            ],
            worker.Fake.Calls.Select(call => call.Method + ":" + call.Args?["state"]?.GetValue<string>())
        );
        await runner.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
    }

    /// <summary>
    /// .NET-only: the run's worker lifecycle, the path <c>e2e explore</c>, <c>e2e mcp</c>, and the open session take. The host prepares the
    /// engine once, runs its attempts one at a time, and finishes the engine when it closes. The leased device must stay booted across the
    /// attempts, its session close at the finish, and the lease release after it.
    /// </summary>
    [Fact]
    public async Task Reuses_the_leased_worker_across_attempts_through_the_standalone_host()
    {
        var cloud = new ToyCloud();
        var runner = Over(cloud);
        var target = runner.Engine.Options.TargetName;
        var host = await Standalone.OpenWorkerAsync(
            new StandaloneHostOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(runner.Engine),
                TargetName = target,
                ProjectRoot = Directory.GetCurrentDirectory(),
            }
        );

        // Prepare warms the device (one boot) and the first attempt boots it under the session; the second attempt boots nothing.
        var boots = 0;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var opened = await host.OpenAttemptAsync(
                new E2ESessionOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(runner.Engine),
                    TargetName = target,
                    TestTitle = $"attempt {attempt}",
                }
            );
            Assert.Empty(await opened.CloseAsync());
            if (attempt == 1)
            {
                boots = runner.Fake.Methods().Count(method => method == DeviceMethods.DevicesBoot);
            }
        }

        Assert.Equal(boots, runner.Fake.Methods().Count(method => method == DeviceMethods.DevicesBoot));
        Assert.DoesNotContain(DeviceMethods.SessionsClose, runner.Fake.Methods());
        Assert.Empty(cloud.Released);

        Assert.Empty(await host.CloseAsync());
        Assert.Equal(DeviceMethods.SessionsClose, runner.Fake.Methods()[^1]);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
    }

    /// <summary>
    /// .NET-only: upstream's run prepares a target once and finishes it after its last worker. Through the port's run path, prepare leases the
    /// device, the attempt runs on it, and the run's finish closes its session and then releases the lease.
    /// </summary>
    [Fact]
    public async Task Runs_the_lease_through_the_runner_and_releases_it_when_the_run_ends()
    {
        var cloud = new ToyCloud();
        var runner = Over(cloud);

        var outcome = await MobileRun.RunAsync(
            runner.Engine,
            [new InMemoryTest("keeps the lease", _ => Task.CompletedTask)]
        );

        Assert.Equal(RunStatus.Passed, outcome.Status);
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
        Assert.Equal(DeviceMethods.SessionsClose, runner.Fake.Methods()[^1]);
    }

    /// <summary>
    /// .NET-only: the public dispose hook of upstream's engine. A live reuse signal keeps a worker's leased session for a replacement, and a null
    /// signal closes it; the lease is left to the run's finish either way.
    /// </summary>
    [Fact]
    public async Task Disposes_a_worker_with_the_reuse_permission_its_signal_grants()
    {
        var cloud = new ToyCloud();
        var runner = Over(cloud);
        var target = runner.Engine.Options.TargetName;
        var host = await Standalone.OpenWorkerAsync(
            new StandaloneHostOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(runner.Engine),
                TargetName = target,
                ProjectRoot = Directory.GetCurrentDirectory(),
            }
        );
        var attempt = await host.OpenAttemptAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(runner.Engine),
                TargetName = target,
                TestTitle = "attempt",
            }
        );
        Assert.Empty(await attempt.CloseAsync());
        var disposable = (IDisposableEngine)runner.Engine;
        using var reuse = new CancellationTokenSource();

        await disposable.DisposeAsync(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), ReuseSignal = reuse.Token },
            CancellationToken.None
        );

        Assert.DoesNotContain(DeviceMethods.SessionsClose, runner.Fake.Methods());
        Assert.Empty(cloud.Released);

        // The kept worker left the engine with its session, so a dispose without the permission has no worker of its own left to close.
        var calls = runner.Fake.Methods().Count;
        await disposable.DisposeAsync(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5) },
            CancellationToken.None
        );

        Assert.Equal(calls, runner.Fake.Methods().Count);
        Assert.Empty(await host.CloseAsync());
        Assert.Equal(["lease-0"], cloud.Released.Select(lease => lease.Id));
    }
}
