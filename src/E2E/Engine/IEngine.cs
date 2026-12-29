// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Engine;

/// <summary>Capabilities the harness reads off an engine. An engine never calls a model.</summary>
[Flags]
public enum EngineCapabilities
{
    None = 0,
    Observation = 1,
    Actions = 2,
    Location = 4,
    Keyboard = 8,

    /// <summary>The viewport swipe, <see cref="LocatorAction.Swipe"/>, and <see cref="LocatorAction.ScrollIntoView"/>.</summary>
    Scroll = 16,

    /// <summary><see cref="IEngineSession.BackAsync(CancellationToken)"/>.</summary>
    History = 32,

    /// <summary><see cref="IEngineSession.ScreenshotAsync(CancellationToken)"/>, which <c>toHaveScreenshot</c> compares.</summary>
    Screenshot = 64,

    /// <summary>The <c>Modifiers</c> of <see cref="LocatorAction.Tap"/> and <see cref="LocatorAction.DoubleTap"/>, and <see cref="LocatorAction.MultiTap"/>: keys held for the click.</summary>
    TapModifiers = 128,

    /// <summary><see cref="IEngineSession.StartVideoAsync(CancellationToken)"/> and <see cref="IEngineSession.StopVideoAsync(CancellationToken)"/>: the engine can record the attempt as video.</summary>
    Video = 256,

    /// <summary>
    /// The engine opens no URL: <see cref="IEngineSession.OpenAsync(string, CancellationToken)"/> relaunches the app the target pins. .NET-only name for upstream's
    /// <c>launchesPinnedApp</c>, which tests for a session with a <c>restart</c> and no <c>open</c>; the port's <c>OpenAsync</c> is not optional.
    /// </summary>
    PinnedApp = 512,

    /// <summary>
    /// <see cref="LocatorAction.SetInputFiles"/>: the engine attaches files to a file input, or to a control that opens a file chooser. .NET-only
    /// name for the <c>upload</c> verb an upstream engine lists in its <c>verbs</c>.
    /// </summary>
    Upload = 1024,

    /// <summary>
    /// <see cref="IEngineSession.CaptureStateAsync(CancellationToken)"/> and <see cref="IEngineSession.RestoreStateAsync(EngineStorageData, CancellationToken)"/>: the engine saves and restores the
    /// app's state, which a saved session needs. .NET-only name for upstream's optional <c>engine.state</c>, which the report records as
    /// <c>stateCapability</c>; the report's <c>capabilities</c> does not list it.
    /// </summary>
    State = 2048,

    /// <summary>
    /// <see cref="IEngineSession.ResizeAsync(TraceViewport, OperationContext, CancellationToken)"/>: the engine sets the viewport size, which the
    /// agent's <c>resize_viewport</c> tool needs. .NET-only name for upstream's optional <c>session.resize</c>, whose being defined lists the
    /// <c>resize</c> verb; C# has no optional member to test, so this declares it.
    /// </summary>
    Resize = 4096,

    /// <summary>
    /// <see cref="IEngineSession.SwitchTabAsync(int, OperationContext, CancellationToken)"/>: the engine shows another open tab, which the
    /// agent's <c>switch_tab</c> tool needs. .NET-only name for upstream's optional <c>session.switchTab</c>, whose being defined lists the
    /// <c>switchTab</c> verb; C# has no optional member to test, so this declares it. Report the tabs with <see cref="Observation.Tabs"/>.
    /// </summary>
    SwitchTab = 8192,

    /// <summary>
    /// <see cref="IEngineSession.CloseTabAsync(int, OperationContext, CancellationToken)"/>: the engine closes an open tab, which the agent's
    /// <c>close_tab</c> tool needs. .NET-only name for upstream's optional <c>session.closeTab</c>, whose being defined lists the
    /// <c>closeTab</c> verb; C# has no optional member to test, so this declares it.
    /// </summary>
    CloseTab = 16384,

    /// <summary>
    /// <see cref="IEngineSession.OpenLinkAsync(string, OperationContext, CancellationToken)"/>: the engine opens a link in the app under test, which
    /// <c>app.open(path)</c> needs on a target that declares <c>app.linkBase</c>. .NET-only name for upstream's optional <c>session.openLink</c>;
    /// C# has no optional member to test, so this declares it.
    /// </summary>
    OpenLink = 65536,

    /// <summary>
    /// <see cref="IEngineSession.ViewportIntersectionAsync(SemanticNode, OperationContext, CancellationToken)"/>: the engine measures how much of a
    /// node is inside the viewport, which <c>ToBeInViewportAsync</c> needs. Upstream's <c>viewport-intersection</c> capability.
    /// </summary>
    ViewportIntersection = 131072,

    /// <summary>
    /// The engine reports what the app writes to its console as <see cref="EngineEvent.Console"/> events, each with its <c>ScreenId</c> (and
    /// <c>FirstScreen</c>) where the engine has screens, for <see cref="App.Logs"/> and <see cref="WindowScreen.Logs"/>. Without it those fail with
    /// <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>logs</c> on the handle.
    /// </summary>
    Logs = 262144,

    /// <summary>
    /// The engine reports each error the app did not catch as an <see cref="EngineEvent.PageError"/> event with its <c>Error</c> parts, for
    /// <see cref="App.Errors"/> and <see cref="WindowScreen.Errors"/>. Without it those fail with <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>errors</c> on the handle.
    /// </summary>
    Errors = 524288,

    /// <summary>
    /// <see cref="IEngineSession.CloseAppAsync(OperationContext, CancellationToken)"/>, which <c>app.close()</c> needs: the engine closes
    /// the app and keeps the context. Upstream's optional <c>engine.closeApp</c>.
    /// </summary>
    CloseApp = 1048576,

    /// <summary>
    /// Located nodes are DOM elements: <c>toHaveScreenshot</c>'s <c>mask</c> covers a match that has a box, hidden ones too, as Playwright's
    /// in-page overlays cover elements. Upstream's <c>domClasses</c> on the handle.
    /// </summary>
    DomClasses = 2097152,
}

/// <summary>
/// What an engine's fixture gets from the attempt, once per attempt. Upstream's <c>EngineFixtureContext</c>, of which the port has
/// <c>locator</c> only: its fixtures take their own cancellation tokens, and record their steps through <c>RunOperationAsync</c>.
/// </summary>
public sealed class EngineFixtureContext
{
    private readonly Screen _screen;
    private readonly Func<OperationContext>? _operation;

    internal EngineFixtureContext(Screen screen, Func<OperationContext>? operation = null, string? attemptId = null)
    {
        _screen = screen;
        _operation = operation;
        AttemptId = attemptId;
    }

    /// <summary>
    /// The id of the attempt this context was made for, or null for a bare fixture. .NET-only: an engine's members are built on first read, so an
    /// engine that binds them to the attempt's handle (upstream's <c>extend</c> does, when the handle is made) checks a context kept past its attempt against it.
    /// </summary>
    public string? AttemptId { get; }

    /// <summary>
    /// The operation context of one fixture call, read fresh on each call so a fixture follows the harness from the test body into its
    /// teardown: its <see cref="OperationContext.Timeout"/> and <see cref="OperationContext.Signal"/> are the ones in force now. Upstream's
    /// <c>operation()</c>. A context built without one (a bare fixture) is <see cref="OperationContext.Test"/>.
    /// </summary>
    public OperationContext Operation() => _operation?.Invoke() ?? OperationContext.Test;

    /// <summary>The attempt's screen, which a scope such as a frame's is made of.</summary>
    internal Screen Root => _screen;

    /// <summary>
    /// Runs one fixture call as a recorded step of the attempt (upstream's <c>FixtureRecorder.run</c>, which wraps each operation a fixture
    /// declares through <c>fixture</c>), mapping the engine error the call throws onto the runner taxonomy. .NET-only: the port's fixtures call it themselves instead of declaring their operations.
    /// <paramref name="verifies"/> is upstream's <c>operation.verifies</c>: whether a pass verifies the previous <c>agent.act</c>; it defaults to
    /// whether the operation is an <see cref="StepKind.Assertion"/>. <paramref name="timeout"/> is upstream's <c>operation.timeout</c>: the action
    /// timeout by default, <see cref="EngineStepBudget.None"/> (upstream's <c>false</c>) when the operation owns its deadline. The session's
    /// deadline cuts the call either way. <paramref name="label"/> is upstream's <c>operation.label</c>.
    /// </summary>
    internal Task<T> RunOperationAsync<T>(
        StepKind kind,
        string api,
        string label,
        Func<Task<T>> body,
        bool? verifies = null,
        EngineStepBudget? timeout = null
    ) =>
        _screen.RunStepAsync(
            kind,
            api,
            label,
            () =>
            {
                var bound = ResolvedBudget(timeout ?? EngineStepBudget.Action);
                // A fixture's code does not start on an ended budget (upstream's `withAbort(() => run(call), budget.signal)`); the step ends with the
                // cut's own reason, which the recorder reads from the signal.
                var ended = _screen.Steps?.PhaseSignal ?? default;
                var call = FixtureRecording.Translated(api, label, () =>
                    ended.IsCancellationRequested ? Task.FromCanceled<T>(ended) : body()
                );
                // Upstream's withTimeout abandons the call the same way: a call that outlives its budget is not awaited, so its later fault is observed here.
                _ = call.ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                return bound is { } limit
                    ? Time.WithTimeout(call, limit, () =>
                        new TestException(
                            "ACTION_FAILED",
                            $"{api} exceeded its timeout of {(long)limit.TotalMilliseconds}ms"
                        )
                    )
                    : call;
            },
            verifies ?? kind == StepKind.Assertion
        );

