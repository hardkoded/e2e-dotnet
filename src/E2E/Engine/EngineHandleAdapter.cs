// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Reports;

namespace E2E.Engine;

/// <summary>
/// .NET-only (#2410): expresses an in-tree <see cref="IEngine"/> as an <see cref="EngineHandle"/>, so
/// <see cref="EngineSessionFactory.CreateEngineSession(EngineSessionOptions)"/> has an input before #2341 defines the engines as handles. Upstream's engines
/// are handles; this adapter is removed with <see cref="IEngine"/>. The handle serves one attempt at a time, as one worker does. The pointer actions and the keyboard dismissal an <see cref="IEngineSession"/> declares per session are declared on the <see cref="IEngine"/> up front (<see cref="IEngine.PointerActionKinds"/>, <see cref="IEngine.CanDismissKeyboard"/>), as a handle declares them. Each node an
/// observation or a locate returns is minted a <see cref="NodeRef"/> whose id is the engine's own <see cref="SemanticNode.Ref"/>, and the
/// adapter keeps the nodes by id so a <c>Perform</c> on a ref reaches the engine with the node it minted. A locator an
/// engine does not resolve itself is resolved over its observation, so every handle has <c>Locate</c>, as upstream's engines do.
/// </summary>
public static class EngineHandleAdapter
{
    /// <summary>The tree root's id: an observation lists roots, and a snapshot has one root.</summary>
    internal const string RootId = "root";

    /// <summary>Builds the handle of <paramref name="engine"/>. <paramref name="app"/> is what <c>StartAsync</c> is given as the app under test.</summary>
    public static EngineHandle ToHandle(IEngine engine, EngineAppInfo? app = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return ToHandle(engine, new AttemptHolder(engine, app, null), false, null);
    }

    /// <summary>
    /// <see cref="ToHandle(IEngine, EngineAppInfo?)"/> whose <c>StartAttempt</c> starts the attempt with <paramref name="start"/>, and whose spec
    /// <paramref name="shape"/> completes before it is defined: an engine that serves several workers reads the slot and environment of its
    /// <c>Init</c> there, and declares its worker cap and isolation. .NET-only until #3048 retires <see cref="IEngine"/>.
    /// </summary>
    internal static EngineHandle ToHandle(
        IEngine engine,
        Func<EngineAttemptContext, Task<IEngineSession>> start,
        Func<EngineSpec, EngineSpec> shape
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(shape);
        return ToHandle(engine, new AttemptHolder(engine, null, null) { StartSession = start }, false, null, shape);
    }

    /// <summary>
    /// <see cref="ToHandle(IEngine, EngineAppInfo?)"/> bound to <paramref name="started"/>, the session the caller already started on
    /// <paramref name="engine"/>. The handle declares no <c>StartAttempt</c>, <c>SettleAttempt</c>, or <c>EndAttempt</c>: the caller owns the
    /// session's start and its disposal. .NET-only until #2341 makes the engines handles that start their own attempts.
    /// </summary>
    internal static EngineHandle ToHandle(IEngine engine, IEngineSession started, string? artifactsDir = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(started);
        return ToHandle(
            engine,
            new AttemptHolder(engine, null, started) { ArtifactsDir = artifactsDir },
            true,
            started
        );
    }

    /// <summary>
    /// <see cref="ToHandle(IEngine, EngineAppInfo?)"/> whose <c>StartAttempt</c> starts the attempt on <paramref name="start"/>, the target's start options
    /// as the caller built them, and keeps the session <paramref name="wrap"/> returns. .NET-only until #2341 makes the engines handles that take
    /// their app from <see cref="EngineAppInfo"/> and read the worker's environment in <c>Init</c>: the port's engines take both on the attempt's start.
    /// <see cref="StartedSession(EngineHandle)"/> reads the session back.
    /// </summary>
    internal static EngineHandle ToHandle(
        IEngine engine,
        EngineStartOptions start,
        Func<IEngineSession, IEngineSession>? wrap = null,
        Action<Observation>? screen = null
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(start);
        var holder = new AttemptHolder(engine, null, null)
        {
            Template = start,
            Wrap = wrap,
            Screen = screen,
        };
        return ToHandle(engine, holder, false, null);
    }

