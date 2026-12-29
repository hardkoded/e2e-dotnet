// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Reports;

namespace E2E.Engine;

/// <summary>Handed to every <c>dispose</c> of the contract (upstream's <c>EngineDisposeOptions</c>, <c>engine/index.ts</c>).</summary>
public sealed record EngineDisposeOptions
{
    /// <summary>Aborts on cleanup timeout or a second Ctrl+C. Upstream's <c>signal</c>.</summary>
    public CancellationToken Signal { get; init; }

    /// <summary>
    /// The cleanup budget left when the dispose starts: when <see cref="Signal"/> aborts at the latest, short of a second Ctrl+C. Core always
    /// gives it; a caller with no budget of its own may leave it out. Upstream's <c>timeoutMs</c>.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// Given when a worker is recycled for a replacement that takes over the same worker data (a leased cloud device). While it is live, close
    /// local connections and keep what the replacement resumes; missing or canceled, clean up for good. It cancels when the permission is revoked,
    /// so watch it until the dispose settles. It never cancels the cleanup itself, which <see cref="Signal"/> bounds. Upstream's <c>reuseSignal</c>.
    /// </summary>
    public CancellationToken? ReuseSignal { get; init; }
}

/// <summary>What <see cref="EngineActions"/> says <see cref="EngineSessionHandle.Perform"/> honors (upstream's <c>EngineActions</c>).</summary>
public sealed record EngineActions
{
    /// <summary>The action kinds <see cref="EngineSessionHandle.Perform"/> honors. Core offers the agent and <c>screen</c> exactly these.</summary>
    public required IReadOnlyList<string> Kinds { get; init; }

    /// <summary>The tap kinds (<c>tap</c>, <c>doubleTap</c>, <c>multiTap</c>, <c>secondaryTap</c>) honor modifiers.</summary>
    public bool? Modifiers { get; init; }
}

/// <summary>What <see cref="EngineSessionHandle.PerformAt"/> honors (upstream's <c>EnginePointerActions</c>).</summary>
public sealed record EnginePointerActions
{
    /// <summary>The pointer action kinds <see cref="EngineSessionHandle.PerformAt"/> honors.</summary>
    public required IReadOnlyList<string> Kinds { get; init; }
}

/// <summary>
/// Upstream's <c>EngineNavigateOptions</c>: the URL as the test or the agent wrote it, and the engine-specific options of
/// <c>Screen.NavigateAsync(url, options)</c>. <see cref="Options"/> is the options object a test passed (core reads
/// <see cref="ActionOptions.Timeout"/> from it); null when the call passed none or only a timeout.
/// </summary>
/// <param name="Url">The path or URL to open.</param>
/// <param name="Options">The test's options object when it carries engine-specific members; the engine validates it and rejects a member it does not take.</param>
public sealed record EngineNavigateOptions(string Url, object? Options = null);

/// <summary>Upstream's <c>EngineTypeOptions</c>.</summary>
public sealed record EngineTypeOptions(string Text)
{
    /// <summary>Clears the field first.</summary>
    public bool Replace { get; init; }
}

/// <summary>Upstream's <c>EnginePressOptions</c>.</summary>
public sealed record EnginePressOptions(string Key)
{
    /// <summary>Modifiers held for the key.</summary>
    public IReadOnlyList<KeyModifier>? Modifiers { get; init; }
}

/// <summary>Upstream's <c>EngineScreenTarget</c>: names one screen.</summary>
public sealed record EngineScreenTarget(string Id);

/// <summary>Upstream's <c>EngineKeyboard</c>. Requires <see cref="EngineSessionHandle.Observe"/>: input to whatever holds focus.</summary>
public sealed record EngineKeyboard
{
    /// <summary>Types into the focused field through the platform's keyboard path. <c>NOT_ACTIONABLE</c> when nothing that accepts text has focus. Required.</summary>
    public Func<EngineTypeOptions, EngineCall, Task>? Type { get; init; }

    /// <summary>Sends one key, with optional held modifiers, to whatever holds focus. Required.</summary>
    public Func<EnginePressOptions, EngineCall, Task>? Press { get; init; }

    /// <summary>Hides an on-screen keyboard. Platforms without one leave it out.</summary>
    public Func<EngineCall, Task>? Dismiss { get; init; }
}