    /// <summary>
    /// What a budget bounds one operation by, or null when only the session's deadline bounds it (upstream's <c>resolvedBudget</c>, <c>run/engine-steps.ts</c>):
    /// the action, assertion, lifecycle (navigation), or test timeout (its remaining time, or the action timeout with no deadline), or a fixed time.
    /// .NET-only adapter name and exposure: upstream's resolver is a free function, and the port's fixture recorder and Electron keyboard share this one.
    /// </summary>
    internal TimeSpan? ResolvedBudget(EngineStepBudget budget) =>
        budget switch
        {
            EngineStepBudget.HarnessBudget { Name: "action" } => _screen.Engine.ActionTimeout,
            EngineStepBudget.HarnessBudget { Name: "assertion" } => _screen.Engine.AssertionTimeout,
            EngineStepBudget.HarnessBudget { Name: "test" } => _screen.Engine.BudgetDeadline is { } deadline
                ? _screen.Engine.OperationWithin(deadline).Timeout ?? _screen.Engine.ActionTimeout
                : _screen.Engine.ActionTimeout,
            EngineStepBudget.HarnessBudget { Name: "lifecycle" or "navigation" } => _screen.Engine.LifecycleTimeout
                ?? E2EDefaults.TestTimeout,
            // Upstream's stepTimeout: zero is no limit of the step's own, the test's deadline alone.
            EngineStepBudget.FixedBudget fixedBudget => fixedBudget.Timeout != TimeSpan.Zero ? fixedBudget.Timeout
            : _screen.Engine.BudgetDeadline is { } phase
                ? _screen.Engine.OperationWithin(phase).Timeout ?? Time.Unbounded
            : Time.Unbounded,
            _ => null,
        };

    /// <summary>Mints a public locator from a raw expression (a platform selector, say). Upstream's <c>locator</c>.</summary>
    public Locator Locator(LocatorExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return new Locator(_screen, expression);
    }

    /// <summary>
    /// The expression behind a test's locator, to build a new one on (a platform selector scoped inside it, say). Upstream's
    /// <c>expressionOf</c>.
    /// </summary>
    /// <param name="api">The API the locator was given to, which an error names.</param>
    /// <param name="locator">A locator made by this attempt's screen.</param>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: <paramref name="locator"/> belongs to another target's screen or another engine session.</exception>
    public LocatorExpression ExpressionOf(string api, Locator locator)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(locator);
        _screen.OwnLocator(locator, api);
        return locator.Query;
    }
}

/// <summary>
/// An engine session that contributes a fixture, which the harness tells about the attempt when it starts. .NET-only: upstream's engine
/// declares <c>fixtures</c>, factories the harness calls with an <see cref="EngineFixtureContext"/>; the port's session builds its own
/// fixture (<c>Device</c>), so this hands it the context.
/// </summary>
public interface IEngineFixtureHost
{
    void CreateFixtures(EngineFixtureContext context);
}

/// <summary>
/// An engine that contributes fixtures to the contexts opened on it, which <see cref="Launch.LaunchAsync{TFixtures}(IEngine{TFixtures}, LaunchOptions, CancellationToken)"/> reads back as <c>context.Members&lt;TFixtures&gt;()</c>; the launched context itself is a plain <c>Context</c>.
/// Upstream's <c>EngineHandle&lt;Fixtures&gt;</c> (<c>defineEngine&lt;Fixtures&gt;</c>).
/// </summary>
/// <typeparam name="TFixtures">What a session on this engine holds beside <c>Screen</c> and <c>App</c>, such as <c>Device</c> on a mobile engine.</typeparam>
public interface IEngine<out TFixtures> : IEngine
    where TFixtures : class
{
    /// <summary>The fixtures of one session, over the engine's own <paramref name="session"/> and the <paramref name="context"/> the harness built for it (its <see cref="Context.App"/> and <see cref="Context.Screen"/>). Upstream's engine fixtures read the context the same way.</summary>
    TFixtures CreateFixtures(IEngineSession session, Context context);
}

/// <summary>Passed to <see cref="IEngine.StartAsync"/> once per test attempt.</summary>
public sealed class EngineStartOptions
{
    public string? BaseUrl { get; init; }

    /// <summary>The target's name, for the errors an engine raises about its <c>app</c>. Upstream's <c>EngineInitContext.targetName</c>.</summary>
    public string? TargetName { get; init; }

    /// <summary>The <c>launch()</c> host this worker belongs to; hosts name their targets alike, so this keeps them apart. Upstream's <c>EngineInitInfo.hostId</c>.</summary>
    public string? HostId { get; init; }

    /// <summary>
    /// Whether the run asked for a visible surface (<c>--headed</c>). .NET-only place: upstream hands it to <c>init</c> (<see cref="EngineInitInfo.Headed"/>),
    /// which the port does not call per worker, so a session start carries it.
    /// </summary>
    public bool Headed { get; init; }

    /// <summary>
    /// Takes a progress line the engine logs while it starts, as <see cref="EngineInitInfo.Log"/> does. .NET-only place, as <see cref="Headed"/>:
    /// upstream's <c>init</c> takes it.
    /// </summary>
    public Action<string>? Log { get; init; }

    /// <summary>The installed app to launch, as the target declared it (upstream's <c>EngineAppInfo.bundleId</c>). Unset for a target without one.</summary>
    public string? BundleId { get; init; }

    /// <summary>The build to install, as the target declared it, relative to <see cref="ProjectRoot"/> (upstream's <c>EngineAppInfo.appPath</c>).</summary>
    public string? AppPath { get; init; }

    /// <summary>The link base <c>app.open(path)</c> joins a path to on a device, as the target declared it (upstream's <c>app.linkBase</c>). Unset for a target without one.</summary>
    public string? LinkBase { get; init; }

    /// <summary>Arguments every fresh launch passes the app (upstream's <c>EngineAppInfo.launchArguments</c>).</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>
    /// Arguments every fresh launch passes the app, when the target declared them as an object of argument name to value (upstream's
    /// <c>EngineAppInfo.launchArgumentValues</c>); the engine spells them for its launch command.
    /// </summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue>? LaunchArgumentValues { get; init; }

