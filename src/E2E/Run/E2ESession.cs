// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using Report = E2E.Reports.Report;

namespace E2E;

/// <summary>
/// One test attempt: an engine session, the fixtures, and the replay cache.
/// Call <see cref="Complete"/> after the test body. Disposing without
/// <see cref="Complete"/> records the attempt as failed.
/// </summary>
public sealed class E2ESession : IAsyncDisposable
{
    private readonly AttemptScope _scope;
    private readonly CancellationTokenSource _timeout;
    private readonly AttemptBudget _budget;
    private CancelsOnClose? _cancelsOnClose;
    private bool _sharesSoftFailures;
    private readonly IDisposable _errorRedaction;
    private IDisposable? _credentials;
    private ResolvedConfig? _config;
    private readonly TextWriter? _debugOutput;
    private readonly long _bodyStarted = System.Diagnostics.Stopwatch.GetTimestamp();
    private int _state;
    private int _teardown;
    private readonly object _timeoutGate = new();
    private int _disposed;
    private ExecuteVideo? _video;
    private EngineSessions _engineSessions = null!;
    private EngineSessions? _ownedWorker;
    private LaunchedSession _launched = null!;
    private bool _sharesLaunch;
    private TraceOutput? _trace;

    // The route this session's own app log goes to, which a serial group's shared session turns off between members.
    private AppLogRoute? _appLog;

    // The route a serial group's member took from the session that launched it, which it lets go of when its entries end.
    private AppLogRoute? _sharedAppLog;

    // Goes before the names of the app log files, as before a context's video: a serial group's members share one artifact directory.
    private string _filePrefix = "";
    private AttemptSessions? _sessions;
    private int _evidenceTried;
    private FailureEvidence? _evidence;
    private Exception? _error;
    private TimeSpan _testTimeout;
    private AttemptTimeout? _attemptTimeout;
    private Func<AttemptTimeout>? _newAttemptTimeout;
    private CancellationToken _openToken;

    /// <summary>The wall clock the session's deadline reads (<see cref="E2ESessionOptions.Clock"/>); storage expiry reads the same one.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    // What the teardown threw (a required video that did not finalize, the engine session's close): upstream's secondaryErrors of phase cleanup.
    private readonly List<Exception> _cleanupErrors = [];
    private readonly List<Exception> _hookErrors = [];
    private readonly List<Exception> _secondaryErrors = [];

    // How many of them an outcome already told, so the close does not repeat them.
    private int _secondaryTold;
    private long _bodyMs;

    // The members of a serial group that shared this session, each with where its records start in the session's (upstream's per-member records, run/serial.ts).
    private readonly List<SerialMemberEntry> _serialMembers = [];
    private int _memberStepsFrom;
    private int _memberLogFrom;
    private int _memberSecondaryFrom;
    private DateTimeOffset? _memberStartedAt;
    private ExpectedFailureInfo? _expectedFailure;
    private AttemptStatus _status = AttemptStatus.Failed;
    private Lazy<Report>? _report;
    private Report1Document? _attemptDocument;
    private JsonObject? _attemptNode;

    /// <summary>Failures of downloads that could not be kept, held until the session ends (upstream's <c>MAX_UNSETTLED</c>).</summary>
    private const int MaxUnsettled = 16;

    private readonly Lazy<Task<IReadOnlyList<Exception>>> _ending;
    private Func<Task<IReadOnlyList<Exception>>>? _hostedClose;
    private SessionEvents? _events;
    private EarlyTraces? _earlyTraces;
    private AttemptGuestSessions? _guests;

    // Takes the release of the session's shared secrets, for an attempt that keeps them shared until its own end. Upstream's `holdSecrets`.
    private Action<Action>? _holdSecrets;

    /// <summary>The replay caches of the contexts the test made (upstream's <c>ContextRecordings</c>); null when the attempt's cache is off or it offers no contexts.</summary>
    private ContextRecordings? _contextRecordings;
    private IDisposable? _published;
    private PublishedAttempt? _publishedAttempt;
    private int _bodyEnded;

    /// <summary>What a task nobody observed faulted with while this attempt was in flight, in the order it landed (upstream's <c>strayFailure</c>).</summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<Exception> _strays = new();
    private readonly Lock _strayGate = new();
    private TaskCompletionSource? _strayLanded;
    private IDisposable? _strayAttempt;

    private E2ESession(
        AttemptScope scope,
        CancellationTokenSource timeout,
        AttemptBudget budget,
        App app,
        Browser browser,
        Agent agent,
        Screen screen,
        TestContext context,
        IDisposable errorRedaction,
        TextWriter? debugOutput
    )
    {
        _ending = new Lazy<Task<IReadOnlyList<Exception>>>(EndOnceAsync);
        _debugOutput = debugOutput;
        _errorRedaction = errorRedaction;
        _scope = scope;
        _timeout = timeout;
        _budget = budget;
        App = app;
        BrowserCore = browser;
        Agent = agent;
        Screen = screen;
        Context = context;
    }

    public App App { get; }

    /// <summary>The browser object every target has internally, whether or not the engine exposes the <c>browser</c> alias.</summary>
    internal Browser BrowserCore { get; }

    public Agent Agent { get; }

    public Screen Screen { get; }

    public TestContext Context { get; }

    private TestLaunch? _testLaunch;

    /// <summary>
    /// The <c>launch</c> fixture: opens another client of the test's target, or of another configured one, on a fresh handle of its engine. Its
    /// steps are in the test's record under its name, its video is among the test's artifacts, and it closes with the test or through its own
    /// <see cref="E2E.Context.CloseAsync"/>. With <see cref="TestLaunchOptions.Session"/> it starts from a saved session the test lists
    /// (<see cref="E2ESessionsAttribute"/>); with <see cref="TestLaunchOptions.Storage"/> from those bytes. Rejects with
    /// <c>UNSUPPORTED_CAPABILITY</c> outside a running test, or on an engine that hosts one context. Upstream's <c>launch()</c>
    /// (<c>createLaunch</c>, <c>run/test-launch.ts</c>).
    /// </summary>
    /// <param name="options">The context's name, and what it starts from.</param>
    public Task<Context> LaunchAsync(TestLaunchOptions options)
    {
        if (_testLaunch is not { } launch)
        {
            return Task.FromException<Context>(
                new ConfigurationException("UNSUPPORTED_CAPABILITY", "launch() needs a running test")
            );
        }

        // The running phase's budget, a teardown's own included (upstream's `environment.budget`).
        if (
            _budget.Token.IsCancellationRequested
            || _budget.Deadline is { } deadline && deadline.Expired(Clock.GetUtcNow())
        )
        {
            return Task.FromException<Context>(
                new InfrastructureException("CANCELLED", "launch() called after the test phase ended")
            );
        }

        return launch.LaunchAsync(options);
    }

    /// <summary>The engine session, for a host that drives the app without a test body.</summary>
    internal IEngineSession Engine =>
        _launched.Engine
        ?? throw new InvalidOperationException(
            "The session runs an engine handle, which has no engine session to drive: use Target."
        );

    /// <summary>The engine session of an in-tree engine; null for a session that runs an engine handle.</summary>
    internal IEngineSession? EngineOrNull => _launched.Engine;

    /// <summary>
    /// The attempt's <see cref="ITargetSession"/> (upstream's <c>TargetSession</c>), for a host that drives the app without a test body and reads the
    /// engine's declared <see cref="ITargetSession.Actions"/>, <see cref="ITargetSession.PointerActions"/>, keyboard dismissal and
    /// <see cref="ISessionArtifacts.StartVideo"/> instead of an <see cref="IEngineSession"/>.
    /// </summary>
    internal ITargetSession TargetSession => _launched.Target;

    /// <summary>The session handle the attempt's target session runs: what declares the engine's pointer actions and keyboard dismissal.</summary>
    internal EngineSessionHandle TargetHandle => _launched.Handle;

    /// <summary>The unique id of this attempt, the one its report names. Upstream's <c>attemptId</c>.</summary>
    internal string AttemptId => _scope.AttemptId;

    /// <summary>The name of the target the session runs on.</summary>
    internal string Target => _scope.TargetName;

    /// <summary>The <c>request</c> fixture of this attempt, the same as <c>Context.Request</c> (upstream's <c>request</c> fixture).</summary>
    public APIRequest Request => Context.Request;

    /// <summary>The records of the artifacts the attempt kept, settled once the session has closed. .NET-only: upstream reads them from the report.</summary>
    internal IReadOnlyList<Reports.ArtifactRecord> Artifacts => _scope.Attached;

    /// <summary>The absolute directory of the attempt's artifacts. Upstream's <c>artifactsDir</c>.</summary>
    internal string ArtifactsDir => _scope.ArtifactsDir!;

    /// <summary>The absolute path of the session's trace page. It is written when the session closes, if the trace mode keeps the attempt.</summary>
    internal string TracePath => Path.Combine(_trace!.TestDir, TracePages.TracePage);

    /// <summary>The attempt's step timeline as the report tells it.</summary>
    internal IReadOnlyList<E2E.Reports.ReportStep> Steps() => [.. StepRecords.Select(StepProgressWire.Public)];

    /// <summary>The attempt's body polls belong to this scope; closed once the body's phase is over (upstream's <c>bodyPolls</c>).</summary>
    internal PollScope? BodyPolls => _publishedAttempt?.Polls;

    /// <summary>The body attempt a deferred teardown republishes so a <c>Step</c> in a hook records into the test's report.</summary>
    internal PublishedAttempt? BodyAttempt => _publishedAttempt;

    /// <summary>How long a hook or cleanup step may take (upstream's <c>cleanupTimeout</c>).</summary>
    internal TimeSpan CleanupTimeout => _scope.CleanupTimeout;

    /// <summary>The attempt's step timeline, which a program's agent reads the verified steps off (upstream's <c>attempt.steps</c>).</summary>
    internal StepRecorder Recorder => _scope.Steps;

    /// <summary>The attempt's scope, which a program's agent runs over (upstream's <c>attempt.agentRuntime</c>).</summary>
    internal AttemptScope Scope => _scope;

    /// <summary>The attempt's step timeline, with the screen each step left when the attempt keeps a trace.</summary>
    internal IReadOnlyList<StepRecord> StepRecords => _scope.Steps.All();

    /// <summary>The hook steps run in from now on; null for the test body (upstream's <c>enter</c>). A test framework's hook methods name theirs themselves.</summary>
    internal StepPhase? Phase
    {
        get => _scope.Steps.Phase;
        set
        {
            _scope.Steps.Phase = value;
            // A pause may wait in beforeEach and the body, never in teardown (upstream's `holdable`).
            _scope.Steps.Holdable = value != StepPhase.AfterEach;
            _scope.Steps.Owner = value switch
            {
                StepPhase.BeforeEach => "the beforeEach hook",
                StepPhase.AfterEach => "the afterEach hook",
                _ => "the test body",
            };
        }
    }

    /// <summary>
    /// Keeps a download an engine reports (upstream's <c>routeDownloads</c> over the <c>download</c> engine event): the step is
    /// captured as the event fires, then the file is copied to the next <c>downloads/NNN.ext</c> of the attempt, scanned and
    /// registered. None is kept before the attempt's scope exists, or holds no artifact sink yet. The scope and its sink are read
    /// here rather than when the session launched, because both are born after the launch that hands the engine this callback
    /// (.NET-only: upstream's <c>routeDownloads</c> runs once the session and its sink exist).
    /// </summary>
    private static Task KeepEngineDownloadAsync(AttemptScope? scope, EngineDownload download)
    {
        if (scope?.Artifacts?.Sink is not { } sink)
        {
            return Task.CompletedTask;
        }

        return AttemptDownloads.RouteDownloadAsync(
            sink,
            scope.Steps.CaptureAttachment(),
            () => scope.Redactor,
            download
        );
    }