/// <summary>
/// Upstream's <c>EngineScreens</c>. Requires <see cref="EngineSessionHandle.Observe"/>: the screens of a handle, each addressable. An engine that
/// declares it honors <see cref="EngineCall.ScreenId"/> on every call that reads or acts on a screen.
/// </summary>
public sealed record EngineScreens
{
    /// <summary>The open screens, in the order they opened. Required.</summary>
    public Func<EngineCall, Task<IReadOnlyList<EngineScreen>>>? List { get; init; }

    /// <summary>Makes a screen the focused one and brings it to the front. Required. Upstream's <c>focus</c>.</summary>
    public Func<EngineScreenTarget, EngineCall, Task>? Focus { get; init; }

    /// <summary>Closes a screen; the engine focuses another when it was focused. Required.</summary>
    public Func<EngineScreenTarget, EngineCall, Task>? Close { get; init; }

    /// <summary>Opens a blank screen, neither focused nor first. Absent where only the app opens screens.</summary>
    public Func<EngineCall, Task<EngineScreen>>? Open { get; init; }

    /// <summary>Current URL of the selected screen. Supplying it adds <c>expect(screen).toHaveURL</c>. Upstream's <c>screens.url</c>.</summary>
    public Func<EngineCall, Task<string>>? Url { get; init; }

    /// <summary>Read only the selected screen's title. Defaults to its title in <see cref="List"/>. Upstream's <c>screens.title</c>.</summary>
    public Func<EngineCall, Task<string>>? Title { get; init; }
}

/// <summary>
/// Upstream's <c>EngineStorage</c>: persisted app or browser storage. It is a credential: the harness encrypts it at rest and never logs, reports, or
/// sends it to a model. An engine must not persist, cache, or log it, or echo it in an error.
/// </summary>
public sealed record EngineStorage
{
    /// <summary>Reads the handle's persisted storage. Required.</summary>
    public Func<EngineCall, Task<EngineStorageData>>? Get { get; init; }

    /// <summary>Replaces the handle's whole persisted storage with what <see cref="Get"/> returned. Never a merge. Required.</summary>
    public Func<EngineStorageData, EngineCall, Task>? Set { get; init; }
}

/// <summary>Upstream's <c>EngineArtifacts</c>: screenshots and videos.</summary>
public sealed record EngineArtifacts
{
    /// <summary>A PNG screenshot with secure fields masked at the source, as a <see cref="Blob"/>. Required.</summary>
    public Func<EngineScreenshotOptions?, EngineCall, Task<Blob>>? Screenshot { get; init; }

    /// <summary>Starts recording the surface. Declared with <see cref="StopVideo"/>.</summary>
    public Func<EngineCall, Task>? StartVideo { get; init; }

    /// <summary>Stops recording and returns every segment written, in order. Declared with <see cref="StartVideo"/>.</summary>
    public Func<EngineCall, Task<IReadOnlyList<VideoSegment>>>? StopVideo { get; init; }
}

/// <summary>
/// One isolated handle <see cref="EngineWorker.Open"/> returns, and every operation on it (upstream's <c>EngineSessionHandle</c>,
/// <c>engine/index.ts</c>). What it declares is what the target can do while it is open: a member it leaves out fails with
/// <c>UNSUPPORTED_CAPABILITY</c> when a test reaches for it. Every operation takes its <see cref="EngineCall"/> last. .NET-only shape: an
/// optional TypeScript method is a nullable delegate property, so a handle that declares half a capability is representable and
/// <see cref="EngineResults.HandleShapeProblem"/> reports it.
/// </summary>
public sealed record EngineSessionHandle
{
    /// <summary>
    /// The browser behind a web handle (upstream's <c>WEB_SURFACE</c>, which <c>extend</c> puts on the members it returns): core builds the
    /// <see cref="WebContext"/> and its members over it. .NET-only shape: a C# object takes no members at run time, so <see cref="WebContext"/>
    /// declares them and only needs the browser they act on.
    /// </summary>
    internal WebSurface? WebSurface { get; init; }

    /// <summary>One fresh semantic snapshot of the surface.</summary>
    public Func<ObserveOptions?, EngineCall, Task<EngineSnapshot>>? Observe { get; init; }

