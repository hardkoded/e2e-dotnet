// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Mobile;

/// <summary>
/// The agent-device engine for e2e: a mobile body built as <see cref="Engine{TWorkerData}"/> (<see cref="MobileWorkerData"/>), validated by the
/// same rules and graded by the same capabilities as any other engine. Upstream's <c>mobile()</c> in <c>@e2e-dev/mobile</c> <c>engine.ts</c>; it
/// contributes the <see cref="Device"/> members on <c>context</c> and as the deprecated <c>device</c> alias, the way the browser engine
/// contributes <c>browser</c>. .NET-only holder name: C# has no free functions. A worker owns one <see cref="MobileSurface"/> per worker
/// (<see cref="MobileWorkerScope"/>) over the <see cref="MobileRuntime"/> every worker shares, as upstream's <c>buildEngine</c> assembles
/// its engine over a <c>MobileRuntime</c> (<c>worker.ts</c>) whose <c>startWorker</c> drives an <c>AgentDeviceSurface</c> (<c>surface.ts</c>).
/// <see cref="MobileEngineAdapter"/> remains the in-tree <see cref="IEngine"/> the fixture hosts and the standalone
/// hosts still start sessions on, until #4431 moves them and retires <see cref="MobileEngineAdapter"/>.
/// </summary>
public static class MobileEngine
{
    /// <summary>The engine's name, <c>mobile</c>.</summary>
    public const string Name = "mobile";

    /// <summary>The name of the deprecated fixture alias the engine adds beside <c>context</c>, <see cref="Device"/>: the same members as <c>context</c>.</summary>
    public const string FixtureName = "device";

    /// <summary>The version of the engine, as upstream's <c>@e2e-dev/mobile</c> numbers the surface this one follows.</summary>
    public const string EngineVersion = MobileEngineAdapter.EngineVersion;

    /// <summary>
    /// Creates one agent-device engine: one device per worker; a test launches the pinned app with <c>app.open()</c>. Upstream's
    /// <c>mobile(options)</c>. Core opens it through <c>Prepare</c>, which binds one device per worker slot and hands each worker its
    /// <see cref="MobileWorkerData"/>, and <c>Start</c>, whose <c>EngineWorker.Open</c> returns one attempt's <c>EngineSessionHandle</c>. Its
    /// <c>Extend</c> adds the device members on <c>context</c> (and the deprecated <c>device</c> alias), the metadata naming the device, the app's
    /// builds, the screen's viewport and selector, and the keyboard's <c>IsShownAsync</c>. A device keeps permissions, keychain, and installed apps
    /// from one attempt to the next. Contract v2 has no manifest <c>selectsDevice</c>, <c>grantsAllPermissions</c>, <c>isolation</c>, or
    /// <c>workers</c> fact: <c>Prepare</c> reports the workers it bound and their limit, the pool reads <c>E2E_DEVICE</c> itself, and the app's
    /// permissions (<c>all</c> included) are read as declared.
    /// </summary>
    /// <param name="options">The engine's options. Needs a platform.</param>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c>: the options are invalid.</exception>
    public static Engine<MobileWorkerData> Create(MobileOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return BuildEngine(new MobileRuntime(options));
    }

    /// <summary>
    /// Assembles the v2 engine for one runtime, which <see cref="Create"/> returns: the seam unit tests script. Upstream's <c>buildEngine</c>:
    /// <c>Prepare</c> binds a device per worker slot and hands each worker its <see cref="MobileWorkerData"/>, <c>Start</c> starts one worker
    /// scope on it, and each <c>Open</c> of that worker is one attempt's handle (the first on the worker's own device, a further one, as
    /// upstream's <c>openAnother</c>, on another free device).
    /// </summary>
    internal static Engine<MobileWorkerData> BuildEngine(MobileRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        var platform = runtime.Options.Platform.WireName();
        return new Engine<MobileWorkerData>
        {
            Name = Name,
            Version = EngineVersion,
            Platform = platform,
            AppIdentity = (app, projectRoot) =>
                MobileEngineAdapter.AppIdentityOf(runtime.Options.App, app, projectRoot),
            Validate = (app, info) =>
            {
                runtime.Pool.LaunchDevice(info.Overrides);
                MobileEngineAdapter.Validate(app, info, runtime.Options.Platform);
            },
            Doctor = info => runtime.DoctorAsync(info, info.Signal),
            Prepare = options => MobileWorker.PrepareAsync(runtime, options),
            Start = options => MobileWorker.StartAsync(runtime, options),
        };
    }

