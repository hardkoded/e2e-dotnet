// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using E2E.Reports;

namespace E2E.Engine;

/// <summary>
/// Upstream's <c>TargetSession</c> (<c>engine/surface.ts</c>): the internal session surface the harness consumes for one attempt. It is
/// produced only by <see cref="EngineSessionFactory.CreateEngineSession(EngineSessionOptions)"/>, the engine-to-session adapter, so revision minting, staleness checks, and
/// capability gating exist once.
/// </summary>
public interface ITargetSession
{
    /// <summary>The grammar verbs the engine can honor, derived from its declared action kinds and hooks.</summary>
    IReadOnlySet<string> Verbs { get; }

    /// <summary>The action kinds the engine declared for <c>perform</c>; empty without the actions capability.</summary>
    IReadOnlySet<string> Actions { get; }

    /// <summary>The pointer action kinds the engine declared for <c>performAt</c>; empty without the pointer capability.</summary>
    IReadOnlySet<string> PointerActions { get; }

    /// <summary>Whether the engine declared tap modifiers, so the tap actions may carry modifier keys.</summary>
    bool TapModifiers { get; }

    /// <summary>Whether the handle declared <c>Logs</c>, so <see cref="App.Logs"/> and <see cref="WindowScreen.Logs"/> read what it reports. Upstream's <c>reportsLogs</c>.</summary>
    bool ReportsLogs { get; }

    /// <summary>Whether the handle declared <c>Errors</c>, so <see cref="App.Errors"/> and <see cref="WindowScreen.Errors"/> read what it reports. Upstream's <c>reportsErrors</c>.</summary>
    bool ReportsErrors { get; }

    /// <summary>Whether located nodes are DOM elements (upstream's <c>domClasses</c>).</summary>
    bool DomClasses => false;

    /// <summary>Whether the engine implements <see cref="ViewportIntersectionAsync"/>, so <c>ToBeInViewportAsync</c> can refuse before it waits for a match. Upstream's <c>measuresViewport</c>.</summary>
    bool MeasuresViewport { get; }

    /// <summary>Captures one atomic agent observation; the harness redacts it downstream.</summary>
    Task<SessionObservation> ObserveAsync(OperationContext operation, ObserveOptions? options = null);

    /// <summary>Resolves a query immediately, returning each match with a fresh ref and its own fields (only observations include children); the runner owns query polling and strictness. Upstream's <c>locateNodes</c>.</summary>
    Task<IReadOnlyList<SemanticNode>> LocateNodesAsync(LocatorExpression expression, OperationContext operation);

    /// <summary>Measures how much of a located node is inside the viewport, checked against the contract's shape (upstream's <c>viewportIntersection</c>).</summary>
    Task<ViewportIntersection> ViewportIntersectionAsync(NodeRef reference, OperationContext operation);

    /// <summary>Performs exactly one action on a located or observed node.</summary>
    Task PerformAsync(NodeRef reference, LocatorAction action, OperationContext operation);

    /// <summary>
    /// Performs a viewport swipe: <c>perform(root, swipe)</c>, observing first when no observation has named the root yet. Upstream's
    /// <c>swipe(action: SwipeAction, operation)</c>.
    /// </summary>
    Task SwipeAsync(LocatorAction.Swipe swipe, OperationContext operation);

    /// <summary>
    /// The observation root's ref, which a screen-wide action such as <see cref="LocatorAction.ScrollTo"/> is performed on; observes first when no
    /// observation has named it yet. Upstream's <c>rootRef</c>.
    /// </summary>
    Task<NodeRef> RootRefAsync(OperationContext operation);

    /// <summary>Performs one pointer action at a viewport point, in CSS pixels, with no node behind it.</summary>
    Task PerformAtAsync(Point point, PointerAction action, OperationContext operation);

    /// <summary>Input to whatever holds focus; each member fails with <c>UNSUPPORTED_CAPABILITY</c> when the engine lacks it.</summary>
    ISessionKeyboard Keyboard { get; }