    /// <summary>
    /// Requires <see cref="Observe"/>. Resolves one expression to the nodes it currently matches, once, immediately: the harness owns polling,
    /// strictness, and staleness.
    /// </summary>
    public Func<LocatorExpression, EngineCall, Task<IReadOnlyList<SemanticNode>>>? Locate { get; init; }

    /// <summary>
    /// Requires <see cref="Observe"/>. One action on a ref this engine minted, with the platform's actionability checks. Throw a retryable
    /// <c>NODE_STALE</c> when the ref no longer binds and <c>ACTION_MAY_HAVE_COMMITTED</c> when input may have reached the app. Declared with <see cref="Actions"/>.
    /// </summary>
    public Func<NodeRef, LocatorAction, EngineCall, Task>? Perform { get; init; }

    /// <summary>What <see cref="Perform"/> honors. Required with it.</summary>
    public EngineActions? Actions { get; init; }

    /// <summary>Requires <see cref="Observe"/>. One pointer action at a viewport point, with no node behind it. Declared with <see cref="PointerActions"/>.</summary>
    public Func<Point, PointerAction, EngineCall, Task>? PerformAt { get; init; }

    /// <summary>What <see cref="PerformAt"/> honors. Required with it.</summary>
    public EnginePointerActions? PointerActions { get; init; }

    /// <summary>
    /// The handle reports what the app writes to its console as <see cref="EngineEvent.Console"/> events, each with its <c>ScreenId</c> (and
    /// <c>FirstScreen</c>) where the handle has screens, for <see cref="App.Logs"/> and <see cref="WindowScreen.Logs"/>. Without it those fail with
    /// <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public bool? Logs { get; init; }

    /// <summary>
    /// The handle reports each error the app did not catch as an <see cref="EngineEvent.PageError"/> event with its <c>Error</c> parts, for
    /// <see cref="App.Errors"/> and <see cref="WindowScreen.Errors"/>. Without it those fail with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public bool? Errors { get; init; }

    /// <summary>
    /// Located nodes are DOM elements: <c>toHaveScreenshot</c>'s <c>mask</c> covers a match that has a box, hidden ones too, as Playwright's
    /// in-page overlays cover elements. A match inside a nested document is still skipped while hidden. Upstream's <c>domClasses</c>.
    /// </summary>
    public bool? DomClasses { get; init; }

    /// <summary>Requires <see cref="Locate"/>. How much of a node <see cref="Locate"/> returned is inside the viewport, without scrolling.</summary>
    public Func<NodeRef, EngineCall, Task<ViewportIntersection>>? MeasureViewportIntersection { get; init; }

    /// <summary>
    /// Facts about what the handle runs on, for the trace page: <c>{ browser: 'chromium 141' }</c>. Read once the handle opens and again as each
    /// attempt settles; each read has 5 seconds.
    /// </summary>
    public Func<EngineCall, Task<IReadOnlyDictionary<string, string>>>? Info { get; init; }

    /// <summary>Opens a URL as the test or the agent wrote it. A path with nothing to resolve against is <c>APP_URL_REQUIRED</c>, a refused scheme <c>POLICY_DENIED</c>.</summary>
    public Func<EngineNavigateOptions, EngineCall, Task>? Navigate { get; init; }

    /// <summary>
    /// Launches or foregrounds the app the handle drives, a pinned app or a browser's page, for <c>App.OpenAsync(options)</c>. The options
    /// object is the engine-specific options of <c>App.OpenAsync(options)</c>, as upstream's <c>openApp(options, call)</c> takes.
    /// </summary>
    public Func<object?, EngineCall, Task>? OpenApp { get; init; }

    /// <summary>.NET-only: whether the bridge built this handle for a pinned app (no <c>Open</c>); null when the handle decides from its members.</summary>
    internal bool? LaunchesPinnedApp { get; init; }

    /// <summary>.NET-only: whether the bridge built this handle for an engine whose navigate opens a link (a device); null when the handle decides from its members.</summary>
    internal bool? OpensLinks { get; init; }

    /// <summary>Navigates back once in the surface's history.</summary>
    public Func<EngineCall, Task>? Back { get; init; }

