// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>The least, the most, and the default of a bound option. Upstream's inline <c>{ min, max, default }</c>.</summary>
public sealed record ExploreBounds<T>(T Min, T Max, T Default);

/// <summary>What <see cref="Explore.ExploreAsync"/> explores, as, and with.</summary>
public sealed class ExploreOptions
{
    /// <summary>What to explore for. Blank is <see cref="Explore.DefaultGoal"/>. At most <see cref="Explore.MaxGoalChars"/> characters once its secret values are redacted.</summary>
    public string? Goal { get; init; }

    /// <summary>Where the config is looked for, and the project root when <see cref="RawConfig"/> is set. Defaults to the working directory.</summary>
    public string? Cwd { get; init; }

    /// <summary>The config file, instead of the nearest <c>e2e.config.json</c> above <see cref="Cwd"/>.</summary>
    public string? ConfigPath { get; init; }

    /// <summary>The target to explore. The config declares one; a name that is not it is <c>UNKNOWN_TARGET</c>.</summary>
    public string? Target { get; init; }

    /// <summary>The agent (<c>agents.&lt;name&gt;</c>) the exploration runs as. Defaults to <c>default</c>.</summary>
    public string? Agent { get; init; }

    /// <summary>
    /// The name of a session already restored into the app, which the exploration starts signed in with, as upstream's <c>session</c>:
    /// the planner and the explorer are told not to sign in again, and the planner does not offer the other-account lens. The port has
    /// no setup runner here, so unlike upstream the option does not run the setup or restore the state itself; the host that passes an
    /// <see cref="Engine"/> has done both.
    /// </summary>
    public string? Session { get; init; }

    /// <summary>
    /// A git ref, such as <c>origin/main</c>, to explore the change since: the planner reads what differs from the merge base of the ref and
    /// HEAD, and plans its charters from it. With no <see cref="Goal"/>, the goal is <see cref="Explore.DefaultChangeGoal"/>. An empty ref,
    /// one starting with <c>-</c>, or one git cannot measure from is <c>INVALID_CHANGED_SINCE</c>.
    /// </summary>
    public string? ChangedSince { get; init; }

    /// <summary>Exploration steps, <see cref="Explore.StepBounds"/>.</summary>
    public int? MaxSteps { get; init; }

    /// <summary>The run's wall clock, <see cref="Explore.TimeoutBounds"/>.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Shows the browser window. Has no effect on an <see cref="Engine"/> of your own.</summary>
    public bool Headed { get; init; }

    /// <summary>The output directory (<c>--output</c>), over the config's <c>output</c>. Finding screenshots and trace pages are kept in <c>results/</c> under it (upstream's <c>output</c>).</summary>
    public string? Output { get; init; }

    /// <summary>
    /// A config value instead of a discovered file, for a host that builds one in code. <see cref="Cwd"/> is the project root then.
    /// </summary>
    public E2EConfig? RawConfig { get; init; }