    /// <summary>
    /// The permissions the app holds, by name: the target's <c>app.permissions</c> (upstream's <c>EngineAppInfo.permissions</c>). What each
    /// state means is the engine's. A browser grants each name to every page of the attempt and takes <c>grant</c> only.
    /// </summary>
    public IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; init; }

    /// <summary>
    /// <c>app.permissions: 'all'</c>: grant every permission the engine can grant, in place of <see cref="Permissions"/> (upstream's
    /// <c>EngineAppInfo.allPermissions</c>). Only an engine whose <see cref="IEngine.GrantsAllPermissions"/> is true receives it.
    /// </summary>
    public bool AllPermissions { get; init; }

    /// <summary>
    /// The target's <c>app.basicAuth</c>: the credentials an engine answers a challenge from the app's origin with. The harness hands
    /// them to the start alone, resolved: a <see cref="Secret"/> password is replaced by its plaintext before the engine sees it, and
    /// the password is registered for redaction under its secret's name (a plain password as <c>&lt;target&gt;.basicAuth.password</c>).
    /// <see cref="EngineAppInfo"/> and the declaration <see cref="IEngine.Validate"/> reads never carry it. Upstream's
    /// <c>EngineOpenOptions.basicAuth</c>.
    /// </summary>
    public EngineBasicAuth? BasicAuth { get; init; }

    /// <summary>
    /// The engine-specific settings of the client this attempt starts, as upstream's <c>EngineLaunchOptions.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }

    /// <summary>These start options with another <see cref="BasicAuth"/>: the harness's resolved credentials in place of the declared ones.</summary>
    internal EngineStartOptions WithBasicAuth(EngineBasicAuth? basicAuth) =>
        new()
        {
            BaseUrl = BaseUrl,
            TargetName = TargetName,
            HostId = HostId,
            Headed = Headed,
            Log = Log,
            BundleId = BundleId,
            AppPath = AppPath,
            LinkBase = LinkBase,
            LaunchArguments = LaunchArguments,
            LaunchArgumentValues = LaunchArgumentValues,
            Permissions = Permissions,
            AllPermissions = AllPermissions,
            BasicAuth = basicAuth,
            Overrides = Overrides,
            ActionTimeout = ActionTimeout,
            ProjectRoot = ProjectRoot,
            ResolveSecret = ResolveSecret,
            AttemptId = AttemptId,
            RunId = RunId,
            Env = Env,
            LeasesPerAttempt = LeasesPerAttempt,
            Slots = Slots,
            ReservedResources = ReservedResources,
            ArtifactsDir = ArtifactsDir,
            Screen = Screen,
            Environment = Environment,
            AppLog = AppLog,
            Navigation = Navigation,
            Download = Download,
        };

    public TimeSpan ActionTimeout { get; init; } = E2EDefaults.ActionTimeout;

    /// <summary>Anchors the files the engine options name, such as an init script's <c>Path</c>. Defaults to the working directory.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>
    /// The plaintext of a secret an engine option carries, resolved per attempt. The value is registered for redaction
    /// before it is returned, with the forms <see cref="ResolveSecretOptions.Derived"/> computes from it.
    /// </summary>
    internal Func<Secret, ResolveSecretOptions?, Task<string>>? ResolveSecret { get; init; }

    /// <summary>
    /// The attempt's id, for naming what an engine leases for it at a hosted service. Defaults to a new one per start.
    /// Upstream's <c>EngineAttemptContext.attemptId</c>. <see cref="E2ESession"/> sets it, and the same id is the <see cref="OperationContext.AttemptId"/>
    /// of every call that takes a context.
    /// </summary>
    public string? AttemptId { get; init; }

    /// <summary>The id of the run the attempt belongs to. Upstream's <c>EngineAttemptContext.runId</c>. <see cref="E2ESession"/> sets it; the same id is the <see cref="OperationContext.RunId"/> of every call that takes a context.</summary>
    public string? RunId { get; init; }

    /// <summary>
    /// The run's environment: where a hosted service's provider reads its token from, with what the engine's prepare left in it.
    /// An engine that leases for the one attempt it starts, as <see cref="WebEngineAdapter"/> does, reads it to prepare that run; it defaults
    /// to the process environment.
    /// </summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>.NET-only: the worker is one attempt's own (<see cref="WebResource.LeasesPerAttempt"/>); the run's prepare owns the sweep that recovers a lease its release left open.</summary>
    internal bool LeasesPerAttempt { get; init; }

    /// <summary>.NET-only: the worker slots the run uses for the target, in all (<see cref="WebResource.Slots"/>).</summary>
    internal int Slots { get; init; } = 1;

    /// <summary>.NET-only: resource ids the run's prepare reserved, as upstream's <c>reservedResources</c> of <c>EngineProvisionOptions</c>.</summary>
    internal IReadOnlyList<string> ReservedResources { get; init; } = [];

    /// <summary>
    /// The attempt's artifact directory: where a recording of the attempt is written, under <c>video</c>. Upstream's
    /// <c>EngineAttemptContext.artifactsDir</c>. An engine that records video needs it.
    /// </summary>
    public string? ArtifactsDir { get; init; }

    /// <summary>
    /// Takes the screen an action left, for the attempt's trace. Upstream's <c>EngineAttemptContext.screen</c>. Null when the
    /// attempt keeps no trace, and an engine then takes no screen. An engine may read the screen on the action's path; it never
    /// fails the action for it, and a sink that throws never fails the attempt.
    /// </summary>
    public Action<Observation>? Screen { get; init; }

    /// <summary>
    /// Takes a download the app finished, for the attempt's report. Upstream's <c>{ type: 'download' }</c> engine event. Null when the
    /// attempt keeps no report; an engine then reports none.
    /// </summary>
    public Func<EngineDownload, Task>? Download { get; init; }

    /// <summary>
    /// Takes the facts the engine learns about what the attempt runs on, such as the browser and its user agent, for the attempt's
    /// trace. Upstream's <c>EngineAttemptContext.environment</c>. An engine tells it at most a few times an attempt, and never
    /// fails the attempt for it.
    /// </summary>
    public Action<IReadOnlyDictionary<string, string>>? Environment { get; init; }

    /// <summary>
    /// Takes one line of what the app did on its own, such as console output, an exception nothing caught, or a failed request, for
    /// the attempt's trace. Upstream's <c>EngineAttemptContext.appLog</c>. An engine may report from the moment it starts, before any
    /// step records; the harness redacts and bounds each line, and a sink that throws never fails the attempt.
    /// </summary>
    public Action<AppLogEntry>? AppLog { get; init; }

    /// <summary>
    /// Takes one line saying where the app went on its own, such as <c>navigated to /checkout</c> or <c>the app opened a new tab at /help</c>.
    /// Upstream's <c>EngineAttemptContext.navigation</c>. A navigation the engine started itself is not told: its step says it.
    /// </summary>
    public Action<string>? Navigation { get; init; }

    /// <summary>
    /// Takes one completed phase in milliseconds, named with a fixed <c>mobile.*</c>-style label, when the run is debugging
    /// (<c>E2E_DEBUG</c>, the port's <c>--debug</c>). Null otherwise. Upstream's <c>EngineOpenOptions.onTiming</c>. Keep arguments and
    /// app content out of phase names.
    /// </summary>
    public Action<string, double>? OnTiming { get; init; }

    /// <summary>
    /// Takes what the handle reports as it runs (<c>notice</c>, <c>error</c>, and the app's events), as <see cref="EngineOpenOptions.OnEvent"/>
    /// does. .NET-only, temporary: an in-tree engine reports beside its other sinks until it moves onto <see cref="EngineSessionHandle"/>, which
    /// opens with <see cref="EngineOpenOptions.OnEvent"/> alone. A sink that throws never fails the attempt.
    /// </summary>
    public Action<EngineEvent>? OnEvent { get; init; }
}

/// <summary>What an engine asks of <see cref="EngineStartOptions.ResolveSecret"/> beside the value. Upstream's <c>ResolveSecretOptions</c>.</summary>
public sealed record ResolveSecretOptions
{
    /// <summary>The forms of the plaintext the engine hands to the app in its place, which are redacted wherever the value is.</summary>
    public Func<string, IReadOnlyList<string>>? Derived { get; init; }

    /// <summary>
    /// The asynchronous form of <see cref="Derived"/>, for an engine that derives a credential by waiting on something, such as a
    /// device. Upstream's <c>derived</c> may return a promise; C# keeps the synchronous callback and adds this one. When both are
    /// set, the forms of both are redacted.
    /// </summary>
    public Func<string, Task<IReadOnlyList<string>>>? DerivedAsync { get; init; }
}

/// <summary>
/// The body of one target. Core knows this contract and never an engine's internals.
/// <see cref="Version"/> is the engine version. It is not part of the replay cache key:
/// a recording re-finds its nodes at replay.
/// </summary>
public interface IEngine
{
    /// <summary>
    /// The engine's name, which the report records in <c>run.targets[].engine</c> and the trace cache keys on (upstream's <c>engine.name</c>).
    /// Defaults to <see cref="Platform"/>, so an engine that does not name itself keeps compiling and keeps its cache key.
    /// </summary>
    string Name => Platform;

    string Platform { get; }

    string Version { get; }

    /// <summary>
    /// Effective non-secret settings that distinguish replays, including factory defaults: a plain object of the values that change what the
    /// agent sees, or null for the default settings (upstream's <c>replayProfile</c>). It only affects agent replay. An engine that does not
    /// implement it keys recordings on the launch's own <paramref name="overrides"/>.
    /// </summary>
    JsonObject? ReplayProfile(object? overrides = null) => Sessions.OverridesProfile(overrides);

    /// <summary>
    /// The locator action kinds every session of this engine declares (<see cref="IEngineSession.ActionKinds"/>), known before a session starts, so an
    /// <see cref="EngineHandle"/> built over the engine (<see cref="EngineHandleAdapter"/>) can declare them up front as upstream's <c>actions</c> does.
    /// .NET-only and transitional, removed with <see cref="IEngine"/> (#2341). The default declares every kind.
    /// </summary>
    IReadOnlyCollection<string> ActionKinds => EngineActionKinds.Locator;

    /// <summary>
    /// The pointer action kinds every session of this engine declares (<see cref="IEngineSession.PointerActionKinds"/>), known before a session starts, so an
    /// <see cref="EngineHandle"/> built over the engine can declare <c>performAt</c> and <c>pointerActions</c> up front as upstream does. .NET-only and
    /// transitional, removed with <see cref="IEngine"/> (#2341). The default declares none.
    /// </summary>
    IReadOnlyCollection<string> PointerActionKinds => [];

    /// <summary>
    /// Whether every session of this engine hides an on-screen keyboard (<see cref="IEngineSession.CanDismissKeyboard"/>), known before a session starts,
    /// so a handle can define <c>keyboard.dismiss</c> up front. .NET-only and transitional, removed with <see cref="IEngine"/> (#2341). The default is false.
    /// </summary>
    bool CanDismissKeyboard => false;

    /// <summary>
    /// Whether every session of this engine lists, activates, and closes its screens (<see cref="IEngineSession.ScreensAsync"/>), known before a
    /// session starts, so a handle can declare <see cref="EngineSpec.Screens"/> up front. .NET-only and transitional, removed with
    /// <see cref="IEngine"/> (#2341). The default is false. A desktop engine opens no screen of its own: only the app opens a window.
    /// </summary>
    bool AddressesScreens => false;

    /// <summary>
    /// What this engine adds to each screen of a session (<see cref="EngineMembersSpec.Screen"/>): given the session and the context of the screen, the
    /// object a test reads as <c>screen.Members&lt;T&gt;()</c>. .NET-only and transitional, removed with <see cref="IEngine"/> (#2341). The default
    /// adds none.
    /// </summary>
    Func<IEngineSession, EngineFixtureContext, object>? ScreenMembers => null;

    /// <summary>
    /// What this engine adds to the <c>context</c> (<see cref="EngineMembersSpec.Context"/>): given the session and the context, the object a test reads as
    /// <c>context.Members&lt;T&gt;()</c>. .NET-only and transitional, removed with <see cref="IEngine"/> (#2341). The default adds none.
    /// </summary>
    Func<IEngineSession, EngineFixtureContext, object>? ContextMembers => null;

    /// <summary>
    /// Builds the <c>context</c> a test reads (<see cref="EngineMembersSpec.ContextFactory"/>), for an engine whose context has a type of its own, such
    /// as a mobile engine's <c>MobileContext</c>. .NET-only and transitional, removed with <see cref="IEngine"/> (#2341). The default builds the core context.
    /// </summary>
    Func<ContextInit, Context>? ContextFactory => null;

    /// <summary>
    /// What this engine adds over an attempt (<see cref="EngineSpec.Extend"/>), given the started session as well because the in-tree adapter knows it only
    /// once the attempt starts. .NET-only and transitional, removed with <see cref="IEngine"/> (#2341). The default adds none.
    /// </summary>
    Func<IEngineSession, EngineStepFactory, Screen, EngineExtension>? Extend => null;

    /// <summary>
    /// Launches or foregrounds the app for <c>App.OpenAsync(options)</c> (<see cref="EngineSessionSpec.OpenApp"/>), given the started session as
    /// the in-tree adapter knows it only then. .NET-only and transitional, removed with <see cref="IEngine"/> (#2341). The default adds none.
    /// </summary>
    Func<IEngineSession, object?, OperationContext, Task>? OpenApp => null;