    /// <summary>Sets the viewport in CSS pixels, for this screen and every one opened after it.</summary>
    public Func<ViewportSize, EngineCall, Task>? Resize { get; init; }

    /// <summary>Recreates the app's execution, keeping persisted storage.</summary>
    public Func<EngineCall, Task>? Restart { get; init; }

    /// <summary>Closes every tab and keeps the context, its storage, routes, and scripts with it: the next navigation opens a fresh first tab (upstream's <c>closeApp</c>).</summary>
    public Func<EngineCall, Task>? CloseApp { get; init; }

    /// <summary>Clears persisted storage and recreates the app's execution, as <see cref="Restart"/> does.</summary>
    public Func<EngineCall, Task>? Reset { get; init; }

    /// <summary>Waits for in-flight background handlers before the harness captures failure evidence and fixes the verdict.</summary>
    public Func<EngineCall, Task>? Flush { get; init; }

    /// <summary>Requires <see cref="Observe"/>. Input to whatever holds focus.</summary>
    public EngineKeyboard? Keyboard { get; init; }

    /// <summary>Requires <see cref="Observe"/>. The handle's tabs or windows, each addressable.</summary>
    public EngineScreens? Screens { get; init; }

    /// <summary>Reads and replaces persisted app or browser storage.</summary>
    public EngineStorage? Storage { get; init; }

    /// <summary>Screenshots and videos.</summary>
    public EngineArtifacts? Artifacts { get; init; }

    /// <summary>
    /// Platform-specific test APIs (<c>Context</c>, <c>Metadata</c>, <c>App</c>, <c>Screen</c>, <c>Keyboard</c>) and agent tools (<c>AgentTools</c>), built
    /// over this handle for an attempt's fixtures. Core may call it more than once, within an attempt and across the attempts a reused handle
    /// serves, so it keeps no state of its own: state that must outlive one call lives on the handle. The <see cref="EngineStepFactory"/> is bound
    /// to that call's step recorder and budgets. The <see cref="Screen"/> is the focused screen, whichever it is when a call runs, as the
    /// context's members act on: build a locator over it with <see cref="EngineExtend.CustomLocator"/>.
    /// </summary>
    public Func<EngineStepFactory, Screen, EngineExtension>? Extend { get; init; }

    /// <summary>Releases what the handle holds. Required: a handle without it can never be closed. Upstream's <c>dispose</c>.</summary>
    public Func<EngineDisposeOptions, Task>? Dispose { get; init; }

    /// <summary>
    /// The engine capabilities the handle's own members declare: the read of an <see cref="EngineSessionHandle"/> as the
    /// <see cref="EngineCapabilities"/> flags the harness still reports and branches on. Upstream reads the handle's own members at each of those
    /// places; the flags go away with <see cref="IEngine"/> (#2341).
    /// </summary>
    internal EngineCapabilities CapabilitiesOfMembers()
    {
        var flags = EngineCapabilities.None;
        var kinds = Actions?.Kinds ?? [];
        if (Observe is not null)
        {
            flags |= EngineCapabilities.Observation;
        }

        if (Perform is not null)
        {
            flags |= EngineCapabilities.Actions;
        }

        if (Locate is not null)
        {
            flags |= EngineCapabilities.Location;
        }

        if (Keyboard is not null)
        {
            flags |= EngineCapabilities.Keyboard;
        }

        if (kinds.Contains("swipe") || kinds.Contains("scrollIntoView"))
        {
            flags |= EngineCapabilities.Scroll;
        }

        if (Back is not null)
        {
            flags |= EngineCapabilities.History;
        }

        if (Artifacts?.Screenshot is not null)
        {
            flags |= EngineCapabilities.Screenshot;
        }

        if (Actions?.Modifiers == true)
        {
            flags |= EngineCapabilities.TapModifiers;
        }

        if (Artifacts?.StartVideo is not null)
        {
            flags |= EngineCapabilities.Video;
        }

        if (OpenApp is not null && (LaunchesPinnedApp ?? true))
        {
            flags |= EngineCapabilities.PinnedApp;
        }

        if (kinds.Contains("setInputFiles"))
        {
            flags |= EngineCapabilities.Upload;
        }

        if (Storage is { Get: not null, Set: not null })
        {
            flags |= EngineCapabilities.State;
        }

        if (Resize is not null)
        {
            flags |= EngineCapabilities.Resize;
        }

        if (Screens is not null)
        {
            flags |= EngineCapabilities.SwitchTab | EngineCapabilities.CloseTab;
        }

        // The bridge's read of an in-tree engine: a pinned app's navigate opens a link; a URL engine's openApp opens its page.
        if (Navigate is not null && OpenApp is not null && (OpensLinks ?? true))
        {
            flags |= EngineCapabilities.OpenLink;
        }

        if (Screens?.Focus is not null)
        {
            flags |= EngineCapabilities.SwitchTab;
        }

        if (Screens?.Close is not null)
        {
            flags |= EngineCapabilities.CloseTab;
        }

        if (MeasureViewportIntersection is not null)
        {
            flags |= EngineCapabilities.ViewportIntersection;
        }

        if (CloseApp is not null)
        {
            flags |= EngineCapabilities.CloseApp;
        }

        return flags;
    }
}