    /// <summary>The app's session hooks.</summary>
    ISessionApp App { get; }

    /// <summary>The session's tabs or windows, which an operation names with <see cref="OperationContext.Screen"/> (see <see cref="ISessionWindows"/>).</summary>
    ISessionWindows Windows { get; }

    /// <summary>The app's artifact hooks.</summary>
    ISessionArtifacts Artifacts { get; }

    /// <summary>Where the engine's app log goes.</summary>
    AppLogRoute AppLog { get; }

    /// <summary>Where the screens of the attempt go for its trace.</summary>
    ScreenRoute Screens { get; }

    /// <summary>What the engine said the attempt runs on, bounded.</summary>
    EnvironmentFacts Environment { get; }

    /// <summary>Captures immutable app state for a session envelope; null without the state capability.</summary>
    Func<OperationContext, Task<EngineStorageData>>? CaptureState { get; }

    /// <summary>Replaces current app state with a captured state; null without the state capability.</summary>
    Func<EngineStorageData, OperationContext, Task>? RestoreState { get; }

    /// <summary>
    /// Waits for the engine's background handlers (<see cref="EngineSessionHandle.Flush"/>), unless a reported failure is already pending (the flush is
    /// skipped, so a hung handler cannot delay it), then rethrows the first failure the engine reported as an <c>error</c> event that no step or settle threw yet. Upstream's <c>settle</c>.
    /// </summary>
    Task SettleAsync(OperationContext operation);

    /// <summary>
    /// Throws the first failure the engine reported as an <c>error</c> event that no step threw yet, as a step does before it starts:
    /// <c>screen.StopRecording()</c> does once its recording is saved. Upstream's <c>throwPending</c>.
    /// </summary>
    void ThrowPending();

    /// <summary>
    /// The failures the engine reported as <c>error</c> events, which a verifying core step fails with when one is reported while it runs; null
    /// outside a session. .NET-only: upstream's core steps reach <c>engine.session.verify</c> directly.
    /// </summary>
    PendingErrors? Pending => null;

    /// <summary>
    /// What the engine adds over this session (<see cref="EngineSessionHandle.Extend"/>), held to its shape (<see cref="EngineResults.CheckExtension"/>);
    /// null when the engine declares none. Upstream's <c>extend</c>. A default member: the session fakes of the tests declare none.
    /// </summary>
    EngineExtension? Extend(EngineStepFactory step, Screen screen) => null;

    /// <summary>Ends the attempt's isolation within the operation's budget. Idempotent.</summary>
    Task CloseAsync(OperationContext operation);
}

/// <summary>Upstream's <c>SessionKeyboard</c>: typing, pressing, and dismissing for whatever holds focus.</summary>
public interface ISessionKeyboard
{
    Task TypeAsync(string text, bool replace, OperationContext operation);

    Task PressAsync(string key, OperationContext operation);

    Task DismissAsync(OperationContext operation);
}

/// <summary>Upstream's <c>SessionApp</c>: the app's session hooks, each failing with <c>UNSUPPORTED_CAPABILITY</c> when the engine lacks it.</summary>
public interface ISessionApp
{
    /// <summary>Whether the handle can launch or foreground an app through <see cref="OpenAppAsync"/> (upstream's <c>session.app.hasOpen</c>).</summary>
    bool HasOpen => false;

    /// <summary>Launches or foregrounds the app for <c>App.OpenAsync(options)</c>: <paramref name="options"/> is the test's options object, or null.</summary>
    Task OpenAppAsync(OperationContext operation, object? options = null);

    /// <summary>Opens the app at one resolved URL. <paramref name="options"/> are the engine-specific options of <c>Screen.NavigateAsync(url, options)</c>.</summary>
    Task OpenAsync(string url, OperationContext operation, object? options = null);

    /// <summary>Navigates back once.</summary>
    Task BackAsync(OperationContext operation);