    /// <summary>
    /// The name of the fixture this engine's sessions contribute (<c>browser</c> on a web engine, <c>device</c> on a mobile one), known before a session
    /// starts, so a handle can declare its factory up front as upstream's <c>fixtures</c> does (<c>run/fixtures.ts</c>). .NET-only and transitional,
    /// removed with <see cref="IEngine"/> (#2341). Null contributes none.
    /// </summary>
    string? FixtureName => null;

    EngineCapabilities Capabilities { get; }

    /// <summary>Whether <see cref="IEngineSession.OpenScreenAsync(OperationContext, CancellationToken)"/> opens a blank screen; false where only the app opens screens. Upstream's <c>screens.open</c> being defined.</summary>
    bool OpensScreens => false;

    /// <summary>
    /// Every secret the engine's options hold (a <c>Secrets.Get</c> handle that went into an engine option), so the
    /// config can check each against <c>secrets</c>. Upstream's <c>EngineHandle.secrets</c>. The default holds none, so an engine without a secret option keeps compiling.
    /// </summary>
    IReadOnlyList<Secret> Secrets => [];

    Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken);

    /// <summary>
    /// Names the app under test when the target or <c>launch()</c> sets no <c>appIdentity</c>: a stable, non-empty name without credentials,
    /// a query, or a fragment, such as a bundle id, a URL's origin and path, or <c>service:&lt;name&gt;</c>. Replay recordings, saved sessions,
    /// and storage key on it, and the report shows it. Return the same value in every process and checkout, and a constant for an engine that
    /// drives no app. Upstream's <c>appIdentity({ projectRoot })</c>; the port's engines do not own their app settings yet, so they are handed
    /// the declaration.
    /// </summary>
    /// <param name="app">The app the target declares, as <see cref="Validate"/> reads it.</param>
    /// <param name="projectRoot">The directory relative paths in the config resolve against.</param>
    string AppIdentity(EngineAppDeclaration app, string projectRoot);

    /// <summary>
    /// Checks the app a target declares against what this engine can drive, at config load, synchronously: throw <c>INVALID_CONFIG</c>
    /// for a field the platform needs and the target left out (a URL, a bundle id) or one it cannot drive; the harness prefixes the
    /// target's name. Core checks <c>url</c>, <c>basicAuth</c>, <c>appIdentity</c>, and <c>environment</c> and passes every other field through
    /// as written (<c>linkBase</c> among them), so this is the only check they get. <c>basicAuth.password</c> arrives as a placeholder: the
    /// password itself reaches the engine's start. Upstream's optional <c>validate</c>; the default checks nothing.
    /// </summary>
    void Validate(EngineAppDeclaration app, EngineValidateOptions options) { }

    /// <summary>
    /// The engine grants <c>app.permissions: 'all'</c>, which reaches it as <see cref="EngineStartOptions.AllPermissions"/>. Without it the harness
    /// refuses <c>'all'</c> at config load, so an engine that predates the value never receives it. Upstream's <c>EngineHandle.grantsAllPermissions</c>.
    /// </summary>
    bool GrantsAllPermissions => false;
}

/// <summary>One attempt's session with the app. Disposed at the end of the attempt, after <c>afterEach</c>.</summary>
public interface IEngineSession : IAsyncDisposable
{
    /// <summary>Location of the current screen: its path, query and fragment, without the origin.</summary>
    string Route { get; }