/// <summary>Handed to <see cref="EngineWorker.Open"/> (upstream's <c>EngineOpenOptions</c>).</summary>
public sealed record EngineOpenOptions
{
    /// <summary>The id of the attempt the handle serves. Name what the handle leases or records outside the machine by it.</summary>
    public string? AttemptId { get; init; }

    /// <summary>Resolved HTTP Basic credentials for the app's origin, when the target's app declares <c>basicAuth</c>.</summary>
    public EngineBasicAuth? BasicAuth { get; init; }

    /// <summary>The handle keeps a trace: the engine may emit <c>snapshot</c> events.</summary>
    public bool Traced { get; init; }

    /// <summary>Unprompted events on this handle: what the app did, where it went, what failed. Upstream's <c>onEvent</c>.</summary>
    public Action<EngineEvent>? OnEvent { get; init; }

    /// <summary>Aborts with the attempt, and when <see cref="EngineWorker.Open"/> exceeds the launch timeout. Upstream's <c>signal</c>.</summary>
    public CancellationToken Signal { get; init; }

    /// <summary>
    /// The engine-specific settings for this client alone, as upstream's <c>EngineLaunchOptions.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }

    /// <summary>
    /// Takes one completed phase in milliseconds, named with a fixed <c>mobile.*</c>-style label, when the run is debugging
    /// (<c>E2E_DEBUG</c>, the port's <c>--debug</c>). Null otherwise. Upstream's <c>EngineLaunchOptions.onTiming</c>. Keep arguments and
    /// app content out of phase names.
    /// </summary>
    public Action<string, double>? OnTiming { get; init; }

    /// <summary>
    /// The budget of a call that brings none of its own, the config's <c>actionTimeout</c> or <c>launch</c>'s <c>Timeout</c>; null when
    /// core opened no attempt. .NET-only: upstream gives every call its <c>operation.timeoutMs</c>, and the port's browser members pass
    /// the web session a token alone, so the session takes the budget as it opens.
    /// </summary>
    internal TimeSpan? ActionTimeout { get; init; }
}

/// <summary>One worker or host scope, as <see cref="Engine{TWorkerData}.Start"/> returns it (upstream's <c>EngineWorker</c>).</summary>
public sealed record EngineWorker
{
    /// <summary>
    /// Opens one isolated client handle (a browser context, an app instance) with cookies, storage, and app data of its own, running beside any other
    /// this worker has open. Core opens one per attempt and one per <c>context.create()</c>, and disposes each when its context ends. Throw
    /// <c>UNSUPPORTED_CAPABILITY</c> when there is no room for another.
    /// </summary>
    public required Func<EngineOpenOptions, Task<EngineSessionHandle>> Open { get; init; }

    /// <summary>Releases what the worker holds, when the worker or host ends.</summary>
    public required Func<EngineDisposeOptions, Task> Dispose { get; init; }
}

/// <summary>Handed to <see cref="Engine{TWorkerData}.Prepare"/>, once per run and target in the orchestrator process (upstream's <c>EnginePrepareOptions</c>).</summary>
public sealed record EnginePrepareOptions
{
    /// <summary>
    /// Whether the worker is one attempt's own, so an engine takes from a hosted service as the worker starts, not here, where
    /// it would be held to the run's end. .NET-only: a test base class that builds its web engine.
    /// </summary>
    internal bool LeasesPerAttempt { get; init; }