    /// <summary>Opens one checked link in the app under test. <paramref name="options"/> are the engine-specific options of <c>Screen.NavigateAsync(url, options)</c>.</summary>
    Task OpenLinkAsync(string url, OperationContext operation, object? options = null);

    /// <summary>Sets the viewport size in CSS pixels.</summary>
    Task ResizeAsync(ViewportSize size, OperationContext operation);

    /// <summary>Shows the open tab at a zero-based index, in the order the tabs opened.</summary>
    Task SwitchTabAsync(int index, OperationContext operation);

    /// <summary>Closes the open tab at a zero-based index, in the order the tabs opened.</summary>
    Task CloseTabAsync(int index, OperationContext operation);

    /// <summary>Recreates the app context without clearing persisted state; shows nothing until <see cref="OpenAsync"/>.</summary>
    Task RestartAsync(OperationContext operation);

    /// <summary>Closes every tab and keeps the context and its storage; shows nothing until <see cref="OpenAsync"/>. Upstream's <c>app.close</c>.</summary>
    Task CloseAppAsync(OperationContext operation);

    /// <summary>Clears persisted client state and recreates the context; shows nothing until <see cref="OpenAsync"/>.</summary>
    Task ResetAsync(OperationContext operation);
}

/// <summary>
/// The session's tabs or windows (<see cref="EngineScreensSpec"/>). Named <c>Windows</c> here, since <see cref="ITargetSession.Screens"/> is the trace's route.
/// Each member fails with UNSUPPORTED_CAPABILITY when the engine lacks it. Upstream's <c>SessionWindows</c>.
/// </summary>
public interface ISessionWindows
{
    /// <summary>Whether the engine declared <c>screens</c>: only then may an operation name a screen.</summary>
    bool Addressable { get; }

    /// <summary>Whether the engine opens a blank screen on request (<see cref="EngineScreensSpec.Open"/>).</summary>
    bool Opens { get; }

    /// <summary>Whether the engine declared <c>screens.url</c>, so a screen has a URL (upstream's <c>windows.hasUrl</c>).</summary>
    bool HasUrl { get; }

    /// <summary>The open screens, the first one (<see cref="EngineScreen.First"/>) at the front, the rest in the engine's order.</summary>
    Task<IReadOnlyList<EngineScreen>> ListAsync(OperationContext operation);

    /// <summary>Makes a screen the active one.</summary>
    Task ActivateAsync(string id, OperationContext operation);

    /// <summary>Closes a screen.</summary>
    Task CloseAsync(string id, OperationContext operation);

    /// <summary>Opens a blank screen.</summary>
    Task<EngineScreen> OpenAsync(OperationContext operation);

    /// <summary>The URL of the screen <paramref name="operation"/> names, else the active one. Requires <see cref="HasUrl"/>.</summary>
    Task<string> UrlAsync(OperationContext operation);

    /// <summary>The title of the screen <paramref name="operation"/> names, else the active one: the engine's <c>screens.title</c> read, or the listed title when it declares none.</summary>
    Task<string> TitleAsync(OperationContext operation);
}

/// <summary>Upstream's <c>SessionArtifacts</c>: the screenshot, and video started and stopped together when the engine declares them.</summary>
public interface ISessionArtifacts
{
    /// <summary>
    /// Captures a redacted screenshot and returns an artifact-relative path; <paramref name="options"/> fails with <c>UNSUPPORTED_CAPABILITY</c>
    /// on an engine that cannot capture it.
    /// </summary>
    Task<string> ScreenshotAsync(string? label, OperationContext operation, EngineScreenshotOptions? options = null);

    /// <summary>Starts video recording; null without the video hooks.</summary>
    Func<OperationContext, Task>? StartVideo { get; }