    /// <summary>The engine session a handle made by <see cref="ToHandle(IEngine, EngineStartOptions, Func{IEngineSession, IEngineSession}, Action{Observation})"/> started for its attempt; null before <c>StartAttempt</c> and after <c>EndAttempt</c>. .NET-only: the port's harness still drives an <see cref="IEngineSession"/> beside the target session.</summary>
    internal static IEngineSession? StartedSession(EngineHandle handle) =>
        Holders.TryGetValue(handle, out var holder) ? holder.Session : null;

    /// <summary>
    /// Binds <paramref name="handle"/>, when it was built over an <see cref="IEngine"/> by this adapter and no attempt is
    /// running on it, to the caller's start: the target's start options as the caller built them, the wrap the caller's
    /// started session gets, and the raw screen sink of the attempt's trace. The handle an <see cref="IEngine"/> path
    /// builds for itself already carries them; a handle built by a caller carries only the app it was given. Returns
    /// whether the handle was bound. .NET-only until #2341 makes the engines handles that take their app from
    /// <see cref="EngineAppInfo"/> and read the worker's environment in <c>Init</c>.
    /// </summary>
    internal static bool TryBindStart(
        EngineHandle handle,
        EngineStartOptions start,
        Func<IEngineSession, IEngineSession>? wrap = null,
        Action<Observation>? screen = null
    )
    {
        ArgumentNullException.ThrowIfNull(handle);
        ArgumentNullException.ThrowIfNull(start);
        if (!Holders.TryGetValue(handle, out var holder) || holder.IsBound || holder.Session is not null)
        {
            return false;
        }

        holder.Template = start;
        holder.Wrap = wrap;
        holder.Screen = screen;
        // Bound to the caller's start like the handle over a started session (<see cref="ToHandle(IEngine, IEngineSession, string?)"/>):
        // the engine's own ids go out as they are, as they did on the IEngine path.
        holder.RawIds = true;
        return true;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EngineHandle, AttemptHolder> Holders =
        new();

    private static EngineHandle ToHandle(
        IEngine engine,
        AttemptHolder holder,
        bool bound,
        IEngineSession? started,
        Func<EngineSpec, EngineSpec>? shape = null
    )
    {
        var capabilities = engine.Capabilities;
        var readsScreensAsPages = engine is WebEngineAdapter;
        var restarts = (capabilities & (EngineCapabilities.History | EngineCapabilities.PinnedApp)) != 0;
        // A session bound to the handle declares its own pointer actions and keyboard dismissal (.NET-only: upstream's handle declares them once).
        // A bound session declares its own action kinds too, as the port's engines narrow them per session (.NET-only: upstream's handle declares them once).
        // The kinds the engine's capabilities do not support are not declared: an in-tree engine that lists every kind by
        // default but no scroll or upload capability honors no swipe, scrollIntoView, or setInputFiles, as its session's
        // verbs already say.
        var actionKinds = (started?.ActionKinds ?? engine.ActionKinds)
            .Where(kind =>
                (kind is not ("swipe" or "scrollIntoView") || capabilities.HasFlag(EngineCapabilities.Scroll))
                && (kind is not "setInputFiles" || capabilities.HasFlag(EngineCapabilities.Upload))
            )
            .ToArray();
        var pointerActions = engine.PointerActionKinds.Union(started?.PointerActionKinds ?? []).ToArray();
        var canDismissKeyboard =
            capabilities.HasFlag(EngineCapabilities.Keyboard)
            && (engine.CanDismissKeyboard || started?.CanDismissKeyboard == true);
        var spec = new EngineSpec
        {
            Name = engine.Name,
            Version = engine.Version,
            Platform = engine.Platform,
            GrantsAllPermissions = engine.GrantsAllPermissions ? true : null,
            Secrets = engine.Secrets.Count == 0 ? null : engine.Secrets,
            AppIdentity = engine.AppIdentity,
            Validate = engine.Validate,
            Fixtures = engine.FixtureName is { } fixture
                ? new Dictionary<string, Delegate> { [fixture] = holder.FixtureFactory() }
                : null,
            Prepare = engine is IPreparableEngine preparable
                ? async info =>
                    (EnginePrepareResult?)await preparable.PrepareAsync(info, info.Signal).ConfigureAwait(false)
                : null,
            Finish = engine is IPreparableEngine finishing ? info => finishing.FinishAsync(info, info.Signal) : null,
            ReplayProfile = engine.ReplayProfile,
            Doctor = engine is IDoctorEngine doctor ? info => doctor.DoctorAsync(info, info.Signal) : null,
            Dispose = engine is IDisposableEngine disposable
                ? context => disposable.DisposeAsync(context, context.Signal)
                : null,
            StartAttempt = bound ? null : holder.StartAttemptAsync,
            SettleAttempt = bound ? null : holder.SettleAsync,
            EndAttempt = bound ? null : holder.EndAsync,
            // A fresh handle over the same engine and template, with an attempt holder of its own: the adapter serves one attempt per
            // handle, so a context made beside this one's runs on a sibling. Upstream's <c>sibling</c>.
            Sibling = bound
                ? null
                : () =>
                    ToHandle(
                        engine,
                        new AttemptHolder(engine, holder.HookApp, null)
                        {
                            Template = holder.Template,
                            Wrap = holder.Wrap,
                            Screen = holder.Screen,
                            StartSession = holder.StartSession,
                            RawIds = holder.RawIds,
                        },
                        false,
                        null,
                        shape
                    ),
            Observe = holder.ObserveAsync,
            Locate = holder.LocateAsync,
            // An engine that lists no action kinds is observation-only: it declares neither perform nor actions.
            Perform = actionKinds.Length == 0 ? null : holder.PerformAsync,
            Actions = actionKinds.Length == 0 ? null : [.. actionKinds],
            TapModifiers = capabilities.HasFlag(EngineCapabilities.TapModifiers) ? true : null,
            Logs = capabilities.HasFlag(EngineCapabilities.Logs) ? true : null,
            Errors = capabilities.HasFlag(EngineCapabilities.Errors) ? true : null,
            DomClasses = capabilities.HasFlag(EngineCapabilities.DomClasses) ? true : null,
            ViewportIntersection = capabilities.HasFlag(EngineCapabilities.ViewportIntersection)
                ? holder.ViewportIntersectionAsync
                : null,
            PerformAt = pointerActions.Length == 0 ? null : holder.PerformAtAsync,
            PointerActions = pointerActions.Length == 0 ? null : pointerActions,
            Keyboard = capabilities.HasFlag(EngineCapabilities.Keyboard)
                ? new EngineKeyboardSpec
                {
                    Dismiss = canDismissKeyboard ? op => holder.Require().DismissKeyboardAsync(op, op.Signal) : null,
                    Type = (text, replace, op) => holder.Require().TypeTextAsync(text, replace, op, op.Signal),
                    Press = (key, op) => holder.Require().PressAsync(key, op, op.Signal),
                }
                : null,
            // .NET-only: an in-tree engine that addresses its screens lists, activates, and closes them through its session; it opens one only where it says so (`OpensScreens`).
            Screens = engine.AddressesScreens
                ? new EngineScreensSpec
                {
                    List = op => holder.Require().ScreensAsync(op, op.Signal),
                    Activate = (id, op) => holder.Require().ActivateScreenAsync(id, op, op.Signal),
                    Close = (id, op) => holder.Require().CloseScreenAsync(id, op, op.Signal),
                    Open = engine.OpensScreens ? op => holder.Require().OpenScreenAsync(op, op.Signal) : null,
                    // A web session's screens are its tabs: the page members read the URL and title of the tab a call names.
                    Url = readsScreensAsPages ? op => PageMembers(holder).GetUrlAsync(op, op.Signal) : null,
                    Title = readsScreensAsPages ? op => PageMembers(holder).GetTitleAsync(op, op.Signal) : null,
                }
                : null,
            Members =
                engine.ScreenMembers is not null
                || engine.ContextMembers is not null
                || engine.ContextFactory is not null
                    ? new EngineMembersSpec
                    {
                        Context = engine.ContextMembers is { } contextMembers
                            ? new Func<EngineFixtureContext, object>(context =>
                                contextMembers(EngineSession.Unwrap(holder.Require()), context)
                            )
                            : null,
                        ContextFactory = engine.ContextFactory,
                        Screen = engine.ScreenMembers is { } screenMembers
                            ? new Func<EngineFixtureContext, object>(context =>
                                screenMembers(EngineSession.Unwrap(holder.Require()), context)
                            )
                            : null,
                    }
                    : null,
            Extend = engine.Extend is { } extend
                ? (step, screen) => extend(EngineSession.Unwrap(holder.Require()), step, screen)
                : null,
            Session = new EngineSessionSpec
            {
                OpenApp = engine.OpenApp is { } openApp
                    ? (options, operation) => openApp(EngineSession.Unwrap(holder.Require()), options, operation)
                    : null,
                // A pinned-app engine opens no URL: its restart launches the app (upstream's launchesPinnedApp reads restart-without-open).
                Open = capabilities.HasFlag(EngineCapabilities.PinnedApp)
                    ? null
                    : (url, op) => holder.Require().OpenAsync(url, op, op.Signal),
                Navigate =
                    capabilities.HasFlag(EngineCapabilities.PinnedApp)
                    || capabilities.HasFlag(EngineCapabilities.OpenLink)
                    || engine is not WebEngineAdapter
                        ? null
                        : (navigate, op) =>
                        {
                            Internal.Options.RejectUnknownOptions(
                                "screen.navigate",
                                navigate.Options,
                                typeof(WebNavigateOptions)
                            );
                            var waitUntil = (navigate.Options as WebNavigateOptions)?.WaitUntil;
                            if (
                                waitUntil is { } event_
                                && event_
                                    is not (
                                        GotoWaitUntil.Load
                                        or GotoWaitUntil.DomContentLoaded
                                        or GotoWaitUntil.NetworkIdle
                                    )
                            )
                            {
                                throw new TestException(
                                    "INVALID_ARGUMENT",
                                    "screen.navigate({ waitUntil }) takes 'load', 'domcontentloaded', or 'networkidle'"
                                );
                            }

                            return holder.Require().OpenAsync(navigate.Url, op, waitUntil, op.Signal);
                        },
                OpenLink = capabilities.HasFlag(EngineCapabilities.OpenLink)
                    ? (url, op) => holder.Require().OpenLinkAsync(url, op, op.Signal)
                    : null,
                Back = capabilities.HasFlag(EngineCapabilities.History)
                    ? op => holder.Require().BackAsync(op, op.Signal)
                    : null,
                Resize = capabilities.HasFlag(EngineCapabilities.Resize)
                    ? (size, op) =>
                        holder.Require().ResizeAsync(new TraceViewport(size.Width, size.Height), op, op.Signal)
                    : null,
                SwitchTab = capabilities.HasFlag(EngineCapabilities.SwitchTab)
                    ? (index, op) => holder.Require().SwitchTabAsync(index, op, op.Signal)
                    : null,
                CloseTab = capabilities.HasFlag(EngineCapabilities.CloseTab)
                    ? (index, op) => holder.Require().CloseTabAsync(index, op, op.Signal)
                    : null,
                // .NET-only: a pinned-app engine (desktop, Windows, mobile) restarts and clears its app without a back stack, so it has no History.
                Restart = restarts ? op => holder.Require().RestartAsync(op, op.Signal) : null,
                Reset = restarts ? op => holder.Require().ClearStateAsync(op, op.Signal) : null,
                Close =
                    (capabilities & (EngineCapabilities.CloseTab | EngineCapabilities.CloseApp)) != 0
                        ? op => holder.Require().CloseAppAsync(op, op.Signal)
                        : null,
            },
            State = capabilities.HasFlag(EngineCapabilities.State)
                ? new EngineStateSpec
                {
                    Capture = op => holder.Require().CaptureStateAsync(op, op.Signal),
                    Restore = (state, op) => holder.Require().RestoreStateAsync(state, op, op.Signal),
                }
                : null,
            Artifacts = capabilities.HasFlag(EngineCapabilities.Screenshot)
                ? new EngineArtifactsSpec
                {
                    Screenshot = holder.ScreenshotAsync,
                    StartVideo = capabilities.HasFlag(EngineCapabilities.Video)
                        ? op => holder.Require().StartVideoAsync(op, op.Signal)
                        : null,
                    StopVideo = capabilities.HasFlag(EngineCapabilities.Video)
                        ? op => holder.Require().StopVideoAsync(op, op.Signal)
                        : null,
                }
                : null,
        };
        var handle = EngineManifest.DefineEngine(shape is null ? spec : shape(spec));
        Holders.Add(handle, holder);
        return handle;
    }

    /// <summary>The image's size: the viewport at the image's scale, or what the image says on a capture of the whole page, which is as tall as the page.</summary>
    private static (int Width, int Height) SizeOf(EngineScreenshot pixels, Observation observation) =>
        pixels.Scroll is not null && E2E.Pixels.ReadPngSize(pixels.Png) is { } size
            ? (size.Width, size.Height)
            : (
                (int)Math.Round((observation.Viewport?.Width ?? 0) * pixels.Scale),
                (int)Math.Round((observation.Viewport?.Height ?? 0) * pixels.Scale)
            );

    /// <summary>Maps an observation to the snapshot an engine hands the session: the roots under one root node, every ref minted from the engine's.</summary>
    internal static EngineSnapshot ToSnapshot(Observation observation, Func<SemanticNode, string> keep)
    {
        var children = observation.Roots.Select(root => Rekey(root, keep)).ToArray();

        var rootNode = new SemanticNode(
            new NodeRef(RootId, ""),
            Role: observation.TreeUnavailable ? null : "root",
            Children: children
        )
        {
            IsAddedRoot = true,
        };
        return new EngineSnapshot(
            rootNode,
            new ViewportSize { Width = observation.Viewport?.Width ?? 0, Height = observation.Viewport?.Height ?? 0 }
        )
        {
            // An engine that reports only a route (a screen title, a path) has that as its location: upstream's engines have one field.
            Location = observation.Location ?? (observation.Route.Length == 0 ? null : observation.Route),
            KeyboardVisible = observation.KeyboardVisible,
            Tabs = observation.Tabs,
            Truncated = observation.Truncated,
            TreeUnavailable = observation.TreeUnavailable,
            // The image comes with its own count when the engine took it; a count with no image is the engine's withholding, which the session
            // reads against the secure nodes. An engine session that already withheld the pixels reports the count it judged them by.
            MaskedRegionCount = observation.Pixels?.MaskedRegionCount
                ?? observation.MaskedRegionCount
                ?? (observation.PixelsWithheld is null ? null : 0),
            Pixels = observation.Pixels is { } pixels
                ? new ObservationPixels(
                    pixels.Png,
                    "image/png",
                    SizeOf(pixels, observation).Width,
                    SizeOf(pixels, observation).Height,
                    pixels.Scale,
                    pixels.Scroll
                )
                : null,
        };
    }

    /// <summary>
    /// Mints every ref of a tree from the engine's: the ref a caller holds is the one the adapter kept, and the node it kept is the engine's
    /// own, which is what the session is handed back for that ref.
    /// </summary>
    internal static SemanticNode Rekey(SemanticNode node, Func<SemanticNode, string> keep)
    {
        var children = node.Children?.Select(child => Rekey(child, keep)).ToArray();
        return node with { Ref = new NodeRef(keep(node), ""), Children = children };
    }

    /// <summary>The page members of the holder's started web session, which read a tab's URL and title.</summary>
    private static IPageMembers PageMembers(AttemptHolder holder) =>
        WebEngineAdapter.PageMembersOf(holder.Require())
        ?? throw new EngineException(
            "WORKER_PROTOCOL",
            "a web engine builds its screen URL and title reads from the web session it started"
        );

    /// <summary>The one attempt a handle serves: its session and the nodes it has minted refs for.</summary>
    private sealed class AttemptHolder(IEngine engine, EngineAppInfo? app, IEngineSession? started)
    {
        private readonly ConcurrentDictionary<string, SemanticNode> _nodes = new(StringComparer.Ordinal);
        private readonly Queue<(string Id, long Sequence)> _locatedOrder = new();
        private readonly Dictionary<string, long> _locatedSequence = new(StringComparer.Ordinal);
        private long _locatedCounter;
        private Task? _disposal;
        private int _generation;
        private int _observationGeneration;

        private readonly bool _bound = started is not null;

        internal IEngineSession? Session { get; private set; } = started;

        /// <summary>The app this holder's starts are given, which a sibling holder starts with too.</summary>
        internal EngineAppInfo? HookApp => app;

        /// <summary>
        /// The factory of the fixture the engine contributes, called with the attempt's context. The browser surface of a web session is the
        /// fixture <c>browser</c> (upstream's <c>createBrowserFixture(surface, context)</c>); a session that builds its own fixture from the context
        /// (<see cref="IEngineFixtureHost"/>) is told it, and is the fixture's surface.
        /// </summary>
        internal Func<EngineFixtureContext, object> FixtureFactory() =>
            context =>
            {
                var session = Require();
                if (EngineSession.Unwrap(session) is IBrowserSession surface)
                {
                    return surface;
                }

                (session as IEngineFixtureHost)?.CreateFixtures(context);
                return EngineSession.Unwrap(session);
            };

        /// <summary>The start options of the target, when the caller built them (<see cref="ToHandle(IEngine, EngineStartOptions, Func{IEngineSession, IEngineSession}, Action{Observation})"/>).</summary>
        internal EngineStartOptions? Template { get; set; }

        /// <summary>Starts the attempt's session in place of <see cref="IEngine.StartAsync"/>, when the caller of <see cref="ToHandle(IEngine, Func{EngineAttemptContext, Task{IEngineSession}}, Func{EngineSpec, EngineSpec})"/> reads its own start from the worker's init.</summary>
        internal Func<EngineAttemptContext, Task<IEngineSession>>? StartSession { get; init; }

        /// <summary>Wraps the session the engine started.</summary>
        internal Func<IEngineSession, IEngineSession>? Wrap { get; set; }

        /// <summary>The raw observation sink of the attempt's trace; with a template, the screen an engine reports goes here and not through a snapshot.</summary>
        internal Action<Observation>? Screen { get; set; }

        /// <summary>Whether the handle was bound to a session the caller already started (<see cref="ToHandle(IEngine, IEngineSession, string?)"/>).</summary>
        internal bool IsBound => _bound;

        /// <summary>Whether ref ids go out as the engine minted them, without a generation prefix (a caller bound the handle to its start, as a bound session's do).</summary>
        internal bool RawIds { get; set; }

        /// <summary>The attempt's artifact directory, where an engine that has only the path-returning screenshot overloads writes its file.</summary>
        internal string? ArtifactsDir { get; set; }

        /// <summary>
        /// The screenshot as a PNG <see cref="Blob"/>: the session's own, or for an engine that has only the path-returning overloads the file it
        /// wrote, read and removed so the session writes the one that counts (.NET-only until #3048 retires <see cref="IEngine"/>).
        /// </summary>
        internal async Task<Blob> ScreenshotAsync(EngineScreenshotOptions? options, OperationContext op)
        {
            var session = Require();
            if (await session.ScreenshotBlobAsync(options, op, op.Signal).ConfigureAwait(false) is { } blob)
            {
                return blob;
            }

            var relative = await (
                options is null
                    ? session.ScreenshotArtifactAsync(null, op.Timeout ?? E2E.Internal.Time.Unbounded, op, op.Signal)
                    : session.ScreenshotArtifactAsync(null, options, op, op.Signal)
            ).ConfigureAwait(false);
            var root = ArtifactsDir
                ?? throw new EngineException("ENGINE_FAILURE", "the attempt has no artifact directory.");
            var file = Path.GetFullPath(Path.Combine(root, relative));
            var prefix = Path.GetFullPath(root);
            if (!prefix.EndsWith(Path.DirectorySeparatorChar))
            {
                prefix += Path.DirectorySeparatorChar;
            }

            if (!file.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new EngineException(
                    "ENGINE_FAILURE",
                    "the engine answered a screenshot path outside the attempt's artifact directory"
                );
            }

            byte[] bytes;
            try
            {
                bytes = await File.ReadAllBytesAsync(file, op.Signal).ConfigureAwait(false);
            }
            finally
            {
                File.Delete(file);
            }

            return Blob.FromBytes(bytes, "image/png");
        }

        internal async Task StartAttemptAsync(EngineAttemptContext context)
        {
            if (Session is not null || _disposal is not null)
            {
                throw new EngineException(
                    "ENGINE_FAILURE",
                    "the previous attempt of this engine has not ended; it cannot start another."
                );
            }

            _nodes.Clear();
            lock (_locatedOrder)
            {
                _locatedOrder.Clear();
                _locatedSequence.Clear();
            }

            _observationGeneration = 0;
            ArtifactsDir = context.ArtifactsDir;
            var started = StartSession is { } startSession
                ? await startSession(context).ConfigureAwait(false)
                : await engine.StartAsync(StartOptions(context), context.Signal).ConfigureAwait(false);
            Session = Wrap is null ? started : Wrap(started);
        }

        private EngineStartOptions StartOptions(EngineAttemptContext context)
        {
            if (Template is { } template)
            {
                // The target's options as the caller built them; the attempt's ids and the sinks of this attempt replace the template's.
                return new EngineStartOptions
                {
                    BaseUrl = template.BaseUrl,
                    TargetName = template.TargetName,
                    HostId = template.HostId,
                    Headed = template.Headed,
                    Log = template.Log,
                    BundleId = template.BundleId,
                    AppPath = template.AppPath,
                    LinkBase = template.LinkBase,
                    LaunchArguments = template.LaunchArguments,
                    Permissions = template.Permissions,
                    AllPermissions = template.AllPermissions,
                    BasicAuth = template.BasicAuth,
                    Overrides = context.Overrides ?? template.Overrides,
                    ActionTimeout = template.ActionTimeout,
                    ProjectRoot = template.ProjectRoot,
                    Env = template.Env,
                    RunId = template.RunId,
                    AttemptId = context.AttemptId,
                    ArtifactsDir = context.ArtifactsDir,
                    ResolveSecret = context.ResolveSecret,
                    AppLog = context.AppLog,
                    Navigation = context.Navigation,
                    Environment = context.Environment,
                    OnTiming = context.OnTiming,
                    OnEvent = context.OnEvent,
                    // The raw observation the caller's trace takes: a snapshot would drop what the trace reads.
                    Screen = Screen,
                    Download = context.Download,
                };
            }

            return new EngineStartOptions
            {
                BaseUrl = app?.Origin,
                AttemptId = context.AttemptId,
                ArtifactsDir = context.ArtifactsDir,
                BundleId = app?.BundleId,
                AppPath = app?.AppPath,
                LaunchArguments = app?.LaunchArguments,
                LaunchArgumentValues = app?.LaunchArgumentValues,
                Permissions = app?.Permissions,
                AllPermissions = app?.AllPermissions ?? false,
                Overrides = context.Overrides,
                ResolveSecret = context.ResolveSecret,
                AppLog = context.AppLog,
                Navigation = context.Navigation,
                Environment = context.Environment,
                Download = context.Download,
                OnEvent = context.OnEvent,
                // A screen the engine reports for the trace is display-only: its refs are never kept, so none can be acted on.
                Screen = context.Screen is { } screen
                    ? observation => screen(ToSnapshot(observation, Qualify(NextGeneration())))
                    : null,
            };
        }

        internal Task SettleAsync(EngineCleanupContext context) =>
            Session is null ? Task.CompletedTask : Session.SettleAttemptAsync(context.Timeout, context.Signal);

        internal async Task EndAsync(EngineCleanupContext context)
        {
            var session = Session;
            if (session is null)
            {
                return;
            }

            // The disposal is bounded by the cleanup budget the host hands over. When it runs past it the session stays owned until it
            // finishes, so a restart cannot reuse the engine under a disposal still running.
            _disposal ??= session.DisposeAsync().AsTask();
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(context.Signal);
            var finished = await Task.WhenAny(_disposal, Task.Delay(context.Timeout, budget.Token))
                .ConfigureAwait(false);
            budget.Cancel();
            if (finished != _disposal)
            {
                throw new EngineException(
                    "CLEANUP_TIMEOUT",
                    $"the engine session did not end within {context.Timeout.TotalMilliseconds:0} ms."
                );
            }

            var disposal = _disposal;
            _disposal = null;
            Session = null;
            _nodes.Clear();
            await disposal.ConfigureAwait(false);
        }

        internal async Task<EngineSnapshot> ObserveAsync(OperationContext operation, ObserveOptions? options)
        {
            var session = Require();
            var observation = await session
                .ObserveAsync(options, operation.Timeout ?? E2E.Internal.Time.Unbounded, operation, operation.Signal)
                .ConfigureAwait(false);
            var generation = NextGeneration();
            RetireObservation(generation);
            return ToSnapshot(observation, node => Keep(generation, node));
        }

        internal async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            OperationContext operation
        )
        {
            var session = Require();
            var timeout = operation.Timeout ?? E2E.Internal.Time.Unbounded;
            var matches = await session
                .LocateAsync(expression, timeout, operation, operation.Signal)
                .ConfigureAwait(false);

            var generation = NextGeneration();
            // One resolution registers and prunes as one step, so an overlapping locate cannot evict its nodes before it returns.
            lock (_locatedOrder)
            {
                var before = _locatedCounter;
                var kept = matches.Select(node => Rekey(node, found => KeepLocated(generation, found))).ToArray();

                // Every node of the resolution stays, children included: a ref the caller holds may name any of them.
                PruneLocated((int)Math.Min(_locatedCounter - before, int.MaxValue));
                return kept;
            }
        }

        internal Task PerformAsync(NodeRef reference, LocatorAction action, OperationContext operation)
        {
            var session = Require();
            if (reference.Id == RootId)
            {
                return action switch
                {
                    LocatorAction.ScrollTo scrollTo => session.ScrollToAsync(
                        scrollTo.Edge,
                        operation,
                        operation.Signal
                    ),
                    LocatorAction.Swipe swipe => session.SwipeAsync(swipe, operation, operation.Signal),
                    _ => throw new EngineException("NODE_STALE", "the screen root takes only a swipe or a scrollTo."),
                };
            }

            // The engine knows a node by its own ref: the drop target of a drag is handed over the same way the source is.
            if (action is LocatorAction.DragTo drag)
            {
                action = new LocatorAction.DragTo(Node(drag.Target).Ref);
            }

            return session.PerformAsync(Node(reference), action, operation, operation.Signal);
        }

        internal Task PerformAtAsync(Point point, PointerAction action, OperationContext operation) =>
            Require().PerformAtAsync(point, action, operation, operation.Signal);

        internal Task<ViewportIntersection> ViewportIntersectionAsync(NodeRef reference, OperationContext operation) =>
            Require().ViewportIntersectionAsync(Node(reference), operation, operation.Signal);

        private SemanticNode Node(NodeRef reference) =>
            _nodes.TryGetValue(reference.Id, out var node)
                ? node
                : throw new EngineException("NODE_STALE", $"node {reference.Id} is not in the current observation.");

        // An engine numbers the nodes of each observation from the start, so a ref names a node only within the observation or resolution that
        // minted it. The adapter qualifies each id with that generation, and an observation retires the nodes of the one before, so a saved ref
        // fails as stale instead of selecting a node that took its number.
        private int NextGeneration() => Interlocked.Increment(ref _generation);

        private static Func<SemanticNode, string> Qualify(int generation) => node => generation + "." + node.Ref.Id;

        private string Keep(int generation, SemanticNode node)
        {
            // A handle bound to a started session serves one agent that acts through the engine's own ids, as it did before the session existed.
            var id = !_bound && !RawIds ? generation + "." + node.Ref.Id : node.Ref.Id;
            _nodes[id] = node;
            return id;
        }

        // Located refs outlive an observation, as upstream's do, but only the newest MaxLocatedRefs stay (never fewer than one resolution returned),
        // so a polling wait cannot grow the map. A ref located again keeps its newest place only, as a Map's delete-then-set does.
        private string KeepLocated(int generation, SemanticNode node)
        {
            var id = Keep(generation, node);
            lock (_locatedOrder)
            {
                _locatedSequence[id] = ++_locatedCounter;
                _locatedOrder.Enqueue((id, _locatedCounter));
            }

            return id;
        }

        private void PruneLocated(int returned)
        {
            var keep = Math.Max(EngineSessionFactory.MaxLocatedRefs, returned);
            lock (_locatedOrder)
            {
                // Entries of a ref located again behind a live head are dropped once they outnumber the live ones, so the queue stays bounded.
                if (_locatedOrder.Count > 2 * keep)
                {
                    var live = _locatedOrder
                        .Where(entry =>
                            _locatedSequence.TryGetValue(entry.Id, out var latest) && latest == entry.Sequence
                        )
                        .ToArray();
                    _locatedOrder.Clear();
                    foreach (var entry in live)
                    {
                        _locatedOrder.Enqueue(entry);
                    }
                }

                while (_locatedOrder.Count > 0)
                {
                    var (id, sequence) = _locatedOrder.Peek();
                    var superseded = _locatedSequence.TryGetValue(id, out var latest) && latest != sequence;
                    if (!superseded && _locatedSequence.Count <= keep)
                    {
                        break;
                    }

                    _locatedOrder.Dequeue();
                    if (!superseded)
                    {
                        _locatedSequence.Remove(id);
                        _nodes.TryRemove(id, out _);
                    }
                }
            }
        }

        private void RetireObservation(int generation)
        {
            var previous = Interlocked.Exchange(ref _observationGeneration, generation);
            if (previous == 0 || _bound || RawIds)
            {
                return;
            }

            var prefix = previous + ".";
            foreach (var id in _nodes.Keys.Where(id => id.StartsWith(prefix, StringComparison.Ordinal)))
            {
                _nodes.TryRemove(id, out _);
            }
        }

        internal IEngineSession Require() =>
            Session ?? throw new EngineException("ENGINE_FAILURE", "the engine has no attempt started.");
    }
}