    /// <summary>Opaque run id, for a cloud provider's build names and sweep ledgers.</summary>
    public required string RunId { get; init; }

    /// <summary>The target being prepared.</summary>
    public required string TargetName { get; init; }

    /// <summary>The app the target declares, as upstream's <c>EnginePrepareOptions.app</c>.</summary>
    public EngineAppInfo? App { get; init; }

    /// <summary>
    /// The run's environment: the run's own variables (<c>LaunchOptions.Env</c>, <c>RunOptions.Env</c>, <c>E2EFixture.RunEnvironment</c>), or the
    /// process environment when the run sets none. The web engine's <c>Prepare</c> hands it to its browser provider, as upstream's
    /// <c>process.env</c>. .NET-only: upstream's <c>EnginePrepareOptions</c> carries no environment.
    /// </summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>Directory relative paths in options resolve against.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>The run asked for a visible surface (<c>--headed</c>).</summary>
    public bool Headed { get; init; }

    /// <summary>The most workers the run starts for this target. Provision for at most these.</summary>
    public required int MaxWorkers { get; init; }

    /// <summary>Aborts on interrupt only: provisioning has no budget.</summary>
    public CancellationToken Signal { get; init; }

    /// <summary>Resource ids reserved for this engine across the run. Upstream's <c>reservedResources</c> of <c>EngineProvisionOptions</c>.</summary>
    public IReadOnlyList<string> ReservedResources { get; init; } = [];

    /// <summary>
    /// The engine-specific settings of the client this prepare is for, as upstream's <c>EngineProvisionOptions.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }

    /// <summary>One <c>notice</c>: a line of progress, streamed to the reporter.</summary>
    public required Action<EngineEvent.Notice> OnEvent { get; init; }
}

/// <summary>What <see cref="Engine{TWorkerData}.Prepare"/> provisioned (upstream's <c>EnginePrepareResult</c>).</summary>
/// <typeparam name="TWorkerData">Upstream's <c>WorkerData</c>.</typeparam>
public sealed record EnginePrepareResult<TWorkerData>
{
    /// <summary>
    /// One entry per worker this engine can serve this run, at most <see cref="EnginePrepareOptions.MaxWorkers"/>: the device that worker drives,
    /// the cloud browser it leased. Core hands worker <c>n</c> entry <c>n</c> as <see cref="EngineStartOptions{TWorkerData}.Worker"/>. Null when the
    /// engine is unbounded and has nothing to hand over.
    /// </summary>
    public IReadOnlyList<TWorkerData>? Workers { get; init; }

    /// <summary>Called after the last worker is gone, on every exit path.</summary>
    public Func<EngineDisposeOptions, Task>? Dispose { get; init; }

    /// <summary>Resource ids this prepare reserved for the engine across the run. Upstream's <c>reservedResources</c> of <c>EngineProvisionResult</c>.</summary>
    public IReadOnlyList<string>? ReservedResources { get; init; }

    /// <summary>
    /// The most runtimes this target runs at once, from <c>0</c> up, across the run and every dedicated host. Null when the engine has no
    /// known limit. A dedicated host refuses when the limit is full: <c>UNSUPPORTED_CAPABILITY</c> when the run's scheduled workers fill it, or
    /// a retryable <c>ENGINE_FAILURE</c> when another dedicated host holds the last slot. Upstream's <c>limit</c> of <c>EngineProvisionResult</c>.
    /// </summary>
    public int? Limit { get; init; }
}

/// <summary>Handed to <see cref="Engine{TWorkerData}.Start"/>, once per worker or host (upstream's <c>EngineStartOptions</c>).</summary>
/// <typeparam name="TWorkerData">Upstream's <c>WorkerData</c>.</typeparam>
public sealed record EngineStartOptions<TWorkerData>
{
    /// <summary>The app the target declares, as upstream's <c>EngineStartOptions.app</c>: what an engine shared by two targets reads its target's build from.</summary>
    public EngineAppInfo? App { get; init; }

