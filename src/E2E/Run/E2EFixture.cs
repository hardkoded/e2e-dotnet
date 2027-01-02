// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// The part of a test base class that every test framework shares. It holds the settings and
/// starts one <see cref="E2ESession"/> per test. A framework adapter, such as <c>E2E.NUnit.E2ETest</c>,
/// calls <see cref="StartSessionAsync"/> before the test body and commits the session from the
/// framework's result after it.
/// <para>
/// Settings come from <see cref="Config"/>, the nearest <c>e2e.config.json</c> above the
/// test assembly or the working directory. Override a property to change one value for a fixture.
/// </para>
/// </summary>
public abstract class E2EFixture
{
    private static readonly Lazy<E2EConfig> DiscoveredConfig = new(
        () => E2EConfig.Discover(),
        LazyThreadSafetyMode.ExecutionAndPublication
    );

    private E2ESession? _session;
    private IEngine? _engine;
    private EngineHandle? _engineHandle;
    private Engine<object>? _engineDefinition;

    protected App App => Session.App;

    /// <summary>
    /// The test's context on a web target, with the browser's members flat on it (<c>WebContext.GotoAsync</c>, <c>WebContext.Locator</c>). Throws
    /// <see cref="InvalidOperationException"/> on a target that is not a web one. .NET-only: upstream's <c>context</c> narrows to the engine's
    /// context type, which a C# base class cannot do through <see cref="Context"/>.
    /// </summary>
    protected WebContext WebContext =>
        Session.Context.Context as WebContext
        ?? throw new InvalidOperationException("The target is not a web target, so it has no web context.");

    protected Agent Agent => Session.Agent;

    protected Screen Screen => Session.Screen;

    /// <summary>The <c>request</c> fixture: HTTP calls from the test, each one a step in the report (upstream's <c>request</c> fixture).</summary>
    protected APIRequest Request => Session.Context.Request;

    protected TestContext Context => Session.Context;

    /// <summary>The <c>launch</c> fixture: another client in this test. See <see cref="E2ESession.LaunchAsync(TestLaunchOptions)"/>.</summary>
    protected Task<Context> LaunchAsync(TestLaunchOptions options) => Session.LaunchAsync(options);

    /// <summary>The browser object of the session, for the tests of the engine contract that run on an engine without a web context. .NET-only.</summary>
    internal Browser BrowserCore => Session.BrowserCore;

    /// <summary>Whether the test is a member of a serial group, which shares one session (.NET-only: the session tells each member's start).</summary>
    internal virtual bool InSerialGroup => false;

    /// <summary>Whether the session launches a serial group's engine session and runs no test of its own (<see cref="E2ESessionOptions.LaunchesSerialGroup"/>).</summary>
    internal virtual bool LaunchesSerialGroup => false;

    /// <summary>
    /// Whether this fixture starts an attempt that is a test's own, checked for <c>failOnAppError</c> as the session opens: false for a serial group's
    /// launching session and a suite hook's short attempt, which run no test (.NET-only).
    /// </summary>
    internal virtual bool RunsTestAttempt => true;

    /// <summary>Whether the session reports itself to the run's events; off for one that runs no test of its own.</summary>
    internal virtual bool EmitsRunEvents => true;

    /// <summary>Whether the session reports the test's own start and finish; false when the run emits them once per result (.NET-only).</summary>
    internal virtual bool EmitsTestLifecycle => true;

    /// <summary>The test the run's events name (upstream's <c>pair.test</c>); null names it from the file and title.</summary>
    internal virtual E2E.Reports.TestIdentity? EventIdentity => null;

    /// <summary>The serial group of <see cref="EventIdentity"/>; null for a test outside one.</summary>
    internal virtual string? EventSerialId => null;

    /// <summary>The discovered <c>e2e.config.json</c>, or the defaults when there is none. Loaded once per test run.</summary>
    protected virtual E2EConfig Config => DiscoveredConfig.Value;

    /// <summary>
    /// What the agent model, judge, named agents, and replay cache read: the config a host loaded for the test it runs (<c>open_session {test}</c>),
    /// else <see cref="Config"/>. .NET-only: upstream runs the test with the host's resolved config.
    /// </summary>
    private E2EConfig HostedConfig => SessionHandover.HostConfig ?? Config;

    /// <summary>Secrets declared in the config, with <c>E2E_SECRET_{NAME}</c> overrides.</summary>
    protected Secrets Secrets => Config.Secrets;

    /// <summary>
    /// An in-tree <see cref="IEngine"/> this fixture runs, when the target declares none and neither <see cref="CreateEngineDefinition"/> nor
    /// <see cref="CreateEngineHandle"/> returns one. Null, the default, runs the web engine of <see cref="WebEngine.Create"/>.
    /// Prefer <see cref="CreateEngineDefinition"/> for a new engine: this goes with <see cref="IEngine"/>. The base returned a
    /// <see cref="WebEngineAdapter"/> before, so an override that wraps the engine creates one itself instead of calling the base.
    /// </summary>
    protected virtual IEngine? CreateEngine() => null;

    /// <summary>The platform of the engine a fixture that supplies none runs.</summary>
    private const string DefaultEnginePlatform = "web";

    /// <summary>
    /// The engine handle this fixture runs, served as it is, when the target declares none. Override to supply one instead of
    /// <see cref="CreateEngine()"/>. .NET-only: upstream's engines are handles, so a fixture there creates no engine.
    /// </summary>
    protected virtual EngineHandle? CreateEngineHandle() => null;

    /// <summary>
    /// The v2 engine this fixture runs, served as it is, when the target declares none. Override to supply an <see cref="Engine{TWorkerData}"/> instead of
    /// <see cref="CreateEngine()"/>. A web engine (<see cref="WebEngine.Create"/>) starts and ends with each attempt. .NET-only: upstream's target holds its engine, and a test base class has no config to put one in.
    /// </summary>
    protected virtual IEngineDefinition? CreateEngineDefinition() => null;

    /// <summary>
    /// Whether the v2 engine <see cref="CreateEngineDefinition"/> returns is this attempt's own, so its worker starts for the attempt and is disposed
    /// with it. A shared one (the default) starts its worker once per target and keeps it to the run's end. .NET-only: a test framework runs
    /// fixtures side by side, and a mobile fixture's device must be free for the next one when its test ends.
    /// </summary>
    internal virtual bool RunsWorkerPerTest => false;

    /// <summary>
    /// Whether a web engine <see cref="CreateEngineDefinition"/> returns is this attempt's own, whose worker starts and ends with it. The
    /// in-memory runner's is the target's, shared by its tests. .NET-only, as <see cref="RunsWorkerPerTest"/>.
    /// </summary>
    internal virtual bool OwnsWebWorker => true;

    /// <summary>
    /// Gives back what preparing this attempt's own engine leased, once the attempt cannot start (.NET-only: the mobile parallel-fixture device
    /// pool leases a device per attempt). Never throws: cleanup must not replace the start failure.
    /// </summary>
    internal virtual Task ReleaseUnstartedAttemptAsync() => Task.CompletedTask;

    /// <summary>The engines this fixture prepares. Defaults to the process's, so a declared engine is prepared once for every test it runs. .NET-only.</summary>
    internal virtual PreparedEngines Prepared => HostRun.Prepared;

    /// <summary>The run's host reservations, whose fixed ids are what <see cref="Prepared"/> reserved; a context the test makes opens beside the run with them. .NET-only.</summary>
    internal virtual HostReservations Reservations => HostRun.Reservations;

    /// <summary>
    /// The environment this run's workers and services resolve against, under what prepare leaves them. Defaults to the process's. A service
    /// reads it in <see cref="ServiceStartContext.Env"/>; runs in one process share a service only when their environments are the same.
    /// </summary>
    protected virtual IReadOnlyDictionary<string, string?> RunEnvironment => PreparedEngines.ProcessEnvironment();

    /// <summary>The environment this run's services resolve against. Defaults to <see cref="RunEnvironment"/>. .NET-only.</summary>
    internal virtual IReadOnlyDictionary<string, string?>? ServiceEnvironment => RunEnvironment;

    /// <summary>The model for <c>agents.default</c>, or null when the config sets no model.</summary>
    protected virtual IAgentModel? CreateModel() => HostedConfig.Agent.CreateModel() ?? Config.Agent.CreateModel();

    /// <summary>The judge for <c>agents.default</c>: <c>agents.default.judge</c>, or null to judge with <see cref="CreateModel"/>.</summary>
    protected virtual IAgentModel? CreateJudge() => HostedConfig.Agent.CreateJudge() ?? Config.Agent.CreateJudge();

