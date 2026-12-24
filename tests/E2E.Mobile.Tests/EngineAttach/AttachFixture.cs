// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.EngineAttach;

/// <summary>
/// What the tests of <c>engine-attach.test.ts</c> share: an open session as agent-device's <c>session list</c> reports it, a harness attached
/// through <c>AGENT_DEVICE_SESSION</c> or through <c>session</c>, and the reads of what the engine did. .NET-only: upstream defines them at the top
/// of its test file.
/// </summary>
internal static class AttachFixture
{
    public const string Udid = "0F5D8E2A-6B7C-4D3E-9A1B-2C3D4E5F6A7B";

    /// <summary>An open session as agent-device's <c>session list</c> reports it; <paramref name="omitAddress"/> simulates an older daemon.</summary>
    public static JsonObject Open(
        string name,
        string? address = null,
        bool omitAddress = false,
        string? id = null,
        string? deviceName = null,
        string platform = "ios",
        string? kind = "simulator"
    )
    {
        var session = new JsonObject { ["name"] = name };
        if (!omitAddress)
        {
            session["address"] = address ?? name;
        }

        session["createdAt"] = 0;
        session["device"] = new JsonObject
        {
            ["platform"] = platform,
            ["id"] = id ?? Udid,
            ["name"] = deviceName ?? "iPhone 17",
            ["kind"] = kind,
        };
        session["identifiers"] = new JsonObject();
        return session;
    }

    public static JsonArray Listed(params JsonObject[] sessions) => [.. sessions];

    /// <summary>Upstream's <c>daemonNotRunning()</c>.</summary>
    public static AgentDeviceError DaemonNotRunning() =>
        new(
            "COMMAND_FAILED",
            "daemon not running",
            new Dictionary<string, object?> { ["reason"] = "daemon-not-running" }
        );

    /// <summary>A harness attached through <c>AGENT_DEVICE_SESSION=mine</c>, whose daemon has <paramref name="sessions"/> open.</summary>
    public static Harness Attached(JsonArray sessions, Func<MobileOptions, MobileOptions>? configure = null)
    {
        var h = Harness.Create(configure);
        h.Environment["AGENT_DEVICE_SESSION"] = "mine";
        h.Fake.Respond(DeviceMethods.SessionsList, _ => sessions.DeepClone());
        return h;
    }

    /// <summary>A harness with <c>session: "mine"</c>, whose daemon has <paramref name="sessions"/> open.</summary>
    public static Harness Named(JsonArray sessions, Func<MobileOptions, MobileOptions>? configure = null)
    {
        var h = Harness.Create(options => (configure?.Invoke(options) ?? options) with { Session = "mine" });
        h.Fake.Respond(DeviceMethods.SessionsList, _ => sessions.DeepClone());
        return h;
    }

    public static int Count(Harness h, string method) => h.Fake.Methods().Count(called => called == method);

    /// <summary>
    /// The clients the engine made that may start the daemon. .NET-only: upstream spies on <c>ensureDaemon</c>; the port starts the daemon when a
    /// client first calls it, so a client that reaches only a running daemon never does.
    /// </summary>
    public static int DaemonStarts(Harness h) =>
        h.Connections.Count(connection => connection is not { ReachesRunningDaemonOnly: true });

    /// <summary>Nothing the engine did changed the attached session or its daemon.</summary>
    public static void Untouched(Harness h)
    {
        Assert.Equal(0, DaemonStarts(h));
        foreach (var method in new[] { "devices.boot", "command.prepare", "sessions.close", "apps.close" })
        {
            Assert.Equal(0, Count(h, method));
        }
    }

    public static Task<MobilePrepareResult> PrepareAsync(
        Harness h,
        int slots = 1,
        Action<string>? log = null,
        IEnumerable<string>? reservedResources = null,
        CancellationToken cancellationToken = default,
        object? overrides = null
    ) =>
        h.Engine.PrepareAsync(
            h.PrepareInfo(slots, log: log, reservedResources: reservedResources, overrides: overrides),
            cancellationToken
        );

    public static IReadOnlyList<SlotBinding> Bindings(MobilePrepareResult prepared) =>
        DeviceBindings.Decode(prepared.Env[Harness.PoolVariableIn(prepared.Env, "IOS")]) ?? [];

    /// <summary>Starts the worker of slot 0 on what prepare left, as a worker that did <c>init</c> and <c>startAttempt</c> does.</summary>
    public static async Task<DeviceSession> OpenAsync(
        Harness h,
        MobilePrepareResult prepared,
        string? artifactsDir = null,
        string target = "ios",
        object? overrides = null
    ) => await h.Boot(target, env: Harness.WorkerEnv(prepared), artifactsDir: artifactsDir, overrides: overrides);

    /// <summary>A worker started without prepare's data, through the handle a run builds: the first attempt of slot 0.</summary>
    public static async Task<EngineHandle> StartUnpreparedAsync(
        Harness h,
        Action<string>? log = null,
        string attemptId = "a1",
        Func<Task<IReadOnlyList<string>>>? getReservedResources = null
    )
    {
        var handle = MobileEngine.BuildHandle(h.Engine.Runtime);
        await handle.Init!(
            new EngineInitInfo
            {
                RunId = "run-1",
                TargetName = "ios",
                WorkerSlot = 0,
                Env = new Dictionary<string, string?>(),
                ProjectRoot = h.Root,
                Log = log ?? (_ => { }),
                GetReservedResources = getReservedResources is null ? null : _ => getReservedResources(),
            }
        );
        await handle.StartAttempt!(Attempt(h, attemptId));
        return handle;
    }

    public static EngineAttemptContext Attempt(Harness h, string id) =>
        new()
        {
            AttemptId = id,
            ArtifactsDir = Path.Combine(h.Root, "artifacts"),
            ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
            AppLog = _ => { },
            Navigation = _ => { },
            Environment = _ => { },
        };

    public static EngineCleanupContext Cleanup() => new(CancellationToken.None, TimeSpan.FromSeconds(5));

    public static Task DisposeWorkersAsync(Harness h, CancellationToken signal = default, TimeSpan? timeout = null) =>
        h.Engine.DisposeAsync(timeout ?? TimeSpan.FromSeconds(5), null, signal);

    public static async Task<Exception> Rejection(Task pending)
    {
        try
        {
            await pending;
        }
        catch (Exception cause)
        {
            return cause;
        }

        throw new InvalidOperationException("expected a rejection");
    }

    /// <summary>Waits for what a pending call does on another thread, bounded so a test that never gets there fails.</summary>
    public static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition never held");
            await Task.Delay(5);
        }
    }

    /// <summary>The farm provider upstream's tests use for a target whose devices a provider leases.</summary>
    public static IDeviceProvider Farm() => new FarmProvider();

    private sealed class FarmProvider : IDeviceProvider
    {
        public string Name => "farm";

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new DeviceLease { Id = "lease-1", Daemon = new DeviceDaemon("http://10.0.0.7:4700") });

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }
}
