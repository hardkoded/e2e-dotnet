// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.Mobile.State;

namespace E2E.Mobile;

/// <summary>What a worker's start is given: which target and worker slot it serves, and the environment <c>prepare</c> left.</summary>
internal sealed record MobileStartInfo
{
    public string RunId { get; init; } = "";

    /// <summary>The attempt's id, which a provider that records names the recording by. Upstream's <c>EngineAttemptContext.attemptId</c>. Defaults to a new one.</summary>
    public string AttemptId { get; init; } = Guid.NewGuid().ToString("n");

    public required string TargetName { get; init; }

    public int WorkerSlot { get; init; }

    /// <summary>
    /// The device and session a context opened beside a worker's drives (<c>context.create()</c>, upstream's <c>openAnother</c>), in place of the ones the
    /// worker's slot has from <c>prepare</c>.
    /// </summary>
    internal (SlotBinding Binding, string Session)? Another { get; init; }

    /// <summary>The <c>launch()</c> host this worker belongs to; the target is held by one host.</summary>
    public string? HostId { get; init; }

    /// <summary>
    /// The device and session this worker's slot drives, from the <see cref="MobileResource"/> <c>prepare</c> handed it. Null for a worker started without
    /// <c>prepare</c>'s data, which acquires a free device of its own.
    /// </summary>
    public SlotBinding? Binding { get; init; }

    /// <summary>The agent-device session this worker drives, from its <see cref="MobileResource"/> when it has one.</summary>
    public string? Session { get; init; }

    /// <summary>Engine-specific settings for this launch, as upstream's <c>EngineLaunchOptions.overrides</c>: <see cref="MobileLaunchOptions.Device"/> names a local device.</summary>
    public object? Overrides { get; init; }

    /// <summary>The host's <c>getReservedResources</c> reader, when a launch may open a device beside the worker's.</summary>
    internal Func<CancellationToken, Task<IReadOnlySet<string>>>? ReadReservedDevices { get; init; }

    public string ProjectRoot { get; init; } = Directory.GetCurrentDirectory();

    /// <summary>The directory the worker keeps its storage cleanup receipts in, shared by the workers of a run and by a replacement worker. Upstream's <c>MobileResource.receiptDir</c>. Default: the one <c>prepare</c> made, else one of the worker's own.</summary>
    public string? ReceiptDir { get; init; }

    /// <summary>The run's environment, the same prepare saw; the worker reads it for <c>E2E_DEVICE</c> and provider options, never the process environment.</summary>
    public IReadOnlyDictionary<string, string?> Env { get; init; } = new Dictionary<string, string?>();

    public Action<string> Log { get; init; } = static _ => { };

    /// <summary>The attempt's artifact directory: where a video is written. Null for a worker started without one.</summary>
    public string? ArtifactsDir { get; init; }

    /// <summary>Takes the screen a locate matched against, for the attempt's trace. Upstream's <c>EngineAttemptContext.screen</c>.</summary>
    public Action<Observation>? Screen { get; init; }

    /// <summary>Takes the facts about what the attempt runs on. Upstream's <c>EngineAttemptContext.environment</c>.</summary>
    public Action<IReadOnlyDictionary<string, string>>? Environment { get; init; }

    /// <summary>Takes one completed phase in milliseconds, named <c>mobile.*</c>, with <c>E2E_DEBUG</c>. Upstream's <c>EngineOpenOptions.onTiming</c>.</summary>
    public Action<string, double>? OnTiming { get; init; }

    /// <summary>The budget of one input. Upstream reads it per call, from <c>operation.timeoutMs</c>; see <see cref="MobileSurface.ActionTimeout"/>.</summary>
    public TimeSpan ActionTimeout { get; init; } = E2EDefaults.ActionTimeout;
}

/// <summary>
/// What every worker of one mobile engine shares: its options, client factory, pool, and the surfaces with an attempt
/// open. Upstream's <c>MobileRuntime</c> (<c>mobile/src/worker.ts</c>), built by <c>mobileRuntime()</c>
/// (<c>mobile/src/engine.ts</c>). The port's surface settings live in <see cref="Options"/>, as they did on the
/// options before this runtime split them out; the registries below (worker per slot, claimed slots, surfaces with an
/// attempt open, in-flight commands per device) are .NET-only: upstream's worker holds one surface per worker process,
/// while this runtime serves every slot of a handle in one process, as one engine of the port serves several workers.
/// </summary>
internal sealed partial class MobileRuntime
{
    private readonly List<MobileSurface> _sessions = [];

    // .NET-only: upstream's surface holds one `client`, `bound`, and `recording` for its worker. The port's attempt is a MobileSurface, so
    // the runtime keeps the device of each worker here, across the attempts that run on it, until the worker is disposed. The owner is the
    // target, the host that prepared the worker, and its slot: two preparations of one target on one runtime keep separate workers.
    private readonly Lock _workersGate = new();
    private readonly Dictionary<(string Target, string? HostId, int Slot), DeviceWorker> _workers = [];