    /// <summary>
    /// The run's environment: the run's own variables (<c>LaunchOptions.Env</c>, <c>RunOptions.Env</c>, <c>E2EFixture.RunEnvironment</c>), or the
    /// process environment when the run sets none. The web engine's worker hands it to its browser provider when it starts on its own, as
    /// upstream's <c>process.env</c>. .NET-only: upstream's <c>EngineStartOptions</c> carries no environment.
    /// </summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>Directory relative paths in options resolve against.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>This worker's entry of <see cref="EnginePrepareResult{TWorkerData}.Workers"/>; a replacement worker gets the same one. Default when <c>Prepare</c> returned none.</summary>
    public TWorkerData? Worker { get; init; }

    /// <summary>The run asked for a visible surface (<c>--headed</c>).</summary>
    public bool Headed { get; init; }

    /// <summary>
    /// Settings for a dedicated runtime only; shared runtimes use the engine defaults. Upstream's <c>EngineStartOptions.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }

    /// <summary>
    /// Returns IDs currently reserved for this engine. Call it with the start's signal each time an extra resource is needed. Upstream's
    /// <c>getReservedResources</c>.
    /// </summary>
    public Func<CancellationToken, Task<IReadOnlyList<string>>>? GetReservedResources { get; init; }

    /// <summary>Aborts on interrupt and when the start exceeds the launch timeout.</summary>
    public CancellationToken Signal { get; init; }

    /// <summary>One <c>notice</c>: a line of progress, streamed to the reporter. Keep secrets out of it.</summary>
    public required Action<EngineEvent.Notice> OnEvent { get; init; }
}

/// <summary>
/// The body of one target under contract v2 (upstream's <c>Engine</c>, <c>engine/index.ts</c>): static facts, run setup, and an optional
/// <see cref="Start"/>. What a target can do is graded from the handle <see cref="EngineWorker.Open"/> returns.
/// </summary>
/// <typeparam name="TWorkerData">Upstream's <c>WorkerData</c>.</typeparam>
public sealed record Engine<TWorkerData> : IEngineDefinition, IErasedEngine
{
    /// <summary>Engine name, for diagnostics.</summary>
    public required string Name { get; init; }

    /// <summary>Implementation version, recorded as provenance and part of the trace cache identity.</summary>
    public required string Version { get; init; }

    /// <summary>Platform label this engine drives (<c>web</c>, <c>ios</c>, <c>android</c>, or a label of the engine's own).</summary>
    public required string Platform { get; init; }

    /// <summary>The secrets the engine's options hold, as handles; each name is kept once (upstream's <c>secrets</c>, <c>engine/index.ts</c>).</summary>
    public IReadOnlyList<Secret>? Secrets { get; init; }

    /// <summary>
    /// Names the app under test when the target or <c>launch()</c> sets no <c>appIdentity</c>, from the declared app and the project root; see
    /// <see cref="IEngine.AppIdentity"/>. Upstream's <c>appIdentity</c>.
    /// </summary>
    public required Func<EngineAppDeclaration, string, string> AppIdentity { get; init; }

    /// <summary>
    /// Checks the app a target declares, at config load. Throw <c>INVALID_CONFIG</c> for a field the platform needs and the target left out, or one
    /// it cannot drive.
    /// </summary>
    public Action<EngineAppDeclaration, EngineValidateOptions>? Validate { get; init; }

    /// <summary>
    /// Read-only checks of this machine for <c>e2e doctor</c>: never install, launch, lease, or start anything a check could instead look up. A
    /// check that cannot tell reports nothing rather than guess. A throw is reported as one failed check of the target.
    /// </summary>
    public Func<EngineDoctorInfo, Task<IReadOnlyList<EngineDoctorCheck>>>? Doctor { get; init; }

    /// <summary>
    /// Effective non-secret settings that distinguish replays, including factory defaults: return a plain object of the values that change
    /// what the agent sees, or null for the default settings. Upstream's <c>replayProfile</c>. It only affects agent replay; it does not
    /// restrict storage transfer. Left unset, the launch overrides are the profile.
    /// </summary>
    public Func<object?, JsonObject?>? ReplayProfile { get; init; }