    /// <summary>
    /// Agents given in code, by name, replacing the config's entry of the same name. Upstream's config file is code, so its agents carry
    /// models and tools; <c>e2e.config.json</c> names a provider and a model id only, so a model of your own or a project tool is set here.
    /// </summary>
    public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }

    /// <summary>The in-tree engine to drive, in place of the target's. Without one, a target that declares none runs on its platform's: <see cref="WebEngine.Create"/> for <c>web</c>.</summary>
    public IEngine? Engine { get; init; }

    /// <summary>
    /// The engine handle to drive, as it is (upstream's <c>engine</c> of a target when it is an <see cref="EngineHandle"/>).
    /// Set this or <see cref="Engine"/>.
    /// </summary>
    public EngineHandle? EngineHandle { get; init; }

    /// <summary>
    /// The v2 engine to drive, as it is (upstream's <c>engine</c> of a target, an <see cref="Engine{TWorkerData}"/>); an <see cref="Engine{TWorkerData}"/>
    /// the selected target declares (<see cref="E2EConfig.WithTarget{TWorkerData}(string, Engine{TWorkerData})"/>) is driven without setting it. Set one of this,
    /// <see cref="Engine"/> and <see cref="EngineHandle"/>. .NET-only name: <see cref="Engine"/> is the in-tree engine, and a property cannot be generic.
    /// </summary>
    public IEngineDefinition? EngineDefinition { get; init; }

    /// <summary>
    /// Ends the exploration on an uncaught exception or unhandled rejection in this process, so services still stop. For a caller that owns
    /// the process (<c>e2e explore</c>); anyone else keeps their own handlers. Upstream's <c>catchUncaught</c>.
    /// </summary>
    internal bool CatchUncaught { get; init; }

    /// <summary>
    /// Upstream's <c>forceSignal</c> (a second Ctrl+C): it aborts the stop signal of the services the exploration started, so their
    /// teardown is cut short.
    /// </summary>
    internal CancellationToken ForceSignal { get; init; }

    /// <summary>
    /// Builds the engine of an <c>ios</c> or <c>android</c> target when <see cref="Engine"/> is not set. .NET-only: <c>E2E</c> cannot reference
    /// <c>E2E.Mobile</c>, so the host (<c>e2e explore</c>) supplies it.
    /// </summary>
    internal Func<TargetConfig, IEngineDefinition>? CreateMobileEngine { get; init; }

    /// <summary>
    /// Builds the v2 engine of a <c>windows</c> target when no engine is set. .NET-only: <c>E2E</c> cannot reference
    /// <c>E2E.WinApp</c>, so the host (<c>e2e explore</c>) supplies it.
    /// </summary>
    internal Func<TargetConfig, IEngineDefinition>? CreateWindowsEngine { get; init; }

    /// <summary>
    /// Builds the v2 engine of a <c>macos</c> target when no engine is set. .NET-only: <c>E2E</c> cannot reference
    /// <c>E2E.Desktop</c>, so the host (<c>e2e explore</c>) supplies it.
    /// </summary>
    internal Func<TargetConfig, IEngineDefinition>? CreateMacosEngine { get; init; }

    /// <summary>
    /// The accounts the explorer can sign in with, by name. Each travels into every step as the username and a password secret
    /// named <c>&lt;name&gt;.password</c>, which the explorer fills with <c>type_secret</c>; the password never reaches a model.
    /// The config's <c>credentials</c> are always accounts, as upstream carries them; this adds accounts the config does not declare
    /// (.NET-only: <c>e2e explore</c> passes the <c>E2E_USER_*</c> pairs of the environment).
    /// </summary>
    public IReadOnlyDictionary<string, UserCredential>? Credentials { get; init; }

    /// <summary>
    /// Notices decided before the run starts: the target and agent chosen, a replaced executor. When null, they reach the run's events
    /// once the run starts, as <see cref="NoticeEvent"/>s of the run.
    /// </summary>
    public Action<string>? Notice { get; init; }

    /// <summary>Receives the exploration's progress as it happens. Upstream's <c>onEvent</c> sink for the <c>explore</c> run events.</summary>
    public ExploreListener? OnProgress { get; init; }

    /// <summary>
    /// Receives this exploration's run events as they happen: the run's start, the notices decided before it as notices of the run
    /// (unless <see cref="Notice"/> takes them), an <see cref="ExploreEvent"/> for each planning decision, step, and finding, the test's
    /// own events, and <c>run-finished</c> last. It must not block; a sink that throws is called no more and does not fail the run. A call
    /// that throws (a cancel, or an app or engine that fails to start) sends no <c>run-finished</c>. Upstream's <c>onEvent</c>.
    /// </summary>
    public Action<RunEvent>? OnEvent { get; init; }

    /// <summary>
    /// Which attempts keep a trace page, upstream's <c>--trace [mode]</c>; over the target's and the config's <c>trace</c>. The exploration is
    /// one attempt, so a retry mode keeps none. Defaults to the target's mode, <c>retain-on-failure</c> unless the config says otherwise.
    /// An exploration's own verdict, the issues its findings tell, gets no page.
    /// </summary>
    public RecordingMode? Trace { get; init; }

    /// <summary>
    /// Which attempts record a video, upstream's <c>--video [mode]</c>; over the target's and the config's <c>video</c>. The exploration is
    /// one attempt, so a retry mode records none. Defaults to the target's mode, <c>off</c> unless the config says otherwise.
    /// </summary>
    public RecordingMode? Video { get; init; }

    /// <summary>Upstream's <c>--debug</c>: prints the phase timings and the agent step table to stderr. <c>E2E_DEBUG=1</c> turns it on too.</summary>
    public bool Debug { get; init; }

    /// <summary>
    /// Upstream's <c>--ai-trace</c>: records every model call to <c>ai-trace-&lt;process id&gt;.json</c> next to the results directory
    /// (<c>.e2e</c> by default). <c>E2E_AI_TRACE=1</c> turns it on too.
    /// </summary>
    public bool AiTrace { get; init; }
}

/// <summary>What an exploration ended with. Upstream's <c>ExploreOutcome</c>, which extends the runner's <c>RunOutcome</c>.</summary>
/// <param name="Status">How the run ended. An agent step the run could not finish for lack of credentials, environment, or setup is <see cref="RunStatus.Blocked"/>.</param>
/// <param name="ExitCode">0 when the exploration reported no issue (warnings do not count), 1 when it reported one or explored nothing, 2 for a configuration or policy error, 3 for an engine, app, or model provider failure. A failure of closing the exploration joins it: the code is the verdict's combined with the cleanup failure's (precedence 130, 4, 3, 2, 1, 0).</param>
/// <param name="Error">The error that ended the run, or else the first cleanup failure, or null for a pass.</param>
/// <param name="Explore">What was asked, did, and found.</param>
public sealed record ExploreOutcome(RunStatus Status, int ExitCode, E2EException? Error, ReportExplore Explore)
{
    /// <summary>
    /// The run's report, as <see cref="ReportPath"/> holds it; null when the file could not be written or read back. Explorations and tests
    /// of one process that share an output directory share one document.
    /// </summary>
    public Report? Report { get; init; }

    /// <summary>Where <c>report.json</c> was written; null when <see cref="Report"/> is.</summary>
    public string? ReportPath { get; init; }

    /// <summary>Where the process's model calls were written; null when the exploration was not traced.</summary>
    public string? AiTracePath { get; init; }

    /// <summary>The artifacts the exploration's attempt kept, where a finding's <see cref="ReportExploreFinding.ArtifactId"/> is found. .NET-only: upstream's list reporter reads them from the run's result event.</summary>
    internal IReadOnlyList<ArtifactRecord> Artifacts { get; init; } = [];

    /// <summary>The directory the paths of <see cref="Artifacts"/> are relative to. .NET-only, like <see cref="Artifacts"/>.</summary>
    internal string? ArtifactsRoot { get; init; }
}

/// <summary>
/// An exploration: a run whose one test is a goal. The config is loaded as a test run loads it, the exploration body runs as the
/// run's only test, and within that test alone the explorer takes the place of the agent the run uses. The exploration's progress
/// reaches <see cref="ExploreOptions.OnProgress"/>, and its record is <see cref="ExploreOutcome.Explore"/>.
/// </summary>
public static class Explore
{
    /// <summary>The goal when none is given.</summary>
    public const string DefaultGoal = "Explore the app and find bugs";

    /// <summary>The goal with <see cref="ExploreOptions.ChangedSince"/> and none given: the change is the scope. Upstream's <c>DEFAULT_CHANGE_GOAL</c>.</summary>
    public const string DefaultChangeGoal = "Explore what this change affects and find bugs in it";