    Task OpenAsync(string url, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="OpenAsync(string, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>session.open</c>. The default drops the context, as <see cref="PerformAsync(SemanticNode, LocatorAction, OperationContext, CancellationToken)"/> does (.NET-only: it keeps the engines that ignore it compiling).
    /// </summary>
    Task OpenAsync(string url, OperationContext context, CancellationToken cancellationToken) =>
        OpenAsync(url, cancellationToken);

    /// <summary>
    /// <see cref="OpenAsync(string, OperationContext, CancellationToken)"/> waiting for <paramref name="waitUntil"/> (<see cref="WebNavigateOptions.WaitUntil"/>).
    /// .NET-only seam for upstream's <c>navigate</c> options: the default drops it, as an engine with no load events does.
    /// </summary>
    Task OpenAsync(
        string url,
        OperationContext context,
        GotoWaitUntil? waitUntil,
        CancellationToken cancellationToken
    ) => OpenAsync(url, context, cancellationToken);

    /// <summary>
    /// Opens a link in the app under test, as a deep link or a universal link would: <c>Screen.NavigateAsync(path)</c> on a target that declares
    /// <c>app.linkBase</c> lands here with the link joined and its scheme checked. Engines that declare <see cref="EngineCapabilities.OpenLink"/>
    /// implement it. Upstream's <c>session.openLink</c>.
    /// </summary>
    Task OpenLinkAsync(string url, OperationContext context, CancellationToken cancellationToken) =>
        Unsupported("app links");

    Task<Observation> ObserveAsync(CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="ObserveAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>observe(operation)</c>. The default drops the context (.NET-only).
    /// </summary>
    Task<Observation> ObserveAsync(OperationContext context, CancellationToken cancellationToken) =>
        ObserveAsync(cancellationToken);

    /// <summary>
    /// <see cref="ObserveAsync(CancellationToken)"/> within <paramref name="timeout"/>, the operation budget left for the read: upstream's
    /// <c>observe(operation)</c>, whose <c>operation.timeoutMs</c> bounds every device command of the observation. An engine that bounds
    /// its reads overrides it and ends the read at the budget with <c>OPERATION_TIMEOUT</c>; the default drops the budget and observes
    /// as <see cref="ObserveAsync(CancellationToken)"/> does (.NET-only: it keeps the engines that bound nothing compiling).
    /// </summary>
    Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        ObserveAsync(cancellationToken);

    /// <summary>
    /// <see cref="ObserveAsync(TimeSpan, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>observe(operation)</c> with its <c>operation.timeoutMs</c>. The default drops the context (.NET-only).
    /// </summary>
    Task<Observation> ObserveAsync(TimeSpan timeout, OperationContext context, CancellationToken cancellationToken) =>
        ObserveAsync(timeout, cancellationToken);

    /// <summary>
    /// <see cref="ObserveAsync(TimeSpan, CancellationToken)"/> with <paramref name="options"/>: upstream's
    /// <c>observe(operation, { pixels, comparable })</c>. With <see cref="ObserveOptions.Pixels"/> the observation carries the screen's
    /// <see cref="Observation.Pixels"/>, taken under the same budget as the tree. An engine that takes none returns the tree alone, and the
    /// default does (.NET-only: it keeps the engines that capture no pixels compiling).
    /// </summary>
    Task<Observation> ObserveAsync(ObserveOptions? options, TimeSpan timeout, CancellationToken cancellationToken) =>
        ObserveAsync(timeout, cancellationToken);

    /// <summary>
    /// <see cref="ObserveAsync(ObserveOptions?, TimeSpan, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>observe(operation, { pixels, comparable })</c>. The default drops the context (.NET-only).
    /// </summary>
    Task<Observation> ObserveAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => ObserveAsync(options, timeout, cancellationToken);

    Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="PerformAsync(SemanticNode, LocatorAction, CancellationToken)"/> with <paramref name="context"/>, who acts: upstream's
    /// <c>perform(ref, action, operation)</c>. An engine that acts differently for a test's step than for the agent (a device that settles
    /// only for the agent) overrides it. The default drops the context (.NET-only: it keeps the engines that ignore it compiling, as upstream's
    /// web and document engines do).
    /// </summary>
    Task PerformAsync(
        SemanticNode node,
        LocatorAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => PerformAsync(node, action, cancellationToken);

    /// <summary>
    /// The locator action kinds the engine declared for <see cref="PerformAsync(SemanticNode, LocatorAction, CancellationToken)"/>, by upstream's names (<see cref="EngineActionKinds.Locator"/>).
    /// The harness refuses any other kind with <c>UNSUPPORTED_CAPABILITY</c> before it resolves the node. Upstream's <c>actions</c>. The
    /// default declares every kind, so an engine that does not narrow it keeps compiling.
    /// </summary>
    IReadOnlyCollection<string> ActionKinds => EngineActionKinds.Locator;

    /// <summary>
    /// The pointer action kinds the engine declared for <see cref="PerformAtAsync(Point, PointerAction, CancellationToken)"/> (<see cref="EngineActionKinds.Pointer"/>), empty for an
    /// engine with no pointer. Upstream's <c>pointerActions</c>.
    /// </summary>
    IReadOnlyCollection<string> PointerActionKinds => [];

    /// <summary>
    /// Carries out one pointer action at a viewport point, with no node behind it. Engines that declare pointer actions implement it.
    /// Upstream's <c>performAt</c>.
    /// </summary>
    Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken) =>
        Unsupported("the pointer actions");

    /// <summary>
    /// <see cref="PerformAtAsync(Point, PointerAction, CancellationToken)"/> with <paramref name="context"/>: upstream's
    /// <c>performAt(point, action, operation)</c>. The default drops the context, as <see cref="PerformAsync(SemanticNode, LocatorAction, OperationContext, CancellationToken)"/> does.
    /// </summary>
    Task PerformAtAsync(
        Point point,
        PointerAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => PerformAtAsync(point, action, cancellationToken);

    /// <summary>
    /// Whether this engine implements <see cref="ViewportIntersectionAsync"/>, so <c>ToBeInViewportAsync</c> can refuse before it waits for a
    /// match. Upstream's <c>measuresViewport</c> (<c>engine/surface.ts</c>).
    /// </summary>
    bool MeasuresViewport => false;

    /// <summary>
    /// Measures how much of a node this engine minted is inside the viewport, for <c>ToBeInViewportAsync</c>, without scrolling or changing app
    /// state. Throw <c>NODE_STALE</c> if the node no longer binds, and <c>UNSUPPORTED_CAPABILITY</c> for a node whose geometry the platform does
    /// not report. Engines that declare <see cref="EngineCapabilities.ViewportIntersection"/> implement it; the default refuses with
    /// <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>viewportIntersection(ref, operation)</c>.
    /// </summary>
    Task<ViewportIntersection> ViewportIntersectionAsync(
        SemanticNode node,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Task.FromException<ViewportIntersection>(
            new EngineException("UNSUPPORTED_CAPABILITY", "viewport intersection is not supported by this engine.")
        );

    /// <summary>Sends a key to whatever holds focus. The harness has already validated the key.</summary>
    Task PressAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="PressAsync(string, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>keyboard.press(key, operation)</c>. The default drops the context (.NET-only).
    /// </summary>
    Task PressAsync(string key, OperationContext context, CancellationToken cancellationToken) =>
        PressAsync(key, cancellationToken);

    /// <summary>
    /// Types <paramref name="text"/> into whatever holds focus, with no node resolved: how a field the tree does not list (drawn on a
    /// canvas, flattened out of a platform's tree) gets its text after a tap gave it focus. With <paramref name="replace"/> the field's
    /// value is cleared first, select all and delete. An engine that finds nothing that accepts the keys focused (with <paramref name="replace"/>, no editable field) refuses with
    /// <c>NOT_ACTIONABLE</c>. Engines that declare <see cref="EngineCapabilities.Keyboard"/> implement it; the default refuses with
    /// <c>UNSUPPORTED_CAPABILITY</c> (.NET-only: it keeps an engine written before the member compiling). Upstream's <c>keyboard.type</c>,
    /// with <see cref="PressAsync(string, CancellationToken)"/> its <c>keyboard.press</c>.
    /// </summary>
    Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken) => Unsupported("keyboard input");

    /// <summary>
    /// <see cref="TypeTextAsync(string, bool, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>keyboard.type</c>. The default drops the context (.NET-only).
    /// </summary>
    Task TypeTextAsync(string text, bool replace, OperationContext context, CancellationToken cancellationToken) =>
        TypeTextAsync(text, replace, cancellationToken);

    /// <summary>
    /// Whether the engine hides an on-screen keyboard (<see cref="DismissKeyboardAsync(CancellationToken)"/>). The harness lists <c>dismissKeyboard</c> in the
    /// target's verbs only for an engine that says true. .NET-only: upstream's <c>keyboard.dismiss</c> is an optional hook, and a hook that is
    /// defined is what lists the verb; C# has no optional member to test, so this declares it. The default is false, so an engine written
    /// before the member keeps compiling.
    /// </summary>
    bool CanDismissKeyboard => false;

    /// <summary>
    /// Hides an on-screen keyboard, so a control it covered can be reached. Platforms without one leave <see cref="CanDismissKeyboard"/>
    /// false. The default refuses with <c>UNSUPPORTED_CAPABILITY</c> (.NET-only: it keeps an engine written before the member compiling).
    /// Upstream's <c>keyboard.dismiss</c>.
    /// </summary>
    Task DismissKeyboardAsync(CancellationToken cancellationToken) => Unsupported("keyboard dismissal");

    /// <summary>
    /// <see cref="DismissKeyboardAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>keyboard.dismiss</c>. The default drops the context (.NET-only).
    /// </summary>
    Task DismissKeyboardAsync(OperationContext context, CancellationToken cancellationToken) =>
        DismissKeyboardAsync(cancellationToken);

    /// <summary>
    /// The open screens of the session, the first one at the front (<see cref="EngineScreensSpec.List"/>). Only an engine whose
    /// <see cref="IEngine.AddressesScreens"/> is true implements it; the default refuses with <c>UNSUPPORTED_CAPABILITY</c> (.NET-only).
    /// </summary>
    Task<IReadOnlyList<EngineScreen>> ScreensAsync(OperationContext context, CancellationToken cancellationToken) =>
        Unsupported<IReadOnlyList<EngineScreen>>("screens");

    /// <summary>Makes a screen the active one (<see cref="EngineScreensSpec.Activate"/>); see <see cref="ScreensAsync"/>.</summary>
    Task ActivateScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
        Unsupported("screens");

    /// <summary>Closes a screen (<see cref="EngineScreensSpec.Close"/>); see <see cref="ScreensAsync"/>.</summary>
    Task CloseScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
        Unsupported("screens");

    /// <summary>
    /// Resolves a locator against the screen as it is now and returns every match in document order. Polling and strictness stay with
    /// the harness. A screen the engine cannot read yet matches nothing, so the harness keeps polling. <paramref name="timeout"/> is the
    /// budget left for the resolve, which an engine uses to tell a screen that is still arriving from one that never rendered. A
    /// waiting call's last locate can get more than its deadline leaves: as long as the slowest one it has seen, within the test timeout.
    /// An engine ends the resolve at this budget, with <c>OPERATION_TIMEOUT</c>, and does not let a hung device hold it longer. A
    /// <c>union</c> expression matches either branch in document order, without duplicate nodes. Engines that declare
    /// <see cref="EngineCapabilities.Location"/> implement it. Upstream's <c>locate</c>.
    /// </summary>
    Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) =>
        Task.FromException<IReadOnlyList<SemanticNode>>(
            new EngineException("UNSUPPORTED_CAPABILITY", "locators (screen) is not supported by this engine.")
        );

    /// <summary>
    /// <see cref="LocateAsync(LocatorExpression, TimeSpan, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>locate(expression, operation)</c>. The default drops the context (.NET-only).
    /// </summary>
    Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => LocateAsync(expression, timeout, cancellationToken);

    /// <summary>
    /// Scrolls the viewport, or the scroll container under it: upstream's <c>session.swipe(action, operation)</c>, whose action is the
    /// distance and duration of the gesture. Engines that declare <see cref="EngineCapabilities.Scroll"/> implement it.
    /// </summary>
    Task SwipeAsync(LocatorAction.Swipe swipe, CancellationToken cancellationToken) => Unsupported("scroll");

    /// <summary>
    /// <see cref="SwipeAsync(LocatorAction.Swipe, CancellationToken)"/> with <paramref name="context"/>: upstream swipes the screen root
    /// through <c>perform(root, swipe, operation)</c>. The default drops the context, as <see cref="PerformAsync(SemanticNode, LocatorAction, OperationContext, CancellationToken)"/> does.
    /// </summary>
    Task SwipeAsync(LocatorAction.Swipe swipe, OperationContext context, CancellationToken cancellationToken) =>
        SwipeAsync(swipe, cancellationToken);

    /// <summary>
    /// <see cref="LocatorAction.ScrollTo"/> on the screen: upstream performs it on the observation root (<c>perform(rootRef, scrollTo, operation)</c>),
    /// which this interface has no node for, as for <see cref="SwipeAsync(LocatorAction.Swipe, OperationContext, CancellationToken)"/>. An engine
    /// that lists <c>scrollTo</c> in <see cref="ActionKinds"/> overrides it. The default refuses it, as an engine that does not declare the action does.
    /// </summary>
    Task ScrollToAsync(ScrollEdge edge, OperationContext context, CancellationToken cancellationToken) =>
        Unsupported("scrollTo");

    /// <summary>
    /// Goes back one entry in the session history. With no earlier entry the web and Electron engines fail with <c>NOT_ACTIONABLE</c>.
    /// Engines that declare <see cref="EngineCapabilities.History"/> implement it.
    /// </summary>
    Task BackAsync(CancellationToken cancellationToken) => Unsupported("screen.back");

    /// <summary>
    /// <see cref="BackAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>back(operation)</c>. The default drops the
    /// context, as <see cref="PerformAsync(SemanticNode, LocatorAction, OperationContext, CancellationToken)"/> does.
    /// </summary>
    Task BackAsync(OperationContext context, CancellationToken cancellationToken) => BackAsync(cancellationToken);

    /// <summary>
    /// Sets the viewport to <paramref name="size"/> in CSS pixels, for this page and every page the attempt opens after it. Engines that declare
    /// <see cref="EngineCapabilities.Resize"/> implement it. Upstream's <c>session.resize</c>.
    /// </summary>
    Task ResizeAsync(TraceViewport size, OperationContext context, CancellationToken cancellationToken) =>
        Unsupported("viewport resizing");

    /// <summary>
    /// Shows the open tab at <paramref name="index"/>, zero-based in the order the tabs opened, as <see cref="Observation.Tabs"/> counts them:
    /// every observation and action after it reads and acts on that tab. An index with no open tab is an <c>ACTION_FAILED</c> the model
    /// reads. Engines that declare <see cref="EngineCapabilities.SwitchTab"/> implement it. Upstream's <c>session.switchTab</c>.
    /// </summary>
    Task SwitchTabAsync(int index, OperationContext context, CancellationToken cancellationToken) =>
        Unsupported("tab switching");

    /// <summary>
    /// Closes the open tab at <paramref name="index"/>, counted as <see cref="SwitchTabAsync(int, OperationContext, CancellationToken)"/> counts
    /// them. When it was the tab shown, the engine shows another, such as the tab that opened it. An index with no open tab, or the last open
    /// tab, is an <c>ACTION_FAILED</c> the model reads. Engines that declare <see cref="EngineCapabilities.CloseTab"/> implement it.
    /// Upstream's <c>session.closeTab</c>.
    /// </summary>
    Task CloseTabAsync(int index, OperationContext context, CancellationToken cancellationToken) =>
        Unsupported("tab closing");

    /// <summary>Opens a blank screen, which becomes neither active nor first. Upstream's <c>screens.open</c>.</summary>
    Task<EngineScreen> OpenScreenAsync(OperationContext context, CancellationToken cancellationToken) =>
        Task.FromException<EngineScreen>(
            new EngineException("UNSUPPORTED_CAPABILITY", "screens is not supported by this engine.")
        );

    /// <summary>Closes the current document and opens a blank one, keeping cookies and storage.</summary>
    Task RestartAsync(CancellationToken cancellationToken) => Unsupported("app.restart");

    /// <summary>
    /// <see cref="RestartAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>session.restart</c>. The default drops the context (.NET-only).
    /// </summary>
    Task RestartAsync(OperationContext context, CancellationToken cancellationToken) => RestartAsync(cancellationToken);

    /// <summary>Closes every tab and keeps the context, its storage, routes, and scripts: the next navigation opens a fresh first tab. Upstream's <c>closeApp</c>.</summary>
    Task CloseAppAsync(CancellationToken cancellationToken) => Unsupported("app.close");

    /// <summary>
    /// <see cref="CloseAppAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>session.close</c>. The default drops the context (.NET-only).
    /// </summary>
    Task CloseAppAsync(OperationContext context, CancellationToken cancellationToken) =>
        CloseAppAsync(cancellationToken);

    /// <summary>Discards cookies, storage, and history and leaves the app closed: the test opens it again with <c>App.OpenAsync()</c>.</summary>
    Task ClearStateAsync(CancellationToken cancellationToken) => Unsupported("context.storage.clear");

    /// <summary>
    /// <see cref="ClearStateAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>session.reset</c>. The default drops the context (.NET-only).
    /// </summary>
    Task ClearStateAsync(OperationContext context, CancellationToken cancellationToken) =>
        ClearStateAsync(cancellationToken);

    /// <summary>
    /// Captures the viewport as a PNG for <c>toHaveScreenshot</c>, with animations stopped, the text caret hidden,
    /// and every secure field covered before the image leaves the engine. Engines that declare
    /// <see cref="EngineCapabilities.Screenshot"/> implement it.
    /// </summary>
    Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken) =>
        Task.FromException<EngineScreenshot>(
            new EngineException("UNSUPPORTED_CAPABILITY", "toHaveScreenshot is not supported by this engine.")
        );

    /// <summary>
    /// <see cref="ScreenshotAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>artifacts.screenshot</c>. The default drops the context (.NET-only).
    /// </summary>
    Task<EngineScreenshot> ScreenshotAsync(OperationContext context, CancellationToken cancellationToken) =>
        ScreenshotAsync(cancellationToken);

    /// <summary>
    /// <see cref="ScreenshotAsync(CancellationToken)"/> within <paramref name="timeout"/>, the operation budget left for the capture
    /// (upstream's <c>operation.timeoutMs</c>). An engine that bounds its reads overrides it and ends the capture at the budget with
    /// <c>OPERATION_TIMEOUT</c>; the default passes it on as the call's timeout (.NET-only, as <see cref="ObserveAsync(TimeSpan, CancellationToken)"/>).
    /// </summary>
    Task<EngineScreenshot> ScreenshotAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        ScreenshotAsync(OperationContext.Test with { Timeout = timeout }, cancellationToken);

    /// <summary>
    /// <see cref="ScreenshotAsync(TimeSpan, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>artifacts.screenshot</c> with its <c>operation.timeoutMs</c>. The default passes the timeout on as the context's timeout (.NET-only).
    /// </summary>
    Task<EngineScreenshot> ScreenshotAsync(
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => ScreenshotAsync(context with { Timeout = timeout }, cancellationToken);

    /// <summary>
    /// Captures a redacted screenshot into the attempt's artifact directory and returns its artifact-relative path, <c>screenshots/NNN-label.png</c>.
    /// Every secure field is covered before the file is written. Upstream's <c>session.artifacts.screenshot</c>; an engine that keeps none
    /// fails with <c>UNSUPPORTED_CAPABILITY</c>, as upstream's guard does.
    /// </summary>
    Task<string> ScreenshotArtifactAsync(string? label, CancellationToken cancellationToken) =>
        Task.FromException<string>(
            new EngineException("UNSUPPORTED_CAPABILITY", "screenshots is not supported by this engine.")
        );

    /// <summary>
    /// <see cref="ScreenshotArtifactAsync(string?, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>artifacts.screenshot</c>. The default drops the context (.NET-only).
    /// </summary>
    Task<string> ScreenshotArtifactAsync(
        string? label,
        OperationContext context,
        CancellationToken cancellationToken
    ) => ScreenshotArtifactAsync(label, cancellationToken);

    /// <summary>
    /// <see cref="ScreenshotArtifactAsync(string?, CancellationToken)"/> within <paramref name="timeout"/>, the operation budget its snapshot
    /// and capture share (upstream's <c>artifacts.screenshot</c>). The default passes it on as the call's timeout (.NET-only, as
    /// <see cref="ObserveAsync(TimeSpan, CancellationToken)"/>).
    /// </summary>
    Task<string> ScreenshotArtifactAsync(string? label, TimeSpan timeout, CancellationToken cancellationToken) =>
        ScreenshotArtifactAsync(label, OperationContext.Test with { Timeout = timeout }, cancellationToken);

    /// <summary>
    /// <see cref="ScreenshotArtifactAsync(string?, TimeSpan, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>artifacts.screenshot</c>. The default passes the timeout on as the context's timeout (.NET-only).
    /// </summary>
    Task<string> ScreenshotArtifactAsync(
        string? label,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => ScreenshotArtifactAsync(label, context with { Timeout = timeout }, cancellationToken);

    /// <summary>
    /// <see cref="ScreenshotArtifactAsync(string?, OperationContext, CancellationToken)"/> of the whole page, cut to the clip when there is one:
    /// upstream's <c>artifacts.screenshot</c> with <c>options</c>. An engine that cannot capture <see cref="EngineScreenshotOptions.FullPage"/> throws
    /// <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task<string> ScreenshotArtifactAsync(
        string? label,
        EngineScreenshotOptions options,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Task.FromException<string>(
            new EngineException("UNSUPPORTED_CAPABILITY", "full-page screenshots are not supported by this engine.")
        );

    /// <summary>
    /// The redacted screenshot as a PNG <see cref="Blob"/>, for the session to number, name, and write: upstream's <c>artifacts.screenshot(options, call)</c>.
    /// .NET-only member beside the path-returning overloads; null (the default) says the engine has only those, and the handle adapter reads the file
    /// they write instead.
    /// </summary>
    Task<Blob?> ScreenshotBlobAsync(
        EngineScreenshotOptions? options,
        OperationContext context,
        CancellationToken cancellationToken
    ) => Task.FromResult<Blob?>(null);

    /// <summary>
    /// Starts recording the surface. Engines that declare <see cref="EngineCapabilities.Video"/> implement it. An attempt may
    /// start and stop more than once, never overlapping: the runner calls it for the attempt's video and for each
    /// <c>Screen.StartRecordingAsync()</c>, and moves the files a stop returns before the next start. A surface with nothing
    /// to show yet, such as one with no page open, may defer the capture until it does. Upstream's <c>startVideo</c>.
    /// </summary>
    Task StartVideoAsync(CancellationToken cancellationToken) => Unsupported("video recording");

    /// <summary>
    /// <see cref="StartVideoAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>artifacts.startVideo</c>. The default drops the context (.NET-only).
    /// </summary>
    Task StartVideoAsync(OperationContext context, CancellationToken cancellationToken) =>
        StartVideoAsync(cancellationToken);

    /// <summary>
    /// Stops the recording and returns the segments written, in order: files in the attempt's <c>video</c> directory, or
    /// links to recordings a hosted service keeps. Engines that declare <see cref="EngineCapabilities.Video"/> implement
    /// it. Upstream's <c>stopVideo</c>.
    /// </summary>
    Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken) =>
        Task.FromException<IReadOnlyList<VideoSegment>>(
            new EngineException("UNSUPPORTED_CAPABILITY", "video recording is not supported by this engine.")
        );

    /// <summary>
    /// <see cref="StopVideoAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>artifacts.stopVideo</c>. The default drops the context (.NET-only).
    /// </summary>
    Task<IReadOnlyList<VideoSegment>> StopVideoAsync(OperationContext context, CancellationToken cancellationToken) =>
        StopVideoAsync(cancellationToken);

    /// <summary>
    /// Captures the app's state (cookies and storage) as a payload another session can restore: upstream's optional <c>captureState</c>
    /// over an <see cref="EngineStorageData"/> (the port's Blob equivalent is a <see cref="byte"/> array). A session that keeps none
    /// fails with <c>UNSUPPORTED_CAPABILITY</c>, as upstream's <c>session.save()</c> does.
    /// </summary>
    Task<EngineStorageData> CaptureStateAsync(CancellationToken cancellationToken) =>
        Task.FromException<EngineStorageData>(
            new EngineException("UNSUPPORTED_CAPABILITY", "capturing a state is not supported by this engine.")
        );

    /// <summary>
    /// <see cref="CaptureStateAsync(CancellationToken)"/> with <paramref name="context"/>: upstream's <c>state.capture</c>. The default drops the context (.NET-only).
    /// </summary>
    Task<EngineStorageData> CaptureStateAsync(OperationContext context, CancellationToken cancellationToken) =>
        CaptureStateAsync(cancellationToken);

    /// <summary>Replaces the app's current state with one <see cref="CaptureStateAsync(CancellationToken)"/> captured. Upstream's optional <c>restoreState</c>.</summary>
    Task RestoreStateAsync(EngineStorageData state, CancellationToken cancellationToken) =>
        Unsupported("restoring a state");

    /// <summary>
    /// <see cref="RestoreStateAsync(EngineStorageData, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>state.restore</c>. The default drops the context (.NET-only).
    /// </summary>
    Task RestoreStateAsync(EngineStorageData state, OperationContext context, CancellationToken cancellationToken) =>
        RestoreStateAsync(state, cancellationToken);

    /// <summary>
    /// After the body has settled, and again after teardown, before the verdict, within the cleanup budget: wait for the callbacks the
    /// session ran for the test (a request interceptor, a native dialog handler) that are still running. Report what one fails with as an
    /// <see cref="EngineEvent.Failure"/> through <see cref="EngineStartOptions.OnEvent"/> as it happens, which core holds for the next step
    /// or the settle; a failure thrown from here still fails the attempt, after a reported one. MUST report each failure once. Upstream's <c>settleAttempt</c>, whose <c>EngineCleanupContext</c> is the timeout and the token.
    /// </summary>
    Task SettleAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// <see cref="SettleAttemptAsync(TimeSpan, CancellationToken)"/> with <paramref name="context"/>: upstream's <c>settle(operation)</c>, whose <c>operation.timeoutMs</c> is the cleanup budget. The default drops the context (.NET-only).
    /// </summary>
    Task SettleAttemptAsync(TimeSpan timeout, OperationContext context, CancellationToken cancellationToken) =>
        SettleAttemptAsync(timeout, cancellationToken);

    private static Task<T> Unsupported<T>(string operation) =>
        Task.FromException<T>(
            new EngineException("UNSUPPORTED_CAPABILITY", operation + " is not supported by this engine.")
        );

    private static Task Unsupported(string operation) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", operation + " is not supported by this engine.")
        );
}

/// <summary>A captured viewport: PNG bytes, and how many image pixels one viewport (CSS) pixel takes.</summary>
/// <param name="Png">The image, with every secure field covered.</param>
/// <param name="Scale">Image pixels per viewport (CSS) pixel.</param>
/// <param name="MaskedRegionCount">How many regions the engine covered, so a caller can prove the image is at least as redacted as the tree. Null when the engine cannot say.</param>
/// <param name="Scroll">
/// How far the page is scrolled, in CSS pixels, on a capture of the whole page (<see cref="ObserveOptions.FullPage"/>): where the viewport's
/// top-left corner, and so every node rect, sits in the image. Null means the image starts at the viewport's corner.
/// </param>
public sealed record EngineScreenshot(byte[] Png, double Scale, int? MaskedRegionCount = null, Point? Scroll = null);

/// <summary>
/// What <c>ScreenshotArtifactAsync</c> captures when it is not the viewport. Upstream's <c>EngineScreenshotOptions</c>.
/// </summary>
/// <param name="FullPage">The whole scrollable page, every secure field on it masked. An engine that cannot capture it throws <c>UNSUPPORTED_CAPABILITY</c>.</param>
/// <param name="Clip">
/// The part of the page to keep, in CSS pixels from the page's top-left corner: finite, with a width and height above 0, as the harness checked.
/// Keep the part of it on the page; throw <c>INVALID_ARGUMENT</c> when none of it is. Null keeps the whole page.
/// </param>
public sealed record EngineScreenshotOptions(bool FullPage = false, BoundingBox? Clip = null);

/// <summary>
/// The facts handed to an engine's prepare (<see cref="IPreparableEngine.PrepareAsync"/>), once per run and target in the runner
/// process, before any worker exists. Upstream's <c>EnginePrepareInfo</c>.
/// </summary>
public sealed record EnginePrepareInfo
{
    /// <summary>Set when a <c>launch()</c> host holds the target: a token no other host has. Upstream's <c>hostId</c>.</summary>
    public string? HostId { get; init; }