    /// <summary>
    /// .NET-only: a fresh engine with the same options, so a host on it is isolated from this one's (upstream's <c>sibling</c> lives on the engine
    /// handle <c>defineEngine</c> returns; here the engine is the handle). <c>context.create()</c> hosts the context it makes on one. Without it the
    /// engine cannot host a second context beside the test's.
    /// </summary>
    public Func<Engine<TWorkerData>>? Sibling { get; init; }

    /// <summary>
    /// Gets ready before any worker starts: download a browser, build a device pool, lease cloud resources. Outside every budget and the run's clock.
    /// A <c>Prepare</c> that throws part-way cleans up its own partial leases before it rethrows.
    /// </summary>
    public Func<EnginePrepareOptions, Task<EnginePrepareResult<TWorkerData>>>? Prepare { get; init; }

    /// <summary>
    /// Starts one worker or host scope. Core calls it once per worker (or <c>launch()</c> host, MCP session), opens isolated handles through
    /// <see cref="EngineWorker.Open"/>, and calls <see cref="EngineWorker.Dispose"/> when the worker or host ends. Left out, every handle declares
    /// nothing beside <c>Dispose</c>: an engine for tests that drive no UI (<see cref="EngineManifest.StartEmpty"/>).
    /// </summary>
    public Func<EngineStartOptions<TWorkerData>, Task<EngineWorker>>? Start { get; init; }

    /// <summary>
    /// .NET-only: the engine with its worker data erased, so core starts and opens an engine of any <typeparamref name="TWorkerData"/> through one
    /// <c>Engine&lt;object&gt;</c> (the harness holds targets by their definition, as upstream's TypeScript erases <c>WorkerData</c> at the run).
    /// The worker entry <c>Prepare</c> handed out is passed back to <c>Start</c> as it was; an entry of another type is not handed on.
    /// </summary>
    Engine<object> IErasedEngine.Erase() => AsDefinition();

    internal Engine<object> AsDefinition() =>
        new()
        {
            Name = Name,
            Version = Version,
            Platform = Platform,
            Secrets = Secrets,
            AppIdentity = AppIdentity,
            Validate = Validate,
            Doctor = Doctor,
            ReplayProfile = ReplayProfile,
            Sibling = Sibling is { } sibling ? () => sibling().AsDefinition() : null,
            Prepare = Prepare is { } prepare
                ? async options =>
                {
                    var prepared = await prepare(options).ConfigureAwait(false);
                    return new EnginePrepareResult<object>
                    {
                        Workers = prepared.Workers?.Select(worker => (object)worker!).ToList(),
                        Dispose = prepared.Dispose,
                        ReservedResources = prepared.ReservedResources,
                        Limit = prepared.Limit,
                    };
                }
                : null,
            Start = Start is { } start
                ? options =>
                    start(
                        new EngineStartOptions<TWorkerData>
                        {
                            App = options.App,
                            Env = options.Env,
                            ProjectRoot = options.ProjectRoot,
                            Worker = options.Worker is TWorkerData worker ? worker : default,
                            Headed = options.Headed,
                            Overrides = options.Overrides,
                            GetReservedResources = options.GetReservedResources,
                            Signal = options.Signal,
                            OnEvent = options.OnEvent,
                        }
                    )
                : null,
        };
}

/// <summary>.NET-only, internal: an <see cref="Engine{TWorkerData}"/> as the <c>Engine&lt;object&gt;</c> core starts, whatever its worker data.</summary>
internal interface IErasedEngine
{
    /// <summary>See <see cref="Engine{TWorkerData}.AsDefinition"/>.</summary>
    Engine<object> Erase();
}

/// <summary>
/// .NET-only: the one <c>Engine&lt;object&gt;</c> of a v2 engine, so every place that holds the engine by its <see cref="IEngineDefinition"/> (a target,
/// a launch, a session) hands core the same instance, which core prepares and finishes by identity (<see cref="PreparedEngines"/>).
/// </summary>
internal static class EngineDefinitions
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Engine<object>> Erased = new();

    /// <summary>The engine's one erased form.</summary>
    public static Engine<object> Of(IEngineDefinition engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (engine is Engine<object> erased)
        {
            return erased;
        }

        return engine is IErasedEngine source
            ? Erased.GetValue(engine, _ => source.Erase())
            : throw new ArgumentException("The engine definition is not an Engine<TWorkerData>.", nameof(engine));
    }
}
