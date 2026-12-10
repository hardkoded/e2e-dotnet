// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Mobile;

/// <summary>What <see cref="MobileEngineAdapter"/> hands the code that turns a node and an action into device commands.</summary>
/// <remarks>
/// Upstream's <c>AgentDeviceSurface</c> owns these members next to observe and the session hooks. <see cref="DeviceActions"/> is
/// the implementation the engine uses unless a caller sets another through <see cref="MobileEngineAdapter.Actions"/>.
/// </remarks>
internal interface IDeviceActions
{
    Task PerformAsync(
        MobileSurface session,
        SemanticNode node,
        LocatorAction action,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// <see cref="PerformAsync(MobileSurface, SemanticNode, LocatorAction, CancellationToken)"/> with <paramref name="context"/>, who acts
    /// (upstream's <c>operation.origin</c>). The default drops the context (.NET-only), so an implementation that defines only the member
    /// without one keeps compiling.
    /// </summary>
    Task PerformAsync(
        MobileSurface session,
        SemanticNode node,
        LocatorAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => PerformAsync(session, node, action, cancellationToken);

    Task PressAsync(MobileSurface session, string key, CancellationToken cancellationToken);

    /// <summary><see cref="PressAsync(MobileSurface, string, CancellationToken)"/> with its input budget named <paramref name="budgetLabel"/>. The default drops the name (.NET-only).</summary>
    Task PressAsync(MobileSurface session, string key, string budgetLabel, CancellationToken cancellationToken) =>
        PressAsync(session, key, cancellationToken);

    Task SwipeAsync(MobileSurface session, ScrollDirection direction, CancellationToken cancellationToken);

    /// <summary><see cref="SwipeAsync(MobileSurface, ScrollDirection, CancellationToken)"/> with <paramref name="context"/>. The default drops it, as <see cref="PerformAsync(MobileSurface, SemanticNode, LocatorAction, OperationContext, CancellationToken)"/> does.</summary>
    Task SwipeAsync(
        MobileSurface session,
        ScrollDirection direction,
        OperationContext context,
        CancellationToken cancellationToken
    ) => SwipeAsync(session, direction, cancellationToken);

    Task<EngineScreenshot> ScreenshotAsync(MobileSurface session, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="ScreenshotAsync(MobileSurface, CancellationToken)"/> within <paramref name="timeout"/>, the operation budget its snapshot
    /// and capture share (upstream's <c>operation.timeoutMs</c>). The default drops the budget (.NET-only), so an implementation that
    /// defines only the member without a timeout keeps compiling.
    /// </summary>
    Task<EngineScreenshot> ScreenshotAsync(
        MobileSurface session,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => ScreenshotAsync(session, cancellationToken);
}

/// <summary>What a worker's start is given: which target and worker slot it serves, and the environment <c>prepare</c> left.</summary>
public sealed record MobileStartInfo
{
    public string RunId { get; init; } = "";

    /// <summary>The attempt's id, which a provider that records names the recording by. Upstream's <c>EngineAttemptContext.attemptId</c>. Defaults to a new one.</summary>
    public string AttemptId { get; init; } = Guid.NewGuid().ToString("n");

    public required string TargetName { get; init; }

    public int WorkerSlot { get; init; }

    /// <summary>The <c>launch()</c> host this worker belongs to; see <see cref="IEngineHostIdentity.HostId"/>.</summary>
    public string? HostId { get; init; }

    public string ProjectRoot { get; init; } = Directory.GetCurrentDirectory();

    /// <summary>The environment the worker reads its binding from, never the process environment.</summary>
    public IReadOnlyDictionary<string, string?> Env { get; init; } = new Dictionary<string, string?>();

    public Action<string> Log { get; init; } = static _ => { };

    /// <summary>The attempt's artifact directory: where a video is written. Null for a worker started without one.</summary>
    public string? ArtifactsDir { get; init; }

    /// <summary>Takes the screen a locate matched against, for the attempt's trace. Upstream's <c>EngineAttemptContext.screen</c>.</summary>
    public Action<Observation>? Screen { get; init; }

    /// <summary>Takes the facts about what the attempt runs on. Upstream's <c>EngineAttemptContext.environment</c>.</summary>
    public Action<IReadOnlyDictionary<string, string>>? Environment { get; init; }

    /// <summary>The budget of one input. Upstream reads it per call, from <c>operation.timeoutMs</c>; see <see cref="MobileSurface.ActionTimeout"/>.</summary>
    public TimeSpan ActionTimeout { get; init; } = E2EDefaults.ActionTimeout;
}

/// <summary>
/// The agent-device engine for e2e: a mobile body that implements the core engine contract, one device session per
/// worker, over an <see cref="IDeviceClient"/>. A test launches the pinned app with <c>app.open()</c>, which is the
/// fresh launch of the pinned app. The device is a simulator, an emulator, or a connected phone, named by the options,
/// discovered, or leased from an <see cref="IDeviceProvider"/>.
/// </summary>
public sealed partial class MobileEngineAdapter
    : IPreparableEngine,
        IDisposableEngine,
        IDoctorEngine,
        IEngine<MobileFixtures>
{
    /// <inheritdoc/>
    public IReadOnlyCollection<string> ActionKinds => DeviceActions.NodeActionKinds;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> PointerActionKinds => DeviceActions.PointerActionKinds;

    /// <inheritdoc/>
    public bool CanDismissKeyboard => true;

    /// <summary>The version of the engine, as upstream's <c>@e2e-dev/mobile</c> numbers the surface this one follows.</summary>
    public const string EngineVersion = "0.11.0";

    /// <summary>The fixtures of a session on this engine: its <c>Device</c>. A session no device engine started is a <c>WORKER_PROTOCOL</c> failure.</summary>
    public MobileFixtures CreateFixtures(IEngineSession session, Session controls) =>
        session is DeviceSession device
            ? new MobileFixtures(device.Device)
            : throw new EngineException(
                "WORKER_PROTOCOL",
                "a mobile engine builds its fixtures from the device session it started"
            );

    private static readonly Dictionary<MobilePlatform, string> LoopbackNotes = new()
    {
        [MobilePlatform.Ios] = "a simulator shares this machine's loopback, and a hosted device cannot reach it at all",
        [MobilePlatform.Android] =
            "127.0.0.1 on an Android emulator is the emulator itself (this machine is 10.0.2.2), and a hosted device cannot reach this machine's loopback at all",
    };

    private readonly DeviceClientFactory _createClient;

    /// <summary>
    /// Creates the engine over the local agent-device daemon, or the daemon a lease names. Needs Node 22.12 or newer at
    /// run time. A provider that implements <see cref="IDeviceClientSource"/> makes the clients itself instead.
    /// </summary>
    public MobileEngineAdapter(MobileOptions options)
        : this(options, ClientsOf(options)) { }

    /// <summary>Creates the engine over a client of the caller's making: the seam unit tests script.</summary>
    internal MobileEngineAdapter(MobileOptions options, DeviceClientFactory createClient)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(createClient);
        Validate(options);
        Options = options;
        _createClient = createClient;
        Pool = new DevicePool(options, createClient);
    }

    public MobileOptions Options { get; }

    /// <summary>The target's devices, one per worker slot.</summary>
    public DevicePool Pool { get; }

    /// <summary>The code that performs node actions, keys, scrolls, and screenshots.</summary>
    internal IDeviceActions Actions { get; init; } = new DeviceActions();

    /// <summary>The clock the transition budget counts on. Tests replace it with one the delays advance.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    private readonly List<MobileSurface> _sessions = [];

    /// <summary>The sessions this engine started that have not closed: the attempts running on it right now.</summary>
    public IReadOnlyList<DeviceSession> ActiveSessions => [.. ActiveSurfaces.Select(surface => surface.View)];

    /// <summary>The surfaces behind <see cref="ActiveSessions"/>.</summary>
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

    /// <summary>Takes a session off <see cref="ActiveSessions"/>. True when it was one of them, so only the call that removed it frees the slot it held.</summary>
    internal bool Unregister(MobileSurface session)
    {
        lock (_sessions)
        {
            return _sessions.Remove(session);
        }
    }

    // .NET-only: upstream's surface holds one `client`, `bound`, and `recording` for its worker. The port's attempt is a MobileSurface, so the
    // engine keeps the device of each worker slot here, across the attempts that run on it, until the worker is disposed.
    private readonly Lock _workersGate = new();
    private readonly Dictionary<(string Target, int Slot), DeviceWorker> _workers = [];

    /// <summary>The worker of a slot the engine keeps, or a new one for the binding when it has none (upstream's surface, one per worker).</summary>
    internal DeviceWorker WorkerOf(string targetName, int slot, SlotBinding? binding)
    {
        lock (_workersGate)
        {
            if (!_workers.TryGetValue((targetName, slot), out var worker))
            {
                _workers[(targetName, slot)] = worker = new DeviceWorker { Binding = binding };
            }

            return worker;
        }
    }

    /// <summary>Forgets a worker the engine disposed, if it still holds that one for the slot.</summary>
    internal void DropWorker((string Target, int Slot) slot, DeviceWorker worker)
    {
        lock (_workersGate)
        {
            if (_workers.TryGetValue(slot, out var held) && ReferenceEquals(held, worker))
            {
                _workers.Remove(slot);
            }
        }
    }

    /// <summary>Takes every worker the engine keeps, so each is disposed once.</summary>
    private List<(string Target, int Slot, DeviceWorker Worker)> TakeWorkers()
    {
        lock (_workersGate)
        {
            var taken = _workers.Select(pair => (pair.Key.Target, pair.Key.Slot, pair.Value)).ToList();
            _workers.Clear();
            return taken;
        }
    }

    // .NET-only: upstream's worker holds one `attempt`; this engine serves several slots, so the claims are per slot, under their own lock.
    private readonly Lock _slotsGate = new();
    private readonly HashSet<(string Target, int Slot)> _claimedSlots = [];

    /// <summary>Claims one worker slot for an attempt. Upstream's <c>startAttempt</c> refuses one while <c>this.attempt</c> is set.</summary>
    internal void ClaimSlot(string targetName, int workerSlot)
    {
        lock (_slotsGate)
        {
            if (!_claimedSlots.Add((targetName, workerSlot)))
            {
                throw DeviceSupport.InvalidState("an attempt is already running on this agent-device engine");
            }
        }
    }

    /// <summary>Frees the worker slot an attempt held. A slot nobody holds stays free.</summary>
    internal void ReleaseSlot(string targetName, int workerSlot)
    {
        lock (_slotsGate)
        {
            _claimedSlots.Remove((targetName, workerSlot));
        }
    }

    private readonly Dictionary<(string Target, int Slot, string? Device), InflightCommands> _inflight = [];

    /// <summary>
    /// The device commands still running on one worker slot's device (the lease or device its binding names), kept across the attempts that drive it. Upstream's surface is
    /// the worker and holds them itself; the port's session is one attempt, so the engine holds them for the slot.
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

    /// <summary>The wait between two attempts at a sparse snapshot. Tests replace it to spend no time.</summary>
    internal Func<TimeSpan, CancellationToken, Task> Delay { get; init; } =
        static (span, token) => Task.Delay(span, token);

    public string Name => "mobile";

    /// <inheritdoc/>
    public string? FixtureName => "device";

    public string Platform => Options.Platform.WireName();

    public string Version => EngineVersion;

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | EngineCapabilities.Keyboard
        | EngineCapabilities.Scroll
        | EngineCapabilities.History
        | EngineCapabilities.Screenshot
        | EngineCapabilities.Video
        | EngineCapabilities.PinnedApp
        | EngineCapabilities.OpenLink
        | EngineCapabilities.ViewportIntersection;

    /// <summary>The device engine reads the object form of <c>app.launchArguments</c>, spelling it for the platform.</summary>
    bool IEngine.LaunchArgumentValues => true;

    /// <summary>
    /// A device target launches an installed app or a build: one of the bundle id and the build path is required. A URL
    /// (a website in the device's browser) is not supported yet, and a link as the bundle id is a mistake: a test opens
    /// one with <c>device.openLink</c>.
    /// </summary>
    void IEngine.ValidateApp(EngineAppDeclaration app, EngineAppCheckInfo info)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(info);
        ValidateApp(
            new MobileApp
            {
                BundleId = app.BundleId,
                AppPath = app.AppPath,
                LaunchArguments = app.LaunchArguments,
                LaunchArgumentValues = app.LaunchArgumentValues?.ToDictionary(
                    pair => pair.Key,
                    pair => (LaunchArgumentValue?)pair.Value,
                    StringComparer.Ordinal
                ),
                AllPermissions = app.AllPermissions,
            },
            app.Url,
            info.TargetName,
            Options.Platform
        );
    }

    /// <summary>The device engine grants <c>app.permissions: 'all'</c> as one agent-device <c>all</c> grant.</summary>
    public bool GrantsAllPermissions => true;

    /// <summary>The device-app checks of <see cref="IEngine.ValidateApp"/>, over the target's app and URL.</summary>
    internal static void ValidateApp(MobileApp app, string? url, string targetName, MobilePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        var where = $"target \"{targetName}\"";
        if (url is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} declares app.url, but a mobile() target cannot open a website in the device's browser yet; test the installed app with app.bundleId or app.appPath. When it lands, note that {LoopbackNotes[platform]}"
            );
        }

        if (app.BundleId is null && app.AppPath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} needs app.bundleId or app.appPath: a mobile() target launches an installed app, targets: [{{ engine: mobile({{ platform }}), app: {{ bundleId: 'com.example.app' }} }}]"
            );
        }

        if (app.BundleId is not null && DeviceLinks.IsLink(app.BundleId))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} app.bundleId names an app by bundle id, package, or display name, not a link; a test opens a deep link or web link with device.openLink"
            );
        }

        DeviceLaunchArguments.AssertLaunchArgumentsFor(
            platform,
            $"{where} app.launchArguments",
            LaunchArgumentRules.CheckLaunchArguments(
                $"{where} app.launchArguments",
                app.LaunchArguments,
                app.LaunchArgumentValues
            )
        );
    }

    /// <summary>
    /// Binds a device to every worker slot the run will use and warms each, once per run and target, before any worker
    /// starts. See <see cref="DevicePool.PrepareAsync"/>. The result's environment is what the workers read.
    /// </summary>
    public Task<MobilePrepareResult> PrepareAsync(MobilePrepareInfo info, CancellationToken cancellationToken) =>
        Pool.PrepareAsync(info, cancellationToken);

    /// <summary>
    /// Closes the sessions the run kept open across its attempts, then the sessions prepare opened, and releases the leases, once per run and
    /// target. The kept workers close first, each within the finish's cleanup budget; a close that outlives it is abandoned, as a hung hook is, and the release follows.
    /// </summary>
    public async Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);

        // Together, as upstream's pool finish runs its session closes beside the source release under the one budget: a hung close does
        // not delay the release.
        await Task.WhenAll(
                DisposeAsync(info.CleanupTimeout, null, cancellationToken),
                Pool.FinishAsync(info, cancellationToken)
            )
            .ConfigureAwait(false);
    }

    /// <summary>The core hook of upstream's <c>prepare</c>: <see cref="PrepareAsync(MobilePrepareInfo, CancellationToken)"/> for this engine's app.</summary>
    async Task<EnginePrepareResult> IPreparableEngine.PrepareAsync(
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
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        return new EnginePrepareResult { Workers = prepared.Workers, Env = prepared.Env };
    }

    /// <summary>
    /// The core hook of upstream's <c>dispose</c>: <see cref="DisposeAsync(TimeSpan, CancellationToken?, CancellationToken)"/> with the reuse permission
    /// of <see cref="EngineDisposeContext.ReuseSignal"/>. A live signal keeps each worker's run-owned lease for a replacement, which the run's finish
    /// releases; a null or canceled signal closes the worker's session, as the run's own finish does.
    /// </summary>
    Task IDisposableEngine.DisposeAsync(EngineDisposeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        CancellationToken? reuse = context.ReuseSignal is { IsCancellationRequested: false } live ? live : null;
        return DisposeAsync(context.CleanupTimeout, reuse, cancellationToken);
    }

    /// <summary>The core hook of upstream's <c>finish</c>: <see cref="FinishAsync(MobileFinishInfo, CancellationToken)"/>.</summary>
    Task IPreparableEngine.FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken)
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
    /// Starts one attempt: the worker of slot 0, on the device prepare bound for the target. A host that starts the engine on its own, as
    /// <c>e2e explore</c> and <c>e2e mcp</c> do, calls <see cref="IPreparableEngine.PrepareAsync"/> and <see cref="IPreparableEngine.FinishAsync"/>
    /// around it, as upstream's <c>openStandaloneAttempt</c> does.
    /// </summary>
    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateApp(Options.App, options.BaseUrl, Options.TargetName, Options.Platform);
        return await StartAsync(
                new MobileStartInfo
                {
                    TargetName = Options.TargetName,
                    HostId = options.HostId,
                    AttemptId = options.AttemptId ?? Guid.NewGuid().ToString("n"),
                    ProjectRoot = options.ProjectRoot ?? Directory.GetCurrentDirectory(),
                    Env = options.Env ?? new Dictionary<string, string?>(),
                    ArtifactsDir = options.ArtifactsDir,
                    Screen = options.Screen,
                    Environment = options.Environment,
                    ActionTimeout = options.ActionTimeout,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>Starts the worker of one slot: boots its device under its session and resumes the app prepare opened there.</summary>
    public async Task<DeviceSession> StartAsync(MobileStartInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        var surface = await MobileSurface
            .StartAsync(this, info, _createClient, cancellationToken)
            .ConfigureAwait(false);
        return surface.View;
    }

    /// <summary>
    /// Ends the attempts running on this engine, within the cleanup budget: each one's dangling recording is stopped and its slot freed. The
    /// workers stay booted for the next attempt on their slot. Upstream's worker-level <c>endAttempt</c>. Cold, with no attempt running, it is a
    /// no-op.
    /// </summary>
    public async Task EndAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        // Together, so one budget bounds the lot and one failing close does not leave the others running.
        await Task.WhenAll(ActiveSurfaces.Select(session => session.EndAttemptAsync(timeout, cancellationToken)))
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Closes the sessions this engine started, within the cleanup budget. Upstream's worker-level <c>dispose</c> without reuse. Cold, with no
    /// attempt running, it is a no-op.
    /// </summary>
    public Task DisposeAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        DisposeAsync(timeout, null, cancellationToken);

    /// <summary>
    /// Disposes every worker this engine keeps and ends the attempts still running. Upstream's worker-level <c>dispose</c>: with a <paramref name="reuse"/>
    /// signal that is not revoked, a leased device keeps its session for a replacement worker, and the lease is left to the run's finish.
    /// </summary>
    internal async Task DisposeAsync(TimeSpan timeout, CancellationToken? reuse, CancellationToken cancellationToken)
    {
        foreach (var session in ActiveSurfaces)
        {
            if (Unregister(session))
            {
                ReleaseSlot(session.Slot.Target, session.Slot.Slot);
            }
        }

        await Task.WhenAll(
                TakeWorkers()
                    .Select(entry =>
                        MobileSurface.DisposeWorkerAsync(
                            this,
                            (entry.Target, entry.Slot),
                            entry.Worker,
                            timeout,
                            reuse,
                            cancellationToken
                        )
                    )
            )
            .ConfigureAwait(false);
    }

    private static DeviceClientFactory ClientsOf(MobileOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Provider is IDeviceClientSource source
            ? source.CreateClient
            : static (session, connection) => DeviceClientConfig.For(session, connection).Connect();
    }

    private static void Validate(MobileOptions options)
    {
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
    }
}