    // .NET-only: upstream's worker holds one `attempt`; this runtime serves several slots of several hosts, so the claims are per slot, under their own lock.
    private readonly Lock _slotsGate = new();
    private readonly HashSet<(string Target, string? HostId, int Slot)> _claimedSlots = [];

    private readonly Dictionary<(string Target, int Slot, string? Device), InflightCommands> _inflight = [];

    // .NET-only: the device this engine's attempt leased from a shared configured pool, the run id that keeps its session distinct,
    // what its coordinated prepare bound, and the in-flight prepare so an attempt that cannot start stops it before returning the device.
    private readonly Lock _leaseGate = new();
    private MobileDevicePoolCoordinator.Lease? _deviceLease;
    private string? _coordinatedRunId;
    private MobilePrepareInfo? _coordinatedPrepare;
    private TaskCompletionSource<bool>? _coordinatedPrepareDone;
    private CancellationTokenSource? _coordinatedPrepareAbort;
    private bool _coordinatedPrepareAbandoned;
    private readonly HashSet<MobileDevicePoolCoordinator.Lease> _deferredLeases = [];

    /// <summary>Creates the runtime over the local agent-device daemon, or the daemon a lease names. Needs Node 22.12 or newer at run time. A provider that implements <see cref="IDeviceClientSource"/> makes the clients itself instead.</summary>
    internal MobileRuntime(MobileOptions options)
        : this(options, ClientsOf(options), EnsureLocalDaemonAsync) { }

    /// <summary>
    /// Creates the runtime over a client of the caller's making: the seam unit tests script. <paramref name="startDaemon"/> starts the
    /// local daemon; without one nothing is started (upstream's <c>mobileRuntime</c>).
    /// </summary>
    internal MobileRuntime(
        MobileOptions options,
        DeviceClientFactory createClient,
        Func<CancellationToken, Task>? startDaemon = null
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(createClient);
        Validate(options);
        Options = options;
        CreateClient = createClient;
        _startDaemon = startDaemon ?? (static _ => Task.CompletedTask);
        Pool = new DevicePool(options, createClient);
    }

    public MobileOptions Options { get; }

    private readonly Func<CancellationToken, Task> _startDaemon;

    /// <summary>
    /// .NET-only: splits a configured device pool among the parallel test fixtures of this process. <c>MobileAppHost</c> attaches
    /// it; a standalone engine leaves it null and binds its slots as upstream does.
    /// </summary>
    internal MobileDevicePoolCoordinator? DevicePoolCoordinator { get; set; }

    /// <summary>The target's devices, one per worker slot.</summary>
    public DevicePool Pool { get; }

    /// <summary>How a surface's client is made, for its session and connection.</summary>
    internal DeviceClientFactory CreateClient { get; }