    /// <summary>What the app logged this attempt, each line under the step it happened in.</summary>
    // Before the session's scope exists, what the engine registered while it started (a basic-auth password) redacts too.
    private static string RedactWithStartupLedger(List<(string Name, string Value)> ledger, string text)
    {
        // The engine adds to the list while it starts; a copy taken as it grows is taken again.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return Redactor.For([.. ledger]).Redact(Secrecy.Redact(text));
            }
            catch (InvalidOperationException) when (attempt < 5)
            {
                Thread.Yield();
            }
        }
    }

    internal IReadOnlyList<AppLogRecord> AppLog => _scope.Steps.AppLog();

    /// <summary>What the engine said the attempt runs on, redacted and bounded; null when it said nothing.</summary>
    internal IReadOnlyDictionary<string, string>? Environment => _scope.Environment.Read(_scope.Redactor.Redact);

    /// <summary>What the attempt saw the moment it failed, once the session is released and the trace page keeps the attempt; null otherwise.</summary>
    internal FailureEvidence? Evidence => _evidence;

    /// <summary>Redacts the values of the secrets this attempt knows.</summary>
    internal Redactor Redactor => _scope.Redactor;

    /// <summary>The secrets <see cref="Agent"/> may fill by name, and every output redacts.</summary>
    internal IReadOnlyList<Secret> Secrets => _scope.Secrets;

    /// <summary>Adds secrets the attempt knows from the start, as an <c>act</c> does with its params.</summary>
    internal void Remember(IEnumerable<Secret> secrets) =>
        _scope.Remember(secrets.ToDictionary(secret => secret.Name, secret => (object?)secret, StringComparer.Ordinal));

    /// <summary>Registers a value for redaction alone, as the redaction ledger does: the agent may not fill it, and a screenshot does not mask it.</summary>
    internal void Register(string name, string value) => _scope.Register(name, value);

    /// <summary>
    /// The video segments this attempt kept, set once the session is disposed: files in the attempt's <c>video</c>
    /// directory, or links to recordings a hosted service keeps. The port has no report to register them in.
    /// </summary>
    internal IReadOnlyList<SessionVideoSegment> Videos { get; private set; } = [];

    /// <summary>The videos the attempt recorded as its owner hands them on: a file still on disk by its absolute path, and a link a hosted service keeps. Upstream's <c>StandaloneAttempt.videos</c>.</summary>
    internal IReadOnlyList<SessionVideo> SessionVideos() =>
        [
            .. Videos.Select(segment =>
            {
                var startedAt = DateTimeOffset.TryParse(
                    segment.StartedAt,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal,
                    out var parsed
                )
                    ? parsed
                    : (DateTimeOffset?)null;
                return segment switch
                {
                    SessionVideoSegmentFile file => (SessionVideo)
                        new SessionVideoFile(Path.Combine(ArtifactsDir, file.Path), startedAt),
                    SessionVideoSegmentLink link => new SessionVideoLink(
                        link.Url,
                        link.MediaType,
                        startedAt ?? DateTimeOffset.UtcNow
                    ),
                    _ => throw new InvalidOperationException("unknown video segment"),
                };
            }),
        ];

    /// <summary>What the session explored, set by an exploration before it is released: its verdict is told by its findings, and gets no trace page.</summary>
    internal ReportExplore? Exploration { get; set; }

    /// <summary>
    /// The attempt's report-1 document once the session is disposed and its trace page, when the mode keeps one, is written; null before that and
    /// when the page cannot be written. It tells this attempt alone, as a single-result run: its status is the session's, not the verdict of the
    /// test around it. Artifact paths are relative to the results directory. A standalone attempt has none.
    /// </summary>
    internal Report? Report() => Volatile.Read(ref _report)?.Value;

    /// <summary>The attempt's own report document, as the wire document was built from it; null for a standalone attempt, which has none (.NET-only: the in-memory run joins attempts into one document).</summary>
    internal Report1Document? AttemptDocument() => Volatile.Read(ref _attemptDocument);

    /// <summary>The wire form of the attempt's result, as <c>report.json</c> holds it (paths relative to the results directory, redacted); null for a standalone attempt.</summary>
    internal ResolvedConfig? ResolvedConfig() => _config;

    internal JsonObject? AttemptNode() => Volatile.Read(ref _attemptNode);

    public int Replayed => _scope.Replayed;

    public int HandedOff => _scope.HandedOff;

    public int Missed => _scope.Missed;

    public int ModelCalls => _scope.ModelCalls;

    public int InputTokens => _scope.InputTokens;

    public int OutputTokens => _scope.OutputTokens;

    internal static Task<E2ESession> StartAsync(
        E2ESessionOptions options,
        CancellationToken cancellationToken = default
    ) => LaunchAsync(options, null, cancellationToken);

    /// <summary>Starts the session, as <see cref="StartAsync"/>, with the environment a host's prepare left for the engine's worker. Null leaves the engine to read the process environment.</summary>
    internal static async Task<E2ESession> LaunchAsync(
        E2ESessionOptions options,
        IReadOnlyDictionary<string, string?>? env,
        CancellationToken cancellationToken,
        Action<Exception>? onCleanupFailure = null,
        EngineSessions? workerEngineSessions = null,
        Action? onRetired = null
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        options.CheckEngine();
        ArgumentException.ThrowIfNullOrWhiteSpace(options.TestTitle);
        var agents = ResolveAgents(options);
        var runLimits = ResolvedAgent.RunLimits(agents.Values);
        if (options.Agent is { } pinned && !agents.ContainsKey(pinned))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "unknown agent \""
                    + pinned
                    + "\"; configured: "
                    + string.Join(", ", agents.Keys)
                    + Suggestions.DidYouMean(pinned, [.. agents.Keys])
            );
        }

        var baseUrl = string.IsNullOrWhiteSpace(options.BaseUrl) ? null : Urls.NormalizeBaseUrl(options.BaseUrl).Href;
        if (baseUrl is not null)
        {
            // A file URL reaches the engine as it does for a configured target: its own validate says whether it can read the disk.
            var declaration = new EngineAppDeclaration
            {
                Url = baseUrl,
                BundleId = options.BundleId,
                AppPath = options.AppPath,
                LinkBase = options.LinkBase,
                LaunchArguments = options.LaunchArguments,
                LaunchArgumentValues = options.LaunchArgumentValues,
                Permissions = options.Permissions,
                AllPermissions = options.AllPermissions,
            };
            var declaredTarget = string.IsNullOrWhiteSpace(options.TargetName)
                ? options.EnginePlatform
                : options.TargetName;
            if (options.Definition is { } definition)
            {
                TargetApps.CheckFileAppUrl(declaration, definition, declaredTarget, options.Overrides);
            }
            else if (options.EngineHandle is { } declared)
            {
                TargetApps.CheckFileAppUrl(declaration, declared, declaredTarget, options.Overrides);
            }
            else
            {
                TargetApps.CheckFileAppUrl(declaration, options.Engine!, declaredTarget, options.Overrides);
            }
        }

        var recording = options.VideoRecording is { } given
            ? ExecuteVideo.PlanGiven(options, given)
            : ExecuteVideo.Plan(options);

        // Resolved before the timeout source exists, so a bad path throws with nothing to dispose.
        var projectRoot = Path.GetFullPath(
            string.IsNullOrEmpty(options.ProjectRoot) ? Directory.GetCurrentDirectory() : options.ProjectRoot
        );
        // The attempt's id is minted here, before the engine starts, so the start options and every call's context name the one id.
        var attemptId = Guid.CreateVersion7().ToString();
        var targetName = string.IsNullOrWhiteSpace(options.TargetName) ? options.EnginePlatform : options.TargetName;
        var attemptDir = Path.Combine([
            Path.GetFullPath(options.ResultsDirectory ?? Path.Combine(projectRoot, ".e2e", "results")),
            .. options.Shared?.ArtifactSegments
                ?? options.ArtifactSegments?.Invoke(attemptId)
                ?? ArtifactPaths.AttemptSegments(
                    options.RerunDir,
                    AttemptReport.ResultSegmentOf(options.TestFile, options.TestTitle, targetName, options.Repeat),
                    options.Attempt - 1
                ),
        ]);

        var timeout = NewTimeoutSource(options.Clock, cancellationToken);
        Deadline? budgetDeadline = null;

        // The body's operations run under the test's signal; a teardown enters a budget of its own (see EnterTeardownBudget).
        var budget = new AttemptBudget(timeout, options.CancelsOnClose?.Closed, () =>
            !cancellationToken.IsCancellationRequested
        );

        // What test.setTimeout moves: the signal's timer and the deadline the screen and browser cap their steps with.
        Screen? timedScreen = null;
        Browser? timedBrowser = null;
        Action<TimeSpan, Deadline> onMoved = (moved, deadline) =>
        {
            budget.Deadline = deadline;
            // An open, a restart, and a link open take the test's timeout, the new one included.
            if (timedBrowser is not null)
            {
                timedBrowser.DefaultLifecycleTimeout = moved;
            }

            if (timedScreen is not null)
            {
                timedScreen.BudgetDeadline = deadline;
            }

            if (timedBrowser is not null)
            {
                timedBrowser.BudgetDeadline = deadline;
            }
        };
        AttemptTimeout NewAttemptTimeout() => new(timeout, options.TestTimeout, options.Clock, onMoved, budget);
        AttemptTimeout? attemptTimeout = null;

        // The reason the test's own timeout aborts with, one error every step it cuts shares (upstream's signal.reason).
        var timedOut = new Lazy<TestException>(() => TimeoutFailure(attemptTimeout!.Timeout, null, false));

        Func<TestException?> reason = () =>
            budget.TestSignalIsOwn && timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested
                ? timedOut.Value
                : null;

        var debug = new DebugTrace(options.Debug);
        // An attempt that keeps a trace takes the screen each action leaves; one that does not asks the engine for none.
        var screens = new SessionScreens(
            RecordingModes.AttemptKeep(options.Trace.Mode, options.Attempt - 1) is not null
        );
        var environment = new EnvironmentFacts();
        var appLog = new AppLogRoute();
        var unsettled = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var pending = new PendingErrors();
        // A download reported before the scope exists waits here; one that cannot be kept fails the attempt when it settles.
        var downloads = new DownloadRoute(cause =>
        {
            if (unsettled.Count < MaxUnsettled)
            {
                unsettled.Enqueue(cause);
            }
        });
        // The values the engine registers while it starts, before the attempt's scope exists to take them.
        var ledger = new List<(string Name, string Value)>();
        // What a program hears of the app: redacted by the session's ledger once it exists, and by the process's before.
        var hearing = new AttemptScope?[1];
        Action<SessionEvent>? tell = null;
        // Every secret the session knows by now replaced (upstream's `redacted`): a host may set a provider key after the session opened, and the
        // app may print it before any step reads the environment.
        string RedactNow(string text)
        {
            return Volatile.Read(ref hearing[0]) is { } own
                ? own.Redactor.Redact(Secrecy.Redact(text))
                : RedactWithStartupLedger(ledger, text);
        }

        // An entry redacted before it can wait for a step recorder: a session beside this one takes its secrets back when it closes, so a secret
        // that session shared is known now, and may no longer be once a recorder takes the entry.
        void PushRedacted(AppLogEntry entry) => appLog.Push(AppLogRoute.RedactEntry(entry, RedactNow));

        if (options.OnEvent is { } hear)
        {
            tell = heard => hear(HeardEvents.Redacted(heard, RedactNow));
            appLog.Heard = appEvent =>
            {
                if (HeardEvents.Of(appEvent) is { } heard)
                {
                    tell(heard);
                }
            };
        }

        var events = SessionEvents.For(options, targetName);

        // An engine's lines lose what the session's startup ledger knows before they leave: the listener's own redaction has no derived secret.
        Action<string>? notice = options.OnNotice is { } heardLine ? line => heardLine(RedactNow(line)) : null;

        // The worker-scoped instance the caller holds (upstream's one EngineSessions per worker) is used when given, so the attempt's
        // launch, settle and close run on the worker's instance; otherwise a fresh one is built for the attempt.
        var attemptStart = new EngineStartOptions
        {
            BaseUrl = baseUrl,
            TargetName = options.TargetName,
            HostId = options.HostId,
            Headed = options.Headed,
            Log = notice,
            RunId = AttemptReport.RunId,
            Permissions = options.Permissions,
            AllPermissions = options.AllPermissions,
            BasicAuth = options.BasicAuth,
            Overrides = options.Overrides,
            BundleId = options.BundleId,
            AppPath = options.AppPath,
            LinkBase = options.LinkBase,
            LaunchArguments = options.LaunchArguments,
            LaunchArgumentValues = options.LaunchArgumentValues,
            ActionTimeout = options.ActionTimeout,
            ProjectRoot = projectRoot,
            Env = env,
        };

        var engineSessions = workerEngineSessions
            ?? new EngineSessions(
                new EngineSessionsOptions
                {
                    Engine = options.Engine,
                    Handle = options.EngineHandle,
                    Definition = options.Definition,
                    WorkerData = options.WorkerData,
                    TargetName = targetName,
                    RunId = AttemptReport.RunId,
                    LaunchTimeout = options.LaunchTimeout,
                    CleanupTimeout = options.CleanupTimeout,
                    Overrides = options.Overrides,
                    // What a v2 engine's worker is started with: its relative build paths resolve from the project root.
                    ProjectRoot = projectRoot,
                    App = options.HookApp,
                    Headed = options.Headed,
                    OnNotice = notice,
                    Start = attemptStart,
                    Debug = new DebugTrace(options.Debug),
                    Services = options.Services,
                    ReserveHost = options.ReserveHost,
                }
            );
        LaunchedSession launched;
        try
        {
            // A member of a serial group runs on the session its group launched.
            launched = options.Shared?.Session
                ?? await debug
                    .Time("session.launch", () => engineSessions.LaunchSessionAsync(
                            new SessionPlan
                            {
                                Session = options.State is null ? options.Sessions?.Restore : null,
                                State = options.State,
                                Store = options.Sessions?.Store,
                                Identity = options.Sessions?.Identity,
                                Video = recording,
                                OnVideoUnavailable = options.OnTargetNotice,
                                Traced = screens.Traced,
                                Start = attemptStart,
                                Overrides = options.Overrides,
                            },
                            attemptId,
                            attemptDir,
                            new EngineAttemptSinks
                            {
                                AppLog = PushRedacted,
                                Navigation = appLog.Navigated,
                                Network = (request, traced) =>
                                    appLog.Network(AppLogRoute.RedactNetwork(request, RedactNow), traced),
                                Environment = environment.Push,
                                Download = downloads.Push,
                                Screen = screens.Push,
                                // A notice after the engine started, and a failure no call awaited, which the next step or the settle fails with.
                                Notice = tell is null ? notice : message => tell(new SessionEvent.Notice(message)),
                                Failure = tell is null ? null : cause => tell(new SessionEvent.Failure(cause)),
                                UnkeptDownload = cause =>
                                {
                                    if (unsettled.Count < MaxUnsettled)
                                    {
                                        unsettled.Enqueue(cause);
                                    }

                                    tell?.Invoke(new SessionEvent.Failure(cause));
                                },
                                Pending = pending,
                                Ledger = ledger,
                            },
                            timeout.Token,
                            onCleanupFailure
                        ))
                    .ConfigureAwait(false);
        }
        catch
        {
            // .NET-only: a launch with no worker of the host's keeps the sessions to itself, so the host is told here what they learned.
            if (engineSessions.NeedsReplacement)
            {
                onRetired?.Invoke();
            }

            // A launch that failed after the worker started leaves a worker nobody else ends: it is this launch's own.
            if (OwnsWorker(options, workerEngineSessions))
            {
                await engineSessions.DisposeAsync(onFailure: onCleanupFailure).ConfigureAwait(false);
            }

            budget.Dispose();
            timeout.Dispose();
            WriteDebug(debug, options.DebugOutput);
            throw;
        }

        options.OnSessionOpen?.Invoke();

        // A group's members take the session's app log in turn: the session that launched it holds the route.
        var sharedAppLog = options.Shared is not null ? launched.AppLog : null;
        launched.AppLog ??= appLog;
        // A v2 engine declares what it can do on the handle it opened, so the capabilities are read from it now.
        var engineCapabilities = options.Definition is not null
            ? launched.Handle.CapabilitiesOfMembers()
            : options.EngineCapabilities;
        AttemptScope? created = null;
        try
        {
            attemptTimeout = NewAttemptTimeout();

            // The attempt's timeout starts after the launch (upstream's `new Deadline(pair.options.timeout)` follows `launchSession`), and before the timer is armed, so it has elapsed whenever the timer has fired (a close reads it).
            if (options.TestTimeout > TimeSpan.Zero && options.TestTimeout != Timeout.InfiniteTimeSpan)
            {
                timeout.CancelAfter(options.TestTimeout);
                budgetDeadline = new Deadline(options.TestTimeout, options.Clock);
                budget.Deadline = budgetDeadline;
            }

            // The attempt's target session, its recordings and its video came up with the engine (EngineSessions.LaunchSessionAsync).
            var target = launched.Target;
            var recordings = launched.Recordings;
            // A shared session's video is the group's: its host starts it and keeps it.
            var video = options.Shared is null ? launched.Video : null;

            // Outside strict mode, a later attempt never replays but still records, so the attempt number does not turn the cache off.
            // Strict mode treats the store as the reviewed source of truth: every attempt replays, and nothing is written or evicted.
            var cacheOn = options.CacheEnabled && options.CacheMode != CacheMode.Off && options.Cache is not null;
            // Upstream's createAgentCacheContext: the store's mode and replay eligibility, and the advice a stale strict replay carries.
            var cacheConfig = new CacheConfig
            {
                Mode = options.CacheMode,
                Directory = (options.Cache as FileStepCache)?.CacheDirectory
                    ?? Path.Combine(projectRoot, ".e2e", "cache"),
                Strict = options.CacheStrict,
                StrictSource = options.CacheStrict
                    ? options.CacheStrictSource ?? new CacheStrictSource(true, false)
                    : null,
                Store = options.Cache is FileStepCache ? null : options.Cache,
            };
            var cache = cacheOn
                ? CacheContexts.CreateAgentCacheContext(cacheConfig, projectRoot, options.Attempt - 1)
                : null;
            var softFailures = options.SoftFailures ?? new SoftFailures(options.OnSoftFailure);
            var testFailed = options.TestFailed ?? (static () => false);
            var scope = new AttemptScope
            {
                SharesSecrets = true,
                LaunchSharing = options.LaunchSharing,
                Models = options.Models ?? new WorkerModels(),
                AttemptId = attemptId,
                ArtifactsAttemptId = options.MemberId,
                StoreAttemptId = options.Shared?.AttemptId,
                ArtifactsDir = attemptDir,
                RerunDir = options.RerunDir,
                OnProgress = events is null ? options.OnProgress : events.Progress(options.OnProgress),
                Mirror = options.Mirror,
                Report = options.Report,
                OnScreenshot = options.OnScreenshot,
                OnRecording = options.OnRecording,
                OnRecordingLink = options.OnRecordingLink,
                OnDownload = options.OnDownload,
                ArtifactStore = options.ArtifactStore,
                Target = target,
                Screens = screens,
                Environment = environment,
                Downloads = downloads,
                UnsettledDownloads = unsettled,
                Debug = debug,
                AiTrace = options.AiTrace
                    ? new AiTraceRecorder(text => created is null ? text : created.Redactor.Redact(text))
                    : null,
                AiTraceScope = options.AiTrace
                    ? new AiTraceScope
                    {
                        Test = options.TestTitle,
                        TestId = options.TestTitle,
                        Target = string.IsNullOrWhiteSpace(options.TargetName)
                            ? options.EnginePlatform
                            : options.TargetName,
                        Agent = options.Agent ?? "default",
                        Attempt = options.Attempt - 1,
                    }
                    : null,
                AiTracePath = options.AiTrace
                    ? AiTrace.PathFor(
                        options.ResultsDirectory is null
                            ? Path.Combine(projectRoot, ".e2e")
                            : Path.GetDirectoryName(
                                Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.ResultsDirectory))
                            ) ?? projectRoot
                    )
                    : null,
                BaseUrl = baseUrl,
                Agents = agents,
                AgentName = options.Agent ?? "default",
                Cache = options.Cache,
                CacheEnabled = cacheOn,
                // A made context records under its name, not its file key; an unnamed launched one has only the key.
                Actor = options.ContextOwner?.Name ?? options.ContextOwner?.Key,
                AgentCache = options.AgentCache,
                AppIdentity = options.AppIdentity!,
                ReplayAppIdentity = options.ReplayAppIdentity!,
                TargetAppIdentity = options.TargetAppIdentity
                    ?? WebDefinition.AppIdentityOf(baseUrl, null, projectRoot)
                    ?? options.BundleId
                    ?? options.EngineName,
                CacheWrite = cache?.Mode == CacheMode.ReadWrite,
                ReplayEligible = cache?.ReplayEligible ?? false,
                CacheStrict = options.CacheStrict,
                StrictAdvice = cache?.Strict?.Advice ?? "",
                RecordAdvice = cache?.Strict?.RecordAdvice ?? "",
                CleanupTimeout = options.CleanupTimeout,
                TestTitle = options.TestTitle,
                TestFile = options.TestFile,
                SerialTypeArguments = options.SerialTypeArguments,
                TestMethod = options.TestMethod,
                TestSource = options.TestSource,
                ProjectRoot = projectRoot,
                RedactThrown = options.RedactThrown,
                RetainSteps = options.RetainSteps,
                TargetName = string.IsNullOrWhiteSpace(options.TargetName)
                    ? options.EnginePlatform
                    : options.TargetName,
                Ended = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token),
                EnginePlatform = options.EnginePlatform,
                EngineName = options.EngineName,
                EngineVersion = options.EngineVersion,
                Repeat = options.Repeat,
                EngineCapabilities = engineCapabilities,
                ActionKinds = target.Actions,
                Attempt = options.Attempt,
                ActionTimeout = options.ActionTimeout,
                ReplayTimeout = options.ReplayTimeout,
                StepTimeout = options.StepTimeout,
                AssertionTimeout = options.AssertionTimeout,
                Token = () => budget.Token,
                Reason = reason,
                TestFailed = testFailed,
            };
            created = scope;
            if (options.Shared is { } shared)
            {
                scope.Steps.Prior = [.. shared.PriorSteps];
            }

            budget.Reason = reason;
            // The attempt's steps ask its timeout whether a failure at the deadline lost to it (upstream's steps.timedBy, registered by the race).
            _ = scope.Steps.TimedBy(attemptTimeout);
            // Seeded with the static values of the run's config, as upstream's sessionLedger is; what it carries into a saved state leaves them out.
            Secrecy.SessionLedger(scope, options.Config?.AllSecrets ?? []);
            Secrecy.AdoptSecrets(scope, ledger);
            // Published once the session's ledger holds what the engine registered while it started.
            Volatile.Write(ref hearing[0], scope);
            events?.Output.Adopt(() => scope.Redactor);

            // A screen is read once, when its step ends, redacted with what the attempt knows by then.
            screens.Route(screen =>
                scope.Steps.RecordScreen(() =>
                    StepScreens.TraceScreen(
                        screen,
                        new TraceScreenOptions(scope.Redactor, runLimits.MaxObservationBytes, scope.AppOrigin)
                    )
                )
            );

            // The screens the attempt's target session takes, which the agent's looks are, go to the same recorder.
            scope.Target.Screens.Route(screen =>
                scope.Steps.RecordScreen(() =>
                    StepScreens.TraceScreen(
                        screen,
                        new TraceScreenOptions(scope.Redactor, runLimits.MaxObservationBytes, scope.AppOrigin)
                    )
                )
            );

            // What the app did on its own while the engine launched waits here, and goes under the step it happened in. A serial group's
            // launcher has no attempt of its own, so what the app logs waits for its first member.
            if (!options.LaunchesSerialGroup)
            {
                (sharedAppLog ?? appLog).Route((appEvent, at) => scope.Steps.RecordAppEvent(appEvent, at));
            }
            // What the engine downloaded while it launched waits here too, and is kept in the order it arrived.
            downloads.Route(download => KeepEngineDownloadAsync(scope, download));

            // The hint an APP_UNREACHABLE error words: the target's app unreachable hint, from its URL or service (upstream's unreachableHint).
            string? unreachableHint = null;
            if (options.Config is { } config)
            {
                var targetConfig = config.Targets.FirstOrDefault(candidate =>
                    string.Equals(candidate.Name, scope.TargetName, StringComparison.Ordinal)
                );
                if ((targetConfig?.App.Service ?? targetConfig?.App.ServedBy) is { } service)
                {
                    unreachableHint = TargetApps.ServiceUnreachableHint(service);
                }
                else if (targetConfig?.App.Url is not null)
                {
                    unreachableHint = TargetApps.UnreachableHint;
                }
            }

            var pinnedApp = (engineCapabilities & EngineCapabilities.PinnedApp) != 0;
            // A web target is one WebApp (upstream's `WebApp extends App`, which adds only `baseUrl`), the app of both the `app` fixture and
            // `context.app`; any other target gets a plain App.
            var app =
                options.EnginePlatform == "web" && baseUrl is not null
                    ? new WebApp(target, baseUrl, () => budget.Token, scope.Steps, pinnedApp, scope.TargetName)
                    : new App(target, baseUrl, () => budget.Token, scope.Steps, pinnedApp, scope.TargetName);
            app.ArtifactsDir = attemptDir;
            app.LinkBase = options.LinkBase;
            app.EngineName = scope.EngineName;
            app.Redact = text => scope.Redactor.Redact(text);
            app.Attach = scope.AttachArtifact;
            recordings.BaseUrl = baseUrl;
            app.Recordings = recordings;
            app.SinkOf = () => scope.Artifacts?.Sink;
            app.UnreachableHint = unreachableHint;
            var agent = new Agent(scope);
            // The calls of one engine over the attempt's session: `screen` is the screen they name, null for the active one (`OperationContext.Screen`).
            LocatorEngineOptions OptionsFor(string? screenId) =>
                new()
                {
                    Observe = token => TargetLocatorCalls.ObserveAsync(target, token, screenId),
                    ObserveWithin = (timeout, token) =>
                        TargetLocatorCalls.ObserveAsync(target, timeout, token, screenId),
                    Locate = async (expression, timeout, token) =>
                        (
                            await TargetLocatorCalls
                                .LocateAsync(target, expression, timeout, token, screenId)
                                .ConfigureAwait(false)
                        ).ToArray(),
                    LocateDiagnostic = async (expression, timeout, token) =>
                        (
                            await TargetLocatorCalls
                                .LocateAsync(target, expression, timeout, token, screenId, diagnostic: true)
                                .ConfigureAwait(false)
                        ).ToArray(),
                    ViewportIntersection = target.MeasuresViewport
                        ? (node, operation, token) =>
                            TargetLocatorCalls.ViewportIntersectionAsync(target, node, operation, token)
                        : null,
                    ScreenshotArtifact = (label, operation, token) =>
                        TargetLocatorCalls.ScreenshotArtifactAsync(target, label, operation, token),
                    Perform = (node, action, operation, token) =>
                        TargetLocatorCalls.PerformAsync(target, node, action, operation, token),
                    PerformAt = (point, action, operation, token) =>
                        TargetLocatorCalls.PerformAtAsync(target, point, action, operation, token),
                    ScrollTo = (edge, operation, token) =>
                        TargetLocatorCalls.ScrollToAsync(target, edge, operation, token),
                    TypeText = (text, replace, operation, token) =>
                        TargetLocatorCalls.TypeTextAsync(target, text, replace, operation, token),
                    PressKey = (key, operation, token) =>
                        TargetLocatorCalls.PressKeyAsync(target, key, operation, token),
                    DismissKeyboard = target.Verbs.Contains("dismissKeyboard")
                        ? (operation, token) => TargetLocatorCalls.DismissKeyboardAsync(target, operation, token)
                        : null,
                    Swipe = (swipe, operation, token) =>
                        TargetLocatorCalls.SwipeAsync(target, swipe, operation, token, screenId),
                    Windows = target.Windows,
                    BaseUrl = baseUrl,
                    Session = target,
                    ForScreen = OptionsFor,
                    Cancellation = () => budget.Token,
                    ActionTimeout = options.ActionTimeout,
                    AssertionTimeout = options.AssertionTimeout,
                };
            var locatorEngine = new LocatorEngine(OptionsFor(null));
            // A test's `screen` and `app` stay on the first screen; the agent and the engine's own fixtures go to the active one.
            var addressable = target.Windows.Addressable;
            var pinnedEngine = addressable ? locatorEngine.OnScreen(OperationContext.FirstScreen) : locatorEngine;
            var screen = addressable
                ? new WindowScreen(pinnedEngine, scope.MarkVerified, softFailures, pinnedEngine.Swipe)
                : new Screen(locatorEngine, scope.MarkVerified, softFailures, locatorEngine.Swipe);
            app.PinnedScreen = addressable ? OperationContext.FirstScreen : null;
            screen.Lifecycle = app;
            // What an engine fixture reads goes to the active screen: a screen of the attempt over the engine that names none.
            var unpinnedScreen = addressable ? new Screen(screen, locatorEngine) : screen;
            var fixtureContext = new EngineFixtureContext(
                unpinnedScreen,
                () => (OperationContext.Test with { Timeout = options.ActionTimeout }).WithSignal(budget.Token),
                scope.AttemptId
            );
            // What the engine adds to the context and to each screen (`Engine.members`), built over a context whose operations name the screen.
            EngineFixtureContext MembersContext(Screen root, string? screenId) =>
                new(
                    root,
                    () =>
                        (OperationContext.Test with { Timeout = options.ActionTimeout, Screen = screenId }).WithSignal(
                            budget.Token
                        ),
                    scope.AttemptId
                );
            var memberSpec = launched.Starter?.Members;
            // What the engine adds over the session (`Engine.extend`), built on first read with its steps in this attempt, over the screen the
            // context's members act on (the focused one). Upstream's `extension` of `createFixtures`.
            var lifecycleFallback = Bounded(options.TestTimeout) ? options.TestTimeout : E2EDefaults.TestTimeout;
            var extensionGate = new object();
            EngineExtension? extended = null;
            Exception? extensionFailure = null;
            var extensionRead = false;
            EngineExtension? Extension()
            {
                lock (extensionGate)
                {
                    if (!extensionRead)
                    {
                        // Read once: a failure is kept, so every reader sees the first one and the engine's `Extend` never runs twice.
                        extensionRead = true;
                        try
                        {
                            extended = target.Extend(
                                EngineSteps.Factory(scope.Steps, locatorEngine, lifecycleFallback),
                                unpinnedScreen
                            );
                        }
#pragma warning disable CA1031 // Kept and rethrown below, as the reader that asked sees it.
                        catch (Exception cause)
#pragma warning restore CA1031
                        {
                            extensionFailure = cause;
                        }
                    }

                    if (extensionFailure is not null)
                    {
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(extensionFailure).Throw();
                    }

                    return extended;
                }
            }

            scope.EngineAgentTools = () => Extension()?.AgentTools;
            // What the engine adds to the app (`extension()?.app`, upstream's `createApp`).
            app.EngineMembers = EngineMembers.Extended("the app", () => Extension()?.App);
            // The screen's keyboard from core's (`extension.keyboard`, upstream's `engineScreenExtender`): built over the screen's own steps, once.
            Func<Keyboard, Keyboard> KeyboardHookOf(LocatorEngine over, EngineScreen info) =>
                core =>
                    Extension()?.Keyboard is { } build
                        ? build(core, info, EngineSteps.Factory(scope.Steps, over, lifecycleFallback))
                            ?? throw new ConfigurationException(
                                "INVALID_CONFIG",
                                $"engine {options.EngineName}: Extend().Keyboard must return a keyboard"
                            )
                        : core;
            // `Engine.members` (the port's in-tree engines) first, then what `extend` adds.
            EngineMembers ContextMembers() =>
                memberSpec?.Context is { } declaredContext
                    ? new EngineMembers("the context", declaredContext, () => MembersContext(unpinnedScreen, null))
                    : EngineMembers.Extended("the context", () => Extension()?.Context);
            EngineMembers? ScreenMembersOf(Screen own, EngineScreen info) =>
                memberSpec?.Screen is { } declared
                    ? new EngineMembers("each screen", declared, () => MembersContext(own, info.Id))
                    {
                        KeyboardHook = KeyboardHookOf(own.Engine, info),
                    }
                    : EngineMembers.Extended(
                        "each screen",
                        () =>
                            Extension()?.Screen is { } build
                                ? build(own, info, EngineSteps.Factory(scope.Steps, own.Engine, lifecycleFallback))
                                : null,
                        KeyboardHookOf(own.Engine, info)
                    );
            screen.EngineMembers = ScreenMembersOf(
                screen,
                new EngineScreen(OperationContext.FirstScreen, "", false, true)
            );

            // The target's fixtures, served from its handle: the browser surface the Browser fixture runs over, and the fixture an engine builds from the
            // attempt's context (upstream's engine `fixtures` factories, run/fixtures.ts).
            IBrowserSession? browserSurface = null;
            foreach (var (fixtureName, factory) in launched.Starter?.Fixtures ?? new Dictionary<string, Delegate>())
            {
                object? served;
                try
                {
                    served = factory.DynamicInvoke(fixtureContext);
                }
                catch (System.Reflection.TargetInvocationException invocation)
                    when (invocation.InnerException is not null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(invocation.InnerException).Throw();
                    throw;
                }

                if (served is IBrowserSession surface)
                {
                    browserSurface = surface;
                }
            }

            // A contract-v2 web handle builds no fixtures: its browser is on the handle, and its members record through the steps `Extend` gets.
            var webSurface = launched.Handle.WebSurface;
            var browser = new Browser(
                webSurface?.Session ?? browserSurface,
                options.EnginePlatform,
                baseUrl,
                projectRoot,
                options.ActionTimeout,
                options.AssertionTimeout,
                () => budget.Token,
                scope.MarkVerified,
                softFailures
            )
            {
                Steps = scope.Steps,
                StepFactory = webSurface is null
                    ? null
                    : EngineSteps.Factory(scope.Steps, locatorEngine, lifecycleFallback),
                DeviceScaleFactor = webSurface?.DeviceScaleFactor ?? 1,
                Pending = launched.Pending,
            };
            // A made context's are the test's, which already reports them by the test's redactor and record.
            if (options.SoftFailures is null)
            {
                softFailures.Redact = text => scope.Redactor.Redact(text);
                softFailures.Steps = scope.Steps;
            }

            browser.Redact = text => scope.Redactor.Redact(text);
            app.OperationBudget = api => browser.OperationBudget(api);

            // An open, a restart, and a link open take the test's timeout until a program sets a default one.
            browser.DefaultLifecycleTimeout = Bounded(options.TestTimeout)
                ? options.TestTimeout
                : E2EDefaults.TestTimeout;
            app.LifecycleBudget = browser.LifecycleBudget;
            browser.Failed = scope.Implicate;
            browser.Attach = scope.AttachArtifact;
            browser.Context = fixtureContext;
            screen.Steps = scope.Steps;
            screen.Capabilities = engineCapabilities;
            screen.ActionKinds = target.Actions;
            screen.PointerActionKinds = target.PointerActions;
            screen.BudgetDeadline = budgetDeadline;
            browser.BudgetDeadline = budgetDeadline;
            timedScreen = screen;
            timedBrowser = browser;
            screen.ProjectRoot = projectRoot;
            screen.RememberSecret = secret =>
                scope.Remember(new Dictionary<string, object?>(StringComparer.Ordinal) { [secret.Name] = secret });
            screen.RegisterSecretValue = scope.Register;
            screen.Redact = text => scope.Redactor.Redact(text);
            screen.Failed = scope.Implicate;
            screen.ArtifactsDir = attemptDir;
            screen.AttachArtifact = scope.AttachArtifact;
            screen.RenderTree = observation =>
                Screen.TreeText(observation, scope.Redactor, scope.AppOrigin, runLimits.MaxObservationBytes);
            screen.Screenshots = scope.Screenshots = new ScreenshotContext
            {
                ProjectRoot = projectRoot,
                TargetName = string.IsNullOrWhiteSpace(options.TargetName)
                    ? options.EnginePlatform
                    : options.TargetName,
                PathTemplate = options.SnapshotPathTemplate,
                TitlePath = options.ScreenshotTitlePath ?? [options.TestTitle],
                TitleShared = options.ScreenshotTitleShared,
                Context = options.ContextOwner?.Key,
                ResultsDirectory = attemptDir,
                Update = options.UpdateSnapshots,
                Tolerance = options.Config?.ToHaveScreenshot?.Tolerance ?? ScreenshotTolerance.Default.Tolerance,
                Scale = options.Config?.ToHaveScreenshot?.Scale ?? ScreenshotScale.Css,
                Ignore = options.IgnoreSnapshots,
                Ci = options.Ci ?? E2EConfig.IsCi(),
                // A handle's swipe does not scroll a node into view: only the declared action does.
                ScrollsIntoView =
                    options.EngineHandle is null && options.Definition is null
                        ? (engineCapabilities & EngineCapabilities.Scroll) != 0
                        : target.Actions.Contains("scrollIntoView"),
                DomClasses = target.DomClasses,
                TestFileOf = options.SnapshotTestFileOf,
                Observe = (observeOptions, budget, token) =>
                    TargetLocatorCalls.ObserveAsync(target, observeOptions, budget, token),
                ObserveScreen = (named, observeOptions, budget, token) =>
                    TargetLocatorCalls.ObserveAsync(target, observeOptions, budget, token, named),
            };
            var request = new RequestFixture(
                new RequestWiring(scope.Steps, budget, Urls.BaseOf(baseUrl), options.ActionTimeout, scope.Ended.Token)
            );
            var context = new TestContext
            {
                App = app,
                Platform = options.EnginePlatform,
                Agent = agent,
                Screen = screen,
                Request = request,
                Context = (
                    addressable
                        ? (
                            browser.Session is not null
                                ? new WebContext(
                                    options.ContextOwner?.Name ?? E2E.Context.DefaultName,
                                    string.IsNullOrWhiteSpace(options.TargetName)
                                        ? options.EnginePlatform
                                        : options.TargetName,
                                    app,
                                    (WindowScreen)screen,
                                    locatorEngine,
                                    () => agent,
                                    browser,
                                    ContextMembers(),
                                    ScreenMembersOf
                                )
                                : (
                                    memberSpec?.ContextFactory
                                    ?? (
                                        init => new WindowContext(
                                            init.Name,
                                            init.Target,
                                            init.App,
                                            (WindowScreen)init.Screen,
                                            init.Engine!,
                                            init.AgentSource,
                                            init.Members,
                                            init.ScreenMembers
                                        )
                                    )
                                )(
                                    new ContextInit(
                                        options.ContextOwner?.Name ?? E2E.Context.DefaultName,
                                        string.IsNullOrWhiteSpace(options.TargetName)
                                            ? options.EnginePlatform
                                            : options.TargetName,
                                        app,
                                        screen,
                                        () => agent,
                                        ContextMembers(),
                                        locatorEngine,
                                        ScreenMembersOf
                                    )
                                )
                        )
                        : (
                            memberSpec?.ContextFactory
                            ?? (
                                init => new Context(
                                    init.Name,
                                    init.Target,
                                    init.App,
                                    init.Screen,
                                    init.AgentSource,
                                    init.Members
                                )
                            )
                        )(
                            new ContextInit(
                                options.ContextOwner?.Name ?? E2E.Context.DefaultName,
                                string.IsNullOrWhiteSpace(options.TargetName)
                                    ? options.EnginePlatform
                                    : options.TargetName,
                                app,
                                screen,
                                () => agent,
                                ContextMembers()
                            )
                        )
                ).WithPlatform(options.EnginePlatform),
                Services = options.Services,
                CancellationToken = budget.Token,
            };
            context.Context.ExtensionMetadata = () => Extension()?.Metadata;
            // A context another one made is owned by what made it; the test's own gets its owner once the attempt's guests exist.
            if (options.ContextOwner is { } owned)
            {
                context.Context!.Owner = owned;
            }

            // The session that launches a serial group only takes the group's screens: the group's trace is read from its attempt record, once the group is decided.
            var keep = options.LaunchesSerialGroup
                ? null
                : RecordingModes.AttemptKeep(options.Trace.Mode, options.Attempt - 1);
            var trace = new TraceOutput(
                keep,
                attemptDir,
                (options.Cache as FileStepCache)?.CacheDirectory,
                options.RerunDir
            );
            var hold = options.Registry is { } registry ? SecretRegistry.Hold(registry) : null;
            try
            {
                var session = new E2ESession(
                    scope,
                    timeout,
                    budget,
                    app,
                    browser,
                    agent,
                    screen,
                    context,
                    ErrorRedaction.Install(screen.Redact),
                    options.DebugOutput
                )
                {
                    Clock = options.Clock,
                    _cancelsOnClose = options.CancelsOnClose,
                    _sharesSoftFailures = options.SoftFailures is not null,
                    _video = video,
                    _engineSessions = engineSessions,
                    _ownedWorker = OwnsWorker(options, workerEngineSessions) ? engineSessions : null,
                    _launched = launched,
                    _sharesLaunch = options.Shared is not null,
                    _trace = trace,
                    _appLog = appLog,
                    _filePrefix = options.Shared is null ? "" : attemptId + "-",
                    _sharedAppLog = sharedAppLog,
                    _sessions = options.Sessions,
                    _credentials = hold,
                    _holdSecrets = options.HoldSecrets,
                    _config = options.Config,
                    _events = events,
                    _earlyTraces = options.EarlyTraces,
                    _testTimeout = options.TestTimeout,
                    _attemptTimeout = attemptTimeout,
                    _newAttemptTimeout = NewAttemptTimeout,
                    _openToken = cancellationToken,
                    _failOnAppError = options.FailOnAppError,
                    _failOnAppErrorFromTest = options.FailOnAppErrorFromTest,
                };
                // The test's own context carries storage too (upstream's ContextBase.storage); a launched context's is set again when it opens.
                context.Context!.SetStorage(
                    new ContextStorage(
                        session,
                        Sessions.StorageIdentity(
                            new SessionIdentity(
                                scope.TargetName,
                                scope.EngineName,
                                scope.EngineVersion,
                                scope.EnginePlatform,
                                scope.AppIdentity
                            )
                        ),
                        scope.TargetName,
                        scope.EngineName
                    )
                );
                if (options.OffersGuests)
                {
                    // The contexts the test makes beside its own: their steps are recorded with its own, and the attempt ends them.
                    AttemptGuestSessions? guests = null;
                    if (options.OffersGuests)
                    {
                        guests = new AttemptGuestSessions(
                            scope.Steps,
                            () => scope.Artifacts?.Sink,
                            new AttemptGuestOptions
                            {
                                Keep = recording?.Keep,
                                // A serial member's sessions share one directory with the other members', so each names its files with its own attempt.
                                Trace = trace.Keep,
                                FilePrefix = options.Shared is null ? "" : attemptId + "-",
                                CleanupTimeout = Bounded(options.CleanupTimeout)
                                    ? options.CleanupTimeout
                                    : Timeout.InfiniteTimeSpan,
                            }
                        );
                        session._guests = guests;

                        // The replay cache of each context's agent steps, keyed by the context's name, which settles with this attempt's own recordings.
                        if (cacheOn)
                        {
                            session._contextRecordings = new ContextRecordings(
                                new AttemptCacheIdentity(
                                    cacheConfig,
                                    projectRoot,
                                    options.Attempt - 1,
                                    scope.TestTitle,
                                    new CacheTargetIdentity(
                                        scope.TargetName,
                                        scope.EnginePlatform,
                                        scope.EngineName,
                                        scope.ReplayAppIdentity
                                    )
                                )
                            );
                        }

                        // The contexts the test makes beside its own are opened on its worker, as seats of these guests.
                        session._testLaunch = new TestLaunch(
                            options,
                            new TestLaunchHosting(
                                guests.Offer,
                                options.Sessions?.Listed ?? [],
                                engineSessions,
                                env,
                                (key, placed, destination, overrides) =>
                                    session._contextRecordings?.Cache(
                                        key,
                                        placed,
                                        destination is not null ? destination.ReplayTarget?.Invoke(overrides)
                                            : overrides is null || options.ReplayAppIdentityOf is not { } replay ? null
                                            : new CacheTargetIdentity(
                                                scope.TargetName,
                                                scope.EnginePlatform,
                                                scope.EngineName,
                                                replay(overrides)
                                            )
                                    ),
                                options.ResolveTarget,
                                options.ReserveHost,
                                options.RunEnvironment ?? env,
                                softFailures,
                                cause =>
                                {
                                    lock (session._cleanupErrors)
                                    {
                                        session._cleanupErrors.Add(cause);
                                        session.CleanupFailed = true;
                                    }
                                },
                                options.OnLaunchNotice
                            ),
                            () => session._failOnAppError
                        );
                    }

                    session._publishedAttempt = new PublishedAttempt
                    {
                        AttemptId = scope.AttemptId,
                        Output = events?.Output,
                        SetTimeout = options.OffersGuests ? session.SetTimeoutOf(attemptTimeout) : null,
                        Step = options.OffersGuests ? session.AttemptStep : null,
                        ToPass = options.Config?.ToPass,
                        AssertionTimeout = options.AssertionTimeout,
                        PollIntervals = options.Config?.PollIntervals,
                        RecordSecondaryError = session.RecordSecondaryError,
                        IsRuntimeSkip = session.IsSkipOfTest,
                        Budget = budget,
                        Polls = new PollScope("the test body"),
                    };
                    session._published = Attempts.PublishAttempt(session._publishedAttempt);
                }

                events?.Started();
                if (options.OffersGuests)
                {
                    // Last, so nothing after it can throw and leave the attempt registered with no session to end it.
                    session._strayAttempt = StrayRejections.Attempt(scope.TestTitle, scope.AttemptId, session.OnStray);
                }

                return session;
            }
            catch
            {
                hold?.Dispose();
                throw;
            }
        }
        catch
        {
            // The attempt never took ownership, so release what it started, and stop sharing what its scope learned.
            created?.ReleaseSessionLedger();
            // A launch that fails ends what it opened; onCleanupFailure hears when that fails too, and the launch's own error is still the one thrown.
            try
            {
                if (options.Shared is null)
                {
                    await engineSessions.EndAttemptAsync(launched, attemptId).ConfigureAwait(false);
                }
            }
#pragma warning disable CA1031 // Reported to the host, which retires itself; the launch's own error is the one thrown.
            catch (Exception cleanupFailure)
#pragma warning restore CA1031
            {
                onCleanupFailure?.Invoke(EngineSessions.CleanupError(cleanupFailure));
            }

            // The worker this launch started for itself goes with it; one the host supplied, or the host's prepared engines own, is not this launch's.
            if (OwnsWorker(options, workerEngineSessions))
            {
                await engineSessions.DisposeAsync(onFailure: onCleanupFailure).ConfigureAwait(false);
            }

            budget.Dispose();
            timeout.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Builds the replay cache of this made context's agent steps, once its session is open (upstream's <c>createCache</c> of <c>launchSession</c>).
    /// Call it before the context is handed out.
    /// </summary>
    internal void CreateCache(Func<AgentCacheContext?> createCache) => _scope.AgentCache = createCache();

    /// <summary>Whether an exception is the skip of the running test: the one this session recorded, or the host's own (upstream's <c>isRuntimeSkip</c>).</summary>
    internal bool IsSkipOfTest(Exception thrown) => RuntimeSkip is not null || IsRuntimeSkip?.Invoke(thrown) == true;

    /// <summary>
    /// <c>Step</c> for this attempt, which records on its steps. A skip thrown inside a step leaves the step passed, and the step is cut with the
    /// phase it runs in, since its body may wait on something no engine call cuts. Upstream's <c>attemptStep</c> (<c>internal/skip.ts</c>).
    /// </summary>
    private Task<object?> AttemptStep(string title, Func<Task<object?>> body) =>
        _scope.Steps.GroupAsync(
            title,
            body,
            new StepGroupOptions { PassesThrough = IsSkipOfTest, Signal = _budget.Token }
        );

    /// <summary>A later member of a serial group began executing on this shared session (<c>test-started</c>, with the group's <c>SerialId</c>).</summary>
    internal void StartSerialMember(string title, string? method, bool? failOnAppError = null, bool fromTest = false)
    {
        // Each member of a serial group is checked on its own uncaught errors (upstream's per-member app log store) and opens its own guests.
        if (failOnAppError is { } option)
        {
            _failOnAppError = option;
            _failOnAppErrorFromTest = fromTest;
        }

        // A member's app.logs and app.errors start empty; what the app logged since the member before waits as the trace's alone.
        _scope.Steps.AppLogs.Reset();
        _appLog?.Route((appEvent, at) => _scope.Steps.RecordAppEvent(appEvent, at));
        _guests?.BeginSerialMember();
        AppErrorAtBody = false;
        _events?.MemberStarted(title, method);
    }

    /// <summary>
    /// Names this session's attempt in the flow of the caller, for a later test of a serial group that shares the session: its setup does not start
    /// a session, so nothing else reserves the slot a host the test body launches finds its attempt through. .NET-only (upstream keeps one slot per process).
    /// Call it from a method that is not async, so the slot belongs to the flow of the test body that follows.
    /// </summary>
    internal void HandOverAttempt()
    {
        if (_publishedAttempt is null)
        {
            return;
        }

        // The new member's body ends on its own: what it leaves running on the guests it opened is abandoned at its first settle, as the first member's was.
        Interlocked.Exchange(ref _bodyEnded, 0);
        var previous = _published;
        Attempts.Reserve();

        // Each member of a serial group is an attempt of its own, with its own timeout counted from its start (upstream creates an AttemptTimeout per attempt).
        // The previous member's attempt ends with it: what it left running cannot move the new member's timeout.
        if (_newAttemptTimeout is { } create)
        {
            lock (_timeoutGate)
            {
                var attemptTimeout = create();
                _attemptTimeout?.End();
                _attemptTimeout = attemptTimeout;
                _ = _scope.Steps.TimedBy(attemptTimeout);
                if (_testTimeout > TimeSpan.Zero && _testTimeout != Timeout.InfiniteTimeSpan)
                {
                    attemptTimeout.Set(_testTimeout);
                }

                _publishedAttempt = _publishedAttempt with { SetTimeout = SetTimeoutOf(attemptTimeout) };
            }
        }

        // Each member's body owns the polls it starts.
        _publishedAttempt = _publishedAttempt with { Polls = new PollScope("the test body") };
        _published = Attempts.PublishAttempt(_publishedAttempt);
        previous?.Dispose();
    }

    /// <summary>
    /// Captures the engine's state and stages it under <paramref name="name"/> with the secret values this session learned, to be saved
    /// when the setup test passes. Upstream's <c>session.save(name)</c> fixture. Fails with <c>SESSION_CONTRACT</c> outside a setup test,
    /// for a name the setup did not declare, or for a name saved twice, and with <c>UNSUPPORTED_CAPABILITY</c> on a handle with no
    /// storage. Assert that the sign-in worked before you save: the state is saved as it is.
    /// </summary>
    internal async Task SaveSessionAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_sessions?.Staging is not { } staging)
        {
            throw new TestException("SESSION_CONTRACT", "session.save() is only available in a setup test");
        }

        if ((_scope.EngineCapabilities & EngineCapabilities.State) == 0)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"target \"{_scope.TargetName}\" has no engine storage capability for session.save()"
            );
        }

        // Upstream's `steps.run('session', 'session.save', name, ...)`.
        await _scope
            .Steps.RunAsync(StepKind.Session, "session.save", name, async () =>
            {
                await StageSessionAsync(staging, name, cancellationToken).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    private async Task StageSessionAsync(SessionStaging staging, string name, CancellationToken cancellationToken)
    {
        // The action timeout ends the call through its own token, so the engine tells a timeout from the caller stopping (OperationContext.TimeoutSignal).
        using var timeout = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _scope.Token(),
            timeout.Token
        );
        if (Bounded(_scope.ActionTimeout))
        {
            timeout.CancelAfter(_scope.ActionTimeout);
        }

        var state = await _scope
            .Target.CaptureState!(OperationContext.Test with { Signal = linked.Token, TimeoutSignal = timeout.Token })
            .ConfigureAwait(false);
        // A state that arrives after the call was cut is not saved (upstream's `if (signal.aborted) throw`).
        linked.Token.ThrowIfCancellationRequested();
        staging.Stage(name, state, Secrecy.CarriedSecrets(_scope, _config?.AllSecrets ?? []));
    }

    /// <summary>
    /// Moves the action, assertion, and lifecycle timeouts of the operations that start from now on, for an <c>@e2e-dev/core</c> session's
    /// <c>setDefaultTimeout</c>. A running operation keeps the deadline it started with. Upstream's <c>LocatorEngine.setDefaultTimeouts</c> with
    /// the <c>fixtureContext</c> timeouts, read as getters.
    /// </summary>
    internal void SetDefaultTimeouts(TimeSpan timeout)
    {
        Screen.Engine.SetDefaultTimeouts(timeout, timeout, timeout);
        BrowserCore.SetDefaultTimeouts(timeout, timeout, timeout);
        _scope.ActionTimeout = timeout;
    }

    /// <summary>
    /// Captures the engine's state and the secret values this session learned, in memory. What an <c>@e2e-dev/core</c> session's
    /// <c>saveState()</c> reads off the attempt. Fails with <c>UNSUPPORTED_CAPABILITY</c> on a handle with no storage capability.
    /// </summary>
    internal async Task<SavedSession> CaptureStateAsync(CancellationToken cancellationToken = default)
    {
        if ((_scope.EngineCapabilities & EngineCapabilities.State) == 0)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"engine {_scope.EngineName} has no storage capability, so a session on it cannot be saved"
            );
        }

        // The action timeout ends the call through its own token, so the engine tells a timeout from the caller stopping (OperationContext.TimeoutSignal).
        using var timeout = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _scope.Token(),
            timeout.Token
        );
        if (Bounded(_scope.ActionTimeout))
        {
            timeout.CancelAfter(_scope.ActionTimeout);
        }

        var state = await _scope
            .Target.CaptureState!(
                OperationContext.Test with
                {
                    Screen = OperationContext.FirstScreen,
                    Signal = linked.Token,
                    TimeoutSignal = timeout.Token,
                }
            )
            .ConfigureAwait(false);
        return new SavedSession(state, Secrecy.CarriedSecrets(_scope, _config?.AllSecrets ?? []));
    }

    /// <summary>Whether this session's engine can capture and restore its storage, which <c>context.storage</c> needs.</summary>
    internal bool HasStorageCapability =>
        _scope.Target.CaptureState is not null && _scope.Target.RestoreState is not null;

    /// <summary>
    /// Replaces this session's current state with <paramref name="saved"/>, adopting the secrets it carries into this
    /// session's ledger before the engine has it, as the restored app can echo a value this context never configured.
    /// What <c>context.storage.set()</c> reads. Fails with <c>UNSUPPORTED_CAPABILITY</c> on a session with no storage hooks.
    /// </summary>
    internal async Task RestoreStateAsync(SavedSession saved, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (_scope.Target.RestoreState is not { } restore)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"engine {_scope.EngineName} has no storage capability, so a session on it cannot restore storage"
            );
        }

        Secrecy.AdoptSecrets(_scope, saved.Secrets);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _scope.Token());
        if (Bounded(_scope.ActionTimeout))
        {
            linked.CancelAfter(_scope.ActionTimeout);
        }

        var operation = OperationContext.Test with { Screen = OperationContext.FirstScreen, Signal = linked.Token };
        await ReplacingPageAsync(() => restore(saved.State, operation), linked.Token).ConfigureAwait(false);
    }

    /// <summary>Discards this session's cookies, storage, and history, without reopening the app. What <c>context.storage.clear()</c> reads.</summary>
    internal async Task ResetStorageAsync(CancellationToken cancellationToken = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _scope.Token());
        if (Bounded(_scope.ActionTimeout))
        {
            linked.CancelAfter(_scope.ActionTimeout);
        }

        var operation = OperationContext.Test with { Screen = OperationContext.FirstScreen, Signal = linked.Token };
        await ReplacingPageAsync(() => _scope.Target.App.ResetAsync(operation), linked.Token).ConfigureAwait(false);
    }

    /// <summary>How long a listing of the screens may hold up a call that replaces the page. Upstream's <c>SHOWN_SCREEN_BUDGET_MS</c>.</summary>
    private static readonly TimeSpan ShownScreenBudget = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Runs a call that replaces the page, ending what a running recording covers before it. A refusal that left the same screen shown takes
    /// that back. Upstream's <c>replacingPage</c> (<c>run/app.ts</c>).
    /// </summary>
    private async Task ReplacingPageAsync(Func<Task> replace, CancellationToken cancellationToken)
    {
        if (Recordings.RecordedPageEnding(_scope.Target) is not { } pageStayed)
        {
            await replace().ConfigureAwait(false);
            return;
        }

        var shown = await ShownScreenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await replace().ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (
                ErrorSerializer.Classify(cause).Code is "SESSION_INVALID" or "UNSUPPORTED_CAPABILITY"
                && shown is not null
                && shown == await ShownScreenAsync(cancellationToken).ConfigureAwait(false)
            )
            {
                pageStayed();
            }

            throw;
        }
    }

    /// <summary>The active screen's id, or null where the screens cannot be listed in time. Upstream's <c>shownScreen</c>.</summary>
    private async Task<string?> ShownScreenAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(ShownScreenBudget);
        try
        {
            var operation = OperationContext.DiagnosticCall(OperationContext.Test with { Timeout = ShownScreenBudget });
            var screens = await _scope
                .Target.Windows.ListAsync(operation with { Signal = linked.Token })
                .WaitAsync(linked.Token)
                .ConfigureAwait(false);
            return screens.FirstOrDefault(screen => screen.Active)?.Id;
        }