    /// <summary>
    /// The named agents besides <c>default</c>, picked per call with the <c>Agent</c> option.
    /// Defaults to every other <c>agents.&lt;name&gt;</c> entry in the config.
    /// </summary>
    protected virtual IReadOnlyDictionary<string, AgentOptions> CreateAgents()
    {
        return HostedConfig
            .Agents.Where(pair => !string.Equals(pair.Key, "default", StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value.CreateOptions(), StringComparer.Ordinal);
    }

    /// <summary>
    /// The resolved config of the run, whose digest the reports carry. The digest takes the agents as the fixture builds them in code (the default
    /// agent from the members below, the others from <see cref="CreateAgents"/>, both as <c>StartAsync</c> built them), not the <c>agents</c> the file declares.
    /// </summary>
    private ResolvedConfig ResolvedConfigOf(
        IAgentModel? model,
        IAgentModel? judge,
        IReadOnlyDictionary<string, AgentOptions> others,
        IReadOnlyDictionary<string, AgentTool>? tools,
        IReadOnlyDictionary<string, AgentToolFactory>? factories
    )
    {
        var agents = new Dictionary<string, AgentOptions>(others, StringComparer.Ordinal)
        {
            ["default"] = new AgentOptions
            {
                Model = model,
                Judge = judge,
                Executor = AgentExecutor,
                System = AgentSystem,
                Context = AgentContext,
                JudgmentTimeout = JudgmentTimeout,
                MaxObservationBytes = MaxObservationBytes,
                MaxInputTokens = MaxInputTokens,
                MaxContextBytes = MaxContextBytes,
                ProviderOptions = ProviderOptions,
                Tools = tools,
                ToolFactories = factories,
            },
        };
        return HostTestFilters.Resolve(HostedConfig, [], agents, DeclaredTarget);
    }

    /// <summary><c>agents.default.system</c>: text appended to the act rules.</summary>
    protected virtual string? AgentSystem => HostedConfig.Agent.System;

    /// <summary>The project tools of <c>agents.default</c>, offered to the model beside the agent's own. None by default; a device test passes <c>MobileTools.Create(engine)</c>.</summary>
    protected virtual IReadOnlyDictionary<string, AgentTool>? AgentTools => null;

    /// <summary>The tools of <c>agents.default</c> built from the config's services (upstream's <c>({ services }) =&gt; defineTool(...)</c> entries of <c>tools</c>). None by default. See <see cref="AgentOptions.ToolFactories"/>.</summary>
    protected virtual IReadOnlyDictionary<string, AgentToolFactory>? AgentToolFactories => null;

    /// <summary>
    /// The custom brain of <c>agents.default</c>, upstream's <c>executor</c>. None by default: an executor is code, so the config file cannot name one.
    /// With one, <see cref="AgentSystem"/> and <see cref="AgentTools"/> must be unset.
    /// </summary>
    protected virtual IStepExecutor? AgentExecutor => null;

    /// <summary>
    /// <c>artifacts.store</c>: the host store every produced artifact is handed to. None by default: a store is code, so the config file cannot name one
    /// (<see cref="E2EConfig.WithArtifactStore"/> sets it on the config, or override this).
    /// </summary>
    protected virtual IArtifactStore? ArtifactStore => Config.ArtifactStore;

    /// <summary>
    /// Resolves a configured target a context <see cref="E2ESession.LaunchAsync(TestLaunchOptions)"/> opens on with <see cref="TestLaunchOptions.Target"/> (.NET-only:
    /// upstream's config holds each target's engine). A target another than the fixture's runs on the engine its config declares, or on the
    /// platform's engine; override to drive it as the fixture's own.
    /// </summary>
    internal virtual SessionTargetRuntime? ResolveSessionTarget(string name)
    {
        var target = Config.Targets.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, name, StringComparison.Ordinal)
        );
        if (target is null)
        {
            return null;
        }