    /// <summary>
    /// Stops video recording and returns the segments, in order; null without the video hooks. A recording the engine handed over as data is
    /// written to the attempt's <c>video</c> directory as <c>video/001.webm</c>, <c>video/002.webm</c>, and so on (<c>.mp4</c> when the blob's media type is <c>video/mp4</c>), and comes back by its path.
    /// </summary>
    Func<OperationContext, Task<IReadOnlyList<SessionVideoSegment>>>? StopVideo { get; }
}

/// <summary>A video segment as the session hands it on (upstream's <c>SessionVideoSegment</c>): a file under the attempt's artifact directory, by relative path, or a link.</summary>
public abstract record SessionVideoSegment
{
    /// <summary>When the segment started recording, as an ISO timestamp.</summary>
    public required string StartedAt { get; init; }
}

/// <summary>A video file under the attempt's artifact directory.</summary>
public sealed record SessionVideoSegmentFile : SessionVideoSegment
{
    /// <summary>Path relative to the attempt artifact directory.</summary>
    public required string Path { get; init; }
}

/// <summary>A recording a hosted service keeps, by URL: the report links to it and the runner never downloads it.</summary>
public sealed record SessionVideoSegmentLink : SessionVideoSegment
{
    /// <summary><c>http(s)</c> URL of the recording.</summary>
    public required string Url { get; init; }

    /// <summary>Media type of what the URL serves: <c>video/mp4</c>, or <c>text/html</c> for a player page.</summary>
    public required string MediaType { get; init; }
}

/// <summary>What the app did on its own, as the session passes it on: a log line, or where it went.</summary>
public abstract record AppEvent;

/// <summary>An app log entry the engine reported.</summary>
public sealed record AppLogEvent(AppLogEntry Entry) : AppEvent;

/// <summary>A line saying where the app went (upstream's <c>navigated</c>).</summary>
public sealed record AppNavigationEvent(string Line) : AppEvent;

/// <summary>
/// Upstream's <c>AppLogRoute</c> (<c>engine/session-routes.ts</c>): the route <see cref="ITargetSession.AppLog"/> exposes to engine authors. The engine reports
/// from <c>startAttempt</c> on, before any step records; what arrives before a sink is set waits, up to a bound per kind, and each kind has its own buffer so
/// chatter never crowds out an error. The single implementation is the session's <c>E2E.AppLogRoute</c>, which this class delegates to, so the public route
/// and the one a session routes through hold the same entries (upstream's <c>WAITING_LIMITS</c> of 500 per kind and 50 navigations, and <c>traceOnly</c>).
/// </summary>
public sealed class AppLogRoute
{
    /// <summary>Errors and warnings held while no sink is set, one buffer per kind (upstream's <c>WAITING_LIMITS</c>).</summary>
    public const int MaxErrorsAndWarnings = 500;

    /// <summary>Info entries held while no sink is set, apart from other kinds, so chatter never crowds out an error.</summary>
    public const int MaxInfo = 500;

    /// <summary>Navigations held while no sink is set, apart from the log lines so neither crowds out the other.</summary>
    public const int MaxNavigations = 50;

    private readonly global::E2E.AppLogRoute _route;

    internal AppLogRoute(TimeProvider clock)
    {
        _route = new global::E2E.AppLogRoute(clock);
    }

    /// <summary>Takes one entry from the engine, checked: a malformed one is dropped.</summary>
    public void Push(AppLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _route.Push(entry);
    }

    /// <summary>Takes one line saying where the app went; a blank one is dropped.</summary>
    public void Navigated(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        _route.Navigated(line);
    }

    /// <summary>
    /// Sends everything from now on, and everything still waiting, to <paramref name="sink"/>; null holds it again. With <paramref name="traceOnly"/>,
    /// each log entry held from now on is the trace's alone, as what a serial group's session logs between members is.
    /// </summary>
    public void Route(Action<AppEvent, DateTimeOffset>? sink, bool traceOnly = false)
    {
        _route.Route(
            sink is null
                ? null
                : (appEvent, at) =>
                    sink(
                        appEvent switch
                        {
                            global::E2E.AppEvent.Log log => new AppLogEvent(log.Entry),
                            global::E2E.AppEvent.Navigation navigation => new AppNavigationEvent(navigation.Line),
                            _ => throw new InvalidOperationException("unexpected app event"),
                        },
                        at
                    ),
            traceOnly
        );
    }
}