    /// <summary>The run id.</summary>
    public required string RunId { get; init; }

    /// <summary>The target being prepared.</summary>
    public required string TargetName { get; init; }

    /// <summary>
    /// The worker slots the run will start for this target, <c>0</c> to <see cref="Slots"/> minus one. Provision for exactly these slots
    /// (boot that many devices of a pool); the workers then find them ready. A standalone attempt, as <c>e2e explore</c> and
    /// <c>e2e mcp</c> open, prepares one slot.
    /// </summary>
    public required int Slots { get; init; }

    /// <summary>
    /// The run's environment: what every worker is started with. A host may hand the run an environment other than the process's own,
    /// so anything provisioned here that a worker later looks up by environment must be resolved against this, not the process
    /// environment.
    /// </summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>
    /// The directory relative paths in the config resolve against: where an engine resolves a relative option, such as a build to install.
    /// Null leaves it to the working directory. Upstream's <c>projectRoot</c>.
    /// </summary>
    public string? ProjectRoot { get; init; }

    /// <summary>
    /// The app the target declares, as upstream's <c>EnginePrepareInfo.app</c>: where an engine reads the build it installs
    /// (<see cref="EngineAppInfo.AppPath"/>, relative to <see cref="ProjectRoot"/>). Null for a caller that supplies none.
    /// </summary>
    public EngineAppInfo? App { get; init; }