#pragma warning disable CA1031 // Upstream reads a listing that fails as no screen.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>Runs one <c>context.storage.*</c> call as a recorded step of this session, as upstream's <c>steps.run('app', …)</c> does.</summary>
    internal Task<T> RunStorageStepAsync<T>(string api, Func<Task<T>> body) =>
        _scope.Steps.RunAsync(StepKind.App, api, "", body);

    /// <summary>As <see cref="RunStorageStepAsync{T}"/>, for a call that returns nothing.</summary>
    internal Task RunStorageStepAsync(string api, Func<Task> body) =>
        _scope.Steps.RunAsync(StepKind.App, api, "", body);

    /// <summary>
    /// Ends a setup test's attempt: when it passed, fails with <c>SESSION_CONTRACT</c> if it left a declared session unsaved, and otherwise
    /// writes each staged session to the run's store. A failed attempt saves nothing. Does nothing for a test that is not a setup test.
    /// </summary>
    internal async Task FinishSetupAsync(bool passed, CancellationToken cancellationToken = default)
    {
        if (_sessions is not { Staging: { } staging } plan || !passed)
        {
            return;
        }

        var missing = staging.Missing();
        if (missing.Count > 0)
        {
            throw new TestException(
                "SESSION_CONTRACT",
                $"setup must save each declared session exactly once; missing: [{string.Join(", ", missing)}]"
            );
        }

        foreach (var (name, saved) in staging.Entries())
        {
            await plan.Store.SaveAsync(name, plan.Identity, saved, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Ends <c>expect.soft</c> collection and returns one <c>ASSERTION_FAILED</c>
    /// for every failure kept since the session started, or null. Call it when
    /// the test body settles and fail the test with the result. Later soft
    /// matchers throw as hard ones would.
    /// </summary>
    public TestException? CloseSoftFailures() => _sharesSoftFailures ? null : Screen.SoftFailures.Close();

    /// <summary>The signal the test's own timeout cancels.</summary>
    internal CancellationToken TimeoutSignal => _timeout.Token;

    /// <summary>Every secret value this session's ledger knows, the configured ones included: what a storage Blob remembers beside its bytes.</summary>
    internal IReadOnlyList<(string Name, string Value)> LedgerEntries() => _scope.Entries();

    /// <summary>Whether this session's budget signal has aborted, which ends its settlement when it closes. A disposed budget reads as aborted, as its token refuses to be read.</summary>
    internal bool BudgetCancelled
    {
        get
        {
            try
            {
                return _scope.Token().IsCancellationRequested;
            }
#pragma warning disable CA1031 // A disposed budget is an aborted one; its token throws the close's own error instead of answering.
            catch (Exception)
#pragma warning restore CA1031
            {
                return true;
            }
        }
    }

    /// <summary>
    /// Completes when a task nobody observed faults while this attempt is in flight: a running body is cut with it, as a timeout cuts it
    /// (upstream's <c>cutBody</c> of <c>strayFailure</c>).
    /// </summary>
    internal Task StrayLanded
    {
        get
        {
            lock (_strayGate)
            {
                return _strays.IsEmpty
                    ? (
                        _strayLanded ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
                    ).Task
                    : Task.CompletedTask;
            }
        }
    }

    /// <summary>Takes the first stray rejection that landed and has not been taken, which the cut body fails with.</summary>
    internal Exception? TakeStray() => _strays.TryDequeue(out var cause) ? cause : null;

    private CancellationTokenRegistration _targetFailed;

    /// <summary>
    /// Cuts the test when its target fails, as upstream interrupts the test running: its operations are cancelled, and the attempt fails with
    /// the target's error (.NET-only shape: a test framework owns the run, so the test fails where upstream's ends interrupted).
    /// </summary>
    internal void CutOnTargetFailure(TargetFailures failures, string target) =>
        _targetFailed = failures
            .SignalFor(target)
            .Register(() =>
            {
                if (failures.ErrorFor(target) is { } error)
                {
                    OnStray(error);
                    _ = _budget.AbortAsync();
                }
            });

    private void OnStray(Exception cause)
    {
        lock (_strayGate)
        {
            _strays.Enqueue(cause);
            _strayLanded?.TrySetResult();
            _strayLanded = null;
        }
    }

    /// <summary>The error a body the test's own timeout cut short fails with (upstream's <c>TestTimeoutError</c>).</summary>
    internal TestException TestTimeoutError() =>
        TimeoutFailure(_attemptTimeout?.Timeout ?? _testTimeout, null, IsHosted);

    /// <summary>
    /// Stops what the body left in flight on the hosts and sessions it opened, however it ended: an opening under way is cancelled and a session with a
    /// step still running is closed. A timeout cuts the test's own steps at once, and a session's must not go on driving the app through teardown.
    /// Upstream's <c>guests.quiesce()</c> after the body (<c>run/execute.ts</c>).
    /// </summary>
    internal Task QuiesceGuestsAsync() => _guests?.QuiesceAsync() ?? Task.CompletedTask;

    /// <summary>Stored at launch for <see cref="RequireFailOnAppError"/>, which runs once the session exists and its handle reports errors.</summary>
    private bool _failOnAppError;

    private bool _failOnAppErrorFromTest;

    /// <summary>Whether this session's target session reports the app's uncaught errors, for an adapter that checks a serial member's own option.</summary>
    internal bool ReportsErrors => _launched.Target.ReportsErrors;

    /// <summary>
    /// Refuses an attempt that fails on the app's uncaught errors when its session reports none, once the handle opened; a test would otherwise
    /// pass whatever the app threw (upstream's <c>requireAppErrors</c>).
    /// </summary>
    internal void RequireFailOnAppError() =>
        AppErrors.RequireAppErrors(
            _scope.TargetName,
            _scope.EngineName,
            _failOnAppError,
            _failOnAppErrorFromTest,
            TestTitle,
            TestFile,
            ReportsErrors
        );

    /// <summary>The name of the engine this session's target runs.</summary>
    internal string EngineName => _scope.EngineName;

    /// <summary>The test's title, as the session reports it.</summary>
    internal string TestTitle => _scope.TestTitle;

    /// <summary>The file the test is reported in, or null.</summary>
    internal string? TestFile => _scope.TestFile;

    /// <summary>Whether an uncaught app error was found when this attempt's body ended; its final app error reports the phase <c>body</c>.</summary>
    internal bool AppErrorAtBody { get; private set; }

    /// <summary>
    /// Notes that an uncaught app error was found when this attempt's body ended: the app error implicates the unconfirmed recordings, and
    /// passing checks later (in teardown) confirm nothing (upstream's <c>verifiedAtAppError</c> and <c>implicatesUnconfirmed</c>).
    /// </summary>
    internal void NoteAppErrorAtBody()
    {
        AppErrorAtBody = true;
        _scope.NoteAppError();
        _scope.Implicate();
        _scope.Steps.FreezeLastVerified();
    }

    /// <summary>The failure of a test <c>failOnAppError</c> fails, over the test's own app log and every context it made (upstream's <c>uncaughtAppErrorFailure</c>).</summary>
    internal TestException? UncaughtAppErrorFailure()
    {
        var stores = new List<AppLogStore> { _scope.Steps.AppLogs };
        if (_guests is { } guests)
        {
            stores.AddRange(guests.AppLogStores());
        }

        return AppErrors.UncaughtAppErrorFailure(stores);
    }

    /// <summary>Closes the contexts the test made and left open, before the final <c>failOnAppError</c> check, so an error one reports as it closes counts.</summary>
    internal Task CloseGuestsAsync() => _guests?.CloseAllAsync() ?? Task.CompletedTask;

    /// <summary>
    /// Fails what the test body left running, once, when it ends, however it ended: its steps, then those of the contexts it made, then its polls,
    /// which is the order their errors come back in. The steps are cancelled and waited for within the cleanup timeout, so teardown starts with none of
    /// them running. A later call returns nothing. Upstream's <c>abandonNotAwaited</c> (<c>run/execute.ts</c>).
    /// </summary>
    private async Task<IReadOnlyList<Exception>> AbandonNotAwaitedAsync()
    {
        if (Interlocked.Exchange(ref _bodyEnded, 1) != 0)
        {
            return [];
        }

        // A poll is cancelled alone; left alone, its timeout would fail whatever ran then.
        var pollsNotAwaited = _publishedAttempt?.Polls?.Close();
        // A rejection that landed while the body ran is the test's first failure, as it cuts the body upstream.
        List<Exception> abandoned = [];
        while (TakeStray() is { } stray)
        {
            abandoned.Add(stray);
        }

        // A step the test's own timeout cut is still ending: it was not left un-awaited.
        var stepsNotAwaited = TimeoutSignal.IsCancellationRequested ? null : _scope.Steps.AbandonRunning();
        if (stepsNotAwaited is not null)
        {
            abandoned.Add(stepsNotAwaited);
        }

        if (_guests is { } guests)
        {
            abandoned.AddRange(await guests.AbandonRunningAsync().ConfigureAwait(false));
        }

        if (stepsNotAwaited is not null)
        {
            try
            {
                await _budget.AbortBodyAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // A cancellation callback that throws must not replace the body's outcome; upstream reports it apart too.
            catch (Exception callback)
#pragma warning restore CA1031
            {
                RecordSecondaryError(callback);
            }

            var settled = _scope.Steps.SettleAbandonedAsync();
            _ = settled.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            _ = await Task.WhenAny(settled, Task.Delay(_scope.CleanupTimeout)).ConfigureAwait(false);
            // Teardown gets a signal of its own, as upstream's enter('afterEach') gives it: an adapter's derived teardown runs before the adapter
            // enters its teardown budget, and must still drive the app.
            _ = _budget.Enter(_openToken);
        }

        if (pollsNotAwaited is not null)
        {
            abandoned.Add(pollsNotAwaited);
        }

        // A task the body faulted and never awaited reports once it is collected, which .NET waits for; upstream's wait for the microtasks to drain.
        StrayRejections.CollectFor(AttemptId);
        while (TakeStray() is { } after)
        {
            abandoned.Add(after);
        }

        // Last, so that the wait hides nothing the body left running: what a matcher must finish before the teardown (upstream's `bodyPolls.settle()`).
        if (_publishedAttempt?.Polls is { } bodyPolls)
        {
            await bodyPolls.SettleAsync().ConfigureAwait(false);
        }

        return abandoned;
    }

    /// <summary>
    /// The end of a body that threw: what it left running is noted beside its error, never in place of it. A skip keeps its verdict alone, and a body
    /// its own timeout cut is charged with nothing more, since it may have been awaiting what still runs. Upstream's <c>mainWork</c> catch.
    /// </summary>
    internal async Task NoteNotAwaitedAsync(Exception cause)
    {
        var timedOut = TimeoutSignal.IsCancellationRequested;
        var notAwaited = await AbandonNotAwaitedAsync().ConfigureAwait(false);
        if (timedOut || cause is SkipException || IsSkipOfTest(cause))
        {
            return;
        }

        foreach (var error in notAwaited)
        {
            RecordSecondaryError(error);
        }
    }

    /// <summary>
    /// Collects a failure the engine holds from a path no step awaited (a route or dialog handler), within the cleanup budget, and
    /// throws it as it was so its code is kept. An adapter calls it when the test body has settled, then again after the teardown, before
    /// the verdict. Upstream's <c>settleAttempt</c>.
    /// </summary>
    public async Task SettleAttemptAsync(CancellationToken cancellationToken = default)
    {
        // The first call is the body's end: what it left running fails the test, and is cut before teardown starts.
        var bodyEnd = Volatile.Read(ref _bodyEnded) == 0;
        var notAwaited = await AbandonNotAwaitedAsync().ConfigureAwait(false);
        if (notAwaited.Count > 0)
        {
            // The attempt's own settle still runs; the first of the errors is the test's, and the settle's own failure is secondary.
            try
            {
                await SettleOwnAsync(cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The test fails with what the body left running.
            catch (Exception secondary)
#pragma warning restore CA1031
            {
                notAwaited[0].Data["secondary"] = secondary.GetType().Name;
            }

            // Upstream's `moreNotAwaited`: the rest are told beside the first.
            foreach (var more in notAwaited.Skip(1))
            {
                RecordSecondaryError(more);
            }

            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(notAwaited[0]).Throw();
        }

        await SettleOwnAsync(cancellationToken).ConfigureAwait(false);

        // A later settle (after the teardown): a task that faulted during a hook fails the test too.
        if (!bodyEnd && _strayAttempt is not null)
        {
            StrayRejections.CollectFor(AttemptId);
            if (TakeStray() is { } late)
            {
                throw late;
            }
        }
    }

    /// <summary>
    /// Lends the engine session this one launched to a serial group attempt (upstream's <c>launchSession</c> of <c>runSerialAttempt</c>, which launches no
    /// attempt of its own around it): this session stops owning it, so releasing this session leaves it open, and the group's host closes it with
    /// <see cref="EngineSessions"/>.
    /// </summary>
    internal LaunchedSession LendLaunch()
    {
        _sharesLaunch = true;
        return _launched;
    }

    /// <summary>The engine side of this session, which closes a session it lent (<see cref="LendLaunch"/>).</summary>
    internal EngineSessions EngineSessions => _engineSessions;

    private Task SettleOwnAsync(CancellationToken cancellationToken) =>
        _engineSessions.SettleAttemptAsync(_launched, cancellationToken);

    /// <summary>
    /// Writes verified acts and evicts the unverified ones this attempt recorded or
    /// replayed. A passed or skipped attempt confirms only what a later check verified.
    /// An act that missed the cache and never passed leaves its key alone. An entry a
    /// verified replay finished, or one that already holds the same flow, is not
    /// rewritten. A model outage leaves existing entries in place, unless a failure on the app implicated them too. A cancelled
    /// <paramref name="cancellationToken"/> writes nothing.
    /// </summary>
    public void Complete(Exception? error = null, CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _state, 1, 0) != 0)
        {
            return;
        }

        _scope.Debug.Record("test.body", System.Diagnostics.Stopwatch.GetElapsedTime(_bodyStarted).TotalMilliseconds);
        try
        {
            Commit(error, cancellationToken);
        }
        finally
        {
            EndAttempt();
            Volatile.Write(ref _state, 2);
        }
    }

    /// <summary>The phase the attempt's verdict failed in (upstream's <c>failurePhase</c>): <c>beforeEach</c>, <c>body</c>, or <c>afterEach</c>. Null leaves the error without a phase.</summary>
    internal string? FailurePhase { get; set; }

    /// <summary>Records a hook that failed after the body (a failed <c>[TearDown]</c>), which the report tells as an <c>afterEach</c> secondary error beside the body's error.</summary>
    internal void RecordHookFailure(Exception failure) => _hookErrors.Add(failure);

    /// <summary>
    /// Ends one member of a serial group that shares this session: takes the steps, app log, and secondary errors the member recorded since the one before it
    /// into its own record (upstream's <c>SerialMemberRecord</c>). <paramref name="error"/> is what ended the member, and <paramref name="predecessorFailed"/> says a
    /// failed member before it kept it from running. The session stays open for the next member.
    /// </summary>
    internal void FinishSerialMember(
        string title,
        string? method,
        Exception? error,
        bool predecessorFailed,
        SourceLocation? source,
        CancellationToken cancellationToken
    )
    {
        var index = _serialMembers.Count;
        var startedAt = _memberStartedAt ?? _scope.StartedAt;
        var now = DateTimeOffset.UtcNow;
        // What a shared session's app logs from here waits for the next member, as the trace's alone: this member's app.logs is done, and the next
        // member's starts empty.
        _appLog?.Route(null, traceOnly: true);
        _scope.Steps.AppLogs.Close();
        var verdict = predecessorFailed ? null : VerdictOf(error, cancellationToken);
        var status = predecessorFailed ? AttemptStatus.Skipped : StatusOf(error, cancellationToken);
        var failed = status is not (AttemptStatus.Passed or AttemptStatus.Skipped);
        var steps = StepRecords.Skip(_memberStepsFrom).ToList();
        // A response body is kept only with the member's own trace (upstream drops it in each member's attempt).
        if (!(_trace is { Keep: { } memberKeep } && RecordingModes.Keeps(memberKeep, status)))
        {
            _scope.Steps.DropDiscardedResponseBodies(steps);
        }

        _scope.Steps.ResetNetworkQuotas();

        var log = _scope.Steps.AppLog().Skip(_memberLogFrom).ToList();
        var secondary = SecondaryErrorsSnapshot().Skip(_memberSecondaryFrom).ToList();
        ReportSkip? skip = null;

        // A failure outranks the skip; the reason stays beside it (upstream keeps the runtime skip on a failed attempt).
        if (status == AttemptStatus.Skipped || (failed && RuntimeSkip is not null))
        {
            // The failed member this one skipped for, when the group recorded it, so the reason names its test (upstream's
            // `predecessorFailed(member)`; here the failed member is the one the group already recorded).
            var failedMember = _serialMembers.Find(entry =>
                entry.Member.Status is not (AttemptStatus.Passed or AttemptStatus.Skipped)
            );
            skip = predecessorFailed
                ? Serial.PredecessorFailed(failedMember?.Title)
                : new ReportSkip(
                    Skip.RuntimeSkipCause(RuntimeSkip?.Cause),
                    TextRules.RecordedText(
                        RuntimeSkip?.Reason ?? error?.Message ?? "skipped",
                        _scope.Redactor.Redact,
                        TextRules.MaxSkipReasonBytes
                    )
                );
        }

        var testId = _scope.TestFile is { Length: > 0 } file
            ? Ids.TestId(file, [method ?? title])
            : Ids.Sha256Hex(title);
        var member = new ReportSerialMember
        {
            Id = _scope.AttemptId + ":member:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Index = index,
            TestId = testId,
            Status = status,
            StartedAt = startedAt,
            DurationMs = (long)(now - startedAt).TotalMilliseconds,
            Steps = steps,
            AppLog = log,
            Error =
                failed && verdict is not null
                    ? ReportError.Of(
                        ErrorSerializer.Serialize(verdict, _scope.ProjectRoot, _scope.Redactor.Redact),
                        FailurePhase
                    )
                    : null,
            Failure = failed && !_serialMembers.Exists(entry => entry.Member.Failure is not null) ? _evidence : null,
            Skip = skip,
            SecondaryErrors =
            [
                .. secondary.Select(cause =>
                    ReportError.Of(ErrorSerializer.Serialize(cause, _scope.ProjectRoot, _scope.Redactor.Redact), "body")
                ),
            ],
        };
        _serialMembers.Add(new SerialMemberEntry(title, method, member, source));

        // A skip the member made is its own: the next member starts without it.
        RuntimeSkip = null;
        _memberStepsFrom += steps.Count;
        _memberLogFrom += log.Count;
        _memberSecondaryFrom += secondary.Count;
        _memberStartedAt = now;
    }

    /// <summary>
    /// The secondary errors so far, for an outcome told before the session closes (upstream's <c>secondaryErrors</c> of a test's outcome). The
    /// report keeps them, and the close returns only the ones recorded after.
    /// </summary>
    internal IReadOnlyList<Exception> TellSecondaryErrors()
    {
        var told = SecondaryErrorsSnapshot();
        _secondaryTold = told.Count;
        return told;
    }

    private List<Exception> SecondaryErrorsSnapshot()
    {
        lock (_secondaryErrors)
        {
            return [.. _secondaryErrors];
        }
    }

    /// <summary>Records the last failed assertion of a poll its phase timeout cut, which the report tells as a <c>body</c> secondary error beside the timeout (upstream's <c>recordSecondaryError</c>).</summary>
    internal void RecordSecondaryError(Exception failure)
    {
        lock (_secondaryErrors)
        {
            _secondaryErrors.Add(failure);
        }
    }

    /// <summary>
    /// Gives the session no test timeout of its own (<see cref="Timeout.InfiniteTimeSpan"/>), for an attempt whose code a timeout of its own bounds: a suite hook's
    /// short attempt (upstream's <c>AttemptBudget</c> there is given the hook's deadline by <c>budget.enter</c>). False once the attempt ended.
    /// </summary>
    internal bool SetAttemptTimeout(TimeSpan timeout)
    {
        lock (_timeoutGate)
        {
            return _attemptTimeout?.Set(timeout) ?? false;
        }
    }

    /// <summary>The deadline that caps the screen's and the browser's steps now (upstream's <c>AttemptBudget.shiftDeadline</c> and <c>enter</c>, which the port keeps on the session).</summary>
    internal void SetBudgetDeadline(Deadline? deadline)
    {
        _budget.Deadline = deadline;
        Screen.BudgetDeadline = deadline;
        BrowserCore.BudgetDeadline = deadline;
    }

    /// <summary>
    /// Enters the teardown's budget, as upstream's <c>enter('afterEach')</c> does before each teardown: the session's operations run under a
    /// signal that follows <paramref name="interrupt"/> (the run's cancel), not the test timeout, so a body its timeout cut short can still drive
    /// the session. The teardown's deadline is the cleanup timeout, which caps the screen and browser steps that wait on the phase.
    /// </summary>
    internal void EnterTeardownBudget(CancellationToken interrupt)
    {
        // Checks the teardown passes confirm nothing a failed test recorded (upstream's lastVerifiedAtFailure).
        _scope.Steps.FreezeLastVerified();

        // With the gate a timeout change holds, so a change either lands before the cleanup deadlines or is refused.
        lock (_timeoutGate)
        {
            Volatile.Write(ref _teardown, 1);
        }

        _budget.Enter(interrupt);
        var deadline = Bounded(_scope.CleanupTimeout) ? new Deadline(_scope.CleanupTimeout, TimeProvider.System) : null;
        _budget.Deadline = deadline;
        Screen.BudgetDeadline = deadline;
        BrowserCore.BudgetDeadline = deadline;
    }

    /// <summary>The budget the session's operations run under (upstream's <c>OpenAttempt.budget</c>).</summary>
    internal AttemptBudget Budget => _budget;

    /// <summary>Switches the operations the attempt runs from now on to a budget that follows <paramref name="interrupt"/> (upstream's <c>budget.enter(interrupt)</c>): a suite hook's pass.</summary>
    internal CancellationTokenSource EnterBudget(CancellationToken interrupt) => _budget.Enter(interrupt);

    /// <summary>
    /// Enters the budget of one teardown hook (upstream's <c>budget.enter(interrupt, cleanupTimeout)</c> with an <c>AttemptTimeout(budget, cleanupTimeout, steps)</c>,
    /// <c>run/execute.ts</c>): the steps the hook runs follow a signal of their own, which the cleanup timeout cancels, and are recorded as cut when it does. Disposing
    /// the result ends the hook's timeout. <paramref name="timedOut"/> is the signal the hook is raced against.
    /// </summary>
    internal HookBudget EnterHookBudget(CancellationToken interrupt, out CancellationToken timedOut)
    {
        var abort = _budget.Enter(interrupt);
        var cleanup = _scope.CleanupTimeout;

        // The timeout's clock starts before the deadline the engine calls are capped with: an engine call that ends on that deadline must find this
        // timeout due (`AttemptTimeout.TimeOutIfDue`), which a deadline made first, under load, can end more than a millisecond ahead of.
        var timeout = new AttemptTimeout(abort, cleanup, TimeProvider.System, (_, _) => { });
        // The hook's abort timer is armed before the deadline (.NET-only): a call still waiting on the engine is then cancelled by it, never by the
        // engine's own timer a moment ahead. Under load that engine failure is handled after the hook's race settled and closed its poll scope, so
        // `TimeOutIfDue` refused it and the step was recorded as failed instead of cut.
        if (Bounded(cleanup))
        {
            abort.CancelAfter(cleanup);
        }

        var deadline = Bounded(cleanup) ? new Deadline(cleanup, TimeProvider.System) : null;
        _budget.Deadline = deadline;
        Screen.BudgetDeadline = deadline;
        BrowserCore.BudgetDeadline = deadline;
        var timed = _scope.Steps.TimedBy(timeout);

        timedOut = abort.Token;
        return new HookBudget(timeout, timed, () =>
        {
            // The hook's budget may be spent: the rest of the teardown runs on a fresh one, with the teardown's deadline.
            _budget.Enter(interrupt);
            var teardown = Bounded(cleanup) ? new Deadline(cleanup, TimeProvider.System) : null;
            _budget.Deadline = teardown;
            Screen.BudgetDeadline = teardown;
            BrowserCore.BudgetDeadline = teardown;
        });
    }

    internal sealed class HookBudget(AttemptTimeout timeout, IDisposable timed, Action restore) : IDisposable
    {
        /// <summary>Times the hook out now when its deadline has arrived (upstream's <c>timeOutIfDue</c>): a call the deadline cut can end before the hook's own timer fires.</summary>
        public bool TimeOutIfDue() => timeout.TimeOutIfDue();

        public void Dispose()
        {
            timeout.End();
            timed.Dispose();
            restore();
        }
    }

    /// <summary>Whether this session is a standalone one, which runs no e2e test (see <see cref="Host"/>).</summary>
    internal bool IsHosted => _hostedClose is not null;

    /// <summary>
    /// What upstream's <c>phase !== 'beforeEach' &amp;&amp; phase !== 'body'</c> check (<c>run/execute.ts</c>) reads: the teardown budget was entered, so the
    /// body and its hooks are over. .NET-only: the port has no <c>phase</c> variable, as the test framework runs the phases.
    /// </summary>
    internal bool InTeardown => Volatile.Read(ref _teardown) != 0;

    /// <summary>
    /// The attempt's <c>setTimeout</c> (upstream's <c>attempt.setTimeout</c>), bound to <paramref name="bound"/>; false once the attempt ended or its timeout fired, and
    /// where the session has no test timeout to move.
    /// </summary>
    internal Func<Func<TimeSpan, TimeSpan>, bool> SetTimeoutOf(AttemptTimeout bound) =>
        update =>
        {
            if (InTeardown)
            {
                throw Internal.TestTimeout.LateTimeoutError();
            }

            lock (_timeoutGate)
            {
                return Volatile.Read(ref _state) == 0 && ReferenceEquals(_attemptTimeout, bound) && bound.Set(update);
            }
        };

    /// <summary>
    /// Makes this session a standalone one: <paramref name="close"/> is the owner's close, which ends it once through <see cref="EndAsync"/>
    /// and gives its slot back, and <see cref="DisposeAsync"/> throws what <see cref="CloseAsync"/> returns.
    /// </summary>
    internal void Host(Func<Task<IReadOnlyList<Exception>>> close) => _hostedClose = close;

    /// <summary>
    /// Ends the session, once, and returns what went wrong: the soft assertion failures (as one <c>ASSERTION_FAILED</c>), the steps the test
    /// left running (<c>STEP_NOT_AWAITED</c>, whose work is cancelled), and the cleanup failures. A second call returns the same list.
    /// Disposing a standalone session throws them as an <see cref="AggregateException"/>. Upstream's <c>close()</c>, which returns
    /// <c>SerializedError[]</c>: the port keeps the exceptions, and <see cref="E2EException.Code"/> carries the code.
    /// </summary>
    internal Task<IReadOnlyList<Exception>> CloseAsync() => _hostedClose is { } close ? close() : EndAsync();

    internal Task<IReadOnlyList<Exception>> EndAsync() => _ending.Value;

    private async Task<IReadOnlyList<Exception>> EndOnceAsync()
    {
        var errors = new List<Exception>();
        TestException? soft = null;
        TestException? abandoned = null;

        // Read before the close cancels the test's own signal. .NET timers can fire a few milliseconds ahead of the clock the attempt's timeout reads, so the timer having fired is the deadline having passed.
        var timerFired = _timeout.IsCancellationRequested && !_openToken.IsCancellationRequested && !_budget.Aborted;
        try
        {
            soft = CloseSoftFailures();
            if (_cancelsOnClose is { } cancels)
            {
                _scope.Steps.NameRunning(cancels.Closed(), cancels.Cut);
                // The steps named end a moment later; closing returns once they have, so the owner does not find them still running and record them as not awaited.
                await _scope.Steps.WaitForRunningAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            else
            {
                abandoned = _scope.Steps.AbandonRunning();
            }
        }
#pragma warning disable CA1031 // The close result is cached, so a failure here is one of the failures it returns, never a faulted task.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            errors.Add(cause);
        }

        foreach (var failure in new Exception?[] { soft, abandoned })
        {
            if (failure is not null)
            {
                errors.Add(failure);
            }
        }

        if (abandoned is not null || _cancelsOnClose is not null || _hostedClose is not null)
        {
            // The work left running stops with the session, as upstream's close cancels the operations it still holds. A released session is tolerated.
            await _budget.CancelCurrentAsync().ConfigureAwait(false);
        }

        // Upstream's standalone attempt fails as timed out when the deadline passed, whether or not its timer ran before close.
        TestException? timedOut = null;
        if (
            _hostedClose is not null
            && !_openToken.IsCancellationRequested
            && (timerFired || _attemptTimeout is { Expired: true })
        )
        {
            timedOut = new TestException(
                "TEST_TIMEOUT",
                "session timed out after "
                    + ((long)(_attemptTimeout?.Timeout ?? _testTimeout).TotalMilliseconds).ToString(
                        System.Globalization.CultureInfo.InvariantCulture
                    )
                    + " ms"
            );
            errors.Add(timedOut);
        }

        // A poll the timeout cut tells its last failed assertion beside the timeout.
        errors.AddRange(SecondaryErrorsSnapshot().Skip(_secondaryTold));

        // Every download the engine reported is on disk, or among the failures, before the verdict reads them and the engine deletes its copies.
        Exception? unkept = null;
        try
        {
            if (_scope.Downloads is { } downloads)
            {
                await downloads.SettledAsync().WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
                // Nothing the engine reports from now on is kept: its copy is about to go.
                downloads.Route(null);
            }
        }
#pragma warning disable CA1031 // The close result is cached, so a failure here is one of the failures it returns.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            errors.Add(cause);
        }

        // A failure a handler reported that no step or settle threw: it is what went wrong, so it comes before a download that could not be kept.
        if (_launched.Pending.Drain() is { } reported)
        {
            unkept = reported;
            errors.Add(reported);
        }

        while (_scope.UnsettledDownloads.TryDequeue(out var failed))
        {
            unkept ??= failed;
            errors.Add(failed);
        }

        Complete(timedOut ?? soft ?? abandoned ?? unkept, _hostedClose is not null ? _openToken : default);
        try
        {
            await DisposeCoreAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The session's failures are reported together, whichever step they came from.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            errors.Add(cause);
            CleanupFailed = true;
        }

        // The engine closed, so what it reported while closing is kept (upstream's closeOpened); nothing it reports from here belongs to an attempt.
        _appLog?.Route(null, traceOnly: true);
        _sharedAppLog?.Route(null, traceOnly: true);
        _scope.Steps.AppLogs.Close();

        return errors;
    }

    /// <summary>Whether releasing the session failed: what it left may be unclean, unlike a test outcome in <see cref="CloseAsync"/>'s list.</summary>
    internal bool CleanupFailed { get; private set; }

    /// <summary>
    /// Why the test is marked as expected to fail (upstream's <c>fail</c> option or <c>test.fail</c>), null when it is not. A host that reads the mark
    /// from its test framework sets it before <see cref="Complete"/>, which applies it to the attempt (<see cref="E2E.ExpectedFailure.SettleExpectedFailure"/>).
    /// </summary>
    internal string? ExpectedFailure { get; set; }

    /// <summary>
    /// The runtime skip of a test that skipped itself with <c>Fixme</c>; null when it did not. Its skip reports the cause <c>fixme</c> and not
    /// <c>explicit</c> (upstream's <c>RuntimeSkip.cause</c>), with its reason as the host's own skip message may carry a prefix.
    /// </summary>
    internal RuntimeSkip? RuntimeSkip { get; set; }

    /// <summary>
    /// Whether an exception is the host's own skip of the running test (upstream's <c>isRuntimeSkip</c>): a <c>Step</c> it leaves passes it through
    /// and records the step passed. Set by the fixture, whose test framework names its skip; null for a session no framework hosts.
    /// </summary>
    internal Func<Exception, bool>? IsRuntimeSkip { get; set; }

    /// <summary>Whether this is a setup test: the one that declares the sessions others restore.</summary>
    internal bool IsSetup => _sessions is { Staging: not null };

    /// <summary>The mark of the settled attempt: the reason, and the error that made a failed attempt pass. Null when the test is not marked or skipped.</summary>
    internal ExpectedFailureInfo? SettledMark => _expectedFailure;

    /// <summary>The verdict of the settled attempt: what stopped it, null when it passed.</summary>
    internal Exception? SettledError => _error;

    public async ValueTask DisposeAsync()
    {
        if (_hostedClose is null)
        {
            await DisposeCoreAsync().ConfigureAwait(false);
            return;
        }

        // Disposal has no result to return, so it throws the failures rather than dropping them, always as an aggregate.
        var failures = await CloseAsync().ConfigureAwait(false);
        if (failures.Count > 0)
        {
            throw new AggregateException(
                "closing the e2e session failed: " + string.Join("; ", failures.Select(failure => failure.Message)),
                failures
            );
        }
    }

    [SlopwatchSuppress("SW003", "The commit failure is the one to report, so a release failure after it is dropped")]
    private async ValueTask DisposeCoreAsync()
    {
        Exception? commitFailure = null;
        try
        {
            if (Interlocked.CompareExchange(ref _state, 1, 0) == 0)
            {
                _scope.Debug.Record(
                    "test.body",
                    System.Diagnostics.Stopwatch.GetElapsedTime(_bodyStarted).TotalMilliseconds
                );
                try
                {
                    Commit(
                        new TestException("TEST_FAILED", "The session ended before it was completed."),
                        CancellationToken.None
                    );
                }
                finally
                {
                    EndAttempt();
                    Volatile.Write(ref _state, 2);
                }
            }
        }
#pragma warning disable CA1031 // The engine is released first, then this is rethrown.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            commitFailure = ex;
        }

        // After the body and its teardown: what the attempt printed last has no end of line to wait for.
        _events?.Output.Flush();

        try
        {
            await ReleaseAsync().ConfigureAwait(false);
        }
        catch (Exception) when (commitFailure is not null)
        {
            // The commit failure is the one to report.
        }
        finally
        {
            // End app-log subscriptions after the engine has finished reporting this attempt's entries.
            _scope.Steps.AppLogs.Close();
        }

        if (commitFailure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(commitFailure);
        }
    }

    private async ValueTask ReleaseAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // The video is finalized before the engine goes, and a required one that cannot be is reported once the engine is released.
        Exception? videoFailure = null;
        Exception? logFailure = null;
        try
        {
            // A failure that first landed in the teardown has had no look yet.
            if (_error is { } failure)
            {
                await CaptureFailureEvidenceAsync(failure).ConfigureAwait(false);
            }

            // The recording the test left running and the attempt's own video are collected, and the engine goes, in EngineSessions.CloseSessionAsync.
            // What the test opened and left open ends before the engine goes, its videos among the attempt's own.
            try
            {
                await _scope
                    .Debug.Time("session.close", async () =>
                    {
                        var record = new ClosingRecord { Status = _status };
                        try
                        {
                            if (_sharesLaunch)
                            {
                                // The group's host closes the session the members shared; what this member opened beside it ends with the member.
                                if (_guests is { } own)
                                {
                                    foreach (var cause in await own.SettleAsync(_status).ConfigureAwait(false))
                                    {
                                        _cleanupErrors.Add(cause);
                                        CleanupFailed = true;
                                    }
                                }

                                return;
                            }

                            videoFailure = await _engineSessions
                                .CloseSessionAsync(
                                    _launched,
                                    new SessionClose(_scope.AttemptId, _video),
                                    record,
                                    _scope.Artifacts?.Sink,
                                    _cleanupErrors,
                                    async () =>
                                    {
                                        if (_guests is { } guests)
                                        {
                                            foreach (
                                                var cause in await guests.SettleAsync(_status).ConfigureAwait(false)
                                            )
                                            {
                                                _cleanupErrors.Add(cause);
                                                CleanupFailed = true;
                                            }
                                        }
                                    }
                                )
                                .ConfigureAwait(false);
                        }
                        finally
                        {
                            CleanupFailed |= record.CleanupFailed;
                            if (_video is not null)
                            {
                                Videos = _video.Kept;
                            }
                        }
                    })
                    .ConfigureAwait(false);
            }
            finally
            {
                // Read with the ledger as the attempt ends, before the contexts stop sharing their secrets with it, after theirs are written, and
                // also when the engine could not close: the failure of the close stays the one that surfaces.
                logFailure = await WriteAppLogFileAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            // The worker this session started for itself ends with its attempt.
            if (_ownedWorker is { } ownedWorker)
            {
                await ownedWorker
                    .DisposeAsync(onFailure: failure =>
                    {
                        _cleanupErrors.Add(EngineSessions.CleanupError(failure));
                        CleanupFailed = true;
                    })
                    .ConfigureAwait(false);
            }

            _errorRedaction.Dispose();
            _credentials?.Dispose();
            // The session's secrets are its own again from here, unless the attempt that made it holds them until its own end.
            if (_holdSecrets is { } holdSecrets)
            {
                holdSecrets(_scope.ReleaseSessionLedger);
            }
            else
            {
                _scope.ReleaseSessionLedger();
            }

            _scope.Ended.Dispose();
            _budget.Dispose();
            _scope.SettleAiTrace(AiTraceVerdict());
            WriteDebug(_scope.Debug, _debugOutput, _scope.Steps.All());
            WriteAiTrace(_scope);
            try
            {
                await WriteTracePageAsync().ConfigureAwait(false);
            }
            finally
            {
                // The hosts the test launched share their secrets until the artifacts have settled: a download still being rewritten is redacted with them.
                _guests?.Release();
            }
        }

        // An app log file that could not be written fails the run's cleanup as a video that could not be finalized does.
        if ((videoFailure ?? logFailure) is { } releaseFailure)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(releaseFailure);
        }
    }

    // .NET-only: a session started without a host owns the worker it starts when the engine has an Init to undo (its start may open a browser).
    // A handle with nothing to start is disposed by the prepared engines' finish, as is every handle a host prepared.
    private static bool OwnsWorker(E2ESessionOptions options, EngineSessions? supplied) =>
        supplied is null
        && options.Shared is null
        && (options.EngineHandle?.Init is not null || options.Definition is not null);

    // Tells the executors that hold state for the attempt it is over.
    private void EndAttempt()
    {
        _targetFailed.Dispose();
        _strayAttempt?.Dispose();
        _published?.Dispose();
        try
        {
            _scope.Ended.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The attempt was released already.
        }
        catch (AggregateException)
        {
            // An executor's own release callback failed. That is its failure to report, and it must not hide the attempt's result.
        }
    }

    // The session's own agent settings are the default agent. Agents names the others.
    /// <summary>.NET-only: the test's signal. With the system clock it links to the caller's token; with an injected clock (<see cref="E2ESessionOptions.Clock"/>) its timer reads that clock too, and the caller's token cancels it.</summary>
    private static CancellationTokenSource NewTimeoutSource(TimeProvider clock, CancellationToken cancellationToken)
    {
        if (clock == TimeProvider.System)
        {
            return CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        }

        return new ClockedTimeoutSource(clock, cancellationToken);
    }

    /// <summary>.NET-only: a signal whose timer reads an injected clock and that the caller's token cancels; disposing it releases that registration, as a linked source does.</summary>
    private sealed class ClockedTimeoutSource : CancellationTokenSource
    {
        private readonly CancellationTokenRegistration _caller;

        public ClockedTimeoutSource(TimeProvider clock, CancellationToken cancellationToken)
            : base(Timeout.InfiniteTimeSpan, clock) =>
            _caller = cancellationToken.Register(static state => ((CancellationTokenSource)state!).Cancel(), this);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _caller.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private static Dictionary<string, ResolvedAgent> ResolveAgents(E2ESessionOptions options)
    {
        var agents = new Dictionary<string, ResolvedAgent>(StringComparer.Ordinal)
        {
            ["default"] = ResolvedAgent
                .From(
                    "default",
                    new AgentOptions
                    {
                        Model = options.Model,
                        Judge = options.Judge,
                        Executor = options.AgentExecutor,
                        System = options.AgentSystem,
                        Context = options.AgentContext,
                        MaxSteps = options.MaxSteps,
                        MaxModelCalls = options.MaxModelCalls,
                        JudgmentTimeout = options.JudgmentTimeout,
                        MaxObservationBytes = options.MaxObservationBytes,
                        MaxInputTokens = options.MaxInputTokens,
                        MaxContextBytes = options.MaxContextBytes,
                        ProviderOptions = options.ProviderOptions,
                        Tools = options.AgentTools,
                        ToolFactories = options.AgentToolFactories,
                    }
                )
                .WithServices(options.Services),
        };
        if (options.Agents is null)
        {
            return WithTestContext(agents, options.TestAgentContext);
        }

        foreach (var pair in options.Agents)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                throw new ConfigurationException("INVALID_CONFIG", "agent names must be non-empty");
            }

            if (string.Equals(pair.Key, "default", StringComparison.Ordinal))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "Agents cannot hold \"default\"; the session's Model, Judge, AgentExecutor, AgentSystem, AgentTools, AgentContext, MaxSteps, MaxModelCalls, JudgmentTimeout, and ProviderOptions are the default agent"
                );
            }

            agents[pair.Key] = ResolvedAgent.From(pair.Key, pair.Value).WithServices(options.Services);
        }

        return WithTestContext(agents, options.TestAgentContext);
    }

    // Every prompt reads the agent's own context, then the test's agentContext, whichever agent a call picks.
    private static Dictionary<string, ResolvedAgent> WithTestContext(
        Dictionary<string, ResolvedAgent> agents,
        string? testContext
    )
    {
        return agents.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.WithTestContext(testContext),
            StringComparer.Ordinal
        );
    }

    // A table is a courtesy: a stderr that cannot be written must not hide the test's own result.
    private static void WriteDebug(DebugTrace debug, TextWriter? output, IReadOnlyList<StepRecord>? steps = null)
    {
        if (!debug.Enabled)
        {
            return;
        }

        try
        {
            var writer = output ?? Console.Error;
            writer.Write(debug.Summary());
            if (steps is not null)
            {
                writer.Write(DebugSteps.AgentStepTable([steps]));
            }
        }
        catch (IOException)
        {
            // Nothing reads the table.
        }
    }

    // The attempt's AI trace verdict: upstream's withAiTraceScope takes the settled attempt's status and error. The session owns the
    // attempt's scope and sets its verdict when it settles, here on release.
    private AiTraceVerdict AiTraceVerdict()
    {
        string? code = null;
        string? message = null;
        if (_error is { } error)
        {
            var classified = ErrorSerializer.Classify(error);
            code = classified.Code;
            message = classified.Message;
        }

        return new AiTraceVerdict(
            _status switch
            {
                AttemptStatus.Passed => "passed",
                AttemptStatus.Skipped => "skipped",
                AttemptStatus.TimedOut => "timed-out",
                AttemptStatus.Interrupted => "interrupted",
                _ => "failed",
            },
            code,
            message
        );
    }

    // The trace is a courtesy as well: a file that cannot be written must not hide the test's own result.
    private static void WriteAiTrace(AttemptScope scope)
    {
        if (scope.AiTrace is null || scope.AiTracePath is null)
        {
            return;
        }

        try
        {
            AiTrace.Collect(scope.AiTrace, scope.AiTracePath);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            E2E.OutputCapture.Error.WriteLine(
                "[e2e] could not record the AI trace " + scope.AiTracePath + ": " + ex.Message
            );
        }
    }

    /// <summary>
    /// Looks at the app once more and keeps what the screen holds, the moment a failure is known: an adapter calls it when
    /// the test body fails, ahead of the test's own teardown, so a teardown that navigates away cannot replace the evidence
    /// (upstream's <c>captureEvidence</c>). It looks once per attempt. A failure that first lands in the teardown is
    /// looked at when the session is released. Only an attempt whose trace page is kept looks.
    /// </summary>
    public async Task CaptureFailureEvidenceAsync(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var status = ExecuteVideo.StatusOf(error);
        if (
            status == AttemptStatus.Passed
            || _trace is not { Keep: { } keep } trace
            || !RecordingModes.Keeps(keep, status)
            || Interlocked.Exchange(ref _evidenceTried, 1) != 0
        )
        {
            return;
        }

        // The look is a courtesy: one that fails must not hide the test's own result.
        try
        {
            _evidence = await FailureEvidence
                .CaptureAsync(
                    new FailureEvidenceOptions
                    {
                        Observe = token => TargetLocatorCalls.ObserveAsync(_scope.Target, token, diagnostic: true),
                        Screenshot = token =>
                            _scope.Target.Artifacts.ScreenshotAsync(
                                "failure",
                                OperationContext.DiagnosticCall(_scope.AgentOperation(token))
                            ),
                        Error = error,
                        Redactor = _scope.Redactor,
                        OwnStep =
                            StepRecords.LastOrDefault(step => step.Status != StepStatus.Passed) is not { } failed
                            || OwnSteps.IsOwnStep(failed),
                        AppOrigin = _scope.AppOrigin,
                        MaxObservationBytes = ResolvedAgent.RunLimits(_scope.Agents.Values).MaxObservationBytes,
                        AttemptDir = trace.AttemptDir,
                    }
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Evidence is a courtesy: a look that fails must not hide the test's own result.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _evidence = null;
        }
    }

    // What the test's own app logged, as `logs/default.jsonl`, when the attempt keeps its trace. A file that cannot be written is a cleanup failure.
    private async Task<Exception?> WriteAppLogFileAsync()
    {
        if (
            _trace is not { Keep: { } keep }
            || !RecordingModes.Keeps(keep, _status)
            || _scope.Artifacts?.Sink is not { } sink
        )
        {
            return null;
        }

#pragma warning disable CA1031 // A file that cannot be written is the attempt's cleanup failure.
        try
        {
            await ArtifactPaths
                .WriteAppLogFileAsync(sink, _filePrefix + "default", _scope.Steps.AppLogs.Lines())
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            _cleanupErrors.Add(cause);
            CleanupFailed = true;
            return cause;
        }
#pragma warning restore CA1031

        return null;
    }

    // Tells report.json of a page the run writes again once it ended, as the first write may have failed. Static, so it keeps no session alive.
    private static Action TraceTold(string projectRoot, string resultsRoot, string resultId, string file) =>
        () => ReportFile.SetTrace(resultsRoot, resultId, Path.GetRelativePath(projectRoot, file).Replace('\\', '/'));

    // The page is a courtesy as well: one that cannot be written must not hide the test's own result.
    private async Task WriteTracePageAsync()
    {
        if (_trace is not { } trace)
        {
            return;
        }

        // Every attempt joins its test's report, kept or not, so the page of a test tells all its attempts.
        var kept = trace.Keep is { } keep && RecordingModes.Keeps(keep, _status);
        try
        {
            // The artifacts' sizes and digests, and the hand-offs to the store, finish before the record is read.
            await SettleArtifactsAsync().ConfigureAwait(false);

            // A standalone attempt (a launched or made context) is no test's: it writes no report and no trace page, as upstream's.
            if (_hostedClose is not null)
            {
                return;
            }

            // A serial group's members shared this session: the group is the report, and each member's result lists none of its own attempts.
            if (_serialMembers.Count > 0)
            {
                await WriteSerialGroupAsync(trace).ConfigureAwait(false);
                return;
            }

            // A response body is kept only with the attempt's trace.
            if (!kept)
            {
                _scope.Steps.DropDiscardedResponseBodies(_scope.Steps.All());
            }

            // Every attempt joins its test's report, and the run's report.json tells them all.
            var (single, id) = AttemptReport.Build(
                _scope,
                trace,
                _status,
                _error,
                _bodyMs,
                Exploration,
                _evidence,
                _cleanupErrors,
                _expectedFailure,
                _hookErrors,
                Skip.RuntimeSkipCause(RuntimeSkip?.Cause),
                RuntimeSkip?.Reason,
                SecondaryErrorsSnapshot(),
                FailurePhase
            );
            var (report, traced, redact) = RunReport.Add(
                single,
                trace.ResultsRoot,
                _scope.Attempt,
                kept,
                // Read the redactor at each call: a value another session learns later rebuilds it, and the report is redacted again with it.
                text => _scope.Redactor.Redact(text)
            );
            // The document is a courtesy too: the page below is still written when it cannot be.
            try
            {
                await ReportFile
                    .WriteAsync(
                        report,
                        ReportFile.ProjectRootOf(_scope.ProjectRoot, trace.ResultsRoot),
                        trace.ResultsRoot,
                        redact,
                        _config
                    )
                    .ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The document is a courtesy: whatever fails in building it must not fail a test that passed.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                E2E.OutputCapture.Error.WriteLine(
                    "[e2e] could not write "
                        + ReportFile.FileName
                        + " for "
                        + _scope.TestTitle
                        + ": "
                        + _scope.Redactor.Redact(ex.Message)
                );
            }

            _events?.Finished(report.Run.Results[0], trace.ResultsRoot, redact);
            if (traced)
            {
                var early = _earlyTraces;
                var resultsRoot = trace.ResultsRoot;
                var projectRoot = _scope.ProjectRoot!;
                try
                {
                    var pages = await TracePages
                        .WriteTracePagesAsync(
                            report,
                            new HashSet<string>(StringComparer.Ordinal) { id },
                            new WriteTracePagesOptions(
                                projectRoot,
                                resultsRoot,
                                trace.CacheDir,
                                Running: early is not null
                            ),
                            redact,
                            onPage: early is null
                                ? null
                                : (file, page) => early.Add(file, page, TraceTold(projectRoot, resultsRoot, id, file))
                        )
                        .ConfigureAwait(false);
                    foreach (var (resultId, page) in pages)
                    {
                        ReportFile.SetTrace(resultsRoot, resultId, page);
                    }
                }
#pragma warning disable CA1031 // The page is written again when the run ends, which says what stops it then.
                catch (Exception ex) when (early is not null && ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    early.Failed(_scope.Redactor.Redact(ex.Message));
                }
            }

            var document = await ReportFile
                .SingleAsync(single, _scope.ProjectRoot, trace.ResultsRoot, redact, _config)
                .ConfigureAwait(false);
            Volatile.Write(ref _report, new Lazy<Report>(() => ReportSerializer.Read(document)));
            Volatile.Write(ref _attemptDocument, single);
            Volatile.Write(ref _attemptNode, document["run"]?["results"]?[0] as JsonObject);

            if (!traced && _scope.Attempt == 1)
            {
                // Upstream empties the results directory when a run starts. A first attempt that keeps nothing clears the page an earlier run left.
                try
                {
                    File.Delete(Path.Combine(trace.TestDir, TracePages.TracePage));
                    ReportFile.SetTrace(trace.ResultsRoot, id, null);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A page that cannot be removed is stale, not a failure of the test.
                    E2E.OutputCapture.Error.WriteLine(
                        "[e2e] could not remove the stale trace page of "
                            + _scope.TestTitle
                            + ": "
                            + _scope.Redactor.Redact(ex.Message)
                    );
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            E2E.OutputCapture.Error.WriteLine(
                "[e2e] could not write the trace page for "
                    + _scope.TestTitle
                    + ": "
                    + _scope.Redactor.Redact(ex.Message)
            );
        }
    }

    // The document is a courtesy too: the group's members are still told to the events when it cannot be written.
    private async Task WriteSerialGroupAsync(TraceOutput trace)
    {
        var document = AttemptReport.BuildSerial(
            _scope,
            trace,
            _status,
            _bodyMs,
            _serialMembers,
            _evidence,
            _cleanupErrors
        );
        string Redact(string text) => _scope.Redactor.Redact(text);
        try
        {
            await ReportFile
                .WriteAsync(
                    document,
                    ReportFile.ProjectRootOf(_scope.ProjectRoot, trace.ResultsRoot),
                    trace.ResultsRoot,
                    Redact,
                    _config
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The document is a courtesy: whatever fails in building it must not fail a test that passed.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            E2E.OutputCapture.Error.WriteLine(
                "[e2e] could not write " + ReportFile.FileName + " for " + _scope.TestTitle + ": " + Redact(ex.Message)
            );
        }

        foreach (var group in document.Run.SerialGroups)
        {
            _events?.SerialGroup(group, trace.ResultsRoot, Redact);
        }

        foreach (var result in document.Run.Results)
        {
            _events?.Finished(
                result,
                trace.ResultsRoot,
                Redact,
                new E2E.Reports.TestIdentity(result.TitlePath, result.TestId, result.File, 0)
            );
        }
    }

    // A store that hangs must not hold the session: the hand-offs are bounded by the cleanup timeout, and one that is not done by then
    // leaves its record without a ref (the store's failure is its own).
    private async Task SettleArtifactsAsync()
    {
        if (_scope.CreatedArtifacts is not { } artifacts)
        {
            return;
        }

        using var bound = new CancellationTokenSource();
        if (Bounded(_scope.CleanupTimeout))
        {
            bound.CancelAfter(_scope.CleanupTimeout);
        }

        try
        {
            await artifacts.SettleAsync(bound.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (bound.IsCancellationRequested)
        {
            E2E.OutputCapture.Error.WriteLine(
                "[e2e] the artifacts of " + _scope.TestTitle + " were not all stored within the cleanup timeout."
            );
        }
    }

    private static bool Bounded(TimeSpan timeout) => timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan;

    /// <summary>
    /// How the attempt ended. The caller's <paramref name="cancellationToken"/> is the user's cancel (upstream's interrupt signal), kept apart
    /// from the verdict: a cancellation the user did not ask for (an HTTP timeout inside the test, with the token not cancelled) is a
    /// failure, not an interrupt. A failure is never upgraded, so a timeout the framework reported as a failure stays one.
    /// </summary>
    private AttemptStatus StatusOf(Exception? error, CancellationToken cancellationToken)
    {
        var status = ExecuteVideo.StatusOf(error);
        if (status != AttemptStatus.Interrupted || cancellationToken.IsCancellationRequested)
        {
            return status;
        }

        // The session's own test timeout cancels the calls the test awaits: that is a timeout, not a failure.
        return _timeout.IsCancellationRequested ? AttemptStatus.TimedOut : AttemptStatus.Failed;
    }

    /// <summary>
    /// The failure the attempt ends with for <paramref name="error"/>, as <see cref="Complete"/> keeps it. A cancellation nobody asked for fails the
    /// test: left as is, its CANCELLED error would read as the interrupt category and exit 130. The session's own timeout is upstream's
    /// <c>TestTimeoutError</c>, <c>test timed out after N ms in phase body</c>.
    /// </summary>
    internal Exception? VerdictOf(Exception? error, CancellationToken cancellationToken)
    {
        // A call the session's own timeout cut short fails with its CANCELLED error or a bare cancellation: that is the timeout (upstream's race
        // rejects with TestTimeoutError while the cut calls end cancelled).
        if (
            (error is E2EException { Code: "CANCELLED" } || error is OperationCanceledException)
            && !cancellationToken.IsCancellationRequested
            && _timeout.IsCancellationRequested
        )
        {
            return TimeoutFailure(error);
        }

        return VerdictOf(error, StatusOf(error, cancellationToken));
    }

    private TestException TimeoutFailure(Exception cause) =>
        TimeoutFailure(_attemptTimeout?.Timeout ?? _testTimeout, cause, IsHosted);

    private static TestException TimeoutFailure(TimeSpan testTimeout, Exception? cause, bool hosted)
    {
        // A standalone session runs no test: its timeout reads "session timed out" (upstream's standalone attempt), a test's "in phase body".
        var ms = ((long)testTimeout.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var message = hosted
            ? "session timed out after " + ms + " ms"
            : "test timed out after " + ms + " ms in phase body";
        return cause is null
            ? new TestException("TEST_TIMEOUT", message)
            : new TestException("TEST_TIMEOUT", message, cause);
    }

    private Exception? VerdictOf(Exception? error, AttemptStatus status)
    {
        if (
            error is null
            || status is not (AttemptStatus.Failed or AttemptStatus.TimedOut)
            || ExecuteVideo.StatusOf(error) != AttemptStatus.Interrupted
        )
        {
            return error;
        }

        return status == AttemptStatus.TimedOut
            ? TimeoutFailure(error)
            : new TestException("TEST_FAILED", error.Message, error);
    }

    /// <summary>
    /// Applies the test's mark to the attempt once its status is classified, before its recordings are kept or dropped, so they follow the
    /// verdict (upstream's <c>settleExpectedFailure</c> call in <c>TargetExecutor</c>, <c>run/execute.ts</c>).
    /// </summary>
    private void SettleMark()
    {
        if (ExpectedFailure is not { } mark)
        {
            return;
        }

        Exception? unexpectedPass = null;
        var record = new MarkableAttempt
        {
            Status = _status,
            Error = _error is null
                ? null
                : ReportError.Of(ErrorSerializer.Serialize(_error, _scope.ProjectRoot, _scope.Redactor.Redact), "body"),
        };
        E2E.ExpectedFailure.SettleExpectedFailure(
            record,
            mark,
            new ExpectedFailureSerializer(
                cause =>
                {
                    unexpectedPass = cause;
                    return ReportError.Of(
                        ErrorSerializer.Serialize(cause, _scope.ProjectRoot, _scope.Redactor.Redact),
                        "body"
                    );
                },
                _scope.Redactor.Redact
            )
        );
        _status = record.Status;
        _error = record.Error is null ? null : unexpectedPass ?? _error;
        _expectedFailure = record.ExpectedFailure;
    }

    private void Commit(Exception? error, CancellationToken cancellationToken)
    {
        _status = StatusOf(error, cancellationToken);
        _error = VerdictOf(error, _status);

        // A step the session's own timeout cut short is the timeout, as the host's hand-over reads it.
        if (
            _status == AttemptStatus.Failed
            && VerdictOf(error, cancellationToken) is TestException { Code: "TEST_TIMEOUT" } timedOut
        )
        {
            _status = AttemptStatus.TimedOut;
            _error = timedOut;
        }

        _bodyMs = (long)System.Diagnostics.Stopwatch.GetElapsedTime(_bodyStarted).TotalMilliseconds;

        // The cache below still settles on what the attempt did, read off `error`.
        SettleMark();

        // A made context's agent steps settle with the test that made it (ContextRecordings), by the test's record.
        if (_scope.Actor is not null)
        {
            return;
        }

        if (!_scope.CacheWrite || _scope.Cache is null || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        // A model outage says nothing about the recording, so it stays, unless a failure on the app implicated it too.
        // Strict mode never reaches here: it writes nothing.
        var preserve = (AttemptScope.KeepsCache(error) || _scope.KeepCache) && !_scope.ImplicatesUnconfirmed;
        // A failed test confirms only what a check verified before it failed (upstream's lastVerifiedAtFailure), so checks in teardown never confirm.
        var settlement = new AttemptSettlement(
            error is null ? _scope.Steps.LastVerifiedStepIndex : _scope.Steps.LastVerifiedAtFailure,
            !preserve,
            Screen.SoftFailures.Survived,
            Passed: _status == AttemptStatus.Passed && error is null
        );

        // The test's own recordings settle like a made context's: a passing check confirms an action only when it started after the action finished.
        var writes = new Dictionary<int, CacheWrite>(CacheContexts.SettleStagedTraces(_scope.ActCache()!, settlement));

        // What each made context's agent steps recorded settles by the test's record, where every context's steps stand in the order they began: a check
        // that passed on any context confirms what another did before it.
        if (_contextRecordings is { } recordings)
        {
            foreach (var (index, write) in recordings.Settle(settlement))
            {
                writes[index] = write;
            }
        }

        foreach (var step in _scope.Steps.All())
        {
            if (step.Cache is not null && writes.TryGetValue(step.Index, out var write))
            {
                step.CacheWrite = write;
            }
        }
    }

    /// <summary>
    /// Settles the acts of one attempt: a verified act's recording is written, and an unverified one that
    /// recorded or replayed is evicted, unless <paramref name="preserve"/> says the failure implicates nothing.
    /// Returns what became of each step's recording, by step index.
    /// </summary>
    internal static IReadOnlyDictionary<int, CacheWrite> Flush(
        IStepCache cache,
        IEnumerable<PendingAct> acts,
        bool preserve
    ) => Flush(cache, acts, _ => preserve);

    /// <summary>As <see cref="Flush(IStepCache, IEnumerable{PendingAct}, bool)"/>, with <paramref name="preserveOf"/> decided per act: a program's session settles each failure it went on after separately.</summary>
    internal static IReadOnlyDictionary<int, CacheWrite> Flush(
        IStepCache cache,
        IEnumerable<PendingAct> acts,
        Func<PendingAct, bool> preserveOf
    )
    {
        var outcomes = new Dictionary<int, CacheWrite>();
        foreach (var act in acts)
        {
            var preserve = preserveOf(act);
            var recorded =
                act.Completed
                && act.Entry is { } entry
                && (entry.Actions.Count > 0 || entry.AssertionDigest is not null);
            var outcome = act.Decided;
            try
            {
                if (outcome is not null)
                {
                    // The step settled its own recording when it concluded.
                }
                else if (act.Verified && recorded)
                {
                    if (act.ReplayedWhole)
                    {
                        outcome = CacheWrite.Kept;
                        CompleteProvenance(cache, act);
                    }
                    else if (HoldsSameFlow(cache, act.Key, act.Entry!))
                    {
                        outcome = CacheWrite.Kept;
                    }
                    else
                    {
                        // A store that throws did not write the recording, and neither did one that answers null.
                        outcome = CacheWrite.NotWritten;
                        outcome = WriteRecording(cache, act, act.Redact) is null
                            ? CacheWrite.NotWritten
                            : CacheWrite.Saved;
                    }
                }
                // An entry read for an act that then passed with nothing to record is evicted too: it did not serve
                // this pass, and nothing replaces it, so every later run would hand off the same way.
                else if (!preserve && (recorded || act.ConsumedReplay || (act.Completed && act.ReadEntry)))
                {
                    // An entry the step read existed for certain, so deleting it is an eviction, reported only once the delete
                    // returned. A new recording's delete only clears what an earlier run left, so it stays unconfirmed. A step
                    // that recorded nothing and kept no whole replay reports nothing when the delete throws, as upstream's
                    // evict stages nothing then.
                    var evicts = !recorded || act.ReplayedWhole;
                    outcome = recorded || act.ReplayedWhole ? CacheWrite.Unconfirmed : null;
                    // A store that keeps the entry, as the file store keeps an edited one, leaves the outcome above.
                    if (TryDelete(cache, act.Key) && evicts)
                    {
                        outcome = CacheWrite.Evicted;
                    }
                }
                else if (recorded)
                {
                    outcome = CacheWrite.Unconfirmed;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A store that fails here reports why on the step's cache detail, as upstream's reportWriteFailure.
                act.Completion?.ReportWriteFailure?.Invoke(ex.Message);
                if (act.Verified && recorded && !act.ReplayedWhole)
                {
                    outcome = CacheWrite.NotWritten;
                }
            }

            if (act.StepIndex is { } index && outcome is { } settled)
            {
                outcomes[index] = settled;
            }
        }

        return outcomes;
    }

    // Upstream's `store.delete(...).then(() => true, () => false)` in settleStagedTraces.
    private static bool TryDelete(IStepCache cache, string key)
    {
        try
        {
            cache.Delete(key);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    // A verified whole replay proved which step an entry belongs to when its stored provenance lacks the occurrence fields, or its
    // identity digest is not the step's (missing while the step has one, different, or present while the step has none), so it writes
    // the step's provenance in. Strict mode matches only entries that record the whole step. Every other entry stays as stored.
    private static void CompleteProvenance(IStepCache cache, PendingAct act)
    {
        if (
            act.Step is null
            || cache.Read(act.Key).Entry is not { } existing
            || (
                existing.CallDigest is not null
                    ? string.Equals(existing.CallDigest, Identity.CallDigest(act.Step), StringComparison.Ordinal)
                    : existing.CallIndex is not null
                        && string.Equals(existing.IdentityDigest, act.Step.IdentityDigest, StringComparison.Ordinal)
            )
        )
        {
            return;
        }

        existing.SetStep(act.Step);
        _ = WriteRecording(cache, act, act.Redact, existing);
    }

    // Upstream's writeRecording: a recording that still holds a secret (for example a check whose text would be redacted now) is not
    // written; the store's answer is its size, or null when it did not write it.
    private static int? WriteRecording(
        IStepCache cache,
        PendingAct act,
        Func<string, string>? redact,
        CacheEntry? entry = null
    )
    {
        var write = entry ?? act.Entry;
        if (write is null || ContainsSecret(write, redact ?? (static text => text)))
        {
            return null;
        }

        return cache.Write(act.Key, write);
    }

    private static bool ContainsSecret(CacheEntry entry, Func<string, string> redact)
    {
        var value = JsonSerializer.SerializeToNode(entry, JsonDefaults.Options);
        bool Walk(JsonNode? node) =>
            node switch
            {
                JsonObject map => map.Any(pair => redact(pair.Key) != pair.Key || Walk(pair.Value)),
                JsonArray list => list.Any(Walk),
                JsonValue scalar
                    when scalar.GetValueKind() == JsonValueKind.String && scalar.GetValue<string>() is { } text =>
                    redact(text) != text,
                _ => false,
            };
        return Walk(value);
    }

    // Rewriting an identical flow would only churn a committed cache directory. The model that recorded it decides nothing
    // a replay does, and neither do the measured end wait or model, so another model recording the same flow rewrites nothing.
    private static bool HoldsSameFlow(IStepCache cache, string key, CacheEntry entry)
    {
        var existing = cache.Read(key).Entry;
        return existing is not null && string.Equals(FlowOf(existing), FlowOf(entry), StringComparison.Ordinal);
    }

    private static string FlowOf(CacheEntry entry)
    {
        var flow = JsonSerializer.SerializeToNode(entry, JsonDefaults.Options)!.AsObject();
        flow.Remove("recordedBy");
        flow.Remove("summary");
        flow.Remove("keyedBy");
        flow.Remove("keyedByFingerprint");
        flow.Remove("createdAt");
        foreach (
            var provenance in new[]
            {
                "test",
                "targetId",
                "instruction",
                "engine",
                "paramsDigest",
                "callIndex",
                "agent",
                "actor",
                "identityDigest",
                "callDigest",
            }
        )
        {
            flow.Remove(provenance);
        }

        flow["call"] = entry.AssertionDigest is not null
            ? null
            : (JsonNode?)JsonValue.Create(Identity.CallDigest(entry));
        // The rule that flagged a gap's typed value follows how the agent read the value this time. A replay stops at a gap
        // whatever its rule, which only names the hand-off in the report (upstream's flowOf).
        foreach (var action in flow["actions"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            if (
                string.Equals(
                    (action["kind"] as JsonValue)?.TryGetValue<string>(out var kind) == true ? kind : null,
                    "tool",
                    StringComparison.Ordinal
                )
            )
            {
                action.Remove("derived");
            }
        }

        return Ids.CanonicalJson(flow);
    }
}

/// <summary>What closing a session does to what runs on it. Upstream's <c>cancelsOnClose</c> of <c>StandaloneSessionOptions</c>.</summary>
/// <param name="Closed">What an operation started after the close fails with.</param>
/// <param name="Cut">What a step still running at the close fails with; the argument is its api and, when it has one, its quoted label.</param>
internal sealed record CancelsOnClose(Func<E2EException> Closed, Func<string, E2EException> Cut);

/// <summary>How to open one <see cref="E2ESession"/>. Retries set <see cref="Attempt"/> above 1 so the cache records but does not replay, except under <see cref="CacheStrict"/>, where every attempt replays.</summary>
internal sealed record E2ESessionOptions
{
    // A record for `with`, which a context <c>launch()</c> makes derives its options from the test's by. What it holds (a registry of secrets, a
    // config) is never printed.
    private bool PrintMembers(System.Text.StringBuilder builder) => false;

    /// <summary>What owns the <see cref="Context"/> of this session: the contexts it makes beside it, and for a made context its end. Null where nothing does.</summary>
    internal ContextOwner? ContextOwner { get; init; }

    /// <summary>The title path an unnamed screenshot is named by (upstream's <c>titlePath</c> of <c>ScreenshotContext</c>); null for <see cref="TestTitle"/> alone.</summary>
    internal IReadOnlyList<string>? ScreenshotTitlePath { get; init; }

    /// <summary>Whether the test shares its unnamed screenshot title with another test (upstream's <c>titleShared</c> of <c>ScreenshotContext</c>).</summary>
    internal bool ScreenshotTitleShared { get; init; }

    /// <summary>The replay cache of the agent steps of a context a test made, which the test's attempt gives it (upstream's <c>environment.cache</c>). Null for any other session.</summary>
    internal AgentCacheContext? AgentCache { get; init; }

    /// <summary>Called once the engine's session is open, before anything that can fail the attempt after it (upstream's <c>onSessionOpen</c>).</summary>
    internal Action? OnSessionOpen { get; init; }

    /// <summary>For a made context: the test's soft failures, which it keeps its own into and never closes.</summary>
    internal SoftFailures? SoftFailures { get; init; }

    /// <summary>The values of the config's services for <see cref="TestContext.Services"/>.</summary>
    public ServiceValues Services { get; init; } = ServiceValues.Empty;

    /// <summary>
    /// The engine handle the session drives (upstream's <c>engine</c> of a target when it is an <c>EngineHandle</c>), served as it is: every call crosses the
    /// handle's own hooks. Set this, <see cref="Engine"/> or <see cref="Definition"/>.
    /// </summary>
    public EngineHandle? EngineHandle { get; init; }

    /// <summary>
    /// The in-tree engine a host in this assembly hands the session until the engines are handles (#2966); set this, <see cref="EngineHandle"/> or
    /// <see cref="Definition"/>. .NET-only and not public: upstream's session options hold an engine handle only.
    /// </summary>
    internal IEngine? Engine { get; init; }

    /// <summary>
    /// The engine the session drives when it is an <see cref="Engine{TWorkerData}"/> (contract v2, <see cref="Engine{TWorkerData}.AsDefinition"/>): core
    /// starts and opens it as it is. Set this, <see cref="EngineHandle"/> or <see cref="Engine"/>. .NET-only name: upstream's <c>target.engine</c> is always this.
    /// </summary>
    internal Engine<object>? Definition { get; init; }

    /// <summary>The worker entry <see cref="Definition"/>'s <c>Prepare</c> handed this session's worker (upstream's <c>EngineStartOptions.worker</c>).</summary>
    internal object? WorkerData { get; init; }

    internal string EnginePlatform => Definition?.Platform ?? Engine?.Platform ?? EngineHandle!.Platform;

    internal string EngineName => Definition?.Name ?? Engine?.Name ?? EngineHandle!.Name;

    internal string EngineVersion => Definition?.Version ?? Engine?.Version ?? EngineHandle!.Version;

    // A v2 engine declares what it can do on the session handle it opens, so what is known before the open is nothing; the session reads the open handle's.
    internal EngineCapabilities EngineCapabilities =>
        Definition is not null
            ? EngineCapabilities.None
            : Engine?.Capabilities ?? EngineHandle!.CapabilitiesOfMembers();

    internal IReadOnlyList<Secret> EngineSecrets =>
        Definition?.Secrets ?? Engine?.Secrets ?? EngineHandle?.Secrets ?? [];

    internal void CheckEngine()
    {
        if (new object?[] { Engine, EngineHandle, Definition }.Count(set => set is not null) != 1)
        {
            throw new ArgumentException("Set exactly one of Engine, EngineHandle and Definition.", nameof(Engine));
        }
    }

    /// <summary>Throws a failed step's error classified and redacted, for a program with no report around it. Upstream's <c>redactThrown</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal bool RedactThrown { get; init; }

    /// <summary>
    /// Makes closing the way the session's owner cancels what runs on it. Absent, a step still running at close was not awaited and fails the
    /// attempt as <c>STEP_NOT_AWAITED</c>. Upstream's <c>StandaloneSessionOptions.cancelsOnClose</c>.
    /// </summary>
    internal CancelsOnClose? CancelsOnClose { get; init; }

    /// <summary>Whether the engine shows its surface; handed to the engine's start. Upstream's <c>headed</c>.</summary>
    internal bool Headed { get; init; }

    /// <summary>Takes a progress line an engine hook logs while the session opens. Upstream's <c>events.onNotice</c>.</summary>
    internal Action<string>? OnNotice { get; init; }

    /// <summary>Takes a progress line of a context <c>launch()</c> makes, its name in front. Upstream's <c>notice</c> of <c>createLaunch</c> (<c>run/execute.ts</c>).</summary>
    internal Action<string>? OnLaunchNotice { get; init; }

    /// <summary>Hears that the target's engine records no video for the run-wide video asked of it (upstream's <c>onTargetNotice</c>).</summary>
    internal Action<string>? OnTargetNotice { get; init; }

    /// <summary>
    /// A program's own ear on the session (<c>launch({ onEvent })</c>): what the app did on its own, besides the session's own routes, redacted with
    /// the session's secrets. What it throws is ignored. Upstream's <c>onEvent</c> of <c>HandleSessionOptions</c>.
    /// </summary>
    internal Action<SessionEvent>? OnEvent { get; init; }

    /// <summary>Takes each progress of the session's steps with the record it is of, for a session whose steps a test's recorder mirrors (<see cref="GuestSteps"/>). Upstream's <c>mirror</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal Action<StepProgress, StepRecord>? Mirror { get; init; }

    /// <summary>The report that counts this session's steps, for a session whose steps a test's recorder mirrors. See <see cref="StepRecorderOptions.Report"/>.</summary>
    internal IStepReport? Report { get; init; }

    /// <summary>Called when a screenshot artifact is registered in this session, while its file is on disk. Upstream's <c>onScreenshot</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal Action<SessionScreenshot>? OnScreenshot { get; init; }

    /// <summary>Called when a recording of <c>Screen.StartRecordingAsync</c> is registered in this session, while its file is on disk. Upstream's <c>onRecording</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal Action<SessionRecording>? OnRecording { get; init; }

    /// <summary>Called when a recording of <c>Screen.StartRecordingAsync</c> that a hosted service keeps is linked in this session. Upstream's <c>onRecordingLink</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal Action<SessionRecordingLink>? OnRecordingLink { get; init; }

    /// <summary>Called when a download artifact is registered in this session, while its file is on disk. Upstream's <c>onDownload</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal Action<SessionDownload>? OnDownload { get; init; }

    /// <summary>The video this session records, in place of what the target's mode says. Upstream's <c>video</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal VideoRecording? VideoRecording { get; init; }

    internal EarlyTraces? EarlyTraces { get; init; }

    /// <summary>Whether this attempt fails on the app's uncaught errors, and its session reports none: only a session's handle knows, so the check runs after it opens (upstream's <c>failOnAppError</c>).</summary>
    internal bool FailOnAppError { get; init; }

    /// <summary>Whether the test's or its group's own option turned <see cref="FailOnAppError"/> on, so the refusal names that layer (upstream's <c>pair.options.failOnAppError === true</c>).</summary>
    internal bool FailOnAppErrorFromTest { get; init; }

    /// <summary>
    /// Whether the session takes in the contexts its test makes beside it with <see cref="E2ESession.LaunchAsync(TestLaunchOptions)"/> (<see cref="AttemptGuestSessions"/>), and
    /// is published (<see cref="Attempts.PublishAttempt"/>). A test's attempt does; a standalone one does not. Upstream's <c>guests</c> of
    /// the attempt <c>execute.ts</c> publishes.
    /// </summary>
    internal bool OffersGuests { get; init; }

    /// <summary>
    /// Takes the release of the secrets the session shared when it closes, instead of the session releasing them: the attempt that made it calls it at its
    /// own end, so a test may close a context and go on reading screens that show them. Upstream's <c>holdSecrets</c> (<c>run/worker-engine.ts</c>).
    /// </summary>
    internal Action<Action>? HoldSecrets { get; init; }

    /// <summary>
    /// The shared session of a serial group attempt this session runs one member on (upstream's <c>AttemptContext</c> of kind <c>serial</c>, <c>run/execute.ts</c>):
    /// the session does not launch an engine session or close one, its artifacts go in the group attempt's directory, and the steps earlier members ran are
    /// the ones before its own. The host that launched the shared session closes it.
    /// </summary>
    internal SharedSerialSession? Shared { get; init; }

    /// <summary>The member's id in the report when <see cref="Shared"/> is set: its artifact ids are minted from it.</summary>
    internal string? MemberId { get; init; }

    /// <summary>How many finished steps the session keeps, for a program whose session has no report. Upstream's <c>retainSteps</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal int? RetainSteps { get; init; }

    /// <summary>A state an earlier session captured, restored at launch. Upstream's <c>state</c> of <c>StandaloneSessionOptions</c>.</summary>
    internal SavedSession? State { get; init; }

    /// <summary>The config's accounts and secrets, which <see cref="E2E.Credentials.User"/> and <see cref="Secrets.Current"/> resolve while the session runs. A fixture passes <c>Config.Secrets</c>.</summary>
    internal Secrets? Registry { get; init; }

    /// <summary>The resolved config the session runs under, whose digest every report it writes carries as <c>project.configDigest</c> (upstream's <c>config</c> of <c>buildReport</c>). A fixture passes <c>HostTestFilters.Resolve</c> of its config.</summary>
    internal ResolvedConfig? Config { get; init; }

    /// <summary>The default agent's model.</summary>
    public IAgentModel? Model { get; init; }

    /// <summary>The default agent's judge for <c>assert</c>, <c>waitFor</c>, and <c>extract</c>. Defaults to <see cref="Model"/>.</summary>
    public IAgentModel? Judge { get; init; }

    /// <summary>The default agent's upstream <c>system</c>: text appended to the act rules. Judges never see it.</summary>
    public string? AgentSystem { get; init; }

    /// <summary>The default agent's project tools, offered to the model beside the agent's own. See <see cref="AgentOptions.Tools"/>.</summary>
    public IReadOnlyDictionary<string, AgentTool>? AgentTools { get; init; }

    /// <summary>The default agent's tools built from <see cref="Services"/> (upstream's <c>({ services }) =&gt; defineTool(...)</c> entries of <c>tools</c>). See <see cref="AgentOptions.ToolFactories"/>.</summary>
    public IReadOnlyDictionary<string, AgentToolFactory>? AgentToolFactories { get; init; }

    /// <summary>The default agent's custom brain, upstream's <c>executor</c>. See <see cref="AgentOptions.Executor"/>.</summary>
    public IStepExecutor? AgentExecutor { get; init; }

    /// <summary>The default agent's upstream <c>context</c>: told to every model call, at most <see cref="MaxContextBytes"/> UTF-8 bytes.</summary>
    public string? AgentContext { get; init; }

    /// <summary>The default agent's <c>judgmentTimeout</c>: the deadline of one <c>assert</c>, <c>waitFor</c>, or <c>extract</c>.</summary>
    public TimeSpan JudgmentTimeout { get; init; } = E2EDefaults.JudgmentTimeout;

    /// <summary>The default agent's <c>maxObservationBytes</c>. See <see cref="AgentOptions.MaxObservationBytes"/>.</summary>
    public int MaxObservationBytes { get; init; } = E2EDefaults.MaxObservationBytes;

    /// <summary>The default agent's <c>maxInputTokens</c>. See <see cref="AgentOptions.MaxInputTokens"/>.</summary>
    public int MaxInputTokens { get; init; } = E2EDefaults.MaxInputTokens;

    /// <summary>The default agent's <c>maxContextBytes</c>. See <see cref="AgentOptions.MaxContextBytes"/>.</summary>
    public int MaxContextBytes { get; init; } = E2EDefaults.MaxContextBytes;

    /// <summary>The default agent's provider options, keyed by provider. See <see cref="ModelRequest.ProviderOptions"/>.</summary>
    public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }

    /// <summary>
    /// Named agents besides the default one, picked per call with the <c>Agent</c> option.
    /// Each starts from the built-in defaults, not from the default agent.
    /// </summary>
    public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }

    /// <summary>The agent a call that names none uses, upstream's <c>agent</c> option of a test or run. Unset, it is <c>default</c>. An unknown name is <c>INVALID_ARGUMENT</c>.</summary>
    public string? Agent { get; init; }

    /// <summary>Upstream's <c>agentContext</c> of a test or group: appended to the context of every agent, after its own.</summary>
    public string? TestAgentContext { get; init; }

    public string? BaseUrl { get; init; }

    /// <summary>The target's <c>app.permissions</c>: what the engine grants the app. Upstream's <c>EngineAppInfo.permissions</c>.</summary>
    public IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; init; }

    /// <summary>The target's <c>app.permissions: 'all'</c>, handed to the engine as <see cref="EngineStartOptions.AllPermissions"/>.</summary>
    public bool AllPermissions { get; init; }

    /// <summary>The target's <c>app.basicAuth</c>, handed to the engine as <see cref="EngineStartOptions.BasicAuth"/>.</summary>
    public EngineBasicAuth? BasicAuth { get; init; }

    /// <summary>The engine-specific settings of the client this session opens, as upstream's <c>SessionOptions.overrides</c>.</summary>
    public object? Overrides { get; init; }

    /// <summary>The target's <c>app.bundleId</c>, handed to the engine as <see cref="EngineStartOptions.BundleId"/>.</summary>
    public string? BundleId { get; init; }

    /// <summary>The target's <c>app.appPath</c>, handed to the engine as <see cref="EngineStartOptions.AppPath"/>.</summary>
    public string? AppPath { get; init; }

    /// <summary>The target's <c>app.linkBase</c>, handed to the engine as <see cref="EngineStartOptions.LinkBase"/>.</summary>
    public string? LinkBase { get; init; }

    /// <summary>The target's <c>app.launchArguments</c>, handed to the engine as <see cref="EngineStartOptions.LaunchArguments"/>.</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>The target's <c>app.launchArguments</c> when declared as an object, handed to the engine as <see cref="EngineStartOptions.LaunchArgumentValues"/>.</summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue>? LaunchArgumentValues { get; init; }

    /// <summary>Anchors the files a test names, such as a route's fulfill <c>Path</c>. Defaults to the working directory.</summary>
    public string? ProjectRoot { get; init; }

    public IStepCache? Cache { get; init; }

    /// <summary>
    /// Where artifacts go besides the results directory (upstream's <c>artifacts.store</c>): every artifact the attempt registers, a
    /// download or a video, is handed to the store as it is produced, and the store's reference is recorded as the artifact's <c>ref</c>.
    /// Null keeps files local only. The automatic failure screen text and screenshot are not handed over yet.
    /// </summary>
    public IArtifactStore? ArtifactStore { get; init; }

    /// <summary>
    /// The digest of the target app's resolved <c>identity</c> and <c>environment</c> that the replay cache keys on (upstream's
    /// <c>SessionIdentity.appIdentity</c>). Unset, entries key on the <c>test</c> environment alone.
    /// </summary>
    public string? AppIdentity { get; init; }

    /// <summary>
    /// <see cref="AppIdentity"/> with the engine's replay profile folded in, which the replay cache keys on (upstream's <c>replayIdentity</c>).
    /// Saved storage keys on <see cref="AppIdentity"/>. Unset, entries key on <see cref="AppIdentity"/>.
    /// </summary>
    public string? ReplayAppIdentity { get; init; }

    /// <summary>
    /// <see cref="ReplayAppIdentity"/> with a context's own overrides folded in (upstream's <c>replayIdentity(target, overrides)</c>), for the
    /// recordings of a context the test makes on its own target. .NET-only: upstream holds the resolved target.
    /// </summary>
    internal Func<object?, string>? ReplayAppIdentityOf { get; init; }

    /// <summary>
    /// The target's app identity as the report names it (upstream's <c>ResolvedTarget.appIdentity</c>), where <see cref="AppIdentity"/> is the
    /// digest the cache keys on. .NET-only: a session opened from options alone holds no resolved target, and its report names the engine.
    /// </summary>
    internal string? TargetAppIdentity { get; init; }

    /// <summary>The saved session this test restores and the sessions it saves; see <see cref="AttemptSessions"/>. Null for a test that uses none.</summary>
    internal AttemptSessions? Sessions { get; init; }

    /// <summary>Which run of the test this is under repeat-each, 0 for the first; upstream's <c>pair.repeat</c>.</summary>
    internal int Repeat { get; init; }

    /// <summary>
    /// Resolves a configured target a context <see cref="E2ESession.LaunchAsync(TestLaunchOptions)"/> opens on with <see cref="TestLaunchOptions.Target"/> (.NET-only:
    /// upstream's config holds each target's engine; a session receives them from the fixture or run).
    /// </summary>
    internal Func<string, SessionTargetRuntime?>? ResolveTarget { get; init; }

    /// <summary>The run's host reservations, which a context the test makes opens its own runtime with. Upstream's <c>reserveHost</c> of <c>Hosting</c> (<c>run/test-launch.ts</c>).</summary>
    internal ReserveHost? ReserveHost { get; init; }

    /// <summary>The run's own environment, before any engine prepare: a foreign target's context prepares on it (.NET-only; null falls back to the session's worker environment).</summary>
    internal IReadOnlyDictionary<string, string?>? RunEnvironment { get; init; }

    public bool CacheEnabled { get; init; } = true;

    /// <summary><see cref="CacheMode.ReadOnly"/> replays but never writes or deletes recordings.</summary>
    public CacheMode CacheMode { get; init; } = CacheMode.ReadWrite;

    /// <summary>
    /// When true, an act never calls the model: a recording that no longer matches fails it with <c>REPLAY_STALE</c>, so does a
    /// <c>no-entry</c> miss while a <see cref="FileStepCache"/> holds a recording of the same step under another key, and a step the cache
    /// does not cover (no recording, a <c>gap</c> or <c>truncated</c> one, an unreadable store, an executor with the cache off) fails with <c>REPLAY_MISSING</c>.
    /// Retries replay too, and the session never writes or deletes a recording, whatever <see cref="CacheMode"/> says.
    /// </summary>
    public bool CacheStrict { get; init; }

    /// <summary>What turned <see cref="CacheStrict"/> on, for the advice a stale strict replay carries. Unset, the config key did.</summary>
    internal CacheStrictSource? CacheStrictSource { get; init; }

    /// <summary>How long the engine may take to start. Upstream <c>launchTimeout</c>.</summary>
    public TimeSpan LaunchTimeout { get; init; } = E2EDefaults.LaunchTimeout;

    /// <summary>How long the engine may take to shut down on dispose. Upstream <c>cleanupTimeout</c>.</summary>
    public TimeSpan CleanupTimeout { get; init; } = E2EDefaults.CleanupTimeout;

    public required string TestTitle { get; init; }

    /// <summary>
    /// The full name of the test's class, which stands for upstream's test file: it joins the title in the result id and leads the
    /// name of the result's directory, so two tests with one title in two classes keep apart. The NUnit and xUnit adapters set it,
    /// and <c>e2e explore</c> sets <see cref="Explore.ExploreFile"/>. It also makes the session a test, as upstream's
    /// <c>environment.test</c> does: every prompt then opens with <c>Test: &lt;TestTitle&gt;</c>. Null keeps the title
    /// alone as the identity and adds no title line, as for an <c>e2e mcp</c> session, which runs no test.
    /// </summary>
    public string? TestFile { get; init; }

    /// <summary>The name of the test's method (.NET-only). With <see cref="TestFile"/> it is the test's id in the report (<see cref="Ids.TestId"/>), shared by every row of a parameterized test.</summary>
    internal string? TestMethod { get; init; }

    /// <summary>The line that declares the test (upstream's <c>source</c> of a registered test).</summary>
    internal SourceLocation? TestSource { get; init; }

    public TimeSpan TestTimeout { get; init; } = E2EDefaults.TestTimeout;

    /// <summary>.NET-only: the clock the test's deadline reads (a test moves it).</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    public TimeSpan ActionTimeout { get; init; } = E2EDefaults.ActionTimeout;

    public TimeSpan AssertionTimeout { get; init; } = E2EDefaults.AssertionTimeout;

    /// <summary>How long one <c>ActAsync</c> may run unless <see cref="ActOptions.Timeout"/> says otherwise. Judgments use <see cref="JudgmentTimeout"/>.</summary>
    public TimeSpan StepTimeout { get; init; } = E2EDefaults.StepTimeout;

    /// <summary>How long a replay waits for each recorded target and for the recorded end state.</summary>
    public TimeSpan ReplayTimeout { get; init; } = E2EDefaults.ReplayTimeout;

    /// <summary>The default agent's model calls per agent call, 1 through 100.</summary>
    public int MaxModelCalls { get; init; } = E2EDefaults.MaxModelCalls;

    /// <summary>Actions one <c>ActAsync</c> may take, 1 through 100. <see cref="ActOptions.MaxSteps"/> can only lower it.</summary>
    public int MaxSteps { get; init; } = E2EDefaults.MaxSteps;

    /// <summary>
    /// Receives each <c>expect.soft</c> failure as it happens. Null keeps them
    /// on the session until <see cref="E2ESession.CloseSoftFailures"/>.
    /// </summary>
    public Action<TestException>? OnSoftFailure { get; init; }

    /// <summary>
    /// Whether the session reports its start, steps, and end to the process's run events. Off for a session whose run a test supplies.
    /// </summary>
    internal bool EmitRunEvents { get; init; } = true;

    /// <summary>
    /// Whether the session reports the test's own <c>test-started</c> and <c>test-finished</c> events; false when the run owns them, so a test
    /// that retries reports them once per result, as upstream's runner does (.NET-only: a session is one attempt). Attempt events still come from the session.
    /// </summary>
    internal bool EmitsTestLifecycle { get; init; } = true;

    /// <summary>
    /// The test the run's events name, when the run that registered it says so (upstream's <c>pair.test</c>); null names it from the file and
    /// title. The run then tells a serial member's result itself, after its group.
    /// </summary>
    internal E2E.Reports.TestIdentity? EventIdentity { get; init; }

    /// <summary>The serial group of <see cref="EventIdentity"/> (upstream's <c>pair.test.serialId</c>); null for a test outside one.</summary>
    internal string? EventSerialId { get; init; }

    /// <summary>
    /// Whether the session runs a serial group's members, which share it. Its <c>test-started</c> then carries the group's <c>SerialId</c>, and each later member
    /// starts through <see cref="E2ESession.StartSerialMember"/>. .NET-only: upstream's scheduler tells each member's start itself.
    /// </summary>
    internal bool SerialGroup { get; init; }

    /// <summary>See <see cref="E2EFixture.TypeArgumentsOf"/>.</summary>
    internal string? SerialTypeArguments { get; init; }

    /// <summary>
    /// Whether the session launches a serial group's engine session for its members (<c>InMemorySerialHost</c>) and runs nothing of its own. It takes the screens
    /// of a traced group attempt and writes no trace page: the group's are written from its attempt record. .NET-only.
    /// </summary>
    internal bool LaunchesSerialGroup { get; init; }

    /// <summary>Live progress of the attempt's steps; null feeds none. Upstream's <c>onProgress</c> of the step recorder.</summary>
    internal Action<StepProgress>? OnProgress { get; init; }

    /// <summary>
    /// Reports whether the test has already failed. Once it returns true, a passing check no longer
    /// verifies acts, so a teardown assertion after a failure does not record them.
    /// </summary>
    public Func<bool>? TestFailed { get; init; }

    /// <summary>The target's name in a stored screenshot's file name. Defaults to the engine's platform.</summary>
    public string? TargetName { get; init; }

    /// <summary>
    /// <c>E2E_UPDATE_SNAPSHOTS=1</c>: <c>ToHaveScreenshotAsync</c> writes each stored screenshot it finds missing or
    /// different, and passes.
    /// </summary>
    public bool UpdateSnapshots { get; init; }

    /// <summary>
    /// <c>ignoreSnapshots</c>: <c>ToHaveScreenshotAsync</c> passes without reading the screen or a stored screenshot, and writes nothing, even with
    /// <see cref="UpdateSnapshots"/>.
    /// </summary>
    public bool IgnoreSnapshots { get; init; }

    /// <summary>Where a failed screenshot comparison puts its diff, actual, and expected images. Defaults to <c>.e2e/results</c> under the project root.</summary>
    public string? ResultsDirectory { get; init; }

    /// <summary>
    /// The directory a <c>--last-failed</c> rerun files its attempts in, inside each test's directory (<c>rerun-&lt;n&gt;</c>, upstream's <c>rerunDir</c>), so no
    /// attempt writes over the evidence of the report it reruns. Null for any other run.
    /// </summary>
    internal string? RerunDir { get; init; }

    /// <summary>The <c>launch()</c> host this session belongs to, handed to the engine; the target is held by one host.</summary>
    internal string? HostId { get; init; }

    /// <summary>The share of a launch the session's learned values go to, kept until its worker closes (upstream's <c>launchSharing</c>); none for a test's session.</summary>
    internal Secrecy.Sharing? LaunchSharing { get; init; }

    /// <summary>The run's models, which preflight each agent on its first use. Null gives the session models of its own.</summary>
    internal WorkerModels? Models { get; init; }

    /// <summary>
    /// The folders, under <see cref="ResultsDirectory"/>, the attempt's artifacts go in, given the attempt's id. Null names them after the test, as a
    /// run does. Upstream's <c>identity</c> of <c>openWorker</c>, whose <c>segments</c> a <c>launch()</c> host names after its token.
    /// </summary>
    internal Func<string, IReadOnlyList<string>>? ArtifactSegments { get; init; }

    /// <summary>The test file a call was made from, project-relative with <c>/</c> separators. Null derives it from the caller file and the project root.</summary>
    internal Func<string?, string?>? SnapshotTestFileOf { get; init; }

    /// <summary>The config's <c>snapshotPathTemplate</c>: where <c>ToHaveScreenshotAsync</c> keeps a stored screenshot, from the project root.</summary>
    internal string SnapshotPathTemplate { get; init; } = SnapshotPath.DefaultSnapshotPathTemplate;

    /// <summary>Overrides the <c>CI</c> environment variable for <c>ToHaveScreenshotAsync</c>.</summary>
    internal bool? Ci { get; init; }

    /// <summary>What the handle's hooks were told about the app: the one a context made beside the test's opens its own handle with (<see cref="EngineSpec.Sibling"/>).</summary>
    internal EngineAppInfo? HookApp { get; init; }

    /// <summary>Which attempts record a trace. The session only carries the setting; <see cref="Attempt"/> says which attempt this is.</summary>
    public ResolvedRecording Trace { get; init; } = new(RecordingMode.RetainOnFailure, RecordingSource.Default);

    /// <summary>Which attempts record a video. The session only carries the setting; <see cref="Attempt"/> says which attempt this is.</summary>
    public ResolvedRecording Video { get; init; } = new(RecordingMode.Off, RecordingSource.Default);

    /// <summary>
    /// <c>E2E_DEBUG=1</c>, the port's counterpart of <c>--debug</c>: the session times its phases and the agent's observe, model,
    /// and action phases, writes the table to stderr when it is released, and keeps each agent step's transcript.
    /// </summary>
    public bool Debug { get; init; }

    /// <summary>
    /// <c>E2E_AI_TRACE=1</c>, the port's counterpart of <c>--ai-trace</c>: every model call of the test is recorded as OpenTelemetry
    /// spans and added to <c>ai-trace-&lt;process id&gt;.json</c> next to the results directory (<c>.e2e</c> by default) when the session is released.
    /// </summary>
    public bool AiTrace { get; init; }

    /// <summary>Where the phase table goes when <see cref="Debug"/> is on. Defaults to stderr.</summary>
    internal TextWriter? DebugOutput { get; init; }

    /// <summary>1 is the first try. Later attempts do not replay, and still record verified acts.</summary>
    public int Attempt { get; init; } = 1;
}