/// <summary>
/// Upstream's <c>ScreenRoute</c> (<c>engine/session.ts</c>): where the screens of an attempt go for its trace. Without a sink they are dropped,
/// and nothing waits for them.
/// </summary>
public sealed class ScreenRoute
{
    private readonly TimeProvider _clock;
    private int _screenRevision;
    private Action<SessionObservation>? _sink;

    internal ScreenRoute(bool traced, TimeProvider clock)
    {
        Traced = traced;
        _clock = clock;
    }

    /// <summary>Whether the attempt keeps a trace; without one nothing is pushed or routed, and the engine is not asked.</summary>
    public bool Traced { get; }

    /// <summary>Takes one engine snapshot, checked: a malformed one is dropped.</summary>
    public void Push(EngineSnapshot snapshot)
    {
        if (_sink is null || snapshot.TreeUnavailable)
        {
            return;
        }

        _screenRevision++;
        var minted = $"s{_screenRevision}";
        _sink(
            new SessionObservation
            {
                Kind = "semantic",
                Root = new NodeRef(snapshot.Root.Ref.Id, minted),
                Revision = minted,
                CapturedAt = _clock.GetUtcNow().ToString("O"),
                Location = snapshot.Location,
                Viewport = snapshot.Viewport,
                Redaction = new ObservationRedaction(
                    EngineSessionFactory.CountSecure(snapshot.Root),
                    snapshot.MaskedRegionCount ?? 0
                ),
                Tree = EngineSessionFactory.StampRevision(snapshot.Root, minted),
                Truncated = snapshot.Truncated,
            }
        );
    }

    /// <summary>Sends every screen from now on to <paramref name="sink"/>; null drops them again.</summary>
    public void Route(Action<SessionObservation>? sink) => _sink = sink;
}

/// <summary>
/// Upstream's <c>EnvironmentFacts</c> (<c>engine/session.ts</c>): what the engine said the attempt runs on, bounded to eight facts, with each name
/// and value redacted before it is clipped.
/// </summary>
public sealed class EnvironmentFacts
{
    /// <summary>The most facts kept.</summary>
    public const int MaxFacts = 8;

    /// <summary>The most characters of a fact's name, after redaction.</summary>
    public const int MaxKeyChars = 40;

    /// <summary>The most characters of a fact's value, after redaction.</summary>
    public const int MaxValueChars = 200;

    private readonly Dictionary<string, string> _facts = new(StringComparer.Ordinal);

    /// <summary>Merges facts in, checked: a blank name or value is dropped.</summary>
    public void Push(IReadOnlyDictionary<string, string> facts)
    {
        foreach (var (key, value) in facts)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            // Held whole, however long: a cut before redaction could leave a secret's head behind.
            var name = key.Trim();
            if (!_facts.ContainsKey(name) && _facts.Count >= MaxFacts)
            {
                continue;
            }

            _facts[name] = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }
    }

    /// <summary>The facts so far, each name and value redacted with <paramref name="redact"/>, then clipped; null when there are none.</summary>
    public IReadOnlyDictionary<string, string>? Read(Func<string, string> redact)
    {
        if (_facts.Count == 0)
        {
            return null;
        }

        // Two facts can redact to one name; the later one wins, so the read never throws on a duplicate.
        var read = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in _facts)
        {
            read[Clip(redact(key), MaxKeyChars)] = Clip(redact(value), MaxValueChars);
        }

        return new ReadOnlyDictionary<string, string>(read);
    }

    private static string Clip(string text, int limit) => text.Length <= limit ? text : text[..limit];
}