    /// <summary>Whether the run would show the surface (<c>--headed</c>). Upstream's <c>headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>
    /// The engine-specific settings of the client this prepare is for, as upstream's <c>EngineProvisionOptions.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }

    /// <summary>
    /// Reports one line of progress. A run streams it as a notice to the reporter; the standalone host of <c>e2e explore</c> and
    /// <c>e2e mcp</c> has no reporter, so it drops the line.
    /// </summary>
    public required Action<string> Log { get; init; }

    /// <summary>
    /// Upstream's <c>signal</c>: aborts when the host abandons the call. Set when the info crosses the engine protocol; a hook the host calls
    /// in process takes its own token, and this stays the default, never canceled.
    /// </summary>
    public CancellationToken Signal { get; init; }

    /// <summary>
    /// Resource ids reserved for this engine across the run (device ids other targets or workers hold), so prepare picks none of them.
    /// Upstream's <c>reservedResources</c> of <c>EngineProvisionOptions</c>. Empty when nothing is reserved.
    /// </summary>
    public IReadOnlyList<string> ReservedResources { get; init; } = [];
}

/// <summary>What prepare learned that the run must honour. Upstream's <c>EnginePrepareResult</c>.</summary>
public sealed record EnginePrepareResult
{
    /// <summary>
    /// Upstream's contract: lowers the target's worker cap for this run, <c>1</c> to <see cref="EnginePrepareInfo.Slots"/>: the surfaces the engine actually
    /// provisioned, one per leased resource. Null when prepare bound nothing, so the declared cap stays. The standalone host of
    /// <c>e2e explore</c> and <c>e2e mcp</c> starts one worker and reads no cap. The port has no test runner to apply it, and no host in
    /// this repository reads it.
    /// </summary>
    public int? Workers { get; init; }

    /// <summary>
    /// Variables every worker of this target is started with, on top of the run's environment: how prepare hands what it provisioned
    /// (a device binding) to each worker's start, in <see cref="EngineStartOptions.Env"/>. The run's own variables win on a clash.
    /// </summary>
    public IReadOnlyDictionary<string, string> Env { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Resource ids this prepare reserved for the engine, which every later prepare of the same engine receives as
    /// <see cref="EnginePrepareInfo.ReservedResources"/>. Upstream's <c>reservedResources</c> of <c>EngineProvisionResult</c>.
    /// </summary>
    public IReadOnlyList<string>? ReservedResources { get; init; }

    /// <summary>
    /// The most runtimes this target runs at once, from <c>0</c> up, across the run and every dedicated host. Null when the engine has no
    /// known limit. A dedicated host refuses when the limit is full: <c>UNSUPPORTED_CAPABILITY</c> when the run's scheduled workers fill it, or
    /// a retryable <c>ENGINE_FAILURE</c> when another dedicated host holds the last slot. Upstream's <c>limit</c> of <c>EngineProvisionResult</c>.
    /// </summary>
    public int? Limit { get; init; }
}

/// <summary>
/// The facts handed to an engine's finish (<see cref="IPreparableEngine.FinishAsync"/>), once per run and target after the last worker is
/// gone, with the cleanup budget of one hook. Upstream's <c>EngineFinishInfo</c>.
/// </summary>
public sealed record EngineFinishInfo
{
    /// <summary>Set when a <c>launch()</c> host holds the target: a token no other host has. Upstream's <c>hostId</c>.</summary>
    public string? HostId { get; init; }

    /// <summary>The run id.</summary>
    public required string RunId { get; init; }

    /// <summary>The target being finished.</summary>
    public required string TargetName { get; init; }

    /// <summary>The run's environment, the same prepare saw.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>Reports one line of progress, as <see cref="EnginePrepareInfo.Log"/> does.</summary>
    public required Action<string> Log { get; init; }

    /// <summary>
    /// Upstream's <c>signal</c>: aborts when the host abandons the call. Set when the info crosses the engine protocol; a hook the host calls
    /// in process takes its own token, and this stays the default, never canceled.
    /// </summary>
    public CancellationToken Signal { get; init; }

    /// <summary>
    /// The cleanup budget the host leaves this call: the finish hooks of every prepared target share one <c>cleanupTimeout</c>, so the
    /// host hands each what is left of it when the call starts and cancels the call's token when it is spent. A hook that cannot finish in
    /// time stops instead of hanging the run; one that ignores the token is abandoned at the deadline with <c>CLEANUP_TIMEOUT</c>.
    /// Upstream's <c>timeoutMs</c>.
    /// </summary>
    public TimeSpan CleanupTimeout { get; init; } = E2EDefaults.CleanupTimeout;
}

/// <summary>HTTP Basic credentials for the app's origin, as a target declares them on its <c>app</c> (upstream's <c>EngineBasicAuth</c>).</summary>
public sealed class EngineBasicAuth
{
    public EngineBasicAuth(string username, string password)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(password);
        Username = username;
        Password = password;
    }