    /// <summary>
    /// Assembles the handle one worker scope drives, which the v2 engine's <c>Open</c> expresses as an <see cref="EngineSessionHandle"/>. .NET-only, temporary:
    /// the in-tree <see cref="EngineSpec"/> every hook below is declared on goes with <see cref="EngineHandle"/> (#3735).
    /// </summary>
    internal static EngineHandle BuildHandle(MobileRuntime runtime, MobileWorkerScope? parent = null)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        return HandleOver(runtime, new MobileWorkerScope(runtime, parent));
    }

    /// <summary>The handle over <paramref name="scope"/>, a worker scope the caller made and started. With an <paramref name="attemptId"/> it drives the surface of that attempt only: once the attempt ends, or a later one replaced it, every call fails with <c>INVALID_STATE</c> (upstream's <c>RevocableHandle</c>).</summary>
    internal static EngineHandle HandleOver(MobileRuntime runtime, MobileWorkerScope scope, string? attemptId = null)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(scope);
        MobileSurface Surface() => attemptId is null ? scope.Require() : scope.RequireFor(attemptId);
        bool SupportsStorage() => scope.Current?.SupportsStorage == true;
        var storage = new EngineStateSpec
        {
            Capture = operation => Surface().CaptureStateAsync(operation),
            Restore = (saved, operation) => Surface().RestoreStateAsync(saved, operation),
        };

        // A handle declares storage when its worker's device keeps some: a leased one whose provider implements it, or a local one a host command
        // can read (upstream's `supportsStorage`, which `sessionHandle` reads). A handle of one attempt is built on a booted device, so it declares
        // storage or leaves it out. The in-tree handle is built before any device boots, so it is asked per attempt (#4431 removes it).
        var state =
            attemptId is null ? storage with { Available = SupportsStorage }
            : SupportsStorage() ? storage
            : null;
        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = Name,
                Version = EngineVersion,
                Platform = runtime.Options.Platform.WireName(),
                Workers = runtime.Pool.Size,
                // `e2e run --device` names the device `prepare` binds; a provider's leases have none to name.
                SelectsDevice = runtime.Pool.SelectsDevice ? true : null,
                // The device engine grants `app.permissions: 'all'` as one agent-device `all` grant.
                GrantsAllPermissions = true,
                // A device keeps permissions, keychain, and installed apps from one attempt to the next, so `device`, `app`, and `screen`
                // are worker fixtures: `beforeAll` and `afterAll` can drive them.
                Isolation = EngineIsolation.Worker,
                // A context beside the test's drives another free device of the target's pool, under a session named after this worker's.
                Sibling = () => BuildHandle(runtime, scope),
                AppIdentity = (app, projectRoot) =>
                    MobileEngineAdapter.AppIdentityOf(runtime.Options.App, app, projectRoot),
                Validate = (app, info) =>
                {
                    runtime.Pool.LaunchDevice(info.Overrides);
                    MobileEngineAdapter.Validate(app, info, runtime.Options.Platform);
                },
                Prepare = async info =>
                    (EnginePrepareResult?)await runtime.PrepareEngineAsync(info, info.Signal).ConfigureAwait(false),
                Finish = info => runtime.FinishEngineAsync(info, info.Signal),
                Doctor = info => runtime.DoctorAsync(info, info.Signal),
                Init = info =>
                {
                    scope.Init(info);
                    return Task.CompletedTask;
                },
                StartAttempt = scope.StartAttemptAsync,
                SettleAttempt = scope.SettleAttemptAsync,
                EndAttempt = scope.EndAttemptAsync,
                Dispose = scope.DisposeAsync,
                Observe = async (operation, options) =>
                    EngineHandleAdapter.ToSnapshot(
                        await Surface()
                            .ObserveAsync(options, operation.Timeout ?? Time.Unbounded, operation.Signal)
                            .ConfigureAwait(false),
                        node => node.Ref.Id
                    ),
                Locate = (expression, operation) =>
                    Surface().LocateAsync(expression, operation.Timeout ?? Time.Unbounded, operation.Signal),
                Perform = (reference, action, operation) => Perform(Surface(), reference, action, operation),
                Actions = DeviceActions.NodeActionKinds,
                ViewportIntersection = (reference, operation) =>
                    Surface().ViewportIntersectionAsync(Surface().Resolve(reference).Node, operation, operation.Signal),
                PerformAt = (point, action, operation) =>
                    Surface().PerformAtAsync(point, action, operation, operation.Signal),
                PointerActions = DeviceActions.PointerActionKinds,
                Keyboard = new EngineKeyboardSpec
                {
                    Dismiss = operation =>
                    {
                        var surface = Surface();
                        return surface.DismissKeyboardAsync(
                            operation.Signal,
                            surface.InputBudget("keyboard dismiss", operation.Signal, operation.TimeoutSignal)
                        );
                    },
                    Type = (text, replace, operation) => Surface().TypeTextAsync(text, replace, operation.Signal),
                    Press = (key, operation) => Surface().PressAsync(key, operation.Signal),
                },
                // A pinned-app engine opens no URL: its restart launches the app (upstream's launchesPinnedApp reads restart-without-open).
                Session = new EngineSessionSpec
                {
                    OpenApp = (options, operation) =>
                        Surface().OpenRequestedAppAsync(options, operation, operation.Signal),
                    OpenLink = (url, operation) => Surface().OpenLinkAsync(url, operation, operation.Signal),
                    Navigate = (navigate, operation) =>
                        Surface()
                            .NavigateAsync(
                                navigate.Url,
                                MobileLaunchOptionChecks.NavigateOptions(navigate.Options),
                                operation,
                                operation.Signal
                            ),
                    Back = operation => Surface().BackAsync(operation, operation.Signal),
                    Restart = operation => Surface().RestartAsync(operation, operation.Signal),
                    Reset = operation => Surface().ClearStateAsync(operation.Signal),
                    Close = operation => Surface().CloseAppAsync(operation.Signal),
                },
                State = state,
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = (options, operation) =>
                        options is null
                            ? Surface().ScreenshotArtifactAsync(operation.Timeout ?? Time.Unbounded, operation.Signal)
                            : Task.FromException<Blob>(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "full-page screenshots are not supported by this engine."
                                )
                            ),
                    StartVideo = operation => Surface().StartVideoAsync(operation.Signal),
                    StopVideo = operation => Surface().StopVideoAsync(operation.Signal),
                },
                // The device's members on `context` and as the deprecated `device` alias, the metadata, the app's builds, the screen's viewport
                // and selector, and the keyboard's isShown, as upstream's handle extend adds them.
                Extend = (step, screen) =>
                {
                    var surface = Surface();
                    return MobileExtension.Create(step, screen, surface, surface.Held);
                },
            }
        );
    }

    /// <summary>
    /// Performs one action on the surface: the screen root takes a swipe or a scrollTo of the whole viewport, every
    /// other ref is the surface's own, resolved against its newest observation or its located nodes. Upstream's
    /// <c>perform</c> on <c>AgentDeviceSurface</c> (<c>surface.ts</c>), root branch included.
    /// </summary>
    private static Task Perform(
        MobileSurface surface,
        NodeRef reference,
        LocatorAction action,
        OperationContext operation
    )
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(operation);
        if (reference.Id == SnapshotProjection.RootId)
        {
            return action switch
            {
                LocatorAction.ScrollTo scrollTo => surface.ScrollToAsync(scrollTo.Edge, operation, operation.Signal),
                LocatorAction.Swipe swipe => surface.SwipeAsync(swipe, operation, operation.Signal),
                _ => throw new EngineException("NODE_STALE", "the screen root takes only a swipe or a scrollTo."),
            };
        }

        return surface.PerformAsync(surface.Resolve(reference).Node, action, operation, operation.Signal);
    }
}