    /// <summary>
    /// The virtual file of the exploration's test: it joins the goal in the result id and leads the result's directory, and
    /// it makes the exploration a test, so every prompt opens with <c>Test: &lt;goal&gt;</c>. Upstream's <c>EXPLORE_FILE</c>.
    /// </summary>
    internal const string ExploreFile = "explore";

    /// <summary>The most characters a goal may have once its secret values are redacted.</summary>
    public const int MaxGoalChars = 2_000;

    /// <summary>Each step's action and model-call budget when the agent sets none: a charter is longer than a scripted step.</summary>
    private const int DefaultStepBudget = 40;

    /// <summary>One charter's own deadline. The run's remaining time caps it.</summary>
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(240);

    /// <summary>Added to the test timeout so the body's own clock ends the exploration before the attempt's does.</summary>
    private static readonly TimeSpan TimeoutGrace = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Every charter carries every configured account as a step parameter, and step parameters have a size limit. The inventory takes
    /// at most a quarter of it, leaving room for the findings that ride along, so an oversized one is a configuration error before
    /// anything starts and not a failed first step.
    /// </summary>
    private const int MaxCredentialBytes = ActParams.MaxBytes / 4;

    /// <summary>Exploration steps per run, at most: the planner finishes earlier once nothing new is reachable.</summary>
    public static ExploreBounds<int> StepBounds { get; } = new(1, 100, 8);

    /// <summary>The run's wall clock: three minutes to two hours.</summary>
    public static ExploreBounds<TimeSpan> TimeoutBounds { get; } =
        new(TimeSpan.FromMinutes(3), TimeSpan.FromHours(2), TimeSpan.FromMinutes(10));