    public EngineBasicAuth(string username, Secret password)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(password);
        Username = username;
        Password = password;
    }

    /// <summary>The user name. RFC 7617 does not allow <c>:</c> in one.</summary>
    public string Username { get; }

    /// <summary>
    /// The password as declared: a plain <see cref="string"/>, or a <see cref="Secret"/> handle (<c>Secrets.Get(name)</c>) the harness
    /// resolves before the engine starts. <c>app.basicAuth.password</c> is the only place a handle is accepted.
    /// </summary>
    internal object Password { get; }
}

/// <summary>
/// The app the harness resolved from the target's declaration, as an engine reads it: its base URL, origin, and site policy, and what a
/// device launches. Upstream's <c>EngineApp</c> (the port's <c>EngineAppInfo</c> before it, kept for the doctor hook), with the members the
/// port's config declares.
/// </summary>
public record EngineAppInfo
{
    /// <summary>
    /// The app's <c>url</c>, normalized, on the run's port: what a relative URL a test writes resolves against, through
    /// <see cref="Urls.ResolveNavigationUrl"/>. A file app has one too. Null for an app without a URL, and for a free port the run has not
    /// assigned (<c>e2e doctor</c>). Upstream's <c>EngineApp.base</c>.
    /// </summary>
    public NormalizedBaseUrl? Base { get; init; }

    /// <summary>
    /// The origin of the app's URL on the run's port (<c>scheme://host:port</c>, as <c>URL.origin</c> serializes it): where credentials an
    /// engine injects into requests (headers, basic auth) go by default. Null for an app without a URL, and for a free port the run has not
    /// assigned (<c>e2e doctor</c>).
    /// </summary>
    public string? Origin { get; init; }

    /// <summary>The site of the app's URL, its registrable domain. Null for an app without a URL, which is no policy at all.</summary>
    public string? Site { get; init; }

    /// <summary>The installed app to launch, as the target declared it.</summary>
    public string? BundleId { get; init; }

    /// <summary>The build to install, as the target declared it; relative to <see cref="EngineDoctorInfo.ProjectRoot"/>.</summary>
    public string? AppPath { get; init; }

    /// <summary>Arguments every fresh launch passes the app, when the target declared them as a list of strings.</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>Arguments every fresh launch passes the app, when the target declared them as an object of argument name to value; see <see cref="EngineStartOptions.LaunchArgumentValues"/>.</summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue>? LaunchArgumentValues { get; init; }

    /// <summary>Permissions the app holds, by name; what each state means is the engine's.</summary>
    public IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; init; }

    /// <summary>Whether the app holds <c>app.permissions: 'all'</c> (upstream's <c>EngineAppInfo.allPermissions</c>, present only as <c>true</c>).</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault
    )]
    public bool AllPermissions { get; init; }
}

/// <summary>
/// The app a target declares, as its engine reads it at config load (upstream's <c>EngineAppDeclaration</c>): the target's <c>app</c>, with the
/// URL the target opens. The harness has checked the shape of every field before <see cref="IEngine.Validate"/> sees it.
/// </summary>
public sealed record EngineAppDeclaration : EngineAppInfo
{
    /// <summary>Base URL the target opens, as declared; see <c>app.url</c>.</summary>
    public string? Url { get; init; }

    /// <summary>The name of the service whose value holds the URL the target opens, as declared; see <c>app.service</c>.</summary>
    public string? Service { get; init; }

    /// <summary>
    /// The link base <c>app.open(path)</c> joins a path to on a device target, as declared; see <c>app.linkBase</c>. Core passes it through
    /// unchecked: the engine that opens links checks it in <see cref="IEngine.Validate"/>, and one that opens none refuses it there.
    /// </summary>
    public string? LinkBase { get; init; }

    /// <summary>
    /// The target's <c>app.basicAuth</c>, as <see cref="IEngine.Validate"/> sees it: its password is the placeholder
    /// <c>&lt;withheld&gt;</c>, so an engine's config error can never echo the credential. Only whether the app sends Basic credentials
    /// is the declaration's to tell; the resolved credentials reach <see cref="IEngine.StartAsync"/> alone (see
    /// <see cref="EngineStartOptions.BasicAuth"/>), never <see cref="EngineAppInfo"/>. Upstream's <c>EngineAppDeclaration.basicAuth</c>
    /// at <c>validate</c>.
    /// </summary>
    public EngineBasicAuth? BasicAuth { get; init; }
}

/// <summary>Handed to <see cref="IEngine.Validate"/> beside the declaration. Upstream's <c>EngineValidateOptions</c>.</summary>
public sealed record EngineValidateOptions
{
    /// <summary>
    /// The <c>url</c> names a file on the runner's disk, as the harness reads the URL. Refuse it if this surface cannot read local files.
    /// The harness checks only <see cref="Observation.Location"/>, so <c>ObserveAsync</c> must report the location of the top-level document
    /// it read, and leave out a child document unless both the document read and the browser's URL for it after the read are the app's. A URL
    /// taken before the read decides nothing. Upstream's <c>EngineValidateOptions.fileApp</c>.
    /// </summary>
    public bool FileApp { get; init; }

    /// <summary>
    /// The engine-specific settings of the client being validated, as upstream's <c>EngineValidateOptions.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }
}

/// <summary>
/// The facts handed to an engine's doctor (<see cref="IDoctorEngine.DoctorAsync"/>), once per target in the process <c>e2e doctor</c>
/// runs in. Upstream's <c>EngineDoctorInfo</c>; its <c>signal</c> is the <see cref="CancellationToken"/> of the call.
/// </summary>
public sealed record EngineDoctorInfo
{
    /// <summary>The target being checked.</summary>
    public required string TargetName { get; init; }

    /// <summary>The directory relative paths in the config resolve against, as <see cref="EnginePrepareInfo.ProjectRoot"/>.</summary>
    public required string ProjectRoot { get; init; }

    /// <summary>The app the target declares.</summary>
    public required EngineAppInfo App { get; init; }

    /// <summary>The environment a run would start with.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>Whether the run would show the surface (<c>--headed</c>).</summary>
    public required bool Headed { get; init; }

    /// <summary>One <c>notice</c>: a line of progress, which <c>e2e doctor</c> prints to stderr.</summary>
    public required Action<EngineEvent.Notice> OnEvent { get; init; }

    /// <summary>
    /// Upstream's <c>signal</c>: aborts when the host abandons the call. Set when the info crosses the engine protocol; a hook the host calls
    /// in process takes its own token, and this stays the default, never canceled.
    /// </summary>
    public CancellationToken Signal { get; init; }
}

/// <summary>
/// How one finding of an engine's doctor went. Upstream's <c>EngineDoctorCheck.status</c>, a union of four strings. .NET-only name: a C#
/// union has to be a type.
/// </summary>
public enum EngineDoctorStatus
{
    /// <summary>What was checked is there.</summary>
    Pass,

    /// <summary>Something a run handles on its own, slower: a first-run download.</summary>
    Warn,

    /// <summary>Something that stops a run.</summary>
    Fail,

    /// <summary>A check that does not apply to this target.</summary>
    Skip,
}

/// <summary>One finding of <see cref="IDoctorEngine.DoctorAsync"/>. Upstream's <c>EngineDoctorCheck</c>.</summary>
/// <param name="Id">What was checked, in kebab case: <c>browser</c>, <c>toolchain</c>. <c>node</c>, <c>config</c>, <c>runtime</c>, <c>engine</c>, and <c>model</c> are <c>e2e doctor</c>'s own.</param>
/// <param name="Status">How the check went.</param>
/// <param name="Message">One line: what was found and, unless it passed, what to do.</param>
public sealed record EngineDoctorCheck(string Id, EngineDoctorStatus Status, string? Message = null);

/// <summary>What a worker's init is given, once per worker, before its first attempt. Upstream's <c>EngineInitInfo</c>.</summary>
public sealed record EngineInitInfo
{
    /// <summary>Set when a <c>launch()</c> host holds the target: a token no other host has. Upstream's <c>hostId</c>.</summary>
    public string? HostId { get; init; }

    public required string RunId { get; init; }

    public required string TargetName { get; init; }

    /// <summary>The worker slot this worker serves, <c>0</c> to the target's workers minus one.</summary>
    public required int WorkerSlot { get; init; }

    /// <summary>The run's environment with what prepare left in it.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>Whether the run asked for a visible surface (<c>--headed</c>). Upstream's <c>headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>The directory relative paths in the config resolve against, as <see cref="EnginePrepareInfo.ProjectRoot"/>. Upstream's <c>projectRoot</c>.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>The app the target declares, as <see cref="EnginePrepareInfo.App"/>. Upstream's <c>app</c>.</summary>
    public EngineAppInfo? App { get; init; }

    public required Action<string> Log { get; init; }

    /// <summary>
    /// Returns the ids currently reserved for this engine across the run and its live hosts. Call it with the start's signal each time an extra
    /// resource, such as a device, is needed. Upstream's <c>getReservedResources</c> of <c>EngineStartOptions</c>.
    /// </summary>
    public Func<CancellationToken, Task<IReadOnlyList<string>>>? GetReservedResources { get; init; }

    /// <summary>
    /// Upstream's <c>signal</c>: aborts when the host abandons the call. Set when the info crosses the engine protocol; a hook the host calls
    /// in process takes its own token, and this stays the default, never canceled.
    /// </summary>
    public CancellationToken Signal { get; init; }
}
