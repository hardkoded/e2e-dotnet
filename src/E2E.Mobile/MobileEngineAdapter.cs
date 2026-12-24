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

    Task SwipeAsync(MobileSurface session, LocatorAction.Swipe swipe, CancellationToken cancellationToken);

    /// <summary><see cref="SwipeAsync(MobileSurface, LocatorAction.Swipe, CancellationToken)"/> with <paramref name="context"/>. The default drops it, as <see cref="PerformAsync(MobileSurface, SemanticNode, LocatorAction, OperationContext, CancellationToken)"/> does.</summary>
    Task SwipeAsync(
        MobileSurface session,
        LocatorAction.Swipe swipe,
        OperationContext context,
        CancellationToken cancellationToken
    ) => SwipeAsync(session, swipe, cancellationToken);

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

    /// <summary>
    /// The device and session a context opened beside a worker's drives (<c>context.create()</c>, upstream's <c>openAnother</c>), in place of the ones the
    /// worker's slot has from <c>prepare</c>.
    /// </summary>
    internal (SlotBinding Binding, string Session)? Another { get; init; }

    /// <summary>The <c>launch()</c> host this worker belongs to; the target is held by one host.</summary>
    public string? HostId { get; init; }

    /// <summary>Engine-specific settings for this launch, as upstream's <c>EngineLaunchOptions.overrides</c>: <see cref="MobileLaunchOptions.Device"/> names a local device.</summary>
    public object? Overrides { get; init; }

    /// <summary>The host's <c>getReservedResources</c> reader, when a launch may open a device beside the worker's.</summary>
    internal Func<CancellationToken, Task<IReadOnlySet<string>>>? ReadReservedDevices { get; init; }

    public string ProjectRoot { get; init; } = Directory.GetCurrentDirectory();

    /// <summary>The directory the worker keeps its storage cleanup receipts in, shared by the workers of a run and by a replacement worker. Upstream's <c>MobileResource.receiptDir</c>. Default: the one <c>prepare</c> made, else one of the worker's own.</summary>
    public string? ReceiptDir { get; init; }

    /// <summary>The environment the worker reads its binding from, never the process environment.</summary>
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
/// The agent-device engine for e2e: a mobile body that implements the core engine contract, one device session per
/// worker, over an <see cref="IDeviceClient"/>. A test launches the pinned app with <c>app.open()</c>, which is the
/// fresh launch of the pinned app. The device is a simulator, an emulator, or a connected phone, named by the options,
/// discovered, or leased from an <see cref="IDeviceProvider"/>.
/// </summary>
public sealed partial class MobileEngineAdapter
    : IPreparableEngine,
        IDisposableEngine,
        IDoctorEngine,
        IUnstartedAttemptRelease,
        IEngine<MobileFixtures>
{
    /// <inheritdoc/>
    public IReadOnlyCollection<string> ActionKinds => DeviceActions.NodeActionKinds;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> PointerActionKinds => DeviceActions.PointerActionKinds;

    /// <inheritdoc/>
    public bool CanDismissKeyboard => true;

    /// <inheritdoc/>
    public Func<IEngineSession, EngineFixtureContext, object>? ContextMembers =>
        (session, context) =>
        {
            var device =
                session as DeviceSession
                ?? throw new EngineException(
                    "WORKER_PROTOCOL",
                    "a mobile engine builds its context members from the device session it started"
                );
            ((IEngineFixtureHost)device).CreateFixtures(context);
            return device.Device;
        };

    /// <inheritdoc/>
    public Func<ContextInit, Context>? ContextFactory => MobileContext.Create;

    /// <inheritdoc/>
    public Func<IEngineSession, object?, OperationContext, Task>? OpenApp =>
        (session, options, operation) =>
            (
                (session as DeviceSession)?.Surface
                ?? throw new EngineException(
                    "WORKER_PROTOCOL",
                    "a mobile engine opens the app from the device session it started"
                )
            ).OpenRequestedAppAsync(options, operation, operation.Signal);

    /// <inheritdoc/>
    public Func<IEngineSession, EngineStepFactory, Screen, EngineExtension>? Extend =>
        (session, step, screen) =>
        {
            var surface = (session as DeviceSession)?.Surface
                ?? throw new EngineException(
                    "WORKER_PROTOCOL",
                    "a mobile engine builds its extension from the device session it started"
                );
            return MobileExtension.Create(step, screen, surface, surface.Held);
        };

    /// <summary>The version of the engine, as upstream's <c>@e2e-dev/mobile</c> numbers the surface this one follows.</summary>
    public const string EngineVersion = "0.11.0";

    /// <summary>The fixtures of a session on this engine: its <see cref="MobileContext"/> and <see cref="Screen"/>. A session no device engine started is a <c>WORKER_PROTOCOL</c> failure.</summary>
    public MobileFixtures CreateFixtures(IEngineSession session, Context context) =>
        session is DeviceSession
            ? new MobileFixtures(
                context as MobileContext
                    ?? throw new EngineException(
                        "WORKER_PROTOCOL",
                        "a mobile engine builds its fixtures from the mobile context it started"
                    ),
                context.Screen,
                context.App.Members<MobileApp>()
            )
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

    /// <summary>
    /// Creates the engine over the local agent-device daemon, or the daemon a lease names. Needs Node 22.12 or newer at
    /// run time. A provider that implements <see cref="IDeviceClientSource"/> makes the clients itself instead.
    /// </summary>
    public MobileEngineAdapter(MobileOptions options)
        : this(options, MobileRuntime.ClientsOf(options)) { }

    /// <summary>Creates the engine over a client of the caller's making: the seam unit tests script.</summary>
    internal MobileEngineAdapter(MobileOptions options, DeviceClientFactory createClient)
    {
        Runtime = new MobileRuntime(options, createClient);
    }

    /// <summary>What every worker of this engine shares: its options, client factory, pool, and the surfaces with an attempt open. The handle <see cref="MobileEngine.BuildHandle"/> is built over the same runtime.</summary>
    internal MobileRuntime Runtime { get; }

    public MobileOptions Options => Runtime.Options;

    /// <summary>The target's devices, one per worker slot.</summary>
    public DevicePool Pool => Runtime.Pool;

    /// <summary>The code that performs node actions, keys, scrolls, and screenshots.</summary>
    internal IDeviceActions Actions
    {
        get => Runtime.Actions;
        init => Runtime.Actions = value;
    }

    /// <summary>The clock the transition budget counts on. Tests replace it with one the delays advance.</summary>
    internal TimeProvider Clock
    {
        get => Runtime.Clock;
        init => Runtime.Clock = value;
    }

    /// <summary>The wait between two attempts at a sparse snapshot. Tests replace it to spend no time.</summary>
    internal Func<TimeSpan, CancellationToken, Task> Delay
    {
        get => Runtime.Delay;
        init => Runtime.Delay = value;
    }

    /// <summary>The sessions this engine started that have not closed: the attempts running on it right now.</summary>
    public IReadOnlyList<DeviceSession> ActiveSessions => [.. ActiveSurfaces.Select(surface => surface.View)];

    /// <summary>The surfaces behind <see cref="ActiveSessions"/>.</summary>
    internal IReadOnlyList<MobileSurface> ActiveSurfaces => Runtime.ActiveSurfaces;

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
        | EngineCapabilities.ViewportIntersection
        | EngineCapabilities.CloseApp;

    /// <summary>
    /// A device target launches an installed app or a build: one of the bundle id and the build path is required. A URL
    /// (a website in the device's browser) is not supported yet, and a link as the bundle id is a mistake: a test opens
    /// one with <c>screen.navigate</c>.
    /// </summary>
    void IEngine.Validate(EngineAppDeclaration app, EngineValidateOptions options)
    {
        Runtime.Pool.LaunchDevice(options.Overrides);
        Validate(app, options, Options.Platform);
    }

    /// <summary>The bundle id, else the build path from the project root (upstream's <c>appIdentity</c> in <c>mobile/src/engine.ts</c>).</summary>
    string IEngine.AppIdentity(EngineAppDeclaration app, string projectRoot) =>
        AppIdentityOf(Options.App, app, projectRoot);

    /// <summary>
    /// <see cref="IEngine.AppIdentity"/> over the app the engine's options carry (an engine built in code), else the target's declaration.
    /// </summary>
    internal static string AppIdentityOf(MobileAppDeclaration? own, EngineAppDeclaration app, string projectRoot)
    {
        ArgumentNullException.ThrowIfNull(app);
        var bundleId = own?.BundleId ?? app.BundleId;
        var appPath = own?.AppPath ?? app.AppPath;
        return bundleId ?? (appPath is null ? MobileEngine.Name : Paths.PortableAppPath(appPath, projectRoot));
    }

    /// <summary>The device-app checks of <see cref="IEngine.Validate"/>, over the declaration the harness checked and this platform: the handle's <c>validate</c> hook.</summary>
    internal static void Validate(EngineAppDeclaration app, EngineValidateOptions options, MobilePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        Validate(
            new MobileAppDeclaration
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
                LinkBase = app.LinkBase,
            },
            app.Url,
            options.FileApp,
            platform
        );
    }

    /// <summary>The device engine grants <c>app.permissions: 'all'</c> as one agent-device <c>all</c> grant.</summary>
    public bool GrantsAllPermissions => true;

    /// <summary>
    /// The device-app checks of <see cref="IEngine.Validate"/>, over the target's app and URL. Upstream's <c>validateApp</c> in <c>mobile/src/app.ts</c>.
    /// </summary>
    internal static void Validate(MobileAppDeclaration app, string? url, bool fileApp, MobilePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.BundleId is not null && string.IsNullOrWhiteSpace(app.BundleId))
        {
            throw new ConfigurationException("INVALID_CONFIG", "app.bundleId must be a non-empty string");
        }

        if (app.AppPath is not null && string.IsNullOrWhiteSpace(app.AppPath))
        {
            throw new ConfigurationException("INVALID_CONFIG", "app.appPath must be a non-empty string");
        }

        if (fileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.url names a file on this machine, and a mobile() target drives an installed app, not a local file; test the app with app.bundleId or app.appPath"
            );
        }

        if (url is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"app.url is declared, but a mobile() target cannot open a website in the device's browser yet; test the installed app with app.bundleId or app.appPath. When it lands, note that {LoopbackNotes[platform]}"
            );
        }

        if (app.BundleId is null && app.AppPath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile() needs app.bundleId or app.appPath: it launches an installed app, such as app: { bundleId: 'com.example.app' }"
            );
        }

        if (app.BundleId is not null && DeviceLinks.IsLink(app.BundleId))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.bundleId names an app by bundle id, package, or display name, not a link; a test opens a deep link or web link with screen.navigate"
            );
        }

        DeviceLinks.CheckLinkBase(app.LinkBase);
        DeviceLaunchArguments.AssertLaunchArgumentsFor(
            platform,
            "app.launchArguments",
            DeviceLaunchArguments.CheckLaunchArguments(
                "app.launchArguments",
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
        Runtime.PrepareAsync(info, cancellationToken);

    /// <summary>
    /// Closes the sessions the run kept open across its attempts, then the sessions prepare opened, and releases the leases, once per run and
    /// target. The kept workers close first, each within the finish's cleanup budget; a close that outlives it is abandoned, as a hung hook is, and the release follows.
    /// </summary>
    public Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken) =>
        Runtime.FinishAsync(info, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(
        EngineDoctorInfo info,
        CancellationToken cancellationToken
    ) => Runtime.DoctorAsync(info, cancellationToken);

    /// <summary>The core hook of upstream's <c>prepare</c>: <see cref="PrepareAsync(MobilePrepareInfo, CancellationToken)"/> for this engine's app.</summary>
    Task<EnginePrepareResult> IPreparableEngine.PrepareAsync(
        EnginePrepareInfo info,
        CancellationToken cancellationToken
    ) => Runtime.PrepareEngineAsync(info, cancellationToken);

    /// <summary>
    /// The core hook of upstream's <c>dispose</c>: <see cref="DisposeAsync(TimeSpan, CancellationToken?, CancellationToken)"/> with the reuse permission
    /// of <see cref="EngineDisposeContext.ReuseSignal"/>. A live signal keeps each worker's run-owned lease for a replacement, which the run's finish
    /// releases; a null or canceled signal closes the worker's session, as the run's own finish does.
    /// </summary>
    Task IDisposableEngine.DisposeAsync(EngineDisposeContext context, CancellationToken cancellationToken) =>
        Runtime.DisposeEngineAsync(context, cancellationToken);

    /// <summary>
    /// The core hook of upstream's <c>finish</c>: <see cref="FinishAsync(MobileFinishInfo, CancellationToken)"/>.
    /// </summary>
    Task IPreparableEngine.FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken) =>
        Runtime.FinishEngineAsync(info, cancellationToken);

    /// <summary>.NET-only: gives back the device a coordinated prepare leased when the attempt fails before its session starts.</summary>
    Task IUnstartedAttemptRelease.ReleaseUnstartedAttemptAsync() => Runtime.ReleaseUnstartedAttemptAsync();

    /// <summary>
    /// Starts one attempt: the worker of slot 0, on the device prepare bound for the target. A host that starts the engine on its own, as
    /// <c>e2e explore</c> and <c>e2e mcp</c> do, calls <see cref="IPreparableEngine.PrepareAsync"/> and <see cref="IPreparableEngine.FinishAsync"/>
    /// around it, as upstream's <c>openStandaloneAttempt</c> does.
    /// </summary>
    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            Validate(
                Options.App,
                options.BaseUrl,
                options.BaseUrl is { } baseUrl && E2E.Internal.Urls.NamesFile(baseUrl),
                Options.Platform
            );
            return await StartAsync(
                    new MobileStartInfo
                    {
                        RunId = options.RunId ?? "",
                        TargetName = Options.TargetName,
                        HostId = options.HostId,
                        AttemptId = options.AttemptId ?? Guid.NewGuid().ToString("n"),
                        ProjectRoot = options.ProjectRoot ?? Directory.GetCurrentDirectory(),
                        Env = options.Env ?? new Dictionary<string, string?>(),
                        ArtifactsDir = options.ArtifactsDir,
                        Screen = options.Screen,
                        Environment = options.Environment,
                        OnTiming = options.OnTiming,
                        Overrides = options.Overrides,
                        ActionTimeout = options.ActionTimeout,
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch
        {
            // A refused start before a session opens must give a coordinated pool's device back instead of holding it to the run's end.
            await Runtime.ReleaseUnstartedAttemptAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Starts the worker of one slot: boots its device under its session and resumes the session prepare opened there.</summary>
    public async Task<DeviceSession> StartAsync(MobileStartInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        var surface = await Runtime.StartSurfaceAsync(info, cancellationToken).ConfigureAwait(false);
        return surface.View;
    }

    /// <summary>
    /// Ends the attempts running on this engine, within the cleanup budget: each one's dangling recording is stopped and its slot freed. The
    /// workers stay booted for the next attempt on their slot. Upstream's worker-level <c>endAttempt</c>. Cold, with no attempt running, it is a
    /// no-op.
    /// </summary>
    public Task EndAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        Runtime.EndAllAttemptsAsync(timeout, cancellationToken);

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
    internal Task DisposeAsync(TimeSpan timeout, CancellationToken? reuse, CancellationToken cancellationToken) =>
        Runtime.DisposeWorkersAsync(timeout, reuse, cancellationToken);
}