        var declaredEngine = target.Engine ?? (target.EngineHandle is null ? Prepared.PlatformEngine(target) : null);
        var definition = declaredEngine is null ? null : EngineDefinitions.Of(declaredEngine);
        var handle = definition is null ? target.EngineHandle : null;
        return SessionTargetRuntime.Resolve(
            target,
            null,
            handle,
            definition,
            ProjectRoot,
            ServicesForTarget(Config, target, ServiceEnvironment)
        );
    }

    /// <summary>The values of the running services <paramref name="target"/> sees (upstream's <c>servicesForTarget</c>).</summary>
    private protected static ServiceValues ServicesForTarget(
        E2EConfig config,
        TargetConfig target,
        IReadOnlyDictionary<string, string?>? env = null
    )
    {
        // A test a host runs reads the host's services, as the test's own target does.
        var owner = SessionHandover.HostConfig ?? config;
        // A target whose service exited says so, rather than that the service never started.
        RunApps.FailuresOf(owner).ThrowIfFailed(target.Name);
        return TargetServiceValues.Of(RunApps.ServicesOf(owner, env), owner.ServiceEntries, target);
    }

    /// <summary><c>agents.default.context</c>: project context told to every model call.</summary>
    protected virtual string? AgentContext => HostedConfig.Agent.Context;

    /// <summary>
    /// <c>E2E_AGENT</c>: the agent that calls use when neither the call nor the test (<see cref="AgentAttribute"/>) names one,
    /// the port's counterpart of <c>--agent</c>. Unset, it is <c>default</c>. Override to set it in code.
    /// </summary>
    protected virtual string? RunAgent => TestAgentOptions.RunAgent();

    /// <summary><c>agents.default.judgmentTimeout</c>.</summary>
    protected virtual TimeSpan JudgmentTimeout => HostedConfig.Agent.JudgmentTimeout;

    /// <summary><c>agents.default.maxObservationBytes</c>.</summary>
    protected virtual int MaxObservationBytes => HostedConfig.Agent.MaxObservationBytes;

    /// <summary><c>agents.default.maxInputTokens</c>.</summary>
    protected virtual int MaxInputTokens => HostedConfig.Agent.MaxInputTokens;

    /// <summary><c>agents.default.maxContextBytes</c>.</summary>
    protected virtual int MaxContextBytes => HostedConfig.Agent.MaxContextBytes;

    /// <summary><c>agents.default.providerOptions</c>.</summary>
    protected virtual IReadOnlyDictionary<string, System.Text.Json.JsonElement>? ProviderOptions =>
        HostedConfig.Agent.ProviderOptions;

    /// <summary>The test's own <c>failOnAppError</c> option, over the target's (upstream's <c>failOnAppError</c> of a test or group); null leaves it to the target.</summary>
    internal virtual bool? FailOnAppErrorOption(System.Reflection.MethodBase? testMethod) =>
        TestTargetOptions.FailOnAppErrorOf(GetType(), testMethod);

    /// <summary>Whether the attempt of <paramref name="testMethod"/> fails on the app's uncaught errors: the test's or group's option, else its target's (upstream's <c>failsOnAppError</c>).</summary>
    internal bool FailsOnAppError(System.Reflection.MethodBase? testMethod) =>
        FailOnAppErrorOption(testMethod) ?? DeclaredTarget.FailOnAppError;

    /// <summary>
    /// Checks the app's uncaught errors when the test body ended, before teardown: notes what was verified and captures the screen the app threw on
    /// there, so teardown that navigates away cannot replace it (upstream's <c>failOnAppError</c> check before <c>enter('afterEach')</c>). The
    /// returned failure stays pending until the teardown is over, since a teardown failure comes first.
    /// </summary>
    internal Task<TestException?> AppErrorsAfterBodyAsync(System.Reflection.MethodBase? testMethod) =>
        AppErrorsAfterBodyAsync(CurrentSession, testMethod);

    /// <inheritdoc cref="AppErrorsAfterBodyAsync(System.Reflection.MethodBase?)"/>
    internal async Task<TestException?> AppErrorsAfterBodyAsync(
        E2ESession? session,
        System.Reflection.MethodBase? testMethod
    )
    {
        if (!FailsOnAppError(testMethod) || session is null)
        {
            return null;
        }

        var failure = session.UncaughtAppErrorFailure();
        if (failure is null)
        {
            return null;
        }

        session.NoteAppErrorAtBody();
        await session.CaptureFailureEvidenceAsync(failure).ConfigureAwait(false);
        return failure;
    }

    /// <summary>
    /// Checks the app's uncaught errors once the hooks and teardown settled: closes the clients the test left open first, so an error one reports
    /// while it closes counts (upstream's <c>guests.closeAll()</c> and final <c>failOnAppError</c> check). Null when none did.
    /// </summary>
    internal async Task<TestException?> AppErrorsAfterTeardownAsync(System.Reflection.MethodBase? testMethod) =>
        await AppErrorsAfterTeardownAsync(CurrentSession, testMethod).ConfigureAwait(false);

    /// <inheritdoc cref="AppErrorsAfterTeardownAsync(System.Reflection.MethodBase?)"/>
    internal async Task<TestException?> AppErrorsAfterTeardownAsync(
        E2ESession? session,
        System.Reflection.MethodBase? testMethod
    )
    {
        if (!FailsOnAppError(testMethod) || session is null)
        {
            return null;
        }

        await session.CloseGuestsAsync().ConfigureAwait(false);
        if (session.UncaughtAppErrorFailure() is not { } failure)
        {
            return null;
        }

        // The body's check already captured the screen it threw on; one thrown in teardown captures where the teardown left it.
        await session.CaptureFailureEvidenceAsync(failure).ConfigureAwait(false);
        return failure;
    }

    /// <summary>
    /// Checks the session's <c>failOnAppError</c> once it started, and favours the refusal by disposing the session first: an adapter's setup hook
    /// fails the test, and a test that never ran its teardown must not leak the session.
    /// </summary>
    [SlopwatchSuppress(
        "SW003",
        "The refusal is the failure to report, so a failure while disposing the refused session is dropped"
    )]
    internal async Task RequireAppErrorsForSessionAsync()
    {
        try
        {
            CurrentSession?.RequireFailOnAppError();
        }
        catch
        {
            if (TakeSession() is { } refused)
            {
                try
                {
                    await refused.DisposeAsync().ConfigureAwait(false);
                }
#pragma warning disable CA1031 // The refusal is the failure to report; a shutdown failure must not replace it.
                catch (Exception) { }
#pragma warning restore CA1031
            }

            throw;
        }
    }

    /// <summary>
    /// Refuses a serial group member whose own or group's <c>failOnAppError</c> asks for errors that the shared session reports none of
    /// (upstream's <c>requireAppErrors</c> per member, once the handle opens).
    /// </summary>
    internal void RequireAppErrorsForMember(System.Reflection.MethodBase? testMethod, string? title = null)
    {
        if (CurrentSession is not { } session)
        {
            return;
        }

        var option = FailOnAppErrorOption(testMethod);
        AppErrors.RequireAppErrors(
            TargetName,
            session.EngineName,
            option ?? DeclaredTarget.FailOnAppError,
            option == true,
            title ?? session.TestTitle,
            session.TestFile,
            session.ReportsErrors
        );
    }

    /// <summary>The target this fixture runs on: <see cref="TargetName"/>, which needs overriding when the config declares several.</summary>
    internal TargetConfig DeclaredTarget =>
        SelectTarget.Select(Config.Targets, TargetName, "override E2EFixture.TargetName");

    /// <summary>Whether <see cref="PlaceAsync"/> built this instance to ask it where its tests run; it runs none, so its disposal ends no test.</summary>
    internal bool BuiltToPlan { get; private set; }

    /// <summary>
    /// Each test with the target its fixture runs it on, and why its <c>[Platforms]</c> or <c>[Targets]</c> keep it off that one (upstream's
    /// collection pairs a test with its targets, and <c>select</c> leaves an off-target pair out of the plan). Only a config with several
    /// targets, or a test that names platforms or targets, needs the fixture to be asked. A class is built once with each set of arguments
    /// the framework builds (<see cref="DiscoveredTest.Constructions"/>), and a test comes once for each target those name. With no
    /// arguments, a class whose constructor takes anything but interfaces (which get null) cannot be built. When any instance cannot be
    /// listed, built or asked, its test stays unplaced, since the others name only some of its targets: on an unknown target, planned on the
    /// default one, selected on every one, and judged again as it starts. Such a test, or one read with stand-in arguments, is planned on a target
    /// its <c>[Targets]</c> names when the one it would be planned on is not among them. .NET-only.
    /// </summary>
    internal static async Task<IReadOnlyList<DiscoveredTest>> PlaceAsync(
        IReadOnlyList<DiscoveredTest> discovered,
        E2EConfig config
    )
    {
        ArgumentNullException.ThrowIfNull(discovered);
        ArgumentNullException.ThrowIfNull(config);
        var placed = new Dictionary<int, List<DiscoveredTest>>();
        var asked = Enumerable
            .Range(0, discovered.Count)
            .Where(index =>
                discovered[index] is { Fixture: not null, Method: not null } test
                && (config.Targets.Count > 1 || test.Scope is { Platforms: not null } or { Targets: not null })
            )
            .GroupBy(index => discovered[index].Fixture!);
        var unknown = new HashSet<int>();
        var estimated = new HashSet<int>();
        foreach (var tests in asked)
        {
            if (ConstructionsOf(discovered[tests.First()]) is not { } constructions)
            {
                continue;
            }

            foreach (var (type, arguments, placeholders) in constructions)
            {
                if (Build(type, arguments) is not { } fixture)
                {
                    unknown.UnionWith(tests);
                    continue;
                }

                if (placeholders)
                {
                    estimated.UnionWith(tests);
                }

                fixture.BuiltToPlan = true;
                try
                {
                    foreach (var index in tests)
                    {
                        var answer = Ask(fixture, discovered[index]);
                        if (answer.Target is not { } target)
                        {
                            unknown.Add(index);
                            continue;
                        }

                        if (!placed.TryGetValue(index, out var answers))
                        {
                            placed[index] = answers = [];
                        }

                        // Two instances on one target count once; an argument can pick the engine, so one that runs the test wins.
                        var known = answers.FindIndex(each => each.Target!.Name == target.Name);
                        if (known < 0)
                        {
                            answers.Add(answer);
                        }
                        else if (answers[known].OffTarget is not null && answer.OffTarget is null)
                        {
                            answers[known] = answer;
                        }
                    }
                }
                finally
                {
                    // A user's disposal may well miss an object a stand-in replaced.
                    await DisposeAsync(fixture, config, quiet: placeholders).ConfigureAwait(false);
                }
            }
        }

        return
        [
            .. discovered.SelectMany(
                (test, index) =>
                    unknown.Contains(index) || !placed.TryGetValue(index, out var answers)
                        ? [OnDeclaredTarget(test, config)]
                    : estimated.Contains(index)
                        ? answers
                            .Select(answer => OnDeclaredTarget(answer with { Estimated = true }, config))
                            .DistinctBy(answer => answer.Target!.Name)
                    : answers
            ),
        ];
    }

    // A test the plan has no sure target for, whose [Targets] leave out the one it would be planned on, is planned on the first config target they name:
    // the only place it can run. An estimate still, so selection reads nothing from it.
    private static DiscoveredTest OnDeclaredTarget(DiscoveredTest test, E2EConfig config)
    {
        if (
            test.Scope is not { Error: null, Targets: { } names }
            || names.Contains((test.Target ?? HostTestFilters.DefaultTarget(config)).Name, StringComparer.Ordinal)
            || config.Targets.FirstOrDefault(each => names.Contains(each.Name, StringComparer.Ordinal))
                is not { } target
        )
        {
            return test;
        }

        return test with
        {
            Target = target,
            OffTarget = Selector.OffTarget(test.Scope.Platforms, names, target.Platform, target.Name),
            Estimated = true,
        };
    }

    // Each instance to build, with no arguments where the framework passes none; null when the adapter cannot list them all.
    private static List<FixtureConstruction>? ConstructionsOf(DiscoveredTest test)
    {
        FixtureConstruction plain = new(test.Fixture!, []);
        if (test.Constructions is null)
        {
            return [plain];
        }

        try
        {
            if (test.Constructions() is not { } listed)
            {
                return null;
            }

            List<FixtureConstruction> constructions = [.. listed];
            return constructions.Count > 0 ? constructions : [plain];
        }
#pragma warning disable CA1031 // The plan is an estimate: a data source that throws is the framework's to report.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    // With no arguments, null for interfaces (xUnit's ITestOutputHelper): a value or a class a target is chosen from would answer wrong, not fail.
    private static E2EFixture? Build(Type fixture, object?[] arguments)
    {
        try
        {
            if (arguments.Length > 0)
            {
                return Activator.CreateInstance(
                        fixture,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.DoNotWrapExceptions,
                        null,
                        arguments,
                        null
                    ) as E2EFixture;
            }

            var constructor = fixture
                .GetConstructors()
                .Where(each => each.GetParameters().All(parameter => parameter.ParameterType.IsInterface))
                .MinBy(each => each.GetParameters().Length);

            // Unwrapped, so a cancellation the constructor throws reaches the filter below as itself.
            return constructor?.Invoke(
                    BindingFlags.DoNotWrapExceptions,
                    null,
                    new object?[constructor.GetParameters().Length],
                    null
                ) as E2EFixture;
        }
#pragma warning disable CA1031 // The plan is an estimate: a fixture's code that throws must not stop the run, and its test reports the failure.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static DiscoveredTest Ask(E2EFixture fixture, DiscoveredTest test)
    {
        try
        {
            var target = fixture.DeclaredTarget;
            return test with { Target = target, OffTarget = fixture.OffTargetWithoutSession(test.Method!)?.Skip };
        }
#pragma warning disable CA1031 // As above: a bad option is the test's own error.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return test;
        }
    }

    private static async Task DisposeAsync(E2EFixture fixture, E2EConfig config, bool quiet)
    {
        try
        {
            if (fixture is IAsyncDisposable asyncDisposable)
            {
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
            }
            else if (fixture is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
#pragma warning disable CA1031 // As above: a fixture that never ran a test must not stop the run as it goes.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            if (!quiet)
            {
                var message = Redactor.For(config.AllSecrets).Redact(ex.Message);
                Console.Error.WriteLine($"e2e: could not dispose {fixture.GetType().Name} after planning: {message}");
            }
        }
    }

    /// <summary>Whether <paramref name="layer"/> is a serial group of this adapter.</summary>
    internal virtual bool IsSerialLayer(Type layer) => false;

    /// <summary>
    /// <see cref="OffTargetOf"/> for a test that skips without a session (<c>[Fixme]</c>), whose engine is built only to read its platform.
    /// </summary>
    internal OffTargetException? OffTargetWithoutSession(System.Reflection.MethodBase testMethod) =>
        OffTargetOf(testMethod, () =>
        {
            var declared = DeclaredTarget;
            return declared.Engine is not null || declared.EngineHandle is not null
                ? declared.Platform
                : CreateEngineDefinition()?.Platform
                    ?? CreateEngineHandle()?.Platform
                    ?? CreateEngine()?.Platform
                    ?? DefaultEnginePlatform;
        });

    /// <summary>
    /// The <c>[Platforms]</c> and <c>[Targets]</c> of the test. Refuses a bad option, or one a member of a serial group sets, with
    /// <c>COLLECTION_ERROR</c>, as collection does.
    /// </summary>
    internal TestTargetOptions TargetOptionsOf(System.Reflection.MethodBase? testMethod)
    {
        var scope = TestTargetOptions.Of(GetType(), testMethod, IsSerialLayer);
        return scope.Error is null ? scope : throw new ConfigurationException("COLLECTION_ERROR", scope.Error);
    }

    /// <summary>
    /// Why the <c>[Platforms]</c> or <c>[Targets]</c> of the test keep it off this fixture's target; null when it runs on it. A target name
    /// the config does not declare is a <c>COLLECTION_ERROR</c>. <paramref name="platform"/> is asked only when the test names platforms.
    /// </summary>
    private OffTargetException? OffTargetOf(System.Reflection.MethodBase? testMethod, Func<string> platform)
    {
        if (testMethod is null)
        {
            return null;
        }

        var scope = TargetOptionsOf(testMethod);
        if (scope.Platforms is null && scope.Targets is null)
        {
            return null;
        }

        if (scope.Targets is { } targets)
        {
            HostTestFilters.RequireConfiguredTargets(
                testMethod.Name,
                TestFile ?? GetType().Name,
                targets,
                [.. Config.Targets.Select(target => target.Name)]
            );
        }

        var declared = DeclaredTarget;
        var runsOn = scope.Platforms is null ? declared.Platform : platform();
        return Selector.OffTarget(scope.Platforms, scope.Targets, runsOn, declared.Name) is { } skip
            ? new OffTargetException(skip, declared.Name, runsOn)
            : null;
    }

    /// <summary>The <c>app.url</c> of the target.</summary>
    protected virtual string? BaseUrl => SessionHandover.HostTarget?.App.Url ?? DeclaredTarget.App.Url;

    /// <summary>The <c>app.permissions</c> of the target: the browser permissions every page of a web attempt holds.</summary>
    protected virtual IReadOnlyDictionary<string, AppPermissionState>? Permissions => DeclaredTarget.App.Permissions;

    /// <summary>The target's <c>app.permissions: 'all'</c>.</summary>
    protected virtual bool AllPermissions => DeclaredTarget.App.AllPermissions;

    /// <summary>Anchors the files a test names, such as a route's fulfill path. Defaults to the config's directory.</summary>
    protected virtual string ProjectRoot => Config.ProjectRoot;

    /// <summary><c>cache.dir</c>, resolved against the config directory.</summary>
    protected virtual string CacheDirectory => HostedConfig.Cache.Directory;

    /// <summary><c>cache.store</c>: the store that replaces the file store at <see cref="CacheDirectory"/>. None by default; <see cref="E2EConfig.WithCacheStore"/> sets it on the config.</summary>
    protected virtual IStepCache? CacheStore => HostedConfig.Cache.Store;

    /// <summary><c>cache.mode</c>. Unset, it is read-write locally and read-only in CI.</summary>
    protected virtual CacheMode CacheMode => HostedConfig.Cache.Mode ?? CacheMode.ReadWrite;

    /// <summary><c>cache.strict</c>.</summary>
    protected virtual bool CacheStrict => HostedConfig.Cache.Strict;

    /// <summary>
    /// <c>E2E_UPDATE_SNAPSHOTS</c>: when set to <c>1</c>, <c>ToHaveScreenshotAsync</c> writes each stored screenshot it
    /// finds missing or different, and passes. Override to turn it on in code.
    /// </summary>
    protected virtual bool UpdateSnapshots => Environment.GetEnvironmentVariable("E2E_UPDATE_SNAPSHOTS")?.Trim() == "1";

    /// <summary>Whether the run is in CI, where a missing screenshot is not written into the project. Defaults to the <c>CI</c> variable. .NET-only: a test fixture runs a project as a local run.</summary>
    internal virtual bool? Ci => null;

    /// <summary>
    /// <c>ignoreSnapshots</c> (or <c>E2E_IGNORE_SNAPSHOTS=1</c>, upstream's <c>--ignore-snapshots</c>): every <c>ToHaveScreenshotAsync</c> passes without
    /// reading the screen or a stored screenshot, and writes nothing, <see cref="UpdateSnapshots"/> too.
    /// </summary>
    protected virtual bool IgnoreSnapshots => HostedConfig.IgnoreSnapshots;

    /// <summary>Where a failed screenshot comparison puts its diff, actual, and expected images. Defaults to <c>results</c> under the config's <c>output</c> (<c>.e2e</c> by default).</summary>
    protected virtual string? ResultsDirectory => OutputLayout.Of(Config.Output).Results;

    /// <summary>The name of the target: the only one the config declares, and the target part of a stored screenshot's file name. Override it when the config declares several.</summary>
    protected virtual string TargetName => Config.Target.Name;

    /// <summary>
    /// <c>trace</c> for the target: <c>E2E_TRACE</c>, else the target's <c>trace</c>, else the config's <c>trace</c>, else
    /// <c>retain-on-failure</c>. Override to set it for one fixture.
    /// </summary>
    protected virtual ResolvedRecording Trace => DeclaredTarget.Trace;

    /// <summary>
    /// <c>video</c> for the target: <c>E2E_VIDEO</c>, else the target's <c>video</c>, else the config's <c>video</c>, else
    /// <c>off</c>. Override to set it for one fixture.
    /// </summary>
    protected virtual ResolvedRecording Video => DeclaredTarget.Video;

    /// <summary>The shared session of the serial group attempt this fixture runs a member of (.NET-only: upstream's <c>AttemptContext</c> of kind <c>serial</c>); null for a test that runs alone.</summary>
    internal virtual SharedSerialSession? Shared => null;

    /// <summary>The id the member this fixture runs has in the report (upstream's <c>memberId</c> of <c>AttemptContext</c>); null for a test that runs alone.</summary>
    internal virtual string? SerialMemberId => null;

    /// <summary>The video a session this fixture launches records, given by the group attempt that plans it (upstream's <c>recordings.video</c>); null plans it from <see cref="Video"/>.</summary>
    internal virtual VideoRecording? GivenVideo => null;

    /// <summary>The trace pages of the run this fixture's tests are in; null where no run ends to write them again.</summary>
    internal virtual EarlyTraces? EarlyTraces => null;

    /// <summary>The report segments of the directory the attempt writes its artifacts to, when the host names it (a serial group's attempt); null names it from the attempt.</summary>
    internal virtual IReadOnlyList<string>? ArtifactDirSegments => null;

    /// <summary>
    /// <c>E2E_DEBUG</c>: when set to <c>1</c> or <c>true</c>, the port's counterpart of <c>--debug</c>. Each test prints its phase
    /// timings to stderr and keeps the transcript of every agent step. Override to turn it on in code.
    /// </summary>
    protected virtual bool Debug => IsOn("E2E_DEBUG");

    /// <summary>
    /// <c>E2E_AI_TRACE</c>: when set to <c>1</c> or <c>true</c>, the port's counterpart of <c>--ai-trace</c>. Each test records every model call
    /// as OpenTelemetry spans. The process writes them to <c>ai-trace-&lt;process id&gt;.json</c> next to the results directory
    /// (<c>.e2e</c> by default) as local OTLP JSON that OpenTelemetry backends read. Override to turn it on in code.
    /// </summary>
    protected virtual bool AiTrace => IsOn("E2E_AI_TRACE");

    /// <summary>Whether <paramref name="variable"/> is <c>1</c> or <c>true</c>.</summary>
    internal static bool IsOn(string variable) =>
        Environment.GetEnvironmentVariable(variable)?.Trim() is { } value
        && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    protected virtual TimeSpan TestTimeout => Config.Timeout;

    protected virtual TimeSpan LaunchTimeout => Config.LaunchTimeout;

    protected virtual TimeSpan ActionTimeout => Config.ActionTimeout;

    protected virtual TimeSpan AssertionTimeout => Config.AssertionTimeout;

    protected virtual TimeSpan CleanupTimeout => Config.CleanupTimeout;

    /// <summary>How long one <c>ActAsync</c> may run unless its options say otherwise. A .NET-only setting.</summary>
    protected virtual TimeSpan StepTimeout => E2EDefaults.StepTimeout;

    /// <summary>How long a replay waits for each recorded target and for the recorded end state.</summary>
    protected virtual TimeSpan ReplayTimeout => E2EDefaults.ReplayTimeout;

    /// <summary><c>agents.default.maxModelCalls</c>.</summary>
    protected virtual int MaxModelCalls => HostedConfig.Agent.MaxModelCalls ?? E2EDefaults.MaxModelCalls;

    /// <summary><c>agents.default.maxSteps</c>: actions one <c>ActAsync</c> may take. <c>ActOptions.MaxSteps</c> can only lower it.</summary>
    protected virtual int MaxSteps => HostedConfig.Agent.MaxSteps ?? E2EDefaults.MaxSteps;

    /// <summary>Titles the report's row of a test this instance skips before its session starts as a session would (see <see cref="HostTestFilters.TitleLeftOutAsync"/>).</summary>
    internal Task TitleLeftOutAsync(string method, string title, CancellationToken cancellationToken) =>
        HostTestFilters.TitleLeftOutAsync(
            Config,
            TestFile ?? GetType().Name,
            method,
            title,
            DeclaredTarget.Name,
            ResultsDirectory,
            cancellationToken
        );

    /// <summary>The title path an unnamed screenshot is named by (upstream's <c>titlePath</c>); null for the session's title alone.</summary>
    internal virtual IReadOnlyList<string>? ScreenshotTitlePath => null;

    /// <summary>Whether the test shares its unnamed screenshot title with another one (upstream's <c>screenshotTitleShared</c>).</summary>
    internal virtual bool ScreenshotTitleShared => false;

    /// <summary>The test file screenshots are stored beside, given the caller's file; null to use the caller's.</summary>
    internal virtual Func<string?, string?>? SnapshotTestFileOf => null;

    /// <summary>The file the test is reported in: its class by default (.NET-only: a .NET test has no source file of its own, see <see cref="E2ESessionOptions.TestFile"/>).</summary>
    internal virtual string? TestFile => TestFileOf(GetType());

    /// <summary>
    /// The class name in a test's file, id and filter key. A generic class is named by its definition, as discovery finds it: the closed
    /// type's name lists each type argument with its assembly (.NET-only).
    /// </summary>
    internal static string? TestFileOf(Type type) =>
        (type.IsGenericType ? type.GetGenericTypeDefinition() : type).FullName;

    /// <summary>
    /// The type arguments of a generic class, which keep apart the serial groups of the types a framework closes it with, since they
    /// share one file; null for any other class (.NET-only).
    /// </summary>
    internal static string? TypeArgumentsOf(Type type) =>
        type.IsGenericType ? "<" + string.Join(",", type.GetGenericArguments().AsEnumerable()) + ">" : null;

    /// <summary>
    /// The types the framework closes the generic setup class <paramref name="definition"/> with, for a test that restores its session
    /// (see <see cref="SetupDependencies"/>); empty when the framework runs no such class (.NET-only).
    /// </summary>
    internal virtual IReadOnlyList<Type> CloseGenericSetup(Type definition) => [];

    /// <summary>The class name in the title of a setup test that runs for a dependent, as the framework titles it (.NET-only).</summary>
    internal virtual string? SetupClassTitle(Type fixture) => fixture.FullName;

    /// <summary>The line that declares <paramref name="testMethod"/> (upstream's <c>source</c> of a registered test), or null when the host knows none.</summary>
    internal virtual SourceLocation? TestSourceOf(System.Reflection.MethodBase? testMethod) => null;

    /// <summary>Whether <paramref name="thrown"/> is the skip of the running test that this framework throws (upstream's <c>isRuntimeSkip</c>).</summary>
    internal virtual bool IsRuntimeSkip(Exception thrown) => false;

    private E2ESession Session =>
        _session ?? throw new InvalidOperationException("The E2E session is available after setup, during the test.");

    /// <summary>Upstream's <c>forceSignal</c> (a second Ctrl+C): aborts the stop signal of the services the run starts. Never fires unless the run gives one.</summary>
    protected virtual CancellationToken ForceSignal => default;

    /// <summary>Whether this fixture's session cuts its own test when the target fails; the in-memory run ends such a test itself.</summary>
    internal virtual bool CutsOnTargetFailure => true;

    /// <summary>
    /// The saved sessions the test restores, saves, and starts contexts from. .NET-only: a framework's test is a method carrying
    /// <see cref="E2ESessionAttribute"/>, <see cref="E2ESessionsAttribute"/> and its adapter's setup attribute (upstream's <c>session</c>, <c>sessions</c> and
    /// <c>kind: 'setup'</c> of the test); a run of tests registered in memory says them itself.
    /// </summary>
    internal virtual (string? Restore, IReadOnlyList<string>? Saves, IReadOnlyList<string> Consumed) SessionNames(
        System.Reflection.MethodBase? testMethod
    ) =>
        (
            SessionAttributes.Restore(GetType(), testMethod),
            SessionAttributes.Saves(testMethod),
            SessionAttributes.Consumed(GetType(), testMethod)
        );

    /// <summary>Whether a session nobody saved yet is saved by the one setup test of the test's assembly, at the first test that needs it (<see cref="SetupDependencies"/>). A run that schedules its setup tests itself says no.</summary>
    internal virtual bool SetupsRunAheadOfTests => true;

    /// <summary>
    /// Starts the session for one test. <paramref name="title"/> is the cache identity,
    /// <paramref name="attempt"/> is 1 for a first attempt, <paramref name="onSoftFailure"/> reports
    /// an <c>Expect.Soft</c> failure to the framework (null keeps them on the session), and
    /// <paramref name="testFailed"/> says whether the framework already failed the test.
    /// <paramref name="testMethod"/> is the test's method, which carries its <see cref="AgentAttribute"/> and <see cref="AgentContextAttribute"/>.
    /// <paramref name="repeat"/> is which run of the test this is under the framework's <c>[Repeat]</c>, 0 for the first; upstream's <c>pair.repeat</c>.
    /// </summary>
    protected Task StartSessionAsync(
        string title,
        int attempt,
        Action<TestException>? onSoftFailure,
        Func<bool> testFailed,
        CancellationToken cancellationToken,
        System.Reflection.MethodBase? testMethod = null,
        int repeat = 0
    )
    {
        // Reserved in the caller's own flow, which the test body that follows shares: a host the body launches finds this attempt through it.
        Attempts.Reserve();
        return StartSessionCoreAsync(title, attempt, onSoftFailure, testFailed, cancellationToken, testMethod, repeat);
    }

    private async Task StartSessionCoreAsync(
        string title,
        int attempt,
        Action<TestException>? onSoftFailure,
        Func<bool> testFailed,
        CancellationToken cancellationToken,
        System.Reflection.MethodBase? testMethod,
        int repeat
    )
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InvalidOperationException("CacheTitle returned an empty test name.");
        }

        var cacheMode = CacheMode;

        // The target's services start before the first test and serve every later one; a served app's URL is the service's.
        var baseUrl = BaseUrl;
        var configuredUrl = baseUrl;
        var declared = DeclaredTarget;
        // A target that declares an engine runs it as it is (upstream's target.engine is always an engine).
        var created = declared.Engine is null && declared.EngineHandle is null ? CreateEngineDefinition() : null;
        var definition = (declared.Engine ?? created) is { } engineDefinition
            ? EngineDefinitions.Of(engineDefinition)
            : null;
        var handle = definition is null ? declared.EngineHandle ?? CreateEngineHandle() : null;
        var built = definition is null && handle is null ? CreateEngine() : null;
        // A fixture that supplies no engine runs the web engine.
        if (definition is null && handle is null && built is null)
        {
            created = WebEngine.Create();
            definition = EngineDefinitions.Of(created);
        }

        // A web engine the fixture built has a worker per attempt. One kept to the run's end would hold a browser for every attempt
        // that built its own, and would serve a fixture that keeps one engine the first attempt's BaseUrl and Permissions.
        var ownsWebWorker = created is Engine<WebResource> && OwnsWebWorker;

        // An off-target test is judged before anything starts for it. The platform is the one the engine reports, which a fixture that
        // builds its own engine knows and the config may not.
        if (OffTargetOf(testMethod, () => definition?.Platform ?? handle?.Platform ?? built!.Platform) is { } offTarget)
        {
            await ReleaseUnstartedAttemptAsync().ConfigureAwait(false);
            throw offTarget;
        }

        // Services start before the tests, and each test reads their values.
        // A test a host runs (open_session {test}) takes the services the host acquired for that open, as upstream's test runs with the
        // host's; it starts none of its own. A host that carried no view falls back to the running values of its target.
        // Captured once, so the services, the prepare, and the session all resolve against the same environment.
        var runEnvironment = RunEnvironment;
        var serviceEnvironment = ServiceEnvironment;
        var hostConfig = SessionHandover.HostConfig;
        ServiceValues services;
        if (hostConfig is { } host)
        {
            services = SessionHandover.HostServices
                ?? TargetServiceValues.Of(
                    RunApps.ServicesOf(host, serviceEnvironment),
                    host.ServiceEntries,
                    SessionHandover.HostTarget ?? declared
                );
        }
        else
        {
            services = TargetServiceValues.Of(
                await RunApps
                    .StartServicesAsync(
                        Config,
                        [declared],
                        null,
                        cancellationToken,
                        null,
                        ForceSignal,
                        serviceEnvironment
                    )
                    .ConfigureAwait(false),
                Config.ServiceEntries,
                declared
            );
        }
        // The factories of the agents this session runs are called now, before the session opens, so a factory that
        // throws fails the attempt with no app started (upstream's `checkAgentTools` in `runner.ts`, over the config's agents
        // with the run's own in-memory agents merged over them; here the fixture's agents are that merge). The session
        // resolves the same agents at launch and reads the tools this call built.
        var agents = CreateAgents();
        // Captured once, for the check and for the launch below: an override that allocates a new dictionary per access
        // would otherwise build its tools twice, since the build cache keys on the dictionary itself.
        var agentTools = AgentTools;
        var agentToolFactories = AgentToolFactories;
        ResolvedAgent.CheckAgentTools(
            new Dictionary<string, AgentOptions>(agents, StringComparer.Ordinal)
            {
                ["default"] = new AgentOptions { Tools = agentTools, ToolFactories = agentToolFactories },
            },
            services
        );
        if (
            SessionHandover.HostTarget is null
            && declared.App.Service is not null
            && string.Equals(baseUrl, declared.App.Url, StringComparison.Ordinal)
        )
        {
            // A test a host runs uses the app the host started.
            // A fixture that points BaseUrl somewhere else does not use the declared app, so its service's URL is not read for it.
            baseUrl = (
                await RunApps
                    .StartAsync(Config, declared, null, cancellationToken, null, services)
                    .ConfigureAwait(false)
            )
                .App
                .Url;
        }

        // The replay cache keys on the declared app: its identity keeps a free port at :0, so entries survive the port changing every run.
        // A fixture that points BaseUrl somewhere else is keyed by that URL, in the declared app's identity and environment.
        var engine = built;
        if (definition is null && handle is null)
        {
            TargetApps.CheckAllPermissions(
                AllPermissions && Permissions is null,
                engine!,
                $"target \"{declared.Name}\" app"
            );
        }
        else if (definition is null)
        {
            TargetApps.CheckAllPermissions(
                AllPermissions && Permissions is null,
                handle!,
                $"target \"{declared.Name}\" app"
            );
        }

        // A target whose server exited while it started, or since, runs no test (.NET-only: the framework has no queue the run can skip).
        if (hostConfig is null)
        {
            RunApps.FailuresOf(Config).ThrowIfFailed(declared.Name);
        }

        _engine = engine;
        _engineHandle = handle;
        _engineDefinition = definition;
        // The URL a host opened a served app at is the service's, so the declared app stands, as when the fixture names none.
        var declaredApp =
            string.Equals(configuredUrl, declared.App.Url, StringComparison.Ordinal)
            || (
                declared.App.Service is not null
                && string.Equals(configuredUrl, SessionHandover.HostTarget?.App.Url, StringComparison.Ordinal)
            )
                ? declared.App
                : new AppConfig
                {
                    Url = configuredUrl,
                    BasicAuth = declared.App.BasicAuth,
                    BundleId = declared.App.BundleId,
                    AppPath = declared.App.AppPath,
                    LinkBase = declared.App.LinkBase,
                };
        // The app's name over the app as this session runs it: a fixture that supplies its own URL is named by it, not by the target's service.
        var appIdentity =
            definition is not null
                ? TargetApps.ResolveTargetIdentity(
                    TargetName,
                    definition,
                    ProjectRoot,
                    declared.AppIdentity,
                    declaredApp
                )
            : handle is null
                ? TargetApps.ResolveTargetIdentity(TargetName, engine!, ProjectRoot, declared.AppIdentity, declaredApp)
            : TargetApps.ResolveTargetIdentity(TargetName, handle, ProjectRoot, declared.AppIdentity, declaredApp);
        var resolvedApp = TargetApps.ResolveTargetApp(
            TargetName,
            declaredApp,
            appIdentity: appIdentity,
            environment: declared.Environment
        );
        var sessionIdentity =
            definition is not null ? Sessions.TargetIdentity(TargetName, declared.Platform, definition, resolvedApp)
            : handle is null ? Sessions.TargetIdentity(TargetName, declared.Platform, engine!, resolvedApp)
            : Sessions.TargetIdentity(TargetName, declared.Platform, handle, resolvedApp);
        // Replay cache entries key on the identity with the engine's replay profile folded in; sessions and storage on the bare target's.
        var identity = sessionIdentity.AppIdentity;
        string ReplayAppIdentityOf(object? overrides) =>
            (
                definition is not null
                    ? Sessions.ReplayIdentity(TargetName, declared.Platform, definition, resolvedApp, overrides)
                : handle is null
                    ? Sessions.ReplayIdentity(TargetName, declared.Platform, engine!, resolvedApp, overrides)
                : Sessions.ReplayIdentity(TargetName, declared.Platform, handle, resolvedApp, overrides)
            ).AppIdentity;
        var replayIdentity = ReplayAppIdentityOf(null);

        // A test that restores a session, or a setup test that saves some, works with the run's store.
        var (restore, saves, consumed) = SessionNames(testMethod);
        var sessions =
            consumed.Count == 0 && saves is null
                ? null
                : new AttemptSessions(
                    SessionRun.Store(ProjectRoot, Config.Output),
                    sessionIdentity,
                    restore,
                    saves is null ? null : new SessionStaging(saves),
                    // The sessions the test lists, in its session and sessions options: the ones a context it makes may start from.
                    consumed
                );

        // A session nobody saved yet is saved by its setup test first, as upstream's runner schedules it.
        if (saves is null && sessions is not null && SetupsRunAheadOfTests)
        {
            // The one it restores and each it starts a context from (upstream's consumedSessions).
            foreach (var name in consumed)
            {
                await SetupDependencies
                    .EnsureAsync(sessions, name, GetType(), CloseGenericSetup, RunSetupAsync, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        var defaultModel = CreateModel();
        var defaultJudge = CreateJudge();
        var failOnAppErrorOption = FailOnAppErrorOption(testMethod);
        var failOnAppError = RunsTestAttempt && (failOnAppErrorOption ?? DeclaredTarget.FailOnAppError);
        // Upstream's prepare runs once per run and target, before any worker starts: what it leaves is the worker's environment, under the run's own.
        HostRun.RedactEngineLinesWith(Config);
        // What a handle's hooks are told about the app: the one running, with the fixture's own permissions.
        var hookApp =
            handle is null && definition is null
                ? null
                : TargetApps.EngineAppInfoOf(
                    TargetApps.ResolveTargetApp(
                        TargetName,
                        new AppConfig
                        {
                            Url = baseUrl,
                            BundleId = declaredApp.BundleId,
                            AppPath = declaredApp.AppPath,
                            LinkBase = declaredApp.LinkBase,
                            LaunchArguments = declaredApp.LaunchArguments,
                            LaunchArgumentValues = declaredApp.LaunchArgumentValues,
                            Permissions = Permissions,
                            AllPermissions = AllPermissions && Permissions is null,
                        },
                        environment: declared.Environment
                    )
                );
        var prepareScope = new PrepareScope
        {
            RunId = AttemptReport.RunId,
            ProjectRoot = ProjectRoot,
            Env = runEnvironment,
            Notice = (name, line, level) => HostRun.PrepareNotice(Config.AllSecrets, name, line, level),
            WorkerNotice = (name, line) => HostRun.WorkerNotice(Config.AllSecrets, name, line),
            FinishNotice = (name, line) =>
                E2E.OutputCapture.Error.WriteLine(
                    $"e2e: {name}: {E2E.Internal.Redactor.For(Config.AllSecrets).Redact(line)}"
                ),
            ReserveHost = Reservations.Reserve,
            LeasesPerAttempt = ownsWebWorker,
        };
        try
        {
            var prepared =
                definition is not null
                    ? await Prepared
                        .PrepareAsync(definition, TargetName, 1, prepareScope, hookApp, cancellationToken, shared: true)
                        .ConfigureAwait(false)
                : handle is not null
                    ? await Prepared
                        .PrepareAsync(handle, TargetName, 1, prepareScope, hookApp, cancellationToken, shared: true)
                        .ConfigureAwait(false)
                : await Prepared
                    .PrepareAsync(engine!, TargetName, 1, prepareScope, cancellationToken, shared: true)
                    .ConfigureAwait(false);
            if (prepared is not null)
            {
                Resources.RefuseNoCapacity(
                    definition?.Name ?? handle?.Name ?? engine!.Name,
                    TargetName,
                    1,
                    prepared.Limit
                );
            }

            var workerEnv = prepared is null ? null : PreparedEngines.MergeWorkerEnv(runEnvironment, prepared);
            EngineSessions? workerSessions = null;
            // An engine of this attempt's own starts no shared worker: the session starts one and disposes it with the attempt.
            var ownsWorker = ownsWebWorker || (created is not null && RunsWorkerPerTest);
            if (definition is not null && !ownsWorker)
            {
                await Prepared
                    .StartWorkerOnceAsync(
                        definition,
                        TargetName,
                        prepareScope,
                        workerEnv ?? runEnvironment,
                        hookApp,
                        prepared?.Workers?[0],
                        LaunchTimeout,
                        CleanupTimeout,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                workerSessions = Prepared.Worker(definition, TargetName);
            }
            else if (handle is not null)
            {
                await Prepared
                    .StartWorkerOnceAsync(
                        handle,
                        TargetName,
                        prepareScope,
                        workerEnv ?? runEnvironment,
                        hookApp,
                        LaunchTimeout,
                        CleanupTimeout,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                workerSessions = Prepared.Worker(handle, TargetName);
            }

            // An engine this fixture built lives for this one attempt, so its browser closes with the attempt instead of waiting for the run to end.
            // Only the target's declared engine handle is shared by every test of the run (upstream's one connection per worker).
            if (engine is WebEngineAdapter perTest)
            {
                perTest.DisposeOwned = false;
            }

            _session = await E2ESession
                .LaunchAsync(
                    new E2ESessionOptions
                    {
                        Engine = engine,
                        EngineHandle = handle,
                        Definition = definition,
                        WorkerData = prepared?.Workers?[0],
                        HookApp = hookApp,
                        Services = services,
                        OffersGuests = true,
                        FailOnAppError = failOnAppError,
                        FailOnAppErrorFromTest = failOnAppErrorOption == true,
                        Registry = Config.Secrets,
                        Config = ResolvedConfigOf(defaultModel, defaultJudge, agents, agentTools, agentToolFactories),
                        AppIdentity = identity,
                        TargetAppIdentity = appIdentity,
                        ReplayAppIdentity = replayIdentity,
                        ReplayAppIdentityOf = ReplayAppIdentityOf,
                        Sessions = sessions,
                        ResolveTarget = ResolveSessionTarget,
                        ReserveHost = Reservations.Reserve,
                        RunEnvironment = runEnvironment,
                        Repeat = repeat,
                        Model = defaultModel,
                        Judge = defaultJudge,
                        AgentExecutor = AgentExecutor,
                        ArtifactStore = ArtifactStore,
                        AgentSystem = AgentSystem,
                        AgentTools = agentTools,
                        AgentToolFactories = agentToolFactories,
                        AgentContext = AgentContext,
                        JudgmentTimeout = JudgmentTimeout,
                        MaxObservationBytes = MaxObservationBytes,
                        MaxInputTokens = MaxInputTokens,
                        MaxContextBytes = MaxContextBytes,
                        ProviderOptions = ProviderOptions,
                        Agents = agents,
                        Agent = TestAgentOptions.Agent(GetType(), testMethod) ?? RunAgent,
                        TestAgentContext = TestAgentOptions.AgentContext(GetType(), testMethod),
                        BaseUrl = baseUrl,
                        Permissions = Permissions,
                        // A fixture that overrides Permissions with a map replaces the target's 'all', as upstream's one value does.
                        AllPermissions = AllPermissions && Permissions is null,
                        BasicAuth = DeclaredTarget.App.BasicAuth,
                        BundleId = DeclaredTarget.App.BundleId,
                        AppPath = DeclaredTarget.App.AppPath,
                        LaunchArguments = DeclaredTarget.App.LaunchArguments,
                        LaunchArgumentValues = LaunchArgumentsJson.WithoutNulls(
                            DeclaredTarget.App.LaunchArgumentValues
                        ),
                        ProjectRoot = ProjectRoot,
                        TargetName = TargetName,
                        UpdateSnapshots = UpdateSnapshots,
                        Ci = Ci,
                        SnapshotPathTemplate = HostedConfig.SnapshotPathTemplate,
                        IgnoreSnapshots = IgnoreSnapshots,
                        ResultsDirectory = ResultsDirectory,
                        RerunDir = HostRun.RerunDir,
                        Cache = cacheMode == CacheMode.Off ? null : CacheStore ?? new FileStepCache(CacheDirectory),
                        CacheEnabled = cacheMode != CacheMode.Off,
                        CacheMode = cacheMode,
                        CacheStrict = CacheStrict,
                        CacheStrictSource = HostedConfig.Cache.StrictSource,
                        TestTitle = title,
                        ScreenshotTitlePath = ScreenshotTitlePath,
                        ScreenshotTitleShared = ScreenshotTitleShared,
                        SnapshotTestFileOf = SnapshotTestFileOf,
                        TestFile = TestFile,
                        SerialGroup = InSerialGroup,
                        SerialTypeArguments = TypeArgumentsOf(GetType()),
                        EmitRunEvents = EmitsRunEvents,
                        EmitsTestLifecycle = EmitsTestLifecycle,
                        EventIdentity = EventIdentity,
                        EventSerialId = EventSerialId,
                        LaunchesSerialGroup = LaunchesSerialGroup,
                        TestMethod = testMethod?.Name,
                        TestSource = TestSourceOf(testMethod),
                        Debug = Debug,
                        AiTrace = AiTrace,
                        Trace = Trace,
                        Video = Video,
                        VideoRecording = GivenVideo,
                        EarlyTraces = EarlyTraces,
                        Shared = Shared,
                        MemberId = SerialMemberId,
                        ArtifactSegments = ArtifactDirSegments is { } segments ? _ => segments : null,
                        TestTimeout = TestTimeout,
                        LaunchTimeout = LaunchTimeout,
                        CleanupTimeout = CleanupTimeout,
                        ActionTimeout = ActionTimeout,
                        AssertionTimeout = AssertionTimeout,
                        StepTimeout = StepTimeout,
                        ReplayTimeout = ReplayTimeout,
                        MaxModelCalls = MaxModelCalls,
                        MaxSteps = MaxSteps,
                        Attempt = attempt,
                        OnSoftFailure = onSoftFailure,
                        Models = Prepared.Models,
                        TestFailed = testFailed,
                        OnNotice = line => HostRun.WorkerNotice(Config.AllSecrets, TargetName, line),
                        OnLaunchNotice = line => HostRun.LaunchNotice(Config.AllSecrets, TargetName, line),
                        OnTargetNotice = message =>
                        {
                            if (Prepared.FirstVideoSkip(TargetName))
                            {
                                HostRun.Notice(
                                    Config.AllSecrets,
                                    new RunNotice(new WorkerNoticeSource(TargetName), NoticeLevel.Info, message)
                                );
                            }
                        },
                    },
                    workerEnv,
                    cancellationToken,
                    null,
                    workerSessions
                )
                .ConfigureAwait(false);
            _session.IsRuntimeSkip = IsRuntimeSkip;
            if (CutsOnTargetFailure && SessionHandover.HostConfig is null)
            {
                _session.CutOnTargetFailure(RunApps.FailuresOf(Config), declared.Name);
            }
        }
        catch
        {
            // An engine built for this attempt whose prepare leased a per-attempt resource gives it back once the attempt cannot start.
            await ReleaseUnstartedAttemptAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Runs the setup test <paramref name="fixture"/> holds for a test that restores its session (see <see cref="SetupDependencies"/>): the
    /// fixture's own start, its setup method, the settle, and the commit that saves the sessions, in a session of its own.
    /// </summary>
    private static async Task RunSetupAsync(
        E2EFixture fixture,
        System.Reflection.MethodInfo method,
        CancellationToken cancellationToken
    )
    {
        var title = fixture.SetupClassTitle(fixture.GetType()) + "." + method.Name;
        TestException? soft = null;
        var failed = false;
        await fixture
            .StartSessionAsync(title, 1, failure => soft ??= failure, () => failed, cancellationToken, method)
            .ConfigureAwait(false);
        await fixture.RequireAppErrorsForSessionAsync().ConfigureAwait(false);
        var session = fixture._session!;
        Exception? error = null;
        try
        {
            var invoked = method.Invoke(
                fixture,
                method
                    .GetParameters()
                    .Select(parameter =>
                        parameter.HasDefaultValue ? parameter.DefaultValue
                        : parameter.ParameterType == typeof(CancellationToken) ? cancellationToken
                        : parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType)
                        : null
                    )
                    .ToArray()
            );
            switch (invoked)
            {
                case Task task:
                    await task.ConfigureAwait(false);
                    break;
                case ValueTask valueTask:
                    await valueTask.ConfigureAwait(false);
                    break;
            }

            soft ??= session.CloseSoftFailures();
            await session.SettleAttemptAsync(cancellationToken).ConfigureAwait(false);
            if (soft is not null)
            {
                throw soft;
            }

            // Only a setup that asked for it fails on what the app threw: an opted-out setup still publishes its sessions.
            if (fixture.FailsOnAppError(method))
            {
                await session.CloseGuestsAsync().ConfigureAwait(false);
                if (session.UncaughtAppErrorFailure() is { } appErrors)
                {
                    session.FailurePhase = "body";
                    throw appErrors;
                }
            }

            await session.FinishSetupAsync(true, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failed = true;
            // A setup body that threw leaves its un-awaited calls noted beside its error (upstream's `abandonNotAwaited`).
            await session
                .NoteNotAwaitedAsync(
                    ex is System.Reflection.TargetInvocationException { InnerException: { } thrown } ? thrown : ex
                )
                .ConfigureAwait(false);
            error = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
            try
            {
                await session.CaptureFailureEvidenceAsync(error).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The look is a courtesy: the setup's own failure is the one to report.
            catch (Exception)
#pragma warning restore CA1031
            { }

            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
            throw;
        }
        finally
        {
            try
            {
                session.Complete(error, cancellationToken);
            }
            finally
            {
                fixture.TakeSession();
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Saves the app's state under <paramref name="name"/> for tests that restore it with <see cref="E2ESessionAttribute"/>. Upstream's
    /// <c>session.save(name)</c> (.NET-only shape: a method of the test base class, as the port has no fixtures object). Only a setup test
    /// can call it, once for each name it declares. The session lasts one run. It holds what the app keeps in the browser (cookies, local
    /// storage, IndexedDB), not what the server keeps, and it checks nothing: assert that sign-in worked before you save.
    /// </summary>
    protected Task SaveSessionAsync(string name, CancellationToken cancellationToken = default) =>
        Session.SaveSessionAsync(name, cancellationToken);

    /// <summary>
    /// Looks at the app now, for an adapter to call when the test body has failed and before the test's own teardown runs,
    /// so a teardown that navigates away cannot replace the evidence. See <see cref="E2ESession.CaptureFailureEvidenceAsync"/>.
    /// Does nothing when setup never started a session.
    /// </summary>
    protected Task CaptureFailureEvidenceAsync(Exception error) =>
        _session?.CaptureFailureEvidenceAsync(error) ?? Task.CompletedTask;

    /// <summary>
    /// Collects the failure a route or dialog handler raised where no step awaited it, for an adapter to call when the test body has
    /// settled and again after the teardown, before the verdict. See <see cref="E2ESession.SettleAttemptAsync"/>. Does nothing when setup
    /// never started a session.
    /// </summary>
    protected Task SettleAttemptAsync(CancellationToken cancellationToken = default) =>
        _session?.SettleAttemptAsync(cancellationToken) ?? Task.CompletedTask;

    /// <summary>Whether a session is running, for an adapter whose tests share one.</summary>
    internal bool HasSession => _session is not null;

    /// <summary>Gives this instance the session an earlier test of its serial group started (xUnit v3 and TUnit build one instance for each test).</summary>
    internal void AdoptSession(E2ESession session) => _session = session;

    /// <summary>Hands the open session's attempt slot to the flow of the caller (see <see cref="E2ESession.HandOverAttempt"/>), for a later test of a serial group.</summary>
    internal void HandOverAttempt() => _session?.HandOverAttempt();

    /// <summary>The running test's session, or null outside a test.</summary>
    internal E2ESession? CurrentSession => _session;

    /// <summary>
    /// The soft failures of the running session, closed (the close is cached, so the adapter's own close returns the same failure). For an adapter
    /// whose framework keeps a skipped body skipped whatever its hooks throw: it throws the failure itself, in place of the skip.
    /// </summary>
    internal TestException? CloseSoftFailures() => _session?.CloseSoftFailures();

    /// <summary>The engine of the running session, for an adapter that offers the session to <see cref="SessionHandover"/>.</summary>
    internal IEngine? EngineInUse => _engine;

    /// <summary>
    /// The handle of the running session when the fixture built one instead of an <see cref="IEngine"/> (see <see cref="CreateEngineHandle"/>),
    /// for an adapter that offers the session to <see cref="SessionHandover"/>. .NET-only seam, as <see cref="EngineInUse"/>: upstream's test
    /// runs on the host's engine, so a fixture there hands over no engine.
    /// </summary>
    internal EngineHandle? EngineHandleInUse => _engineHandle;

    /// <summary>The v2 engine of the running session when the target declares one (see <see cref="EngineHandleInUse"/>).</summary>
    internal Engine<object>? EngineDefinitionInUse => _engineDefinition;

    /// <summary>Hands the running session to the adapter to complete and dispose, or null when setup never started one.</summary>
    protected E2ESession? TakeSession()
    {
        var session = _session;
        _session = null;
        return session;
    }
}