    /// <summary>
    /// Runs one exploration and returns the outcome with the exploration record. The config is resolved once here, with the agent
    /// <see cref="ExploreOptions.Agent"/> names, so the target, the agent the explorer is built from, and the credential inventory are
    /// what the run uses; a config that does not resolve, an unknown agent, or an unknown target is an error before anything starts,
    /// as a bad flag is. A step the app or the model fails is not thrown: it ends the run, and the outcome carries the error. A failure of closing the attempt (the engine's finish hook) is not thrown either: it joins the outcome as a cleanup error, and its exit code (3 for an engine failure) outranks a verdict's 1, as a run's run errors do.
    /// A cancelled <paramref name="cancellationToken"/> throws <see cref="OperationCanceledException"/>; the run's own timeout ends it as an outcome whose error is <c>CANCELLED</c>.
    /// One exploration holds the process at a time: a second one, or one started while an <see cref="E2EHost"/> is open or from a running test
    /// or suite hook, throws a <see cref="ConfigurationException"/> <c>RUNNER_BUSY</c>, and a host cannot open while one runs.
    /// </summary>
    public static async Task<ExploreOutcome> ExploreAsync(
        ExploreOptions options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        var release = PublicOwnership.ReserveSuiteRun();
        try
        {
            return await RunExplorationAsync(options, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            release();
        }
    }

    /// <summary>The exploration itself, under the reservation <see cref="ExploreAsync"/> holds. Upstream's <c>explore</c> (<c>explore/index.ts</c>).</summary>
    private static async Task<ExploreOutcome> RunExplorationAsync(
        ExploreOptions options,
        CancellationToken cancellationToken
    )
    {
        using var events = EventSink.Enter(options.OnEvent);
        // Without a sink of the caller's, what is decided before the run starts waits for its start and reaches the run's events.
        var earlyNotices = new List<string>();
        var notice = options.Notice ?? earlyNotices.Add;
        var givenGoal = ValidGoal(options.Goal);
        Changes.ValidateChangedSince(options.ChangedSince);
        var budgets = new ExploreBudgets(
            ResolveBounded(options.MaxSteps, StepBounds, "maxSteps", value => value),
            ResolveBounded(options.Timeout, TimeoutBounds, "timeout", value => (int)value.TotalMilliseconds)
        );

        var config = LoadConfig(options);
        var projectRoot = options.RawConfig is null
            ? config.ProjectRoot
            : Path.GetFullPath(options.Cwd ?? config.ProjectRoot);
        var target = PickTarget(config.Targets, options.Target, notice);
        var credentials = NormalizeCredentials(ConfiguredAccounts(config, options.Credentials));
        CheckCredentialInventory(credentials);
        var secrets = config.AllSecrets.Concat(credentials.Values.Select(credential => credential.Password)).ToList();
        var redactor = Redactor.For(secrets);
        var change = await ExploreChangeAsync(options.ChangedSince, projectRoot, secrets, notice, cancellationToken)
            .ConfigureAwait(false);
        var goal = givenGoal ?? (change is null ? DefaultGoal : DefaultChangeGoal);

        // An exploration runs as exactly one agent: the one named, else `default`.
        var entries = config.Agents.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.CreateOptions(),
            StringComparer.Ordinal
        );
        foreach (var pair in options.Agents ?? new Dictionary<string, AgentOptions>())
        {
            entries[pair.Key] = pair.Value;
        }

        var agentName = options.Agent ?? "default";
        if (!entries.TryGetValue(agentName, out var entry))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "unknown agent \""
                    + agentName
                    + "\"; configured: "
                    + string.Join(", ", entries.Keys)
                    + Suggestions.DidYouMean(agentName, [.. entries.Keys])
            );
        }

        if (!string.Equals(agentName, "default", StringComparison.Ordinal))
        {
            notice("exploring with agent \"" + agentName + "\"");
        }

        var state = new ExploreState(RedactGoal(goal, redactor), budgets, redactor: redactor, change: change?.Report);
        if (options.OnProgress is { } listener)
        {
            state.Subscribe(listener);
        }

        // The run's event spine carries the exploration too, so a reporter on it renders the moments with the test's own events.
        state.Subscribe(progress => RunEvents.Emit(new ExploreEvent(progress)));

        var resolved = ResolvedAgent.From(agentName, entry);
        var explorer = WithStepBudgets(
            ExploreExecutor.ResolveExplorer(new ExplorerOptions(state, agentName, entry, resolved, notice)),
            options.Session,
            change?.Brief
        );

        // The context the step budgets joined in is checked as the agent resolves.
        _ = ResolvedAgent.From(agentName, explorer);

        // The explorer replaces the agent for the exploration alone. The exploration pins no retries and runs with the cache off.
        entries[agentName] = explorer;
        var defaultAgent = entries["default"];
        if (
            new object?[] { options.Engine, options.EngineHandle, options.EngineDefinition }.Count(set =>
                set is not null
            ) > 1
        )
        {
            throw new ArgumentException("Set only one of Engine, EngineHandle and EngineDefinition.", nameof(options));
        }

        // A target that holds an engine is driven as it is, as upstream drives every engine.
        var declaredDefinition = options.EngineDefinition
            ?? (
                options.Engine is null && options.EngineHandle is null
                    ? target.Engine
                        ?? (
                            target switch
                            {
                                { EngineHandle: null, Platform: "windows" } => options.CreateWindowsEngine?.Invoke(
                                    target
                                ),
                                { EngineHandle: null, Platform: "macos" } => options.CreateMacosEngine?.Invoke(target),
                                { EngineHandle: null, Platform: "ios" or "android" } =>
                                    options.CreateMobileEngine?.Invoke(target),
                                _ => null,
                            }
                        )
                    : null
            );
        // A target that declares none runs on the engine of its platform.
        if (
            declaredDefinition is null
            && options is { Engine: null, EngineHandle: null }
            && target.EngineHandle is null
        )
        {
            declaredDefinition = TargetEngines.Create(target, options.Headed ? false : null);
        }

        var definition = declaredDefinition is null ? null : EngineDefinitions.Of(declaredDefinition);
        var handle = definition is null
            ? options.EngineHandle ?? (options.Engine is null ? target.EngineHandle : null)
            : null;
        if (definition is not null)
        {
            TargetApps.CheckTargetApp(target, definition);
        }
        else if (handle is not null)
        {
            TargetApps.CheckTargetApp(target, handle);
        }

        var engine = handle is not null || definition is not null ? null : options.Engine;
        var trace = options.Trace is { } traceFlag
            ? new ResolvedRecording(traceFlag, RecordingSource.Run)
            : target.Trace;
        var video = options.Video is { } videoFlag
            ? new ResolvedRecording(videoFlag, RecordingSource.Run)
            : target.Video;
        using var uncaught = new UncaughtRun(options.CatchUncaught, redactor.Redact, cancellationToken);
        var runToken = uncaught.Token;
        // Upstream's `interrupt()` in `runner.ts`: the interrupt is said at once, so a bounded teardown is not mistaken for a hang.
        using var interrupted = cancellationToken.Register(() =>
            RunEvents.Emit(new RunInterruptedEvent(InterruptMode.Graceful))
        );

        // The exploration is a run of one test on one target: its start is announced before the services' setup, its plan after it.
        await HostRun.StartedAsync(config, [target.Name], agentName).ConfigureAwait(false);
        foreach (var message in earlyNotices)
        {
            HostRun.Notice(secrets, new RunNotice(new RunNoticeSource(), NoticeLevel.Info, message));
        }

        foreach (var message in RecordingNotices.Of([(trace.Mode, video.Mode, 0)], explore: true))
        {
            HostRun.Notice(secrets, new RunNotice(new RunNoticeSource(), NoticeLevel.Warning, message));
        }

        // The target's services start while its engine is prepared, under one startup signal: the first failure of either cancels the
        // other and is the run's (upstream's `runner.ts`). A served app's URL is the service's, so the session opens once both are done.
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(runToken);
        ExceptionDispatchInfo? startFailure = null;
        async Task<T> StartingAsync<T>(Func<Task<T>> start)
        {
            try
            {
                return await start().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (
                    !startup.IsCancellationRequested
                    && Interlocked.CompareExchange(ref startFailure, ExceptionDispatchInfo.Capture(ex), null) is null
                )
                {
                    await startup.CancelAsync().ConfigureAwait(false);
                }

                throw;
            }
        }

        var startupCleanup = new List<Exception>();
        var targetName = target.Name;
        var acquiring = StartingAsync(() =>
            RunApps.AcquireAsync(
                config,
                target,
                (line, _) => options.Notice?.Invoke(line),
                startup.Token,
                options.ForceSignal,
                // Once the engine is up too, below.
                checkAgentTools: false
            )
        );
        // What a handle or v2 engine is started with: its base URL. A served app's is the service's, so that one waits for the services.
        EngineAppInfo? HookApp(TargetConfig opened) =>
            engine is null
                ? TargetApps.EngineAppInfoOf(
                    TargetApps.ResolveTargetApp(opened.Name, opened.App, environment: opened.Environment)
                )
                : null;
        var declared = target;
        var served = engine is null && declared.App.Service is not null;
        var preparing = StartingAsync(() =>
            Standalone.OpenWorkerAsync(
                new StandaloneHostOptions
                {
                    Engine = engine,
                    EngineHandle = handle,
                    Definition = definition,
                    App = served ? null : HookApp(declared),
                    StartApp = served ? async () => HookApp((await acquiring.ConfigureAwait(false)).Target) : null,
                    TargetName = targetName,
                    ProjectRoot = Path.GetFullPath(projectRoot),
                    CleanupTimeout = config.CleanupTimeout,
                    LaunchTimeout = config.LaunchTimeout,
                    Notice = (_, line) => HostRun.WorkerNotice(secrets, targetName, line),
                    CancellationToken = startup.Token,
                    OnStartupCleanup = startupCleanup.Add,
                }
            )
        );
        await ((Task)Task.WhenAll(acquiring, preparing)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        var acquired = acquiring.IsCompletedSuccessfully ? acquiring.Result : null;
        var host = preparing.IsCompletedSuccessfully ? preparing.Result : null;
        var opening = false;
        var appFailures = new List<Exception>();
        Task StopServicesAsync() =>
            acquired?.Processes.StopAsync(appFailures.Add, options.ForceSignal) ?? Task.CompletedTask;
        var resultsDirectory = OutputLayout.Of(config.ResolveOutput(options.Output)).Results;
        IAppProcesses appProcesses;
        StandaloneAttempt attempt;
        try
        {
            startFailure?.Throw();
            (target, appProcesses) = await acquiring.ConfigureAwait(false);
            var worker = await preparing.ConfigureAwait(false);
            RunApps.CheckAgentTools(config, acquired!.Services);
            RunEvents.Emit(new PlanEvent(1, [(ExploreFile, target.Name, 1)]));
            var sessionOptions = new E2ESessionOptions
            {
                Engine = engine,
                EngineHandle = handle,
                Definition = definition,
                Services = acquired!.Services,

                // The report carries the config's digest as upstream's report does: the agents built in code stand in for the file's, as a fixture's do.
                Config = HostTestFilters.Resolve(config, [], options.Agents, target),
                Model = defaultAgent.Model,
                Judge = defaultAgent.Judge,
                AgentExecutor = defaultAgent.Executor,
                AgentSystem = defaultAgent.System,
                AgentTools = defaultAgent.Tools,
                AgentToolFactories = defaultAgent.ToolFactories,
                AgentContext = defaultAgent.Context,
                MaxSteps = defaultAgent.MaxSteps ?? E2EDefaults.MaxSteps,
                MaxModelCalls = defaultAgent.MaxModelCalls ?? E2EDefaults.MaxModelCalls,
                JudgmentTimeout = defaultAgent.JudgmentTimeout,
                MaxObservationBytes = defaultAgent.MaxObservationBytes,
                MaxInputTokens = defaultAgent.MaxInputTokens,
                ProviderOptions = defaultAgent.ProviderOptions,
                Agents = entries
                    .Where(pair => !string.Equals(pair.Key, "default", StringComparison.Ordinal))
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                BaseUrl = target.App.Url,
                HookApp = HookApp(target),
                BasicAuth = target.App.BasicAuth,
                Permissions = target.App.Permissions,
                AllPermissions = target.App.AllPermissions,
                ProjectRoot = projectRoot,
                TargetName = target.Name,
                ResultsDirectory = resultsDirectory,
                CacheEnabled = false,
                CacheMode = CacheMode.Off,
                TestTitle = state.Goal,
                TestFile = ExploreFile,
                TestTimeout = budgets.Timeout + TimeoutGrace,
                LaunchTimeout = config.LaunchTimeout,
                CleanupTimeout = config.CleanupTimeout,
                ActionTimeout = config.ActionTimeout,
                AssertionTimeout = config.AssertionTimeout,
                StepTimeout = StepTimeout,
                Trace = trace,
                Video = video,
                OnNotice = line => HostRun.WorkerNotice(secrets, target.Name, line),
                OnTargetNotice = message =>
                    HostRun.Notice(
                        secrets,
                        new RunNotice(new WorkerNoticeSource(target.Name), NoticeLevel.Info, message)
                    ),
                Debug = options.Debug || E2EFixture.IsOn("E2E_DEBUG"),
                AiTrace = options.AiTrace || E2EFixture.IsOn("E2E_AI_TRACE"),
            };

            opening = true;
            attempt = await Standalone.OpenAttemptOnAsync(worker, sessionOptions, runToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // A service or engine that started while the other failed is given back; a host handed to the open closed with it.
            if (host is not null && !opening)
            {
                startupCleanup.AddRange(await host.CloseAsync().ConfigureAwait(false));
            }

            if (startupCleanup.Count > 0 && !runToken.IsCancellationRequested)
            {
                await StopServicesAsync().ConfigureAwait(false);
                await uncaught.ReleaseAsync().ConfigureAwait(false);
                throw StandaloneHost.Combine(ex, startupCleanup);
            }

            // An engine still preparing when the cleanup budget ends, and what else did not clean up, are run errors of their own.
            foreach (var failure in startupCleanup)
            {
                if (failure is E2EException { Code: "CLEANUP_TIMEOUT" })
                {
                    AbandonedWork.LeaveWorkBehind();
                }

                HostRun.Failed(config, failure);
            }

            // The app this exploration started stops with it, whichever way the open failed.
            await StopServicesAsync().ConfigureAwait(false);
            await ThrowUncaughtAsync(uncaught, ex, config, cancellationToken).ConfigureAwait(false);
            throw;
        }

        E2EException? error = null;
        ReportExplore record;
        List<E2EException> cleanupErrors = [];
        InfrastructureException? uncaughtError = null;
        try
        {
            var session = attempt.Session;

            // The values the goal, the app, or a model may echo are redacted wherever they appear.
            foreach (var secret in secrets.Where(secret => secret.Provider is null))
            {
                session.Register(secret.Name, secret.Value);
            }

            var body = ExploreBody.Create(
                new ExploreBodyOptions(
                    state,
                    StepTimeout,
                    // Upstream's explore leaves `openApp` unset, so the body opens whatever the target has: `openInitialApp`.
                    true,
                    credentials,
                    string.Equals(agentName, "default", StringComparison.Ordinal) ? null : agentName,
                    Session: options.Session,
                    // A goal someone wrote asks for exploration: only the default one may be skipped.
                    Change: change is null ? null : new PlanChange(change.Brief.Complete && givenGoal is null)
                )
            );
            Exception? cut = null;
            try
            {
                await body(
                        new ExploreFixtures(new SessionAgent(session.Agent), token =>
                            session.App.OpenInitialAsync(token)
                        ),
                        runToken
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
                when (uncaught.Error is not null && !cancellationToken.IsCancellationRequested && IsCutShort(ex))
            {
                // The uncaught error cut the exploration short: its attempt is interrupted, and that error is the run's.
                cut = ex;
            }
            catch (E2EException ex)
            {
                error = ex;
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                // The caller's interrupt: the attempt is completed as interrupted before the cancellation goes on.
                session.Complete(ex, cancellationToken);
                throw;
            }
            finally
            {
                // Set whatever ended the body, so the release never writes a page for the verdict.
                session.Exploration = state.Snapshot();
            }

            session.Complete(cut ?? error, cut is null ? cancellationToken : runToken);
            record = state.Snapshot();
        }
        finally
        {
            // The attempt is closed on every path. Its failures are the run's cleanup errors: they join the outcome and never replace it.
            IReadOnlyList<Exception> closed;
            try
            {
                closed = await attempt.CloseAsync().ConfigureAwait(false);
            }
            finally
            {
                // A service stops once the engine is done with it, even when closing the attempt throws; its failure joins the cleanup errors the same way.
                await appProcesses.StopAsync(appFailures.Add, options.ForceSignal).ConfigureAwait(false);
            }

            cleanupErrors =
            [
                .. closed
                    .Concat(appFailures)
                    .Select(failure =>
                        ErrorSerializer.TranslateProvisioningError(
                            failure,
                            " while closing the exploration",
                            CancellationToken.None
                        )
                    )
                    .Select(failure => (E2EException)ErrorRedaction.Cause(failure, redactor.Redact)!),
            ];
            uncaughtError = await uncaught.ReleaseAsync().ConfigureAwait(false);
            if (uncaughtError is not null)
            {
                HostRun.Failed(config, uncaughtError);
                await ReportFile
                    .RecordRunErrorAsync(
                        resultsDirectory,
                        ReportError.Of(ErrorSerializer.Serialize(uncaughtError, config.ProjectRoot, redactor.Redact)),
                        !cancellationToken.IsCancellationRequested,
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);
            }

            // As upstream's runner records them, so the report ends with the errors the outcome ends with. This runs in the finally,
            // so a cancellation that skips the outcome still records its teardown failures before it goes on.
            foreach (var failure in cleanupErrors)
            {
                HostRun.Failed(config, failure);
                await ReportFile
                    .RecordRunErrorAsync(
                        resultsDirectory,
                        ReportError.Of(
                            ErrorSerializer.Serialize(failure, config.ProjectRoot, redactor.Redact),
                            "cleanup"
                        ),
                        false,
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);
            }
        }

        // As upstream's runner does at its end: a trace file that could not be written is an error of the run, so it is settled before the
        // verdict and the report are read. The file is the process's, so only a traced exploration answers for it.
        var traced = options.AiTrace || E2EFixture.IsOn("E2E_AI_TRACE");
        var traceFailure = traced
            ? await ReportFile.WriteAiTraceAsync(resultsDirectory, CancellationToken.None).ConfigureAwait(false)
            : null;
        List<E2EException> runErrors = uncaughtError is null ? [] : [uncaughtError];
        if (traceFailure is not null)
        {
            runErrors.Add(new InfrastructureException(traceFailure.Code, traceFailure.Message));
        }

        var exitCode = ErrorSerializer.CombineExitCodes(
            cleanupErrors
                .Concat(runErrors)
                .Select(failure => ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category))
                .Append(Runner.ExitCodeOf(error))
        );
        var status = cleanupErrors.Count > 0 || runErrors.Count > 0 ? RunStatus.Failed : Runner.StatusOf(error);
        var (report, reportPath, traces) = await ReportFile.ReadRunAsync(resultsDirectory).ConfigureAwait(false);

        var aiTracePath = traced
            ? AiTrace.WrittenPath(Path.GetDirectoryName(Path.GetFullPath(resultsDirectory))!)
            : null;
        events?.Finished(exitCode, reportPath, aiTracePath, traces);
        return new ExploreOutcome(
            status,
            exitCode,
            error ?? runErrors.FirstOrDefault() ?? cleanupErrors.FirstOrDefault(),
            record
        )
        {
            Report = report,
            ReportPath = reportPath,
            AiTracePath = aiTracePath,
            Artifacts = attempt.Session.Artifacts,
            ArtifactsRoot = Path.GetFullPath(resultsDirectory),
        };
    }

    /// <summary>
    /// <see cref="ExploreOptions.OnEvent"/> on the process's run events, hearing only what this exploration's flow emits. .NET-only:
    /// upstream's runner hands its sink to an emitter of the run's own, and ends the run itself.
    /// </summary>
    private sealed class EventSink : IDisposable
    {
        private static readonly AsyncLocal<EventSink?> Flow = new();

        private readonly Action<RunEvent> _sink;
        private readonly IDisposable _subscription;
        private bool _failed;

        /// <summary>
        /// Makes the calling flow this exploration's own, with or without a sink, so one that runs inside another's flow is not heard by
        /// that one's sink.
        /// </summary>
        public static EventSink? Enter(Action<RunEvent>? sink)
        {
            var entered = sink is null ? null : new EventSink(sink);
            Flow.Value = entered;
            return entered;
        }

        private EventSink(Action<RunEvent> sink)
        {
            _sink = sink;
            _subscription = RunEvents.Subscribe(new RunEventSubscriber("onEvent", runEvent =>
                {
                    if (ReferenceEquals(Flow.Value, this))
                    {
                        Hear(runEvent);
                    }
                }));
        }

        /// <summary>Sends <c>run-finished</c> to this sink alone: the host that owns the process's run ends it for its reporters.</summary>
        public void Finished(
            int exitCode,
            string? reportPath,
            string? aiTracePath,
            IReadOnlyDictionary<string, string>? traces
        )
        {
            // Nothing is heard after it: an event still being delivered is delivered before the subscription is gone.
            _subscription.Dispose();
            Hear(
                RunEvents.Stamp(
                    new RunFinishedEvent
                    {
                        Status = exitCode switch
                        {
                            0 => ReportRunStatus.Passed,
                            1 => ReportRunStatus.Failed,
                            130 => ReportRunStatus.Interrupted,
                            _ => ReportRunStatus.Error,
                        },
                        ExitCode = exitCode,
                        ReportPath = reportPath,
                        AiTracePath = aiTracePath,
                        Traces = traces,
                    }
                )
            );
        }

        public void Dispose() => _subscription.Dispose();

        [SlopwatchSuppress("SW003", "A stderr that cannot take the warning must not let a broken sink fail the run")]
        private void Hear(RunEvent runEvent)
        {
            if (_failed)
            {
                return;
            }

            try
            {
                _sink(runEvent);
            }
#pragma warning disable CA1031 // A broken sink never fails the run.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                _failed = true;
                try
                {
                    E2E.OutputCapture.Error.WriteLine(
                        "e2e: onEvent threw: " + cause.Message + "; ignoring it for the rest of the run"
                    );
                }
                catch (IOException)
                {
                    // A broken stderr must not let the warning about a broken sink fail the run.
                }
            }
        }
    }

    // Before a test started there is no report: an uncaught error that cut the start short is what the exploration throws, and one beside a
    // failure of its own is told to the run's events while that failure is thrown.
    private static async Task ThrowUncaughtAsync(
        UncaughtRun uncaught,
        Exception failure,
        E2EConfig config,
        CancellationToken cancellationToken
    )
    {
        if (
            await uncaught.ReleaseAsync().ConfigureAwait(false) is not { } cause
            || cancellationToken.IsCancellationRequested
        )
        {
            return;
        }

        if (IsCutShort(failure))
        {
            throw cause;
        }

        HostRun.Failed(config, cause);
    }

    private static bool IsCutShort(Exception failure) =>
        failure is OperationCanceledException or E2EException { Code: EngineErrorCodes.Cancelled };

    private static E2EConfig LoadConfig(ExploreOptions options)
    {
        if (options.RawConfig is { } raw)
        {
            return raw;
        }

        var cwd = Path.GetFullPath(options.Cwd ?? Directory.GetCurrentDirectory());
        var path = options.ConfigPath is null ? E2EConfig.Find(cwd) : Path.GetFullPath(options.ConfigPath, cwd);
        if (path is null)
        {
            throw new ConfigurationException(
                "CONFIG_NOT_FOUND",
                "no " + E2EConfig.FileName + " found from " + cwd + " upward; create one"
            );
        }

        if (!File.Exists(path))
        {
            throw options.ConfigPath is { } explicitPath
                ? E2EConfig.ExplicitConfigNotFound(cwd, explicitPath, path)
                : new ConfigurationException(
                    "CONFIG_NOT_FOUND",
                    "no " + E2EConfig.FileName + " found from " + cwd + " upward; create one"
                );
        }

        return E2EConfig.Load(path);
    }

    /// <summary>
    /// The change <paramref name="changedSince"/> names, read before anything starts, so a ref git cannot measure from fails as a bad flag
    /// does. Every text git gives is redacted of the config's secrets, fragments included, before the brief cuts it. No change since the
    /// base is a notice; the brief says so. Upstream's <c>exploreChange</c> (<c>explore/index.ts</c>).
    /// </summary>
    private static async Task<ExploreChange?> ExploreChangeAsync(
        string? changedSince,
        string projectRoot,
        IReadOnlyList<Secret> secrets,
        Action<string> notice,
        CancellationToken cancellationToken
    )
    {
        if (changedSince is null)
        {
            return null;
        }

        var change = await ExploreChanges
            .ReadExploreChangeAsync(
                new ReadExploreChangeOptions
                {
                    Cwd = projectRoot,
                    ChangedSince = changedSince,
                    CancellationToken = cancellationToken,
                    Redact = Secrecy.StaticOutputLedger(secrets).RedactFragments,
                }
            )
            .ConfigureAwait(false);
        if (change.Report.Files == 0)
        {
            notice("no files changed since " + changedSince);
        }

        return change;
    }

    /// <summary>The goal given, trimmed, or null when none was; one past <see cref="MaxGoalChars"/> is <c>INVALID_CONFIG</c>.</summary>
    private static string? ValidGoal(string? goal)
    {
        var trimmed = goal?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return null;
        }

        return trimmed.Length > MaxGoalChars
            ? throw new ConfigurationException(
                "INVALID_CONFIG",
                "the goal must be at most "
                    + MaxGoalChars.ToString(CultureInfo.InvariantCulture)
                    + " characters, got "
                    + trimmed.Length.ToString(CultureInfo.InvariantCulture)
            )
            : trimmed;
    }

    /// <summary>
    /// The goal with every secret value it spells out redacted. The goal becomes the test's title, its results directory, the report's
    /// goal, and model input, so it is redacted once, here. A marker can be longer than the value it replaces, so the ceiling is
    /// checked again on what the run will keep.
    /// </summary>
    private static string RedactGoal(string goal, Redactor redactor)
    {
        var redacted = redactor.Redact(goal);
        return redacted.Length > MaxGoalChars
            ? throw new ConfigurationException(
                "INVALID_CONFIG",
                "the goal must be at most "
                    + MaxGoalChars.ToString(CultureInfo.InvariantCulture)
                    + " characters with its secret values redacted, got "
                    + redacted.Length.ToString(CultureInfo.InvariantCulture)
            )
            : redacted;
    }

    private static T ResolveBounded<T>(T? value, ExploreBounds<T> bounds, string label, Func<T, int> number)
        where T : struct, IComparable<T>
    {
        if (value is not { } given)
        {
            return bounds.Default;
        }

        if (given.CompareTo(bounds.Min) < 0 || given.CompareTo(bounds.Max) > 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                label
                    + " must be an integer from "
                    + number(bounds.Min).ToString(CultureInfo.InvariantCulture)
                    + " through "
                    + number(bounds.Max).ToString(CultureInfo.InvariantCulture)
                    + ", got "
                    + number(given).ToString(CultureInfo.InvariantCulture)
            );
        }

        return given;
    }

    /// <summary>The target to explore: the one <see cref="ExploreOptions.Target"/> names (an unknown one is <c>UNKNOWN_TARGET</c>), else the first configured.</summary>
    private static TargetConfig PickTarget(
        IReadOnlyList<TargetConfig> targets,
        string? requested,
        Action<string> notice
    )
    {
        if (requested is null)
        {
            if (targets.Count > 1)
            {
                notice("exploring target \"" + targets[0].Name + "\"; pass --target to explore another");
            }

            return targets[0];
        }

        var names = targets.Select(target => target.Name).ToList();
        return targets.FirstOrDefault(target => string.Equals(target.Name, requested, StringComparison.Ordinal))
            ?? throw new ConfigurationException(
                "UNKNOWN_TARGET",
                "unknown target ID \""
                    + requested
                    + "\"; the config declares "
                    + string.Join(", ", names.Select(name => "\"" + name + "\""))
                    + Suggestions.DidYouMean(requested, names)
            );
    }

    /// <summary>
    /// The explorer's agent with per-step budgets that default higher than a scripted step's, a charter being longer. An agent that
    /// left a budget out has set none, whatever number it would default to.
    /// </summary>
    internal static AgentOptions WithStepBudgets(
        AgentOptions explorer,
        string? session = null,
        ChangeBrief? change = null
    ) =>
        new()
        {
            Model = explorer.Model,
            Judge = explorer.Judge,
            Executor = explorer.Executor,
            System = explorer.System,

            // The change rides in the trusted context, never in a step's label: the planner reads it, the explorer judges against it, and the
            // report and the trace page never copy it.
            Context =
                session is null && change is null
                    ? explorer.Context
                    : string.Join(
                        '\n',
                        new[]
                        {
                            explorer.Context,
                            session is null ? null : ExplorePlan.SignedInContext(session),
                            change is null ? null : ExploreChanges.ChangeContext(change.Text),
                        }.Where(part => !string.IsNullOrWhiteSpace(part))
                    ),
            MaxSteps = explorer.MaxSteps ?? DefaultStepBudget,
            MaxModelCalls = explorer.MaxModelCalls ?? DefaultStepBudget,
            JudgmentTimeout = explorer.JudgmentTimeout,
            MaxObservationBytes = explorer.MaxObservationBytes,
            MaxInputTokens = explorer.MaxInputTokens,
            ProviderOptions = explorer.ProviderOptions,
            Tools = explorer.Tools,
            ToolFactories = explorer.ToolFactories,
        };

    /// <summary>
    /// The config's <c>credentials</c>, which are every account upstream's exploration carries (<c>credentialAccounts(resolved.credentials)</c>),
    /// then the accounts <see cref="ExploreOptions.Credentials"/> adds. .NET-only: an added account replaces a configured one of its name.
    /// </summary>
    private static Dictionary<string, UserCredential> ConfiguredAccounts(
        E2EConfig config,
        IReadOnlyDictionary<string, UserCredential>? added
    )
    {
        var accounts = config.Credentials.ToDictionary(
            pair => pair.Key,
            pair => new UserCredential(pair.Value.Username, pair.Value.Password),
            StringComparer.Ordinal
        );
        foreach (var (name, credential) in added ?? new Dictionary<string, UserCredential>())
        {
            accounts[name] = credential;
        }

        return accounts;
    }

    /// <summary>Each account's password as the secret <c>&lt;name&gt;.password</c> for a password field, as upstream's registry names it.</summary>
    private static Dictionary<string, UserCredential> NormalizeCredentials(
        IReadOnlyDictionary<string, UserCredential>? credentials
    ) =>
        (credentials ?? new Dictionary<string, UserCredential>()).ToDictionary(
            pair => pair.Key,
            pair => new UserCredential(
                pair.Value.Username,
                pair.Value.Password.Provider is { } provider
                    ? Secret.Create(pair.Key + ".password", provider, "password")
                    : Secret.Create(pair.Key + ".password", pair.Value.Password.Value, "password")
            ),
            StringComparer.Ordinal
        );

    /// <summary>
    /// The accounts every charter carries, bounded to what a step parameter holds. Measured as the step sees them: the usernames and
    /// the secret placeholders the passwords become there.
    /// </summary>
    private static void CheckCredentialInventory(IReadOnlyDictionary<string, UserCredential> credentials)
    {
        var carried = new JsonObject();
        foreach (var (name, credential) in credentials)
        {
            carried[name] = new JsonObject
            {
                ["username"] = credential.Username,
                ["password"] = new JsonObject
                {
                    ["kind"] = "secret",
                    ["name"] = credential.Password.Name,
                    ["purpose"] = "password",
                },
            };
        }

        var bytes = Encoding.UTF8.GetByteCount(new JsonObject { ["credentials"] = carried }.ToJsonString());
        if (bytes > MaxCredentialBytes)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "explore carries every configured credential into each step: "
                    + credentials.Count.ToString(CultureInfo.InvariantCulture)
                    + " account(s) serialize to "
                    + bytes.ToString(CultureInfo.InvariantCulture)
                    + " bytes, the maximum is "
                    + MaxCredentialBytes.ToString(CultureInfo.InvariantCulture)
                    + "; explore with fewer credentials"
            );
        }
    }

    /// <summary>The session's <see cref="Agent"/> as the exploration body reads it.</summary>
    private sealed class SessionAgent(Agent agent) : IExploreAgent
    {
        public Task<ActResult> ActAsync(string instruction, ActOptions? options, CancellationToken cancellationToken) =>
            agent.ActAsync(instruction, options, cancellationToken);

        public Task<T> ExtractAsync<T>(
            string instruction,
            ExtractOptions? options,
            CancellationToken cancellationToken
        ) => agent.ExtractAsync<T>(instruction, options, cancellationToken);
    }
}