    /// <summary>Starts the local daemon, or finds the one that runs; a cancel ends the wait. Upstream's <c>ensureDaemon</c>.</summary>
    internal async Task EnsureDaemonAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _startDaemon(cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled("starting the agent-device daemon cancelled");
        }
    }

    /// <summary>Upstream's <c>ensureLocalDaemon</c>: a remote daemon at <c>AGENT_DEVICE_DAEMON_BASE_URL</c> is not ours to start.</summary>
    private static async Task EnsureLocalDaemonAsync(CancellationToken cancellationToken)
    {
        if (AgentDeviceDaemon.NonBlank(Environment.GetEnvironmentVariable("AGENT_DEVICE_DAEMON_BASE_URL")) is null)
        {
            await AgentDeviceDaemon.LocalAsync(null, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The code that performs node actions, keys, scrolls, and screenshots.</summary>
    internal IDeviceActions Actions { get; set; } = new DeviceActions();

    /// <summary>The clock the transition budget counts on. Tests replace it with one the delays advance.</summary>
    internal TimeProvider Clock
    {
        get;
        set
        {
            field = value;
            Pool.Clock = value;
        }
    } = TimeProvider.System;

    /// <summary>
    /// How the engine reads the environment variables <c>AGENT_DEVICE_SESSION</c>, <c>E2E_DEVICE</c>, and the daemon's own. .NET-only: tests
    /// script it, where upstream's stub the process environment (<c>vi.stubEnv</c>), which parallel test classes here must not share.
    /// </summary>
    internal Func<string, string?> ReadEnvironment { get; set; } =
        static name => Environment.GetEnvironmentVariable(name);

    /// <summary>
    /// The host commands a local session save runs (<c>adb</c>, <c>xcrun</c>, <c>plutil</c>, <c>sqlite3</c>). Upstream's <c>MobileRuntime.stateRunner</c>:
    /// tests replace it. Null runs the real ones.
    /// </summary>
    internal IStateCommandRunner? StateRunner { get; set; }

    /// <summary>
    /// The environment a session save runs host commands with and a device provider's storage hooks are given. .NET-only: upstream passes
    /// <c>process.env</c>, which tests here script per runtime, as <see cref="ReadEnvironment"/>. Default: the process's.
    /// </summary>
    internal Func<IReadOnlyDictionary<string, string?>> StateEnvironment { get; set; } = ProcessEnvironment;

    private static Dictionary<string, string?> ProcessEnvironment()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            env[(string)entry.Key] = entry.Value as string;
        }

        return env;
    }

    // The receipt directory each prepared target keeps, which its finish prunes. Upstream's `prepare` makes one per call and prunes it in its `dispose`.
    private readonly Dictionary<(string Target, string? Host), string> _receiptDirs = [];

    /// <summary>The receipt directory <see cref="PrepareAsync"/> made for a target, if it did.</summary>
    internal string? ReceiptDirOf(string targetName, string? hostId)
    {
        lock (_receiptDirs)
        {
            return _receiptDirs.GetValueOrDefault((targetName, hostId));
        }
    }

    /// <summary>The wait between two attempts at a sparse snapshot. Tests replace it to spend no time.</summary>
    internal Func<TimeSpan, CancellationToken, Task> Delay { get; set; } =
        static (span, token) => Task.Delay(span, token);

    /// <summary>The surfaces behind the attempts this runtime started that have not closed: the attempts running right now.</summary>
    internal IReadOnlyList<MobileSurface> ActiveSurfaces
    {
        get
        {
            lock (_sessions)
            {
                return [.. _sessions];
            }
        }
    }

    internal void Register(MobileSurface session)
    {
        lock (_sessions)
        {
            _sessions.Add(session);
        }
    }

    /// <summary>Takes a session off <see cref="ActiveSurfaces"/>. True when it was one of them, so only the call that removed it frees the slot it held.</summary>
    internal bool Unregister(MobileSurface session)
    {
        lock (_sessions)
        {
            return _sessions.Remove(session);
        }
    }

    /// <summary>The worker of a host's slot the runtime keeps, or a new one for the binding when it has none (upstream's surface, one per worker).</summary>
    internal DeviceWorker WorkerOf(string targetName, string? hostId, int slot, SlotBinding? binding)
    {
        lock (_workersGate)
        {
            if (!_workers.TryGetValue((targetName, hostId, slot), out var worker))
            {
                _workers[(targetName, hostId, slot)] = worker = new DeviceWorker { Binding = binding };
            }

            return worker;
        }
    }

    /// <summary>
    /// Every device the runtime's workers drive, by the binding each was handed and the id its boot reported, so <see cref="DevicePool.AcquireAsync"/>
    /// never hands a second context a device the first one is on. Upstream's <c>MobileWorkerScope.driven</c>.
    /// </summary>
    internal HashSet<string> DrivenDevices()
    {
        var devices = new HashSet<string>(StringComparer.Ordinal);
        lock (_workersGate)
        {
            foreach (var worker in _workers.Values)
            {
                if (DeviceBindings.DeviceKey(worker.Binding) is { } key)
                {
                    devices.Add(key);
                }

                if (worker.Bound is { } bound)
                {
                    foreach (
                        var id in new[] { bound.DeviceId, bound.DeviceName }.Where(id => !string.IsNullOrEmpty(id))
                    )
                    {
                        devices.Add(id);
                    }
                }
            }
        }

        return devices;
    }

    /// <summary>The devices an open beside the first is acquiring, until its surface is started, so two such opens never boot the same one.</summary>
    internal HashSet<string> Reserving { get; } = new(StringComparer.Ordinal);

    /// <summary>Reserves a device for an open beside the first, unless <paramref name="reserved"/>, a worker, or another open holds it; what it reserved is <paramref name="claimed"/>, to release.</summary>
    internal bool Reserve(string device, IReadOnlySet<string> reserved, List<string> claimed)
    {
        lock (Reserving)
        {
            // Read again under the lock: an open beside this one may have started its surface since the caller looked.
            if (reserved.Contains(device) || DrivenDevices().Contains(device) || !Reserving.Add(device))
            {
                return false;
            }

            claimed.Add(device);
            return true;
        }
    }

    /// <summary>Releases what <see cref="Reserve"/> took, once the surface's own devices keep the next open off them.</summary>
    internal void ReleaseReservations(IEnumerable<string> devices)
    {
        lock (Reserving)
        {
            foreach (var device in devices)
            {
                Reserving.Remove(device);
            }
        }
    }

    private int _contextSlots;

    /// <summary>A worker slot of its own for a context opened beside a worker's, which no prepared slot takes.</summary>
    internal int NextContextSlot() => int.MaxValue / 2 + Interlocked.Increment(ref _contextSlots);

    /// <summary>Whether the runtime keeps a worker for a host's slot already.</summary>
    internal bool HasWorker(string targetName, string? hostId, int slot)
    {
        lock (_workersGate)
        {
            return _workers.ContainsKey((targetName, hostId, slot));
        }
    }

    /// <summary>Takes the worker a host's slot keeps off the runtime, so it is disposed once.</summary>
    internal DeviceWorker? TakeWorker(string targetName, string? hostId, int slot)
    {
        lock (_workersGate)
        {
            return _workers.Remove((targetName, hostId, slot), out var worker) ? worker : null;
        }
    }

    /// <summary>Forgets a worker the runtime disposed, if it still holds that one for the owner.</summary>
    internal void DropWorker((string Target, string? HostId, int Slot) slot, DeviceWorker worker)
    {
        lock (_workersGate)
        {
            if (_workers.TryGetValue(slot, out var held) && ReferenceEquals(held, worker))
            {
                _workers.Remove(slot);
            }
        }
    }

    /// <summary>Takes every worker the runtime keeps, or only those of one host's preparation, so each is disposed once.</summary>
    private List<(string Target, string? HostId, int Slot, DeviceWorker Worker)> TakeWorkers(
        (string Target, string? HostId)? owner = null
    )
    {
        lock (_workersGate)
        {
            var taken = _workers
                .Where(pair =>
                    owner is not { } only
                    || (
                        string.Equals(pair.Key.Target, only.Target, StringComparison.Ordinal)
                        && string.Equals(pair.Key.HostId, only.HostId, StringComparison.Ordinal)
                    )
                )
                .Select(pair => (pair.Key.Target, pair.Key.HostId, pair.Key.Slot, pair.Value))
                .ToList();
            foreach (var entry in taken)
            {
                _workers.Remove((entry.Target, entry.HostId, entry.Slot));
            }

            return taken;
        }
    }

    /// <summary>Claims one worker slot of a host for an attempt. Upstream's <c>startAttempt</c> refuses one while <c>this.attempt</c> is set.</summary>
    internal void ClaimSlot(string targetName, string? hostId, int workerSlot)
    {
        lock (_slotsGate)
        {
            if (!_claimedSlots.Add((targetName, hostId, workerSlot)))
            {
                throw DeviceSupport.InvalidState("an attempt is already running on this agent-device engine");
            }
        }
    }

    /// <summary>Frees the worker slot of a host an attempt held. A slot nobody holds stays free.</summary>
    internal void ReleaseSlot(string targetName, string? hostId, int workerSlot)
    {
        lock (_slotsGate)
        {
            _claimedSlots.Remove((targetName, hostId, workerSlot));
        }
    }

    /// <summary>
    /// The device commands still running on one worker slot's device (the lease or device its binding names), kept across the attempts that drive it. Upstream's surface is
    /// the worker and holds them itself; the port's session is one attempt, so the runtime holds them for the slot.
    /// </summary>
    internal InflightCommands InflightOf(string targetName, int slot, SlotBinding? binding)
    {
        lock (_inflight)
        {
            var key = (targetName, slot, binding?.LeaseId ?? DeviceBindings.DeviceLabel(binding));
            if (!_inflight.TryGetValue(key, out var commands))
            {
                _inflight[key] = commands = new InflightCommands();
            }

            return commands;
        }
    }

    /// <summary>Starts one attempt's surface: boots its slot's device under its session and resumes the session prepare opened there.</summary>
    internal async Task<MobileSurface> StartSurfaceAsync(MobileStartInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (CoordinatedRunId(info.RunId) is { } runId)
        {
            info = info with { RunId = runId };
        }

        try
        {
            var surface = await MobileSurface.StartAsync(this, info, cancellationToken).ConfigureAwait(false);
            lock (_leaseGate)
            {
                // The session started: its close or the run's finish gives the lease back from here on.
                _coordinatedPrepare = null;
            }

            return surface;
        }
        catch
        {
            // A start refused while another attempt runs keeps the device it drives; a start that never opened one gives it back,
            // closing what prepare warmed so a parallel fixture can drive the device.
            await ReleaseUnstartedAttemptAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Ends the attempts running on this runtime, within the cleanup budget: each one's dangling recording is stopped and its slot freed. The
    /// workers stay booted for the next attempt on their slot. Upstream's worker-level <c>endAttempt</c>. Cold, with no attempt running, it is a
    /// no-op.
    /// </summary>
    internal async Task EndAllAttemptsAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        // Together, so one budget bounds the lot and one failing close does not leave the others running.
        await Task.WhenAll(ActiveSurfaces.Select(session => session.EndAttemptAsync(timeout, cancellationToken)))
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Disposes every worker this runtime keeps and ends the attempts still running. Upstream's worker-level <c>dispose</c>: with a <paramref name="reuse"/>
    /// signal that is not revoked, a leased device keeps its session for a replacement worker, and the lease is left to the run's finish. With an
    /// <paramref name="owner"/>, only the workers and attempts that host's preparation owns are ended.
    /// </summary>
    internal async Task DisposeWorkersAsync(
        TimeSpan timeout,
        CancellationToken? reuse,
        CancellationToken cancellationToken,
        (string Target, string? HostId)? owner = null
    )
    {
        foreach (var session in ActiveSurfaces)
        {
            if (
                owner is { } only
                && (
                    !string.Equals(session.Slot.Target, only.Target, StringComparison.Ordinal)
                    || !string.Equals(session.Slot.HostId, only.HostId, StringComparison.Ordinal)
                )
            )
            {
                continue;
            }

            if (Unregister(session))
            {
                ReleaseSlot(session.Slot.Target, session.Slot.HostId, session.Slot.Slot);
            }
        }

        await Task.WhenAll(
                TakeWorkers(owner)
                    .Select(entry =>
                        MobileSurface.DisposeWorkerAsync(
                            this,
                            (entry.Target, entry.HostId, entry.Slot),
                            entry.Worker,
                            timeout,
                            reuse,
                            cancellationToken
                        )
                    )
            )
            .ConfigureAwait(false);
        ReleaseDeviceLease();
    }

    /// <summary>
    /// Closes the sessions the run kept open across its attempts, then the sessions prepare opened, and releases the leases, once per run and
    /// target. The kept workers close first, each within the finish's cleanup budget; a close that outlives it is abandoned, as a hung hook is, and the release follows.
    /// </summary>
    internal async Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);

        // Together, as upstream's pool finish runs its session closes beside the source release under the one budget: a hung close does
        // not delay the release.
        try
        {
            await Task.WhenAll(
                    DisposeWorkersAsync(info.CleanupTimeout, null, cancellationToken, (info.TargetName, info.HostId)),
                    Pool.FinishAsync(info, cancellationToken)
                )
                .ConfigureAwait(false);
        }
        finally
        {
            // The run's end only drops the in-process claim: the user's session stays open.
            ReleaseAttachedHold(info.TargetName, info.HostId);
            string? receipts;
            lock (_receiptDirs)
            {
                _receiptDirs.Remove((info.TargetName, info.HostId), out receipts);
            }

            if (receipts is not null)
            {
                MobileStateLifecycle.PruneDirtySlotLedger(receipts);
            }

            ReleaseDeviceLease();
        }
    }

    /// <summary>
    /// Leases one device of <see cref="MobileOptions.Devices"/> for this engine's attempt when a coordinator is attached, a pool
    /// is configured, no single device or <c>E2E_DEVICE</c> overrides it, and prepare is not attaching to an open session.
    /// </summary>
    private async Task<MobileDevicePoolCoordinator.Lease?> AcquireCoordinatedDeviceAsync(
        MobilePrepareInfo info,
        MobileDevicePoolCoordinator? coordinator,
        CancellationToken cancellationToken
    )
    {
        if (coordinator is null || Options.Devices is not { Count: > 0 } devices)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        lock (_leaseGate)
        {
            if (_deviceLease is { } existing)
            {
                _coordinatedRunId ??= $"{info.RunId}.{existing.Token}";
                return existing;
            }
        }

        var lease = await coordinator.AcquireAsync(devices, cancellationToken).ConfigureAwait(false);
        lock (_leaseGate)
        {
            if (_deviceLease is { } raced)
            {
                lease.Dispose();
                return raced;
            }

            _deviceLease = lease;
            _coordinatedRunId = $"{info.RunId}.{lease.Token}";
            return lease;
        }
    }

    private MobileDevicePoolCoordinator? CoordinatorFor(MobilePrepareInfo info) =>
        DevicePoolCoordinator is { } coordinator && CanCoordinate(info) ? coordinator : null;

    private bool CanCoordinate(MobilePrepareInfo info) =>
        info.Slots != 0
        && Options.Devices is { Count: > 0 }
        && Options.Device is null
        && Options.Provider is null
        && info.Device is null
        && string.IsNullOrWhiteSpace(info.Env.GetValueOrDefault(DevicePool.DeviceVariable));

    private string? CoordinatedRunId(string runId)
    {
        lock (_leaseGate)
        {
            return _coordinatedRunId is { } coordinated && coordinated != runId ? coordinated : null;
        }
    }

    /// <summary>Gives back the device a shared configured pool leased for this engine, once.</summary>
    internal void ReleaseDeviceLease()
    {
        MobileDevicePoolCoordinator.Lease? lease;
        MobileDevicePoolCoordinator.Lease[] deferred;
        lock (_leaseGate)
        {
            lease = _deviceLease;
            _deviceLease = null;
            _coordinatedRunId = null;
            _coordinatedPrepare = null;
            deferred = [.. _deferredLeases];
            _deferredLeases.Clear();
        }

        lease?.Dispose();
        foreach (var held in deferred)
        {
            held.Dispose();
        }
    }

    /// <summary>
    /// Gives back what a coordinated prepare bound for an attempt that never started a session: stops an in-flight prepare, closes the
    /// sessions prepare warmed for the target and releases the device pool lease. .NET-only: parallel fixtures take one device per
    /// attempt, so a start that failed before a session existed must not keep holding it until the run ends. Never throws.
    /// </summary>
    internal async Task ReleaseUnstartedAttemptAsync()
    {
        if (ActiveSurfaces.Count > 0)
        {
            return;
        }

        Task? preparing;
        lock (_leaseGate)
        {
            preparing = _coordinatedPrepareDone?.Task;
            // Abandoned even before a pending prepare registers: a cancellation that lands between starting a prepare and its
            // lease acquisition must keep the prepare from acquiring a device later.
            _coordinatedPrepareAbandoned = true;
            _coordinatedPrepareAbort?.Cancel();
        }

        if (preparing is not null)
        {
            try
            {
                await preparing.WaitAsync(E2EDefaults.CleanupTimeout).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // A preparation that outlives the budget keeps its reservation, and its own completion releases it.
            catch (Exception)
            {
                return;
            }
#pragma warning restore CA1031
        }

        MobilePrepareInfo? prepared;
        MobileDevicePoolCoordinator.Lease? lease;
        lock (_leaseGate)
        {
            prepared = _coordinatedPrepare;
            lease = _deviceLease;
            _deviceLease = null;
            _coordinatedRunId = null;
            _coordinatedPrepare = null;
        }

        await ReleasePreparedAndLeaseAsync(prepared, lease).ConfigureAwait(false);
    }

    [SlopwatchSuppress("SW003", "A cleanup failure must not replace the start failure that is being reported")]
    private static async Task ReleasePreparedAndLeaseAsync(
        DevicePool pool,
        MobilePrepareInfo? prepared,
        MobileDevicePoolCoordinator.Lease? lease
    )
    {
        try
        {
            if (prepared is not null)
            {
                await pool.FinishAsync(
                        new MobileFinishInfo
                        {
                            RunId = prepared.RunId,
                            TargetName = prepared.TargetName,
                            HostId = prepared.HostId,
                            Env = prepared.Env,
                            Log = prepared.Log,
                            CleanupTimeout = E2EDefaults.CleanupTimeout,
                        },
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // A cleanup failure must not replace the start failure that is being reported.
        catch (Exception) { }
#pragma warning restore CA1031
        finally
        {
            lease?.Dispose();
        }
    }

    private Task ReleasePreparedAndLeaseAsync(MobilePrepareInfo? prepared, MobileDevicePoolCoordinator.Lease? lease) =>
        ReleasePreparedAndLeaseAsync(Pool, prepared, lease);

    /// <summary>
    /// Keeps a coordinated pool lease until a failed prepare's late boot and close settle, so another fixture cannot take the device
    /// while that cleanup still opens or closes its session. A run-end release still gives the lease back if cleanup never settles.
    /// </summary>
    private void ScheduleDeferredLeaseRelease(MobileDevicePoolCoordinator.Lease lease, Task pending)
    {
        _ = pending.ContinueWith(
            _ =>
            {
                lock (_leaseGate)
                {
                    _deferredLeases.Remove(lease);
                }

                lease.Dispose();
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    /// <summary>The in-process holds <see cref="PrepareAsync"/> took on attached sessions, per target and host, which the target's finish drops. Upstream's <c>dispose</c> of <c>prepareAttached</c>.</summary>
    private readonly Dictionary<(string Target, string? Host), Action> _attachedHolds = [];

    /// <summary>
    /// Binds the devices of a target once per run: the open agent-device session the target attaches to when it names one
    /// (<see cref="MobileAttach.AttachTargetAsync"/>), else the pool's. A session the user opened is the user's, and so is the daemon that
    /// holds it. Upstream's <c>provision</c> in <c>buildEngine</c> (<c>engine.ts</c>).
    /// </summary>
    internal async Task<MobilePrepareResult> PrepareAsync(MobilePrepareInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        var device = Pool.LaunchDevice(info.Overrides);
        info = info with { Device = device };
        if (info.Slots > 0 && Pool.DrivesLocalDevices)
        {
            var attached = await MobileAttach
                .AttachTargetAsync(
                    this,
                    cancellationToken,
                    new AttachContext
                    {
                        Device = device,
                        ReservedDevices = info.ReservedDevices,
                        TargetName = info.TargetName,
                        Env = info.Env,
                    }
                )
                .ConfigureAwait(false);
            if (attached is not null)
            {
                var (result, release) = MobileAttach.PrepareAttached(this, attached, info);
                Action? earlier;
                lock (_attachedHolds)
                {
                    _attachedHolds.TryGetValue((info.TargetName, info.HostId), out earlier);
                    _attachedHolds[(info.TargetName, info.HostId)] = release;
                }

                earlier?.Invoke();
                return Receipted(result, info);
            }

            // Upstream's `provision`: the local daemon starts before the pool prepares its devices; a leased target prepares through its leases.
            await EnsureDaemonAsync(cancellationToken).ConfigureAwait(false);
        }

        var coordinator = CoordinatorFor(info);
        TaskCompletionSource<bool>? preparing = null;
        CancellationTokenSource? abort = null;
        if (coordinator is not null)
        {
            abort = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            preparing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            bool abandonedFirst;
            lock (_leaseGate)
            {
                abandonedFirst = _coordinatedPrepareAbandoned;
                if (!abandonedFirst)
                {
                    _coordinatedPrepareAbort = abort;
                    _coordinatedPrepareDone = preparing;
                }
            }

            if (abandonedFirst)
            {
                abort.Dispose();
                throw new OperationCanceledException("the attempt ended before its devices were bound");
            }
        }

        MobileDevicePoolCoordinator.Lease? lease = null;
        MobilePrepareResult preparedResult;
        try
        {
            lease = await AcquireCoordinatedDeviceAsync(info, coordinator, abort?.Token ?? cancellationToken)
                .ConfigureAwait(false);
            abort?.Token.ThrowIfCancellationRequested();
            if (lease is not null && coordinator is not null)
            {
                info = info with { RunId = CoordinatedRunId(info.RunId) ?? info.RunId };
                preparedResult = Receipted(
                    await Pool.PrepareCoordinatedAsync(info, coordinator, lease, abort!.Token).ConfigureAwait(false),
                    info
                );
            }
            else
            {
                preparedResult = Receipted(
                    await Pool.PrepareAsync(info, cancellationToken).ConfigureAwait(false),
                    info
                );
            }
        }
        catch
        {
            var pending = lease is not null && coordinator is not null ? Pool.TakePendingWarmCleanup() : null;
            MobileDevicePoolCoordinator.Lease? toDispose = null;
            MobileDevicePoolCoordinator.Lease? deferred = null;
            lock (_leaseGate)
            {
                _coordinatedPrepareAbort = null;
                _coordinatedPrepareDone = null;
                _coordinatedPrepareAbandoned = false;
                if (lease is not null)
                {
                    if (ReferenceEquals(_deviceLease, lease))
                    {
                        _deviceLease = null;
                        _coordinatedRunId = null;
                        _coordinatedPrepare = null;
                        if (pending is not null)
                        {
                            _deferredLeases.Add(lease);
                            deferred = lease;
                        }
                        else
                        {
                            toDispose = lease;
                        }
                    }
                    else
                    {
                        toDispose = lease;
                    }
                }
            }

            abort?.Dispose();
            toDispose?.Dispose();
            if (deferred is not null)
            {
                ScheduleDeferredLeaseRelease(deferred, pending!);
            }

            preparing?.TrySetResult(false);
            throw;
        }

        if (preparing is not null)
        {
            bool abandoned;
            bool abandonedLease = false;
            lock (_leaseGate)
            {
                _coordinatedPrepareAbort = null;
                _coordinatedPrepareDone = null;
                abandoned = _coordinatedPrepareAbandoned;
                _coordinatedPrepareAbandoned = false;
                if (abandoned && ReferenceEquals(_deviceLease, lease))
                {
                    _deviceLease = null;
                    _coordinatedRunId = null;
                    _coordinatedPrepare = null;
                    abandonedLease = true;
                }
                else if (!abandoned && ReferenceEquals(_deviceLease, lease))
                {
                    _coordinatedPrepare = info;
                }
            }

            abort?.Dispose();
            if (abandoned)
            {
                await ReleasePreparedAndLeaseAsync(abandonedLease ? info : null, lease).ConfigureAwait(false);
                preparing.TrySetResult(false);
                throw new OperationCanceledException("the attempt ended before its devices were bound");
            }

            preparing.TrySetResult(true);
        }

        return preparedResult;
    }

    /// <summary>Gives the workers prepare bound one directory for their storage cleanup receipts, which a replacement worker shares. Upstream's <c>receiptDirectory()</c> in <c>prepare</c>.</summary>
    private MobilePrepareResult Receipted(MobilePrepareResult result, MobilePrepareInfo info)
    {
        if (result.Workers is not > 0)
        {
            return result;
        }

        var directory = MobileStateLifecycle.ReceiptDirectory(ReadEnvironment);
        string? earlier;
        lock (_receiptDirs)
        {
            _receiptDirs.TryGetValue((info.TargetName, info.HostId), out earlier);
            _receiptDirs[(info.TargetName, info.HostId)] = directory;
        }

        if (earlier is not null)
        {
            MobileStateLifecycle.PruneDirtySlotLedger(earlier);
        }

        return result with
        {
            ReceiptDir = directory,
            Resources = result.Resources?.Select(resource => resource with { ReceiptDir = directory }).ToList(),
        };
    }

    /// <summary>Drops the hold <see cref="PrepareAsync"/> took on an attached session for the target, if it took one.</summary>
    private void ReleaseAttachedHold(string targetName, string? hostId)
    {
        Action? release;
        lock (_attachedHolds)
        {
            _attachedHolds.Remove((targetName, hostId), out release);
        }

        release?.Invoke();
    }

    /// <summary>The core hook of upstream's <c>prepare</c>: <see cref="PrepareAsync"/> for this runtime's app.</summary>
    internal async Task<MobilePrepareResult> PrepareEngineAsync(
        EnginePrepareInfo info,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(info);
        var prepared = await PrepareAsync(
                new MobilePrepareInfo
                {
                    RunId = info.RunId,
                    TargetName = info.TargetName,
                    HostId = info.HostId,
                    ProjectRoot = info.ProjectRoot ?? Directory.GetCurrentDirectory(),
                    Slots = info.Slots,
                    Env = info.Env,
                    App = Options.App,
                    Log = info.Log,
                    ReservedDevices = Pool.Reservations(info.ReservedResources),
                    Overrides = info.Overrides,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        // .NET-only: a coordinated parallel fixture's lease is its reservation while the attempt lives; a run-scoped reservation
        // would keep the device reserved for the next fixture after this attempt gives it back.
        return HasCoordinatedDevice() ? prepared with { ReservedResources = null } : prepared;
    }

    private bool HasCoordinatedDevice()
    {
        lock (_leaseGate)
        {
            return _deviceLease is not null || _coordinatedPrepareDone is not null;
        }
    }

    /// <summary>The core hook of upstream's <c>finish</c>: <see cref="FinishAsync(MobileFinishInfo, CancellationToken)"/>.</summary>
    internal Task FinishEngineAsync(EngineFinishInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        return FinishAsync(
            new MobileFinishInfo
            {
                RunId = info.RunId,
                TargetName = info.TargetName,
                HostId = info.HostId,
                Env = info.Env,
                Log = info.Log,
                CleanupTimeout = info.CleanupTimeout,
            },
            cancellationToken
        );
    }

    /// <summary>
    /// The core hook of upstream's <c>dispose</c>: <see cref="DisposeWorkersAsync"/> with the reuse permission
    /// of <see cref="EngineDisposeContext.ReuseSignal"/>. A live signal keeps each worker's run-owned lease for a replacement, which the run's finish
    /// releases; a null or canceled signal closes the worker's session, as the run's own finish does.
    /// </summary>
    internal Task DisposeEngineAsync(EngineDisposeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        CancellationToken? reuse = context.ReuseSignal is { IsCancellationRequested: false } live ? live : null;
        return DisposeWorkersAsync(context.CleanupTimeout, reuse, cancellationToken);
    }

    internal static DeviceClientFactory ClientsOf(MobileOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var unit = CoordinateUnitOf(options);
        if (options.Provider is IDeviceClientSource source)
        {
            return (session, connection) =>
            {
                var client = source.CreateClient(session, connection);
                if (client is AgentDeviceRpcClient rpc)
                {
                    rpc.CoordinateUnit = unit;
                }

                return client;
            };
        }

        return (session, connection) => DeviceClientConfig.For(session, connection, unit).Connect();
    }

    /// <summary>
    /// The unit the client asks agent-device for: dp on Android unless <see cref="MobileOptions.Coordinates"/> is px, nothing on iOS (points need no
    /// conversion) or under px (agent-device keeps physical pixels). The client refuses dp before sending to a daemon older than 0.21.47.
    /// </summary>
    internal static string? CoordinateUnitOf(MobileOptions options) =>
        options.Platform == MobilePlatform.Android && options.Coordinates != MobileCoordinates.Px ? "dp" : null;

    private static void Validate(MobileOptions options)
    {
        if (!Enum.IsDefined(options.Platform))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"mobile() needs platform: 'ios' or 'android', got {((int)options.Platform).ToString(CultureInfo.InvariantCulture)}"
            );
        }

        if (new object?[] { options.Device, options.Devices, options.Provider }.Count(choice => choice is not null) > 1)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: set at most one of `Device`, `Devices`, and `Provider`"
            );
        }

        if (options.Provider is { } provider && string.IsNullOrWhiteSpace(provider.Name))
        {
            throw new ConfigurationException("INVALID_CONFIG", "mobile: a `device` provider needs a non-empty `name`");
        }

        if (options.SettleMilliseconds < 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: `settle` must be a non-negative integer of milliseconds, or false"
            );
        }

        if (options.TransitionMilliseconds < 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: `transition` must be a non-negative integer of milliseconds"
            );
        }

        CheckCoordinates(options);
    }

    /// <summary>Checks the <see cref="MobileOptions.Coordinates"/> option, which only Android takes: iOS always uses points. Upstream's <c>checkCoordinates</c>.</summary>
    private static void CheckCoordinates(MobileOptions options)
    {
        if (options.Coordinates is not { } coordinates)
        {
            return;
        }

        if (options.Platform != MobilePlatform.Android)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: `coordinates` is Android only; iOS always uses points, so leave it out"
            );
        }

        if (!Enum.IsDefined(coordinates))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"mobile: `coordinates` must be 'dp' or 'px', got {((int)coordinates).ToString(CultureInfo.InvariantCulture)}"
            );
        }
    }
}
