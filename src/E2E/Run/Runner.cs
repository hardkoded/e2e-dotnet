// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// One test registered in memory: its title and its body. Upstream's <c>RegisteredTest</c> (<c>collect/registry.ts</c>), with the body
/// taking the session the test's fixtures come from (.NET-only: a test has no <c>{ app, agent, screen }</c> object to destructure).
/// </summary>
internal sealed record InMemoryTest(
    string Title,
    Func<E2ESession, Task> Body,
    [CallerFilePath] string? SourceFile = null,
    [CallerLineNumber] int SourceLine = 0
)
{
    /// <summary>The line that registered the test (<c>RegisteredTest.source</c>).</summary>
    public SourceLocation? Source => E2E.Internal.Source.Declared(SourceFile, SourceLine);

    /// <summary>The file the test is registered in, in place of <see cref="InMemoryTests.File"/> (upstream runs one module per file; a closure has no module, so the file is named here).</summary>
    public string? File { get; init; }

    /// <summary>The test's own <c>timeout</c> option (<c>TestOptions.timeout</c>), in place of the config's.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>The test's own <c>retries</c> option (<c>TestOptions.retries</c>), in place of the config's.</summary>
    public int? Retries { get; init; }

    /// <summary>The test's own <c>video</c> option (<c>TestOptions.video</c>), in place of the config's.</summary>
    public RecordingMode? Video { get; init; }

    /// <summary>The test's own <c>failOnAppError</c> option (upstream's <c>failOnAppError</c> of a test), in place of the target's; null leaves it to the target.</summary>
    public bool? FailOnAppError { get; init; }

    /// <summary>The reason the test is marked expected to fail (upstream's <c>fail</c> test option) (.NET-only: the test harness's shape of <c>test.fail</c>).</summary>
    public string? ExpectedFailure { get; init; }

    /// <summary>The test's own <c>trace</c> option (<c>TestOptions.trace</c>), in place of the config's.</summary>
    public RecordingMode? Trace { get; init; }

    /// <summary>The worker fixtures the test names (<c>RegisteredTest.names</c> of <c>scope: 'worker'</c> fixtures): set up inside the first test that names them.</summary>
    public IReadOnlyList<FixtureDefinition> WorkerFixtures { get; init; } = [];

    /// <summary>The <c>test.extend()</c> chain the test was registered through, outermost definition first (<c>FixtureUser.fixtures</c>).</summary>
    public IReadOnlyList<FixtureDefinition> Fixtures { get; init; } = [];

    /// <summary>The fixtures <see cref="FixtureBody"/> names (<c>FixtureUser.names</c>), by name in <see cref="Fixtures"/> or <see cref="WorkerFixtures"/>.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>The body, when it receives the fixtures it names; it runs in place of <c>Body</c> (.NET-only: <c>Body</c> is positional, and a closure has no destructured parameter to name fixtures with).</summary>
    public Func<E2ESession, FixtureValues, Task>? FixtureBody { get; init; }

    /// <summary>The scopes the test sits in, outermost first (upstream's describe chain, for the suite hooks).</summary>
    public IReadOnlyList<InMemoryScope> Scopes { get; init; } = [];

    /// <summary>The target names the test declares (upstream's <c>targets</c> option of a test): null runs it on every target.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>The saved session the test restores (upstream's <c>session</c> option of <c>test</c>; <see cref="E2ESessionAttribute"/>).</summary>
    public string? Session { get; init; }

    /// <summary>The saved sessions the test starts more contexts from (upstream's <c>sessions</c> option of <c>test</c>; <see cref="E2ESessionsAttribute"/>).</summary>
    public IReadOnlyList<string> Sessions { get; init; } = [];

    /// <summary>The sessions the test saves, when it is a setup test (upstream's <c>test.setup(title, { sessions }, fn)</c>); null for an ordinary test.</summary>
    public IReadOnlyList<string>? Saves { get; init; }
}

/// <summary>
/// A describe block's suite hooks (<c>beforeAll</c> and <c>afterAll</c>), as the in-memory run reads them. A scope is entered before the first test that sits in it and left once
/// the last has run, or as soon as a test fails: the suite instance is then discarded and the next test enters it again (upstream's <c>RealmManager.enterScopes</c>, <c>leaveFinished</c> and <c>leave</c>, <c>run/realm.ts</c>).
/// </summary>
/// <param name="BeforeAll">The scope's <c>beforeAll</c> hooks, in declaration order.</param>
/// <param name="AfterAll">The scope's <c>afterAll</c> hooks, in declaration order.</param>
/// <param name="Title">The describe's title, which names the scope in a hook failure (<c>groupTitles</c>); null for the file's own scope.</param>
internal sealed record InMemoryScope(
    IReadOnlyList<SuiteHook> BeforeAll,
    IReadOnlyList<SuiteHook> AfterAll,
    string? Title = null
)
{
    /// <summary>Whether the describe is <c>describe.serial</c> (upstream's <c>serial</c> of <c>GroupNode</c>): its tests run in order, as one group, on one shared session.</summary>
    public bool Serial { get; init; }

    /// <summary>The scope's <c>beforeEach</c> hooks, in declaration order (upstream's <c>TestHook</c> of kind <c>beforeEach</c>). A test reads them through <see cref="RealmManager.HooksFor"/>, with those of the scopes around it.</summary>
    public IReadOnlyList<TestHook> BeforeEach { get; init; } = [];

    /// <summary>The scope's <c>afterEach</c> hooks, in declaration order (upstream's <c>TestHook</c> of kind <c>afterEach</c>); <see cref="RealmManager.HooksFor"/> returns them in reverse.</summary>
    public IReadOnlyList<TestHook> AfterEach { get; init; } = [];

    /// <summary>The describe's own <c>failOnAppError</c> option (upstream's <c>failOnAppError</c> of <c>describe</c>), or null to leave it to a scope around it.</summary>
    public bool? FailOnAppError { get; init; }

    /// <summary>The describe's own <c>fail</c> option (upstream's <c>fail</c> of <c>describe</c>), or null to leave it to a scope around it.</summary>
    public string? ExpectedFailure { get; init; }

    /// <summary>The target names the describe declares (upstream's <c>targets</c> option of a <c>describe</c>): null runs it on every target.</summary>
    public IReadOnlyList<string>? Targets { get; init; }
}

/// <summary>
/// What an in-memory run registers for its realm (.NET-only: a closure has no module for upstream's <c>collectModule</c> to evaluate, so the scopes and tests the run was given
/// are laid out as the registration the collector would have produced). Each titled scope is a <see cref="GroupNode"/> of its own, nested in the scope before it in a test's chain;
/// an untitled scope is a group with an empty title (a closure has one file's scope of its own, not the realm's file scope), which names no title path.
/// </summary>
internal static class InMemoryRegistration
{
    /// <summary>
    /// Whether each test, by position, shares its unnamed screenshot title with another test of its file that can run on a common target
    /// (upstream's <c>sharedScreenshotTitles</c>, <c>collect/collect.ts</c>). A registered test declares no platforms, so only <c>targets</c> keeps two apart.
    /// </summary>
    public static IReadOnlyList<bool> SharedScreenshotTitles(InMemoryTests tests)
    {
        var entries = Build(tests.Tests)
            .Tests.Select(
                (registered, index) =>
                    (
                        File: tests.Tests[index].File ?? tests.File,
                        Stem: ScreenshotContext.UnnamedScreenshotTitle(registered.TitlePath, shared: false),
                        registered.TitlePath,
                        Targets: TargetsOptionOf(tests.Tests[index])
                    )
            )
            .ToList();
        var groups = entries.ToLookup(entry => (entry.File, entry.Stem));
        return
        [
            .. entries.Select(entry =>
                groups[(entry.File, entry.Stem)]
                    .Any(other =>
                        !other.TitlePath.SequenceEqual(entry.TitlePath, StringComparer.Ordinal)
                        && !DisjointLists(other.Targets, entry.Targets)
                    )
            ),
        ];
    }

    // Upstream's `disjointLists`: an absent or empty list is disjoint with none.
    private static bool DisjointLists(IReadOnlyList<string>? a, IReadOnlyList<string>? b) =>
        a is { Count: > 0 } && b is { Count: > 0 } && !a.Intersect(b, StringComparer.Ordinal).Any();

    /// <summary>The <c>failOnAppError</c> option of <paramref name="test"/>: its own, else the innermost scope that sets one, else null (upstream's <c>resolveOptions</c> layers).</summary>
    public static bool? FailOnAppErrorOptionOf(InMemoryTest test)
    {
        ArgumentNullException.ThrowIfNull(test);
        bool? value = null;
        foreach (var scope in test.Scopes)
        {
            if (scope.FailOnAppError is { } scopeValue)
            {
                value = scopeValue;
            }
        }

        return test.FailOnAppError ?? value;
    }

    /// <summary>The <c>fail</c> option of <paramref name="test"/>: its own, else the innermost scope that sets one, else null (upstream's <c>resolveOptions</c> layers).</summary>
    public static string? ExpectedFailureOptionOf(InMemoryTest test)
    {
        ArgumentNullException.ThrowIfNull(test);
        string? value = null;
        foreach (var scope in test.Scopes)
        {
            if (scope.ExpectedFailure is { } scopeValue)
            {
                value = scopeValue;
            }
        }

        return test.ExpectedFailure ?? value;
    }

    /// <summary>The <c>targets</c> option of <paramref name="test"/>: its own, else the innermost scope that sets one, else null (upstream's <c>resolveOptions</c> layers).</summary>
    public static IReadOnlyList<string>? TargetsOptionOf(InMemoryTest test)
    {
        ArgumentNullException.ThrowIfNull(test);
        IReadOnlyList<string>? value = null;
        foreach (var scope in test.Scopes)
        {
            if (scope.Targets is { } scopeValue)
            {
                value = scopeValue;
            }
        }

        return test.Targets ?? value;
    }

    /// <summary>The registration of <paramref name="tests"/> and, by position, the <see cref="RegisteredTest"/> of each.</summary>
    public static (ModuleRegistration Registration, IReadOnlyList<RegisteredTest> Tests) Build(
        IReadOnlyList<InMemoryTest> tests
    )
    {
        var groups = new Dictionary<InMemoryScope, GroupNode?>(ReferenceEqualityComparer.Instance);
        var hooks = new List<RegisteredHook>();
        var registered = new List<RegisteredTest>();
        for (var index = 0; index < tests.Count; index++)
        {
            GroupNode? parent = null;
            foreach (var scope in tests[index].Scopes)
            {
                if (!groups.TryGetValue(scope, out var group))
                {
                    group = new GroupNode(scope.Title ?? "") { Parent = parent, Serial = scope.Serial };
                    groups[scope] = group;
                    hooks.AddRange(scope.BeforeAll.Select(hook => Placed(hook, group, hooks.Count)));
                    hooks.AddRange(scope.AfterAll.Select(hook => Placed(hook, group, hooks.Count)));
                    hooks.AddRange(scope.BeforeEach.Select(hook => Placed(hook, group, hooks.Count)));
                    hooks.AddRange(scope.AfterEach.Select(hook => Placed(hook, group, hooks.Count)));
                }

                parent = group;
            }

            var chain = parent;
            registered.Add(
                new RegisteredTest
                {
                    Kind = "test",
                    Title = tests[index].Title,
                    TitlePath = [.. Registry.GroupTitles(chain).Where(title => title.Length > 0), tests[index].Title],
                    DeclarationIndex = index,
                    Source = tests[index].Source,
                    Group = chain,
                    Fn = _ => Task.CompletedTask,
                }
            );
        }

        return (new ModuleRegistration { Tests = registered, Hooks = hooks }, registered);
    }

    private static SuiteHook Placed(SuiteHook hook, GroupNode? group, int index) =>
        new()
        {
            Kind = hook.Kind,
            Fn = hook.Fn,
            Names = hook.Names,
            Fixtures = hook.Fixtures,
            Source = hook.Source,
            Group = group,
            DeclarationIndex = index,
        };

    private static TestHook Placed(TestHook hook, GroupNode? group, int index) =>
        new()
        {
            Kind = hook.Kind,
            Fn = hook.Fn,
            Names = hook.Names,
            Fixtures = hook.Fixtures,
            Source = hook.Source,
            Group = group,
            DeclarationIndex = index,
        };
}

/// <summary>The attempt a pass of suite hooks runs in, over a session of its own (.NET-only: the port's host builds the attempt from its session).</summary>
internal sealed class InMemorySuiteSession(E2ESession session, BuiltInReader builtIns) : ISuiteAttemptSession
{
    public BuiltInReader BuiltIns => builtIns;

    public AttemptBudget Budget => session.Budget;

    public CancellationTokenSource Enter(CancellationToken interrupt) => session.EnterBudget(interrupt);

    public IDisposable TimedBy(IPhaseTimeout timeout) => session.Scope.Steps.TimedBy(timeout);

    public void SetBudgetDeadline(Deadline? deadline) => session.SetBudgetDeadline(deadline);

    public void Own(string owner) => session.Scope.Steps.Owner = owner;

    public Exception? AbandonRunning() => session.Scope.Steps.AbandonRunning();

    public Task WaitForCutAsync() => session.Scope.Steps.WaitForRunningAsync(TimeSpan.FromSeconds(5), named: false);

    public Task SettleAbandonedAsync() => session.Scope.Steps.SettleAbandonedAsync();

    public async Task CloseAsync()
    {
        // A step a hook left running was named and cancelled already; what closing finds is the pass's own cleanup, which no test carries.
        try
        {
            _ = await session.CloseAsync().ConfigureAwait(false);
        }
        finally
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }
}

/// <summary>
/// Tests registered in memory instead of found in files: one virtual file name and the tests its module would have registered. Upstream's
/// <c>InMemoryTests</c> (<c>run/runner.ts</c>). Bodies are closures, so the run is in-process, on one worker.
/// </summary>
internal sealed record InMemoryTests(string File, IReadOnlyList<InMemoryTest> Tests);

/// <summary>
/// What <see cref="Runner.RunAsync"/> runs and how. Upstream's <c>RunOptions</c> (<c>run/runner.ts</c>), with the options the port's run has:
/// it has no file collection, selection, or scheduling (a failed test runs again while the config's <c>retries</c> allow), so only <c>cwd</c>, <c>rawConfig</c>, <c>tests</c>, <c>env</c>, <c>noCache</c>,
/// <c>actionTimeout</c>, <c>assertionTimeout</c>, <c>cacheDir</c>, <c>strictCache</c>, <c>maxFailures</c>, and <c>output</c> exist, plus the engine and agents a config file cannot hold.
/// </summary>
internal sealed record RunOptions
{
    /// <summary>The project root, over which the config's relative paths resolve. Defaults to the working directory.</summary>
    public string? Cwd { get; init; }

    /// <summary>A config value instead of a discovered file: the config's JSON. Defaults to <c>{}</c>.</summary>
    public string? RawConfig { get; init; }

    /// <summary>The tests to run, registered in memory.</summary>
    public required InMemoryTests Tests { get; init; }

    /// <summary>The environment the run resolves against, instead of the process's.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>The run's own environment for its services, before a multi-target run adds <c>E2E_TARGET</c> to <see cref="Env"/> for each target (.NET-only).</summary>
    internal IReadOnlyDictionary<string, string?>? ServicesEnv { get; init; }

    /// <summary>The environment the run's services resolve against: <see cref="ServicesEnv"/> for a multi-target run, else <see cref="Env"/>.</summary>
    internal IReadOnlyDictionary<string, string?>? ServiceEnv => ServicesEnv ?? Env;

    /// <summary>The artifact store given in code, in place of the config's (upstream's <c>artifacts.store</c>): a JSON config cannot name one.</summary>
    public IArtifactStore? ArtifactStore { get; init; }

    /// <summary>Runs with the trace cache off (<c>--no-cache</c>), overriding the config.</summary>
    public bool NoCache { get; init; }

    /// <summary>The replay cache directory for this run (<c>--cache-dir</c>), relative to the project root.</summary>
    public string? CacheDir { get; init; }

    /// <summary>Turns <c>cache.strict</c> on (<c>--strict-cache</c>).</summary>
    public bool StrictCache { get; init; }

    /// <summary>The budget of every engine operation (<c>--action-timeout</c>), in milliseconds, over the config's <c>actionTimeout</c>; a call's own timeout still wins.</summary>
    public double? ActionTimeout { get; init; }

    /// <summary>The default <c>Expect</c> deadline (<c>--assertion-timeout</c>), in milliseconds, over the config's <c>assertionTimeout</c> and <c>expect.timeout</c>; a matcher's own timeout still wins.</summary>
    public double? AssertionTimeout { get; init; }

    /// <summary>Stops the run once this many tests have failed (upstream's <c>maxFailures</c>): the tests not yet run are skipped with the cause <c>failure-limit</c>, and the worker's fixtures end with no attempt opened for them.</summary>
    public int? MaxFailures { get; init; }

    /// <summary>
    /// Runs every selected ordinary test this many times (upstream's <c>repeatEach</c>, <c>--repeat-each</c>), each run its own result with
    /// <c>Repeat</c> from 0 through <c>n - 1</c>. Setup tests run once, as do tests the run leaves out or skips at selection. With the trace
    /// cache on, the first run records and the later ones replay; pair it with <see cref="NoCache"/> to exercise the model each time.
    /// </summary>
    public int? RepeatEach { get; init; }

    /// <summary>The results directory for this run (<c>--output</c>), relative to the project root, over the config's <c>output</c>.</summary>
    public string? Output { get; init; }

    /// <summary>The engine every test and attempt runs on, one instance the caller owns and disposes (.NET-only: the config names a platform and holds no engine handle, as upstream's does). Set this, <see cref="EngineHandle"/> or <see cref="EngineDefinition"/>. Defaults to the engine of the target's platform.</summary>
    public IEngine? Engine { get; init; }

    /// <summary>The engine handle every test and attempt runs on, served as it is (upstream's <c>engine</c> of a target when it is an <see cref="EngineHandle"/>). Set this, <see cref="Engine"/> or <see cref="EngineDefinition"/>. .NET-only: the config names a platform and holds no engine handle, as upstream's does.</summary>
    public EngineHandle? EngineHandle { get; init; }

    /// <summary>The v2 engine every test and attempt runs on, started and opened as it is (upstream's <c>engine</c> of a target when it is an <see cref="Engine{TWorkerData}"/>). Set this, <see cref="Engine"/> or <see cref="EngineHandle"/>. .NET-only: the config names a platform and holds no engine.</summary>
    public IEngineDefinition? EngineDefinition { get; init; }

    /// <summary>
    /// Agents given in code, by name, replacing the config's entry of the same name: upstream's config file is code, so its agents carry
    /// models and executors (.NET-only: <c>e2e.config.json</c> names a provider and a model id only).
    /// </summary>
    public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }

    /// <summary>Services given in code, by name, started before the tests (.NET-only: upstream's config file is code and holds <c>services</c>, while <c>e2e.config.json</c> cannot hold a service definition).</summary>
    public IReadOnlyDictionary<string, Service>? Services { get; init; }

    /// <summary>Secrets computed at fill time, by name (.NET-only: upstream's config file is code and holds <c>secrets: { name: () =&gt; string }</c>, while <c>e2e.config.json</c> cannot hold a function). See <see cref="E2EConfig.WithSecretProvider"/>.</summary>
    public IReadOnlyDictionary<string, SecretProvider>? SecretProviders { get; init; }

    /// <summary>Upstream's <c>interruptSignal</c> (the first Ctrl+C): once it fires, no test or service starts, the tests that had not run end <c>interrupted</c>, and the run finishes <see cref="RunStatus.Interrupted"/> with exit code 130.</summary>
    public CancellationToken InterruptSignal { get; init; }

    /// <summary>Upstream's <c>forceSignal</c> (the second Ctrl+C): aborts the stop signal of every started service, so stop code that waits on another service does not hold the run.</summary>
    public CancellationToken ForceSignal { get; init; }

    /// <summary>The fixtures and isolation <see cref="Engine"/> declares (.NET-only: upstream's engine declares <c>fixtures</c> and <c>isolation</c> itself, and an <see cref="IEngine"/> holds neither). Null for an engine with none, whose attempts are isolated.</summary>
    public InMemoryEngineFixtures? EngineFixtures { get; init; }

    /// <summary>
    /// The engine and fixtures each configured target runs on, by target name (.NET-only: upstream's config holds each target's engine; the
    /// port's JSON config names only a platform). A target without an entry runs on <see cref="Engine"/>, <see cref="EngineHandle"/> or <see cref="EngineDefinition"/>.
    /// </summary>
    public IReadOnlyDictionary<string, InMemoryTargetEngine>? TargetEngines { get; init; }

    /// <summary>The v2 engine each named target of the config runs (upstream's <c>engine</c> of a target; .NET-only: the JSON config holds no engine).</summary>
    public IReadOnlyDictionary<string, Engine<object>>? DeclaredEngines { get; init; }

    /// <summary>Every target the config declares, when a multi-target run runs one target at a time (.NET-only: a context another type opens on names a target this run's narrowed config does not declare).</summary>
    internal IReadOnlyList<TargetConfig>? AllTargets { get; init; }

    /// <summary>
    /// The engines a multi-target run prepared for every target before the first one ran, shared by each target's run (upstream's one
    /// <c>EngineResources</c> of <c>provisionEngines</c>, <c>run/runner.ts</c>). The multi-target run finishes them, not the target's run.
    /// </summary>
    internal PreparedEngines? SharedPrepared { get; init; }

    /// <summary>
    /// The start of a multi-target run's services or engines failed: this target's run starts and runs nothing (upstream's <c>runner.ts</c>
    /// returns once its <c>startup</c> controller aborted).
    /// </summary>
    internal bool StartupFailed { get; init; }

    /// <summary>The host reservations of a multi-target run, whose fixed ids are what <see cref="SharedPrepared"/> reserved.</summary>
    internal HostReservations? SharedReservations { get; init; }

    /// <summary>How many tests failed before this target's run began, so the run's failure limit carries across targets.</summary>
    internal int FailuresBefore { get; init; }
}

/// <summary>What one target of an in-memory run runs on (.NET-only: upstream's config holds the engine itself).</summary>
/// <param name="Engine">The in-tree engine, or null when <paramref name="Handle"/>, <paramref name="Definition"/> or the target's declared engine is used.</param>
/// <param name="Handle">The handle the target runs, or null when <paramref name="Engine"/>, <paramref name="Definition"/> or the target's declared engine is used.</param>
/// <param name="Fixtures">The fixtures and isolation the engine declares; null for none.</param>
/// <param name="Definition">The v2 engine the target runs, or null when <paramref name="Engine"/>, <paramref name="Handle"/> or the target's declared engine is used.</param>
internal sealed record InMemoryTargetEngine(
    IEngine? Engine = null,
    EngineHandle? Handle = null,
    InMemoryEngineFixtures? Fixtures = null,
    Engine<object>? Definition = null
);

/// <summary>
/// What an in-memory run's engine contributes to the built-in fixtures of an attempt (.NET-only, see <see cref="RunOptions.EngineFixtures"/>).
/// </summary>
/// <param name="Names">The names of the engine's fixtures, such as <c>gadget</c> (<c>ResolvedEngine.fixtures</c>).</param>
/// <param name="Isolation">How long the state behind them lives: <see cref="EngineIsolation.Attempt"/> or <see cref="EngineIsolation.Worker"/>.</param>
/// <param name="Read">Reads the fixtures of the session started last, by name; called right after each session starts, with that attempt's context.</param>
internal sealed record InMemoryEngineFixtures(
    IReadOnlyList<string> Names,
    string Isolation,
    Func<Context?, IReadOnlyDictionary<string, object?>> Read
);

/// <summary>What a run ended with. Upstream's <c>RunOutcome</c> (<c>run/runner.ts</c>), with the report of the tests that ran.</summary>
/// <param name="ExitCode">0 when every test passed, 1 for a test failure, 2 for a configuration or agent policy error, 3 for an engine, app, or model provider failure; a failure of closing a test's session joins it by the precedence 130, 4, 3, 2, 1, 0.</param>
/// <param name="Status">The same status <c>report.run.status</c> carries.</param>
/// <param name="Report">The report of the tests that ran, one result each, with the attempt of each.</param>
internal sealed record RunOutcome(int ExitCode, RunStatus Status, Report Report)
{
    /// <summary>The report as its <c>report.json</c> document, when the run built one from the report's records (.NET-only: <see cref="Runner.RunDiscoveredAsync"/>); null otherwise.</summary>
    public System.Text.Json.Nodes.JsonObject? Document { get; init; }

    /// <summary>The report's model before it was written as JSON, when the run built one (a multi-target run merges the targets' models into one report).</summary>
    internal Report1Document? Model { get; init; }

    /// <summary>Upstream's <c>reportPath</c>: the <c>report.json</c> the run wrote; null when no attempt wrote one, or the last write failed.</summary>
    public string? ReportPath { get; init; }

    /// <summary>How many tests failed in this run, so a multi-target coordinator carries the failure limit to the next target.</summary>
    internal int Failures { get; init; }
}

/// <summary>How a run ended. Upstream's <c>RunStatus</c>, with the values a single run in the port can have.</summary>
public enum RunStatus
{
    Passed,

    /// <summary>A test or an agent step failed.</summary>
    Failed,

    /// <summary>Credentials, the environment, test setup, or the agent's own budget stopped the run, rather than the app misbehaving.</summary>
    Blocked,

    /// <summary>The run was cancelled (upstream's <c>interrupted</c>): the tests that had not run ended interrupted, and the exit code is 130.</summary>
    Interrupted,
}

/// <summary>The run's exit code and status, derived from the error that ended it, as upstream's runner derives them.</summary>
internal static partial class Runner
{
    /// <summary>The title the short attempt of the suite hooks is cached under (upstream's <c>SUITE_HOOKS_DIR</c>).</summary>
    private const string SuiteHooksTitle = "suite-hooks";

    private static readonly InMemoryTest SuiteHooks = new(SuiteHooksTitle, _ => Task.CompletedTask);

    /// <summary>
    /// The process exit code for an error: 0 for none, 1 for a test failure, 2 for a configuration or agent policy error, 3 for an
    /// engine, app, or model provider failure. The class of an agent code follows upstream's table.
    /// </summary>
    public static int ExitCodeOf(E2EException? error) =>
        error switch
        {
            null => 0,
            AgentException agent => AgentCodeExit(agent.Code),
            TestException => 1,
            ConfigurationException or FixtureUseException => 2,
            _ => 3,
        };

    public static RunStatus StatusOf(E2EException? error) =>
        error switch
        {
            null => RunStatus.Passed,
            AgentException { Blocked: true } => RunStatus.Blocked,
            _ => RunStatus.Failed,
        };

    /// <summary>
    /// Runs the in-memory tests of <paramref name="options"/> one after another, each attempt in a session of its own, and returns the run's
    /// exit code, status, and report. Upstream's <c>run</c> for a run with <c>tests</c> (<c>run/runner.ts</c>); a test that fails does not stop the
    /// next. A config that does not resolve throws, as a bad flag does. A cancelled <paramref name="cancellationToken"/> throws <see cref="OperationCanceledException"/>.
    /// </summary>
    public static async Task<RunOutcome> RunAsync(RunOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (
            new object?[] { options.Engine, options.EngineHandle, options.EngineDefinition }.Count(set =>
                set is not null
            ) > 1
        )
        {
            throw new ArgumentException("Set only one of Engine, EngineHandle and EngineDefinition.", nameof(options));
        }

        // The SDK path is bounded like the flag: a count below one is a configuration error, not a run that stops at once (upstream's `positiveInt(options.maxFailures, 'maxFailures')`).
        if (options.MaxFailures is < 1)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"maxFailures must be a positive safe integer, got {options.MaxFailures}"
            );
        }

        if (options.RepeatEach is < 1)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"repeatEach must be a positive safe integer, got {options.RepeatEach}"
            );
        }

        var root = Path.GetFullPath(options.Cwd ?? Directory.GetCurrentDirectory());
        var env = options.Env;

        // The workers start with this environment, so a key only it holds is redacted here too, before the config loads.
        Secrecy.RegisterProviderKeys(env);
        var config = E2EConfig.Parse(
            options.RawConfig ?? "{}",
            root,
            name => env is null ? Environment.GetEnvironmentVariable(name) : env.GetValueOrDefault(name),
            new CliOverrides
            {
                ActionTimeout = options.ActionTimeout,
                AssertionTimeout = options.AssertionTimeout,
                NoCache = options.NoCache,
                CacheDir = options.CacheDir,
                CacheStrict = options.StrictCache,
            }
        );
        // The run's static values are shared with the hosts a test launches for as long as the run lasts (upstream's registerStaticSecrets keeps them for
        // the worker's life; a .NET process runs other tests side by side, so the share is withdrawn when the run ends).
        foreach (var (name, provider) in options.SecretProviders ?? new Dictionary<string, SecretProvider>())
        {
            config = config.WithSecretProvider(name, provider);
        }

        foreach (var (name, service) in options.Services ?? new Dictionary<string, Service>())
        {
            config = config.WithService(name, service);
        }

        // A target run of a multi-target run is part of that run, which said it started and collected.
        var announce = options.SharedPrepared is null && RunEvents.HasSubscribers;
        // Upstream's `executeRun` returns before it collects when the run is already interrupted: nothing is planned, started, or reported.
        var interruptedBeforeStart = options.SharedPrepared is null && options.InterruptSignal.IsCancellationRequested;
        if (announce)
        {
            // CI is read from the run's environment, as the report reads it.
            await HostRun
                .StartedAsync(config, env: name =>
                    env is null ? Environment.GetEnvironmentVariable(name) : env.GetValueOrDefault(name)
                )
                .ConfigureAwait(false);
        }

        // Upstream's `interrupt`: each mode is told once, a forced one after the graceful one. A signal already raised is told here.
        var toldGraceful = 0;
        void Interrupt(InterruptMode mode)
        {
            if (mode == InterruptMode.Forced)
            {
                Interrupt(InterruptMode.Graceful);
            }

            if (mode == InterruptMode.Forced || Interlocked.Exchange(ref toldGraceful, 1) == 0)
            {
                RunEvents.Emit(new RunInterruptedEvent(mode));
            }
        }

        using var graceful = announce
            ? options.InterruptSignal.Register(() => Interrupt(InterruptMode.Graceful))
            : default;
        using var forced = announce ? options.ForceSignal.Register(() => Interrupt(InterruptMode.Forced)) : default;
        if (announce && !interruptedBeforeStart)
        {
            _ = HostRun.Collect(() => ScheduleSetups(options.Tests.Tests));
        }

        foreach (var (name, engine) in options.DeclaredEngines ?? new Dictionary<string, Engine<object>>())
        {
            // A target run of a multi-target run declares its own target only.
            if (config.Targets.Any(target => string.Equals(target.Name, name, StringComparison.Ordinal)))
            {
                config = config.WithTarget(name, engine);
            }
        }

        if (config.Targets.Count > 1 && !interruptedBeforeStart)
        {
            return await RunAnnouncedAsync(announce, config, () =>
                    RunMultipleTargetsAsync(options, config, cancellationToken)
                )
                .ConfigureAwait(false);
        }

        var sharing = Secrecy.Share(config.AllSecrets.Select(secret => (secret.Name, secret.Value)));
        var results = new List<ReportResult>();
        var runPlatform = options.Engine?.Platform
            ?? options.EngineHandle?.Platform
            ?? options.EngineDefinition?.Platform
            ?? config.Targets.FirstOrDefault()?.Platform
            ?? "web";
        var nodes = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        var resultsRoot = OutputLayout.Of(config.ResolveOutput(options.Output)).Results;
        var (registration, registeredTests) = InMemoryRegistration.Build(options.Tests.Tests);
        var titleShared = InMemoryRegistration.SharedScreenshotTitles(options.Tests);
        void AddSkipped(ReportResult skipped)
        {
            // A test that did not run is still reported at the line that declares it (upstream's `serializeResult`).
            if (
                BuildReport.ProjectSource(
                    config.ProjectRoot,
                    registeredTests[skipped.DeclarationIndex].Source,
                    skipped.File
                ) is
                { } declaredAt
            )
            {
                skipped = skipped with { Source = declaredAt };
            }

            results.Add(skipped);
            var node = ReportWire.Result(skipped, runPlatform, resultsRoot);
            ReportWire.Redact(node, Redactor.For(config.AllSecrets).Redact);
            nodes[skipped.Id] = node;
            EmitRecordedResult(skipped, registeredTests, resultsRoot, config);
        }

        ResolvedConfig? resolvedConfig = null;
        var startedAt = DateTimeOffset.UtcNow;
        Report1Document? first = null;
        // Upstream's `startedAt`, taken as the plan is said: the engines are prepared by then.
        DateTimeOffset? plannedAt = null;
        // Upstream's `recordFailure(cause, 'launch')`: an engine could not be prepared, so no test runs.
        var launchFailed = options.StartupFailed;
        var exitCodes = new List<int>();
        var errors = new List<Exception>();
        var prepared = options.SharedPrepared ?? new PreparedEngines();
        var reservations = options.SharedReservations
            ?? ReservationsOf(prepared, ScheduledAllocations(options, config));
        // Cancelled once the failure limit is reached (upstream's interrupt signal): no attempt opens after it, for a hook or a worker fixture's teardown.
        using var interrupt = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            options.InterruptSignal
        );
        // What the attempts run under: the caller's cancel, or the run's interrupt signal (not the failure limit, which lets the attempt in hand finish).
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, options.InterruptSignal);
        var signal = stopped.Token;
        var interrupted = interruptedBeforeStart;
        var failed = options.FailuresBefore;
        var workerTarget = new BuiltInTarget(
            config.Targets.FirstOrDefault()?.Name ?? "default",
            options.Engine?.Platform
                ?? options.EngineHandle?.Platform
                ?? options.EngineDefinition?.Platform
                ?? config.Targets.FirstOrDefault()?.Platform
                ?? "web",
            new Dictionary<string, string>(),
            options.EngineFixtures is { } declared
                ? new ResolvedEngine(
                    options.Engine?.Name ?? options.EngineHandle?.Name ?? options.EngineDefinition?.Name ?? "fake",
                    new HashSet<string>(),
                    null,
                    declared.Isolation,
                    declared.Names
                )
                : null
        );
        var workers = new WorkerFixturePool(workerTarget);
        // What the tests and their hooks write is the run's, told as `output` (upstream's worker captures it while a reporter or viewer listens).
        using var captured = RunEvents.HasSubscribers
            ? OutputCapture.CaptureOutput(workerTarget.Name, config.AllSecrets)
            : null;
        string ResultIdOf(InMemoryTest test, string title, int repeat = 0) =>
            AttemptReport.ResultId(test.File ?? options.Tests.File, title, workerTarget.Name, repeat);

        void AddInterrupted(
            InMemoryTest test,
            int index,
            IReadOnlyList<ReportAttempt>? attempts = null,
            int repeat = 0
        ) =>
            AddSkipped(
                new ReportResult
                {
                    Id = Guid.CreateVersion7().ToString(),
                    File = test.File ?? options.Tests.File,
                    TitlePath = [test.Title],
                    DeclarationIndex = index,
                    TargetId = workerTarget.Name,
                    Platform = workerTarget.Platform,
                    Status = ResultStatus.Interrupted,
                    Attempts = attempts ?? [],
                    Repeat = repeat,
                }
            );
        // Failures that belong to no test, in the order they happened: a launch failure or a failed teardown (upstream's runErrors, recorded by its runError).
        var suiteRunErrors = new List<ReportError>();
        // A model failure that stops the run (upstream's `abortRun`): recorded once, however many attempts meet it, and no later test starts. It is
        // queued for the runner, which merges it with the run's other errors after teardown, so a test body abandoned by a timeout cannot touch the lists.
        // A task nobody observed that faults between two tests is a run error naming the last test that finished (upstream's `strayRejection` between attempts).
        System.Collections.Concurrent.ConcurrentQueue<(ReportError Error, int ExitCode)> strayBetweenErrors = [];
        // A cleanup failure of the engines' preparation, which may land while the run tears down (upstream's `recordFailure(cause, 'cleanup')`).
        var finished = false;
        void RecordRunCleanup(Exception failure)
        {
            if (Volatile.Read(ref finished))
            {
                return;
            }

            var configured = Redactor.For(config.AllSecrets);
            var error = ReportError.Of(
                ErrorSerializer.Serialize(failure, config.ProjectRoot, text =>
                    Secrecy.RedactError(configured.Redact(text))
                ),
                "cleanup"
            );
            RunEvents.Emit(new RunErrorEvent(EventWire.Error(error)));
            strayBetweenErrors.Enqueue(
                (error, ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category))
            );
        }

        var runAborted = 0;
        prepared.Models = new WorkerModels(failure =>
        {
            if (Interlocked.Exchange(ref runAborted, 1) != 0)
            {
                return;
            }

            var redact = Redactor.For(config.AllSecrets).Redact;
            E2E.OutputCapture.Error.WriteLine($"e2e: {redact(failure.Message)}");
            strayBetweenErrors.Enqueue(
                (
                    ReportError.Of(ErrorSerializer.Serialize(failure, config.ProjectRoot, redact)),
                    ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category)
                )
            );
            interrupt.Cancel();
        });
        using var strayBetween = StrayRejections.OnBetween(
            (last, cause) =>
            {
                var redact = Redactor.For(config.AllSecrets).Redact;
                var error = new TestException(
                    "UNHANDLED_REJECTION",
                    "a promise rejected between tests, most likely left by \""
                        + last
                        + "\", the last test to finish in this worker: "
                        + redact(cause.Message),
                    cause
                );
                // Reported by the finalizer thread: queued, and added to the run's errors where the report is built.
                strayBetweenErrors.Enqueue(
                    (
                        ReportError.Of(ErrorSerializer.Serialize(error, config.ProjectRoot, redact)),
                        ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(error).Category)
                    )
                );
            }
        );
        var suiteAttempts = new SuiteAttemptContext(
            new InMemorySuiteAttemptHost(workerTarget, workers, (phase, failure) =>
            {
                E2E.OutputCapture.Error.WriteLine(
                    phase == "cleanup"
                        ? $"e2e: worker fixture teardown failed: {Redactor.For(config.AllSecrets).Redact(failure.Message)}"
                        : $"e2e: {phase} failed: {Redactor.For(config.AllSecrets).Redact(failure.Message)}"
                );
                {
                    suiteRunErrors.Add(
                        ReportError.Of(
                            ErrorSerializer.Serialize(
                                failure,
                                config.ProjectRoot,
                                Redactor.For(config.AllSecrets).Redact
                            ),
                            phase
                        )
                    );
                    exitCodes.Add(ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category));
                }
            }) { InterruptSignal = interrupt.Token, Open = ct => new InMemoryFixture(config, options, options.Tests.File, prepared, reservations, SuiteHooks).OpenSuiteAttemptAsync(workerTarget, ct) },
            config.CleanupTimeout,
            config.AssertionTimeout,
            config.ToPass,
            config.PollIntervals
        );
        ModuleRegistration? built = null;
        var realms = new RealmManager(
            workers,
            workerTarget,
            config.Timeout,
            config.CleanupTimeout,
            suiteAttempts.Host,
            Redactor.For(config.AllSecrets).Redact,
            suiteRunErrors,
            config.AssertionTimeout,
            config.ToPass,
            config.PollIntervals,
            // A serial group attempt makes a realm of its own over the registration, as upstream's creates one from the file.
            _ => Task.FromResult(built!)
        );
        built = registration;
        var realm = realms.Adopt(registration, options.Tests.File);
        // The tests of each serial describe run as one unit on one shared session (upstream's `runSerialUnit`), when the unit's first member comes up.
        var serialTarget = config.Targets.FirstOrDefault() is { } declaredTarget
            ? new ResolvedTarget(declaredTarget.Name, declaredTarget.Platform, declaredTarget.App)
            {
                Trace = declaredTarget.Trace,
                Video = declaredTarget.Video,
                FailOnAppError = declaredTarget.FailOnAppError,
            }
            : new ResolvedTarget(workerTarget.Name, workerTarget.Platform, new AppConfig());
        var targetHasTests = options.Tests.Tests.Any(test =>
            InMemoryRegistration.TargetsOptionOf(test) is not { } declaredTargets
            || declaredTargets.Contains(workerTarget.Name, StringComparer.Ordinal)
        );
        TargetConfig[] activeTargets = targetHasTests && config.Targets.Count > 0 ? [config.Targets[0]] : [];

        // A target whose server exited, or whose service reported a failure, runs no more tests (upstream's `appExited` in `scheduler.ts`): the
        // test running ends interrupted, the queued ones are skipped, and the failure is one run error, unless no test depended on it any more.
        var targetFailures = RunApps.FailuresOf(config);
        var targetName = activeTargets.FirstOrDefault()?.Name ?? workerTarget.Name;
        var laterTargets = (options.AllTargets ?? [])
            .SkipWhile(target => target.Name != targetName)
            .Skip(1)
            .Where(target => TargetIsPlanned(options, target))
            .Select(target => target.Name)
            .ToHashSet(StringComparer.Ordinal);
        var testsDone = false;
        using var failureObservation = targetFailures.Observe(failure =>
        {
            var pending = failure.TargetNames.Any(name =>
                laterTargets.Contains(name) || (name == targetName && !Volatile.Read(ref testsDone))
            );
            // A run already stopping records nothing more (upstream's `appExited` returns while interrupting).
            if (!pending || options.InterruptSignal.IsCancellationRequested || interrupt.IsCancellationRequested)
            {
                return;
            }

            var configured = Redactor.For(config.AllSecrets);
            string redact(string text) => Secrecy.RedactError(configured.Redact(text));
            strayBetweenErrors.Enqueue(
                (
                    ReportError.Of(ErrorSerializer.Serialize(failure.Error, config.ProjectRoot, redact)),
                    ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure.Error).Category)
                )
            );
        });
        // What the target's tests run under: the run's signal, and the target's failure.
        using var targetStopped = CancellationTokenSource.CreateLinkedTokenSource(
            signal,
            targetFailures.SignalFor(targetName)
        );
        using var targetInterrupt = CancellationTokenSource.CreateLinkedTokenSource(
            interrupt.Token,
            targetFailures.SignalFor(targetName)
        );
        bool TargetCut() =>
            targetFailures.For(targetName) is not null
            && !cancellationToken.IsCancellationRequested
            && !options.InterruptSignal.IsCancellationRequested;
        ReportAttempt InterruptedAttempt() =>
            new() { Id = Guid.CreateVersion7().ToString(), Status = Internal.AttemptStatus.Interrupted };
        if (options.MaxFailures is { } beforeLimit && failed >= beforeLimit)
        {
            // The failure limit was reached on an earlier target: report this target's runnable tests as left out, and start no service or app.
            interrupt.Cancel();
        }

        // A target of a multi-target run had these said for the whole run.
        if (options.SharedPrepared is null && !interruptedBeforeStart)
        {
            EmitRunNotices(options, config, config.Targets);
        }

        var serialUnits = SerialUnits(config, options, serialTarget, registeredTests);
        var serialOf = serialUnits
            .SelectMany(unit => unit.Value.Select(pair => (pair.Test.DeclarationIndex, unit.Key)))
            .ToDictionary(entry => entry.DeclarationIndex, entry => entry.Key);
        var ranUnits = new HashSet<(string SerialId, int Repeat)>();
        var serialGroups = new List<ReportSerialGroup>();
        var earlyTraces = new EarlyTraces(message =>
            HostRun.Notice(config.AllSecrets, new RunNotice(new RunNoticeSource(), NoticeLevel.Warning, message))
        );
        try
        {
            // Eager `checkAgentTools` (upstream `runner.ts`): the config's agents with this run's in-memory agents merged over
            // them are called with the started services once, before any attempt, so a factory that throws is
            // one run error (`INVALID_CONFIG`, exit 2) with the services stopped in the teardown below — not a failure of
            // every attempt. A run with no test to run checks none, as upstream's `hasWork` guard does.
            E2EException? factoryFailure = null;
            // Upstream's `startup` controller: a failure of the services or of an engine cancels the other's start.
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(signal);
            ServiceValues? started = null;
            async Task StartRunServicesAsync()
            {
                if (
                    !options.StartupFailed
                    && targetHasTests
                    && options.Tests.Tests.Count > 0
                    && !interrupt.IsCancellationRequested
                )
                {
                    try
                    {
                        // A target an earlier one's failure took down starts nothing.
                        var services = targetFailures.For(targetName) is null
                            ? await RunApps
                                .StartServicesAsync(
                                    config,
                                    activeTargets,
                                    null,
                                    startup.Token,
                                    null,
                                    options.ForceSignal,
                                    options.ServiceEnv,
                                    // Upstream's `startFailed`: the engines are cancelled at once, not after the other services settled.
                                    _ => startup.CancelAsync(),
                                    keepStartedOnInterrupt: true,
                                    checkAgentTools: false
                                )
                                .ConfigureAwait(false)
                            : ServiceValues.Empty;
                        started = services;
                    }
                    catch (Exception) when (launchFailed && !signal.IsCancellationRequested)
                    {
                        // The engine that failed to prepare cancelled the services still starting: only its failure is the run's.
                        return;
                    }
                    catch (E2EException ex)
                    {
                        factoryFailure = ex;
                        await startup.CancelAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (signal.IsCancellationRequested)
                    {
                        // The interrupt cut the services' start short (a handler of the starting event can do it): no factory
                        // failure to record, and the attempt loop below ends the run interrupted as it does without this check.
                        interrupted = true;
                    }
                    catch
                    {
                        await startup.CancelAsync().ConfigureAwait(false);
                        throw;
                    }
                }
            }

            // Upstream's `provisioning`: the engines are prepared while the services start. A multi-target run did it for every target.
            async Task ProvisionRunEnginesAsync()
            {
                if (
                    options.SharedPrepared is not null
                    || !targetHasTests
                    || startup.IsCancellationRequested
                    || interrupt.IsCancellationRequested
                )
                {
                    return;
                }

                try
                {
                    await ProvisionedAsync(options, config, prepared, reservations, startup.Token, RecordRunCleanup)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (startup.IsCancellationRequested)
                {
                    interrupted |= signal.IsCancellationRequested;
                }
#pragma warning disable CA1031 // Upstream's `recordFailure(cause, 'launch')` takes whatever a prepare throws.
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    // A failure after the start was cancelled is not the run's (upstream's `failed`).
                    if (startup.IsCancellationRequested)
                    {
                        return;
                    }

                    var configured = Redactor.For(config.AllSecrets);
                    var error = ReportError.Of(
                        ErrorSerializer.Serialize(ex, config.ProjectRoot, text =>
                            Secrecy.RedactError(configured.Redact(text))
                        ),
                        "launch"
                    );
                    suiteRunErrors.Add(error);
                    RunEvents.Emit(new RunErrorEvent(EventWire.Error(error)));
                    exitCodes.Add(ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(ex).Category));
                    launchFailed = true;
                    await startup.CancelAsync().ConfigureAwait(false);
                }
            }

            var startingServices = StartRunServicesAsync();
            await Task.WhenAll(startingServices, ProvisionRunEnginesAsync()).ConfigureAwait(false);

            // Once services and engines are up (upstream's `checkAgentTools` in `runner.ts`).
            if (started is { } ready && factoryFailure is null && !launchFailed && !interrupted)
            {
                try
                {
                    var mergedAgents = config.Agents.ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value.CreateOptions(),
                        StringComparer.Ordinal
                    );
                    foreach (var pair in options.Agents ?? new Dictionary<string, AgentOptions>())
                    {
                        mergedAgents[pair.Key] = pair.Value;
                    }

                    foreach (var view in RunApps.ViewsOf(config, activeTargets, ready))
                    {
                        ResolvedAgent.CheckAgentTools(mergedAgents, view);
                    }
                }
                catch (E2EException ex)
                {
                    factoryFailure = ex;
                }
            }

            if (factoryFailure is not null)
            {
                suiteRunErrors.Add(
                    ReportError.Of(
                        ErrorSerializer.Serialize(factoryFailure, config.ProjectRoot, text =>
                            Secrecy.RedactError(Redactor.For(config.AllSecrets).Redact(text))
                        )
                    )
                );
                exitCodes.Add(ExitCodeOf(factoryFailure));
            }

            if (options.SharedPrepared is null && factoryFailure is null && !launchFailed && !interrupted)
            {
                plannedAt = DateTimeOffset.UtcNow;
                EmitPlan(options, config.ProjectRoot, config.Targets.Count > 0 ? [config.Targets[0]] : []);
            }

            // The setup tests the tests list the sessions of run first, in declaration order, and the setup tests nothing lists do not run (upstream schedules a
            // `test.setup` ahead of the tests that declare its session).
            var order = ScheduleSetups(options.Tests.Tests);
            var repeatEach = options.RepeatEach ?? 1;
            // The sessions whose setup test did not pass, with that test's id, for the skip of the tests that list them (upstream's `setupFailedSkip`).
            var failedSetups = new Dictionary<string, string>(StringComparer.Ordinal);
            void SkipForSetup(InMemoryTest test, int index, string session, int repeat = 0)
            {
                // The session its setup test was to save is not there: the test is left out, as one that starts from that session is.
                var skip = Units.SetupFailedSkip(session, failedSetups[session]);
                AddSkipped(
                    new ReportResult
                    {
                        Id = Guid.CreateVersion7().ToString(),
                        File = test.File ?? options.Tests.File,
                        TitlePath = [test.Title],
                        DeclarationIndex = index,
                        TargetId = workerTarget.Name,
                        Platform = workerTarget.Platform,
                        Status = ResultStatus.Skipped,
                        Skip = new ReportSkip(skip.Cause, skip.Reason, null, skip.RelatedId),
                        Repeat = repeat,
                    }
                );
            }

            for (
                var turn = 0;
                !interruptedBeforeStart && factoryFailure is null && !launchFailed && turn < order.Count;
                turn++
            )
            {
                var index = order[turn];
                var test = options.Tests.Tests[index];
                var following = order.Skip(turn + 1).Select(next => registeredTests[next]).ToList();
                cancellationToken.ThrowIfCancellationRequested();
                var declaredTargets = InMemoryRegistration.TargetsOptionOf(test);
                var offTarget =
                    declaredTargets is not null && !declaredTargets.Contains(workerTarget.Name, StringComparer.Ordinal);
                var repetitions = !offTarget && test.Saves is null ? repeatEach : 1;
                for (var repeat = 0; repeat < repetitions; repeat++)
                {
                    if (offTarget)
                    {
                        AddSkipped(
                            new ReportResult
                            {
                                Id = ResultIdOf(test, test.Title),
                                File = test.File ?? options.Tests.File,
                                TitlePath = [test.Title],
                                DeclarationIndex = index,
                                TargetId = workerTarget.Name,
                                Platform = workerTarget.Platform,
                                Selected = false,
                                Status = ResultStatus.Skipped,
                                Skip = new ReportSkip(
                                    "target-unavailable",
                                    Selector.OffTargetReason("targets", declaredTargets!)
                                ),
                            }
                        );
                        continue;
                    }

                    if (serialOf.TryGetValue(index, out var serialId) && ranUnits.Contains((serialId, repeat)))
                    {
                        // The unit ran with its first member.
                        continue;
                    }

                    // A run stopped by an interrupt or its failure limit leaves its tests out for that reason, below.
                    if (
                        !interrupt.IsCancellationRequested
                        && !options.InterruptSignal.IsCancellationRequested
                        && targetFailures.SkipReasonFor(targetName) is { } unavailable
                    )
                    {
                        AddSkipped(
                            new ReportResult
                            {
                                Id = Guid.CreateVersion7().ToString(),
                                File = test.File ?? options.Tests.File,
                                TitlePath = [test.Title],
                                DeclarationIndex = index,
                                TargetId = workerTarget.Name,
                                Platform = workerTarget.Platform,
                                Status = ResultStatus.Skipped,
                                Skip = new ReportSkip("infrastructure-unavailable", unavailable),
                                Repeat = repeat,
                            }
                        );
                        continue;
                    }

                    if (
                        serialOf.ContainsKey(index)
                        && !options.InterruptSignal.IsCancellationRequested
                        && !interrupt.IsCancellationRequested
                    )
                    {
                        var unitSerialId = serialOf[index];
                        ranUnits.Add((unitSerialId, repeat));
                        var unit = serialUnits[unitSerialId].Select(pair => pair with { Repeat = repeat }).ToList();
                        var members = unit.Select(pair => pair.Test.DeclarationIndex).ToList();
                        if (
                            members
                                .SelectMany(member => ConsumedBy(options.Tests.Tests[member]))
                                .FirstOrDefault(failedSetups.ContainsKey) is
                            { } failedForUnit
                        )
                        {
                            // A group runs as one unit: a member that lists a session whose setup failed leaves the whole group out.
                            foreach (var member in members)
                            {
                                SkipForSetup(options.Tests.Tests[member], member, failedForUnit, repeat);
                            }

                            continue;
                        }

                        var unitErrors = new List<Exception>();
                        var host = new InMemorySerialHost(
                            config,
                            options,
                            prepared,
                            reservations,
                            serialTarget,
                            realms,
                            workers,
                            workerTarget,
                            resultsRoot,
                            // The serial host's interrupt signal: the run's abort (a model failure) and the failure limit cancel it, so the
                            // unit stops admitting members and group retries. The member in flight keeps its own step signal.
                            targetInterrupt.Token,
                            targetStopped.Token,
                            TargetCut,
                            () =>
                                targetFailures.SkipReasonFor(targetName) is { } reason
                                    ? new SkipInfo("infrastructure-unavailable", reason)
                                    : null,
                            AddSkipped,
                            group =>
                            {
                                serialGroups.Add(group);
                                if (RunEvents.HasSubscribers)
                                {
                                    SessionEvents.Emit(() =>
                                        EventWire.Group(group, resultsRoot, EventRedaction(config))
                                    );
                                }
                            },
                            (document, resolved, failure, cleanup) =>
                            {
                                first ??= document;
                                resolvedConfig ??= resolved;
                                if (failure is not null)
                                {
                                    unitErrors.Add(failure);
                                }

                                exitCodes.AddRange(
                                    cleanup.Select(each =>
                                        ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(each).Category)
                                    )
                                );
                            }
                        );
                        ReportSerialGroup group;
                        try
                        {
                            group = await Serial
                                .RunSerialUnitAsync(
                                    host,
                                    unit,
                                    new FileRef(options.Tests.File, Path.Combine(root, options.Tests.File))
                                )
                                .ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                            when ((options.InterruptSignal.IsCancellationRequested || TargetCut())
                                && !cancellationToken.IsCancellationRequested
                            )
                        {
                            // The interrupt, or the target's failure, cut the group short: its members that had no result end interrupted.
                            interrupted |= options.InterruptSignal.IsCancellationRequested;
                            foreach (
                                var member in unit.Where(pair =>
                                    !results.Exists(result => result.TestId == pair.Test.Id && result.Repeat == repeat)
                                )
                            )
                            {
                                AddInterrupted(
                                    options.Tests.Tests[member.Test.DeclarationIndex],
                                    member.Test.DeclarationIndex,
                                    repeat: repeat
                                );
                            }

                            continue;
                        }

                        interrupted |= group.Status == ResultStatus.Interrupted && !TargetCut();
                        // A group that passed on a retry is flaky, not failed: the attempts before the last are not the run's failures.
                        if (group.Status is ResultStatus.Passed or ResultStatus.Flaky)
                        {
                            unitErrors.Clear();
                        }

                        // The group's pages come with its last member: every one of them has its result now.
                        await WriteEarlyTraceAsync(
                                group,
                                results,
                                first,
                                config,
                                resolvedConfig,
                                plannedAt ?? startedAt,
                                resultsRoot,
                                earlyTraces
                            )
                            .ConfigureAwait(false);

                        errors.AddRange(unitErrors);
                        exitCodes.AddRange(
                            unitErrors.Select(failure =>
                                failure is E2EException known
                                    ? ExitCodeOf(known)
                                    : ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category)
                            )
                        );
                        if (group.Status is ResultStatus.Failed or ResultStatus.TimedOut)
                        {
                            if (unitErrors.Count == 0)
                            {
                                // A hook or a launch failed the group with no member's error behind it.
                                exitCodes.Add(1);
                            }

                            failed += Math.Max(1, unitErrors.Count);
                            if (options.MaxFailures is { } groupLimit && failed >= groupLimit)
                            {
                                interrupt.Cancel();
                            }
                        }

                        continue;
                    }

                    if (options.InterruptSignal.IsCancellationRequested)
                    {
                        // The run was interrupted before the test started: it ends interrupted, with no attempt.
                        interrupted = true;
                        AddInterrupted(test, index, repeat: repeat);
                        continue;
                    }

                    if (Volatile.Read(ref runAborted) != 0)
                    {
                        // A model failure aborted the run: the test ends interrupted, and the run's exit code is the failure's, not 130 (upstream's `abortRun`).
                        AddInterrupted(test, index, repeat: repeat);
                        continue;
                    }

                    if (interrupt.IsCancellationRequested)
                    {
                        // The limit stopped the run: the test is left out, not run (upstream's `failure-limit` skip).
                        AddSkipped(
                            new ReportResult
                            {
                                Id = Guid.CreateVersion7().ToString(),
                                File = test.File ?? options.Tests.File,
                                TitlePath = [test.Title],
                                DeclarationIndex = index,
                                TargetId = workerTarget.Name,
                                Platform = workerTarget.Platform,
                                Status = ResultStatus.Skipped,
                                Skip = new ReportSkip(
                                    "failure-limit",
                                    $"run stopped after {options.MaxFailures} failures (--max-failures {options.MaxFailures})"
                                ),
                                Repeat = repeat,
                            }
                        );
                        continue;
                    }

                    if (
                        test.Saves is null
                        && ConsumedBy(test).FirstOrDefault(failedSetups.ContainsKey) is { } failedSession
                    )
                    {
                        SkipForSetup(test, index, failedSession, repeat);
                        continue;
                    }

                    // Until the setup test passes, the sessions it saves are not there (a hook that skips it or a plan that fails it leaves no result to read).
                    if (test.Saves is { } setupSaves)
                    {
                        foreach (var name in setupSaves)
                        {
                            failedSetups[name] = Ids.SetupTestId(test.File ?? options.Tests.File, [test.Title]);
                        }
                    }

                    // The test starts once, before its first attempt (upstream's `test-started`); a retry tells its own attempt events.
                    if (RunEvents.HasSubscribers)
                    {
                        var eventFile = test.File ?? options.Tests.File;
                        var testId = Ids.TestId(eventFile, registeredTests[index].TitlePath);
                        SessionEvents.Emit(() =>
                            new TestStartedEvent(
                                testId,
                                "default",
                                repeat,
                                test.Title,
                                eventFile,
                                null,
                                workerTarget.Name
                            )
                        );
                    }

                    // A test that fails is run again while the config allows retries; the last attempt's error is the test's, and every attempt's cleanup failure is the run's.
                    Report1Document? report = null;
                    var attempts = new List<ReportAttempt>();
                    var attemptNodes = new List<JsonObject>();
                    Exception? error = null;
                    Exception? hookSkip = null;
                    var cutShort = false;
                    try
                    {
                        for (var attempt = 1; attempt <= (test.Retries ?? config.Retries) + 1; attempt++)
                        {
                            if (attempt > 1 && Volatile.Read(ref runAborted) != 0)
                            {
                                // A model failure aborted the run: a retry opens no attempt.
                                break;
                            }

                            var fixture = new InMemoryFixture(
                                config,
                                options,
                                test.File ?? options.Tests.File,
                                prepared,
                                reservations,
                                test
                            )
                            {
                                DeclarationIndex = index,
                                Repeat = repeat,
                                TitleShared = titleShared[index],
                                Traces = earlyTraces,
                            };
                            IReadOnlyList<Exception> cleanup;
                            // A scope's beforeAll runs once per instance of it: before the first test that sits in it, and again for a test that follows a failure.
                            var hookFailure = await realms
                                .EnterScopesAsync(realm, registeredTests[index], targetStopped.Token)
                                .ConfigureAwait(false);
                            if (hookFailure is not null && TargetCut())
                            {
                                // The hook failed because its target did: the test ends interrupted by that, not left out by the hook.
                                targetStopped.Token.ThrowIfCancellationRequested();
                            }

                            if (hookFailure is not null)
                            {
                                // The failure is a run error of its scope; the tests in the scope are left out with it, and no attempt ran (upstream's `hook-failed` skip).
                                hookSkip = hookFailure;
                                break;
                            }

                            (_, report, var attemptNode, var resolved, error, cleanup) = await fixture
                                .RunAsync(
                                    test,
                                    attempt,
                                    new AttemptHooks(
                                        realms.HooksFor(realm, registeredTests[index], "beforeEach"),
                                        realms.HooksFor(realm, registeredTests[index], "afterEach")
                                    ),
                                    workers,
                                    workerTarget,
                                    targetStopped.Token
                                )
                                .ConfigureAwait(false);

                            // A session's report holds its own attempt only; the test's result holds them all, as upstream's does.
                            attempts.AddRange(report?.Run.Results.SelectMany(result => result.Attempts) ?? []);
                            resolvedConfig ??= resolved;
                            if (attemptNode is not null)
                            {
                                attemptNodes.Add(attemptNode);
                            }

                            // A body that returned while the session failed (a soft failure, a teardown) still failed the attempt.
                            if (
                                error is null
                                && report?.Run.Results.SelectMany(result => result.Attempts).LastOrDefault()
                                    is {
                                        Status: not (Internal.AttemptStatus.Passed or Internal.AttemptStatus.Skipped),
                                        Error: { } sessionError
                                    }
                            )
                            {
                                error = new TestException(sessionError.Code, sessionError.Message);
                            }

                            // A failed test discards the suite instance: its afterAll runs now, and the next test enters a fresh one.
                            exitCodes.AddRange(
                                FailureCodes(
                                    error is null
                                        ? await realms.LeaveFinishedAsync(realm, following).ConfigureAwait(false)
                                        : await realms.LeaveAsync(realm).ConfigureAwait(false),
                                    config
                                )
                            );

                            exitCodes.AddRange(
                                cleanup.Select(failure =>
                                    ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category)
                                )
                            );
                            if (error is null)
                            {
                                break;
                            }

                            // An attempt the target's failure broke ends interrupted, and is not retried.
                            if (TargetCut())
                            {
                                // The attempt just recorded is the one the failure broke.
                                if (attempts.Count > 0)
                                {
                                    attempts[^1] = attempts[^1] with { Status = Internal.AttemptStatus.Interrupted };
                                }

                                AddInterrupted(test, index, [.. attempts], repeat);
                                cutShort = true;
                                break;
                            }
                        }
                    }
                    catch (OperationCanceledException) when (TargetCut())
                    {
                        // The attempts that finished before it stay on the result.
                        AddInterrupted(test, index, [.. attempts, InterruptedAttempt()], repeat);
                        continue;
                    }
                    catch (OperationCanceledException)
                        when (options.InterruptSignal.IsCancellationRequested
                            && !cancellationToken.IsCancellationRequested
                        )
                    {
                        // The interrupt cut the attempt short (a service had not started, a hook was waiting): the test ends interrupted, and the run finishes after its teardown.
                        interrupted = true;
                        AddInterrupted(test, index, repeat: repeat);
                        continue;
                    }

                    if (cutShort)
                    {
                        continue;
                    }

                    if (hookSkip is not null)
                    {
                        AddSkipped(
                            new ReportResult
                            {
                                Id = Guid.CreateVersion7().ToString(),
                                File = test.File ?? options.Tests.File,
                                TitlePath = [test.Title],
                                DeclarationIndex = index,
                                TargetId = workerTarget.Name,
                                Platform = workerTarget.Platform,
                                Status = ResultStatus.Skipped,
                                Repeat = repeat,
                                Skip = new ReportSkip(
                                    "hook-failed",
                                    Redactor
                                        .For(config.AllSecrets)
                                        .Redact(RealmManager.HookFailureMessage("beforeAll", hookSkip))
                                ),
                            }
                        );
                        exitCodes.Add(ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(hookSkip).Category));
                        // The skipped test leaves its scopes too, so an afterAll no remaining test needs runs now.
                        exitCodes.AddRange(
                            FailureCodes(
                                await realms.LeaveFinishedAsync(realm, following).ConfigureAwait(false),
                                config
                            )
                        );
                        // An attempt that failed before its retry's beforeAll did still counts toward the limit.
                        if (error is not null)
                        {
                            failed += 1;
                            if (options.MaxFailures is { } skipLimit && failed >= skipLimit)
                            {
                                interrupt.Cancel();
                            }
                        }

                        continue;
                    }

                    if (report is { Run.Results: [var only] })
                    {
                        report = new Report1Document(
                            report.Run with
                            {
                                Results =
                                [
                                    only with
                                    {
                                        Attempts = attempts,
                                        Status = Enum.Parse<ResultStatus>(
                                            Retry
                                                .RetryVerdict([
                                                    .. attempts.Select(each => new RetryAttempt(each.Status)),
                                                ])
                                                .ToString()
                                        ),
                                    },
                                ],
                            }
                        );
                    }

                    first ??= report;
                    var finishedResults = report
                        ?.Run.Results.Select(each =>
                            each with
                            {
                                File = test.File ?? options.Tests.File,
                                DeclarationIndex = index,
                                // The session named the test after the file it found on the stack; the registration names it, as the run's events do.
                                TestId = Ids.TestId(test.File ?? options.Tests.File, registeredTests[index].TitlePath),
                                Repeat = repeat,
                            }
                        )
                        .ToList();
                    results.AddRange(finishedResults ?? []);
                    foreach (var emitted in finishedResults ?? [])
                    {
                        // The test finishes once, after its last attempt (upstream's `test-finished`); attempts stay per attempt.
                        EmitRecordedResult(emitted, registeredTests, resultsRoot, config);
                    }
                    if (
                        test.Saves is { } saved
                        && report is { Run.Results: [{ Status: ResultStatus.Passed or ResultStatus.Flaky }] }
                    )
                    {
                        // A setup that passed, on a retry too, left its sessions in the store.
                        foreach (var name in saved)
                        {
                            failedSetups.Remove(name);
                        }
                    }

                    if (report is { Run.Results: [var kept] } && attemptNodes.Count > 0)
                    {
                        // The result's node is the last attempt's, with every attempt the test had and the verdict over them.
                        var node = (JsonObject)attemptNodes[^1].DeepClone();
                        node["attempts"] = new JsonArray([
                            .. attemptNodes.SelectMany(each =>
                                (each["attempts"] as JsonArray ?? []).Select(attempt => attempt?.DeepClone())
                            ),
                        ]);
                        // Each attempt of the test is numbered by its place among them, and the test by its place in the file.
                        foreach (
                            var (attempt, position) in ((JsonArray)node["attempts"]!).Select((each, at) => (each, at))
                        )
                        {
                            attempt!["index"] = position;
                        }

                        node["declarationIndex"] = index;
                        node["testId"] = Ids.TestId(test.File ?? options.Tests.File, registeredTests[index].TitlePath);
                        node["status"] = ReportWire.ResultStatusName(kept.Status);
                        node["file"] = ReportWire
                            .Result(kept with { File = test.File ?? options.Tests.File }, "web", resultsRoot)["file"]
                            ?.DeepClone();
                        nodes[kept.Id] = node;
                    }

                    // A test that skipped itself ended with its skip, which is no failure of the run.
                    var failure = error is SkipException ? null : error;
                    if (failure is not null)
                    {
                        errors.Add(failure);
                        failed += 1;
                        if (options.MaxFailures is { } limit && failed >= limit)
                        {
                            interrupt.Cancel();
                        }
                    }

                    exitCodes.Add(
                        failure is null ? 0
                        : failure is E2EException known ? ExitCodeOf(known)
                        : ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category)
                    );
                }
            }
        }
        finally
        {
            // No test is left to lose: an exit from here on fails nothing on this target.
            Volatile.Write(ref testsDone, true);

            // The pages written while the run was going say so: written again however the run ended.
            await EndEarlyTracesAsync(earlyTraces, config).ConfigureAwait(false);
            // A scope still entered ends with the run, before the worker's fixtures its hooks may name.
            exitCodes.AddRange(FailureCodes(await realms.LeaveAsync(realm).ConfigureAwait(false), config));
            // The worker's fixtures end with the worker, after the last test and before what the run prepared: a failure is a cleanup failure of the run.
            await SuiteAttempt.TearDownWorkerFixturesAsync(suiteAttempts).ConfigureAwait(false);
            // The services the run started stop with it, a second interrupt aborting their stop signals (upstream's teardown in `runner.ts`).
            await RunApps
                .StopAsync(
                    config,
                    failure =>
                        exitCodes.Add(ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category)),
                    options.ForceSignal
                )
                .ConfigureAwait(false);
            sharing.Withdraw();
            // A run of several targets keeps its failures for the targets after this one.
            if (options.SharedPrepared is null)
            {
                RunApps.ForgetFailures(config);
            }

            // The engines the run prepared are finished on every exit path, as upstream's run does: a failure is a cleanup failure of the run.
            // A multi-target run shares them across its targets: it ends this target's worker here and finishes them after the last one.
            var finishScope = new FinishScope
            {
                RunId = AttemptReport.RunId,
                Env = options.Env ?? PreparedEngines.ProcessEnvironment(),
                CleanupTimeout = E2EDefaults.CleanupTimeout,
                Notice = (target, line) =>
                    E2E.OutputCapture.Error.WriteLine($"e2e: {target}: {Redactor.For(config.AllSecrets).Redact(line)}"),
                OnFailure = failure =>
                {
                    // The targets finish concurrently.
                    lock (exitCodes)
                    {
                        exitCodes.Add(ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category));
                    }
                },
            };
            if (options.SharedPrepared is null)
            {
                await prepared.FinishAsync(finishScope).ConfigureAwait(false);
            }
            else
            {
                await prepared.DisposeWorkersAsync(config.Targets[0].Name, finishScope).ConfigureAwait(false);
            }
        }

        // A task the last hook left faulted reports once it is collected: looked for before the run's errors are read, and a run error fails the run.
        StrayRejections.Collect();
        Volatile.Write(ref finished, true);
        var strayRunErrors = strayBetweenErrors.ToArray();
        exitCodes.AddRange(strayRunErrors.Select(each => each.ExitCode));

        // Upstream writes the run's trace here; a multi-target run does it once, after its last target.
        var traceFailure = options.SharedPrepared is null
            ? await ReportFile.WriteAiTraceAsync(resultsRoot, CancellationToken.None).ConfigureAwait(false)
            : null;
        if (traceFailure is not null)
        {
            exitCodes.Add(ErrorSerializer.ExitCodeForCategory(traceFailure.Category));
        }

        // Upstream's `writeCanonicalReport`, which a multi-target run does once, after its last target.
        // A run that ran nothing wrote nothing: what an earlier run of the process left there is not its own.
        var (reportPath, reportFailure) =
            options.SharedPrepared is null && !interruptedBeforeStart
                ? ReportFile.Written(resultsRoot, Redactor.For(config.AllSecrets).Redact)
                : default;
        if (reportFailure is not null)
        {
            RunEvents.Emit(new RunErrorEvent(EventWire.Error(reportFailure)));
            exitCodes.Add(ErrorSerializer.ExitCodeForCategory(reportFailure.Category));
        }

        // The interrupt wins over a failure of a test, as upstream's exit code fold does (130 comes first in the precedence).
        if (interrupted)
        {
            exitCodes.Add(130);
        }

        var cleanupFailed = exitCodes.Any(code => code is not (0 or 130)) && errors.Count == 0;
        var status =
            interrupted ? RunStatus.Interrupted
            : cleanupFailed ? RunStatus.Failed
            : errors.Count == 0 ? RunStatus.Passed
            : errors.All(error => error is E2EException known && StatusOf(known) == RunStatus.Blocked)
                ? RunStatus.Blocked
            : RunStatus.Failed;
        var exitCode = ErrorSerializer.CombineExitCodes(exitCodes);
        var runStatus =
            status == RunStatus.Interrupted ? E2E.ReportRunStatus.Interrupted
            : status == RunStatus.Blocked ? E2E.ReportRunStatus.Blocked
            : status == RunStatus.Passed ? E2E.ReportRunStatus.Passed
            : E2E.ReportRunStatus.Failed;
        if ((traceFailure is not null || reportFailure is not null || launchFailed) && exitCode is not (1 or 130))
        {
            runStatus = E2E.ReportRunStatus.Error;
        }

        foreach (var result in results.Where(result => !nodes.ContainsKey(result.Id)))
        {
            nodes[result.Id] = ReportWire.Result(
                result,
                result.Platform.Length > 0 ? result.Platform : "web",
                resultsRoot
            );
        }

        // The document of the whole run, built as the host's is from the results of the attempts (.NET-only: each attempt wrote its own).
        var runReport = BuildReport.Build(
            new BuildReportOptions
            {
                RunId = first?.Run.Id ?? Guid.CreateVersion7().ToString(),
                ProjectRoot = config.ProjectRoot,
                StartedAt = plannedAt ?? first?.Run.StartedAt ?? startedAt,
                Config = resolvedConfig,
                Status = runStatus,
                ExitCode = exitCode,
                Results = results,
                SerialGroups = serialGroups,
                ReportTargets = first?.Run.Targets ?? [],
                Limits = first?.Run.Limits,
                RunErrors =
                [
                    .. first?.Run.Errors ?? [],
                    .. realms.RunErrors,
                    .. strayRunErrors.Select(each => each.Error),
                    .. traceFailure is null ? [] : new[] { traceFailure },
                    .. reportFailure is null ? [] : new[] { reportFailure },
                ],
                Redact = Redactor.For(config.AllSecrets).Redact,
                Git = await ReportFile.DetectGitSafeAsync(config.ProjectRoot).ConfigureAwait(false),
                Ci = await CiDetection
                    .DetectAsync(name =>
                        env is null ? Environment.GetEnvironmentVariable(name) : env.GetValueOrDefault(name)
                    )
                    .ConfigureAwait(false),
            }
        );
        await WriteTracesAsync(runReport, serialGroups, config, resultsRoot).ConfigureAwait(false);
        var wire = ReportWire.Document(
            runReport,
            nodes,
            serialGroups: [.. serialGroups.Select(group => (JsonNode)ReportWire.SerialGroup(group, resultsRoot))]
        );
        var merged = ReportSerializer.Read(wire);
        var outcome = new RunOutcome(exitCode, status, merged)
        {
            Document = wire,
            Model = runReport,
            Failures = failed,
            ReportPath = reportPath,
        };
        return Finished(announce, outcome);
    }

    // What the run's own events lose: the config's secrets, and what the process learned since.
    private static Func<string, string> EventRedaction(E2EConfig config)
    {
        var configured = Redactor.For(config.AllSecrets);
        return text => Secrecy.RedactError(configured.Redact(text));
    }

    // Upstream's `recordResult` of a result no session tells: a serial member, after its group with the attempts left to the group record,
    // and a test skipped or interrupted by the run.
    private static void EmitRecordedResult(
        ReportResult result,
        IReadOnlyList<RegisteredTest> registered,
        string resultsRoot,
        E2EConfig config
    )
    {
        if (!RunEvents.HasSubscribers)
        {
            return;
        }

        var declared = registered[result.DeclarationIndex];
        var identity = new E2E.Reports.TestIdentity(
            declared.TitlePath,
            Ids.TestId(result.File, declared.TitlePath),
            result.File,
            result.DeclarationIndex
        );
        SessionEvents.Emit(() =>
            new TestFinishedEvent(EventWire.Result(result, identity, resultsRoot, EventRedaction(config)))
        );
    }

    // Upstream's `writeTraces` for the pages written while the run was going; a serial member's are written again from the run's report.
    private static async Task EndEarlyTracesAsync(EarlyTraces earlyTraces, E2EConfig config)
    {
        try
        {
            await earlyTraces.RewriteAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TracesNotWritten(ex, config);
        }
    }

    /// <summary>
    /// Writes the trace page of each member of a serial group whose attempt kept its trace, from the run's report, as upstream's
    /// <c>writeTraces</c> does. Like the other pages it adds nothing the report lacks, so a page that cannot be written is a line on stderr.
    /// </summary>
    private static async Task WriteTracesAsync(
        Report1Document report,
        IReadOnlyList<ReportSerialGroup> serialGroups,
        E2EConfig config,
        string resultsRoot
    )
    {
        try
        {
            await WriteSerialTracePagesAsync(report, serialGroups, config, resultsRoot, running: false)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TracesNotWritten(ex, config);
        }
    }

    private static void TracesNotWritten(Exception ex, E2EConfig config) =>
        E2E.OutputCapture.Error.WriteLine(
            "e2e: the trace pages could not be written: " + Redactor.For(config.AllSecrets).Redact(ex.Message)
        );

    // The pages of a serial group that has just finished, so a failure is readable before the run ends (upstream's `writeEarlyTrace`).
    // A test outside a group has its page from its own session.
    private static async Task WriteEarlyTraceAsync(
        ReportSerialGroup group,
        IReadOnlyList<ReportResult> results,
        Report1Document? first,
        E2EConfig config,
        ResolvedConfig? resolved,
        DateTimeOffset startedAt,
        string resultsRoot,
        EarlyTraces earlyTraces
    )
    {
        try
        {
            var report = BuildReport.Build(
                new BuildReportOptions
                {
                    RunId = first?.Run.Id ?? AttemptReport.RunId,
                    ProjectRoot = config.ProjectRoot,
                    StartedAt = startedAt,
                    Config = resolved,
                    Status = E2E.ReportRunStatus.Passed,
                    ExitCode = 0,
                    Results = [.. results.Where(result => result.SerialGroupId == group.Id)],
                    SerialGroups = [group],
                    ReportTargets = first?.Run.Targets ?? [],
                    Redact = Redactor.For(config.AllSecrets).Redact,
                }
            );
            // Kept for a run that ends before its report is built (a caller's cancel); one that builds it writes these pages again from it.
            await WriteSerialTracePagesAsync(report, [group], config, resultsRoot, running: true, earlyTraces)
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The pages are written again when the run ends, which says what stops them then.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            earlyTraces.Failed(Redactor.For(config.AllSecrets).Redact(ex.Message));
        }
    }

    // Writes the page of each member of a serial group whose attempt kept its trace, from the run's report.
    private static async Task WriteSerialTracePagesAsync(
        Report1Document report,
        IReadOnlyList<ReportSerialGroup> serialGroups,
        E2EConfig config,
        string resultsRoot,
        bool running,
        EarlyTraces? early = null
    )
    {
        var traced = Records.TracedResultIds(report.Run.Results, serialGroups);
        if (traced.Count == 0)
        {
            return;
        }

        var pages = await TracePages
            .WriteTracePagesAsync(
                report,
                traced,
                new WriteTracePagesOptions(config.ProjectRoot, resultsRoot, Running: running),
                Redactor.For(config.AllSecrets).Redact,
                onPage: early is null ? null : (file, page) => early.Add(file, page)
            )
            .ConfigureAwait(false);
        // Each member's result tells where its page is, as a session's own does.
        // The sessions' report.json names a member's result by `AttemptReport.ResultId`, so the page is told under that id (the coordinator's own ids differ).
        foreach (var result in report.Run.Results)
        {
            if (pages.TryGetValue(result.Id, out var page))
            {
                ReportFile.SetTrace(
                    resultsRoot,
                    AttemptReport.ResultId(result.File, result.TitlePath[^1], result.TargetId, result.Repeat),
                    page
                );
            }
        }
    }

    /// <summary>Runs <paramref name="restore"/> when disposed.</summary>
    private sealed class Leaving(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }

    /// <summary>
    /// The host reservations of a run: the fixed ids and worker count each engine's target holds, from what the run prepared and what its
    /// scheduled targets take. Upstream's fixed reservations callback of <c>run/runner.ts</c>.
    /// </summary>
    private static HostReservations ReservationsOf(
        PreparedEngines prepared,
        IReadOnlyDictionary<string, TargetAllocation> scheduled
    ) =>
        new(
            (engine, target) =>
            {
                var allocation = prepared.AllocationOf(target) ?? scheduled.GetValueOrDefault(target);
                return new HostFixedAllocation(
                    prepared.ReservedResources(engine),
                    allocation?.Workers ?? 0,
                    allocation?.Limit
                );
            }
        );

    /// <summary>
    /// What the run's scheduled targets hold before any host opens: one worker for each target whose tests run and whose engine has a
    /// <c>prepare</c> hook, as upstream's <c>provisionEngines</c> allocates for an in-process run. The target's prepare fills in its limit here
    /// once it runs; a multi-target run prepares its planned targets up front (see <c>ProvisionedAsync</c>).
    /// </summary>
    private static Dictionary<string, TargetAllocation> ScheduledAllocations(RunOptions options, E2EConfig config)
    {
        var allocations = new Dictionary<string, TargetAllocation>(StringComparer.Ordinal);
        foreach (var target in options.AllTargets ?? config.Targets)
        {
            var scheduled = options.Tests.Tests.Any(test =>
            {
                var declared = InMemoryRegistration.TargetsOptionOf(test);
                return declared is null || declared.Contains(target.Name, StringComparer.Ordinal);
            });
            if (!scheduled || !HasPrepareHook(options, target))
            {
                continue;
            }

            // The port's runner is in-process, where upstream's runWorkers is one, so a scheduled target takes one worker.
            allocations[target.Name] = new TargetAllocation(1, null);
        }

        return allocations;
    }

    // Whether the target's engine declares a prepare hook the port runs (an in-tree engine or handle that prepares, or a v2 engine's Prepare).
    private static bool HasPrepareHook(RunOptions options, TargetConfig target)
    {
        var runtime = RuntimeForTarget(options, target);
        if (runtime?.Engine is { } engine)
        {
            return engine is IPreparableEngine;
        }

        if (runtime?.Handle is { } handle)
        {
            return handle.Prepare is not null;
        }

        if (runtime?.Definition is { } runtimeDefinition)
        {
            return runtimeDefinition.Prepare is not null;
        }

        if (target.Engine is { } definition && definition is IErasedEngine)
        {
            return EngineDefinitions.Of(definition).Prepare is not null;
        }

        return target.EngineHandle is { Prepare: not null };
    }

    /// <summary>
    /// The exit code of the first failure of a suite hook that ended a scope, noted on stderr as a worker fixture's teardown failure is.</summary>
    private static IEnumerable<int> FailureCodes(Exception? failure, E2EConfig config)
    {
        if (failure is null)
        {
            yield break;
        }

        E2E.OutputCapture.Error.WriteLine(
            $"e2e: afterAll failed: {Redactor.For(config.AllSecrets).Redact(failure.Message)}"
        );
        yield return ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category);
    }

    /// <summary>
    /// Runs the tests a framework adapter discovered, as upstream's <c>run</c> runs the tests it collected (.NET-only shape: the adapter's host runs
    /// each test itself, so <paramref name="body"/> stands for that run). The selection is made first, as the host's does with none of those: a <c>.only</c> keeps only the
    /// focused tests and is refused in CI with <c>ONLY_IN_CI</c>, which ends the run with exit code 2 and the error in the report's <c>run.errors</c>.
    /// Each test that is not left out passes when <paramref name="body"/> returns and fails (exit code 1) when it throws; a test left out is skipped and unselected, with the reason the selection gave. The selection is the host's with no filters, no changed-since and no last-failed unless <paramref name="filters"/> or <paramref name="changedSince"/> says otherwise; each test runs as many times as its <see cref="DiscoveredTest.Repeat"/> asks for an ordinary test, as the framework's repeat attribute repeats it, and a setup test once.
    /// The run's services resolve against <paramref name="env"/> when it is set, the process's otherwise.
    /// </summary>
    public static async Task<RunOutcome> RunDiscoveredAsync(
        E2EConfig config,
        IReadOnlyList<DiscoveredTest> discovered,
        Func<DiscoveredTest, Task> body,
        CancellationToken cancellationToken = default,
        CancellationToken forceToken = default,
        IReadOnlyDictionary<string, string?>? env = null,
        IReadOnlyList<ITestFilter>? filters = null,
        string? changedSince = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(discovered);
        ArgumentNullException.ThrowIfNull(body);
        var results = new List<ReportResult>();
        var errors = new List<ReportError>();
        // The config's secrets and what only the process knows, such as a model key a service's error quotes.
        Secrecy.RegisterProviderKeys(env);
        var configured = Redactor.For(config.AllSecrets);
        string redact(string text) => Secrecy.RedactError(configured.Redact(text));
        E2EException? failure = null;
        var failedAny = false;
        var started = false;
        var cleanup = new List<Exception>();
        var serviceFailures = new System.Collections.Concurrent.ConcurrentQueue<E2EException>();
        var startedAt = DateTimeOffset.UtcNow;
        // Upstream's `interruptSignal` is `cancellationToken` and its `forceSignal` is `forceToken`; a forced interrupt is also an interrupt.
        var abandoned = false;
        bool Interrupted() =>
            abandoned || cancellationToken.IsCancellationRequested || forceToken.IsCancellationRequested;
        var targetFailures = RunApps.FailuresOf(config);
        IDisposable? failureObservation = null;
        // The reason each test left out gives, and the result the selection built for it, with the filter that left it out; the host reports those as
        // they are. `finished` holds the tests this run has dealt with.
        IReadOnlyDictionary<string, string> excluded = new Dictionary<string, string>(StringComparer.Ordinal);
        var leftOut = new Dictionary<string, ReportResult>(StringComparer.Ordinal);
        var finished = new HashSet<string>(StringComparer.Ordinal);

        // A test left out is recorded once; a setup test has no left-out result, as upstream's non-run filter drops setup tests from the results.
        void AddLeftOut(DiscoveredTest test, string reason)
        {
            if (test.Saves is not null)
            {
                return;
            }

            results.Add(
                leftOut.GetValueOrDefault(test.Key)
                    ?? new ReportResult
                    {
                        Id = Guid.CreateVersion7().ToString(),
                        File = test.Namespace.Length == 0 ? test.TypeName : test.Namespace,
                        Source = BuildReport.ProjectSource(config.ProjectRoot, test.Source, test.TypeName)
                            ?? new SourceLocation("unknown", 0, 0),
                        TestId = test.Key,
                        TitlePath = [.. test.TypeName.Split('+'), test.Title],
                        Selected = false,
                        Status = ResultStatus.Skipped,
                        Skip = new ReportSkip("filtered", reason),
                        Attempts = [],
                    }
            );
        }

        try
        {
            var selection = await HostTestFilters
                .ExcludeAsync(config, filters ?? [], changedSince, discovered, _ => { }, cancellationToken)
                .ConfigureAwait(false);
            excluded = selection.Excluded;
            // Only targets with tests to run start the services they need (upstream's active targets).
            var activeTargets = (selection.Pairs ?? [])
                .Where(pair => pair.Disposition == Disposition.Run)
                .Select(pair => pair.Target.Name)
                .Distinct(StringComparer.Ordinal)
                .Select(name => config.Targets.FirstOrDefault(target => target.Name == name))
                .OfType<TargetConfig>()
                .ToList();
            // The target each test runs on: the body runs once, on the first target that runs it.
            var targetOf = (selection.Pairs ?? [])
                .Where(pair => pair.Disposition == Disposition.Run)
                .GroupBy(pair => selection.Keys![pair.Test.Id], StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Target.Name, StringComparer.Ordinal);
            if (selection.Keys is not null)
            {
                foreach (var left in selection.Results)
                {
                    if (left.TestId is { } leftId && selection.Keys.TryGetValue(leftId, out var leftKey))
                    {
                        leftOut[leftKey] = left;
                    }
                }
            }
            var testsDone = false;
            // A target whose server exited, or whose service reported a failure, runs no more tests, and the failure is one run error, unless no
            // test depended on it any more (upstream's `appExited`). One reported as the run stops its services is a run error too.
            failureObservation = targetFailures.Observe(failure =>
            {
                lock (finished)
                {
                    if (Interrupted())
                    {
                        return;
                    }

                    if (
                        testsDone
                        || targetOf.Any(entry =>
                            !finished.Contains(entry.Key) && failure.TargetNames.Contains(entry.Value)
                        )
                    )
                    {
                        serviceFailures.Enqueue(failure.Error);
                    }
                }
            });

            // Services start before the tests; a run that selected no test starts
            // neither (upstream's `hasWork`). A service that fails to stop after a failed start is a cleanup error of the run.
            if (activeTargets.Count > 0)
            {
                started = true;
                var services = await RunApps
                    .StartServicesAsync(config, activeTargets, null, cancellationToken, cleanup.Add, forceToken, env)
                    .ConfigureAwait(false);
                var configAgents = config.Agents.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value.CreateOptions(),
                    StringComparer.Ordinal
                );
                foreach (var view in RunApps.ViewsOf(config, activeTargets, services))
                {
                    ResolvedAgent.CheckAgentTools(configAgents, view);
                }

                foreach (var target in config.Targets)
                {
                    // Nothing spawns once the run was interrupted.
                    if (Interrupted())
                    {
                        break;
                    }

                    if (targetFailures.For(target.Name) is not null)
                    {
                        continue;
                    }

                    await RunApps
                        .StartAsync(config, target, null, cancellationToken, cleanup.Add, services)
                        .ConfigureAwait(false);
                }
            }

            foreach (var test in discovered)
            {
                var skipped = selection.Excluded.TryGetValue(test.Key, out var reason);
                if (skipped)
                {
                    lock (finished)
                    {
                        finished.Add(test.Key);
                    }

                    AddLeftOut(test, reason!);
                    continue;
                }

                var repeats = test.Saves is null ? Math.Max(1, test.Repeat) : 1;
                for (var repeat = 0; repeat < repeats; repeat++)
                {
                    // A test that had not started when the run was interrupted ends interrupted, without an attempt.
                    var cut = Interrupted();
                    var target = targetOf.GetValueOrDefault(test.Key);
                    var unavailable = !cut && target is not null ? targetFailures.SkipReasonFor(target) : null;
                    var exited = false;
                    ReportError? failed = null;
                    if (!cut && unavailable is null)
                    {
                        var signal = target is null ? CancellationToken.None : targetFailures.SignalFor(target);
                        try
                        {
                            var running = body(test);
                            // A body left behind by its target's failure is nobody's to observe.
                            _ = running.ContinueWith(
                                static task => _ = task.Exception,
                                TaskContinuationOptions.OnlyOnFaulted
                            );
                            await running.WaitAsync(signal).ConfigureAwait(false);
                            exited = signal.IsCancellationRequested;
                        }
                        catch (Exception) when (signal.IsCancellationRequested && !Interrupted())
                        {
                            exited = true;
                        }
                        catch (Exception error) when (error is not OperationCanceledException)
                        {
                            failed = ReportError.Of(ErrorSerializer.Serialize(error, config.ProjectRoot, redact));
                            failedAny = true;
                        }
                    }

                    results.Add(
                        new ReportResult
                        {
                            Id = Guid.CreateVersion7().ToString(),
                            File = test.Namespace.Length == 0 ? test.TypeName : test.Namespace,
                            Source = BuildReport.ProjectSource(config.ProjectRoot, test.Source, test.TypeName)
                                ?? new SourceLocation("unknown", 0, 0),
                            TestId = test.Key,
                            TitlePath = [.. test.TypeName.Split('+'), test.Title],
                            Repeat = repeat,
                            Selected = true,
                            Status =
                                unavailable is not null ? ResultStatus.Skipped
                                : cut || exited ? ResultStatus.Interrupted
                                : failed is null ? ResultStatus.Passed
                                : ResultStatus.Failed,
                            Skip = unavailable is not null
                                ? new ReportSkip("infrastructure-unavailable", unavailable)
                                : null,
                            Attempts =
                                cut || unavailable is not null
                                    ? []
                                    :
                                    [
                                        new ReportAttempt
                                        {
                                            Id = Guid.CreateVersion7().ToString(),
                                            Status =
                                                exited ? Internal.AttemptStatus.Interrupted
                                                : failed is null ? Internal.AttemptStatus.Passed
                                                : Internal.AttemptStatus.Failed,
                                            Error = failed,
                                        },
                                    ],
                        }
                    );
                }

                lock (finished)
                {
                    finished.Add(test.Key);
                }
            }

            lock (finished)
            {
                testsDone = true;
            }
        }
        catch (OperationCanceledException) when (Interrupted())
        {
            // The interrupt cut the start or a test short: the run finishes interrupted, after its teardown.
            abandoned = true;
        }
        catch (E2EException error)
        {
            failure = error;
            errors.Add(ReportError.Of(ErrorSerializer.Serialize(error, config.ProjectRoot, redact)));
        }
        finally
        {
            // The apps stop first, then the services the apps depended on (upstream's teardown in `runner.ts`). A second Ctrl+C aborts the stop code's signals.
            if (started)
            {
                await RunApps.StopAsync(config, cleanup.Add, forceToken).ConfigureAwait(false);
            }

            failureObservation?.Dispose();
            RunApps.ForgetFailures(config);
        }

        // A service that reported a failure after it yielded fails the run (upstream's `failed` hook of `startServices`).
        errors.AddRange(
            serviceFailures.Select(cause =>
                ReportError.Of(ErrorSerializer.Serialize(cause, config.ProjectRoot, redact))
            )
        );

        // A failure to stop is a cleanup error of the run, recorded after the failure of the start, as upstream's is.
        errors.AddRange(
            cleanup.Select(cause =>
                ReportError.Of(ErrorSerializer.Serialize(cause, config.ProjectRoot, redact), "cleanup")
            )
        );

        // A test the interruption cut before the loop reached it (the services were still starting) ends interrupted too; one the filters left out
        // keeps its non-run result, which upstream records after an interrupt as well (`pendingNonRun`).
        if (Interrupted())
        {
            var recorded = results.Select(result => result.TestId).ToHashSet(StringComparer.Ordinal);
            foreach (var test in discovered.Where(test => !finished.Contains(test.Key) && !recorded.Contains(test.Key)))
            {
                if (excluded.TryGetValue(test.Key, out var reason))
                {
                    AddLeftOut(test, reason);
                    continue;
                }

                results.Add(
                    new ReportResult
                    {
                        Id = Guid.CreateVersion7().ToString(),
                        File = test.Namespace.Length == 0 ? test.TypeName : test.Namespace,
                        Source = BuildReport.ProjectSource(config.ProjectRoot, test.Source, test.TypeName)
                            ?? new SourceLocation("unknown", 0, 0),
                        TestId = test.Key,
                        TitlePath = [.. test.TypeName.Split('+'), test.Title],
                        Selected = true,
                        Status = ResultStatus.Interrupted,
                        Attempts = [],
                    }
                );
            }
        }

        var exitCode = failure is null && failedAny ? 1 : ExitCodeOf(failure);
        var status = failure is null && failedAny ? RunStatus.Failed : StatusOf(failure);
        foreach (var cause in cleanup.Concat(serviceFailures))
        {
            var code = ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(cause).Category);
            if (code > exitCode)
            {
                exitCode = code;
            }

            if (status == RunStatus.Passed)
            {
                status = RunStatus.Failed;
            }
        }

        // The interrupt wins over a failure of a test, as upstream's exit code fold does; a run error keeps its own code.
        if (Interrupted() && failure is null)
        {
            exitCode = 130;
            status = RunStatus.Interrupted;
        }

        var document = BuildReport.Build(
            new BuildReportOptions
            {
                RunId = Guid.CreateVersion7().ToString(),
                ProjectRoot = config.ProjectRoot,
                StartedAt = startedAt,
                Status =
                    status == RunStatus.Passed ? E2E.ReportRunStatus.Passed
                    : status == RunStatus.Interrupted ? E2E.ReportRunStatus.Interrupted
                    : status == RunStatus.Blocked ? E2E.ReportRunStatus.Blocked
                    : E2E.ReportRunStatus.Failed,
                ExitCode = exitCode,
                Results = results,
                RunErrors = errors,
                Redact = Redactor.For(config.AllSecrets).Redact,
                Ci = await CiDetection.DetectAsync(Environment.GetEnvironmentVariable).ConfigureAwait(false),
            }
        );
        var wire = ReportWire.Document(document, "results");
        return new RunOutcome(exitCode, status, ReportSerializer.Read(wire)) { Document = wire };
    }

    /// <summary>
    /// The fixture one in-memory test runs in (.NET-only: upstream's worker builds the test's fixtures from the resolved config; in the port a
    /// session is started by <see cref="E2EFixture"/>, whose settings this takes from the run's options).
    /// </summary>
    private sealed class InMemoryFixture(
        E2EConfig config,
        RunOptions options,
        string file,
        PreparedEngines prepared,
        HostReservations reservations,
        InMemoryTest registered
    ) : E2EFixture
    {
        /// <summary>The shared session of the serial group attempt this fixture runs a member on (upstream's <c>AttemptContext</c> of kind <c>serial</c>).</summary>
        public SharedSerialSession? SharedSession { get; init; }

        /// <summary>The member's id in the report, which its artifact ids are minted from.</summary>
        public string? MemberId { get; init; }

        /// <summary>The video the group attempt planned for the session this fixture launches as the group's.</summary>
        public VideoRecording? PlannedVideo { get; init; }

        /// <summary>The report segments of the group attempt's directory, which the session the group launches writes to.</summary>
        public IReadOnlyList<string>? GroupSegments { get; init; }

        /// <summary>Whether this fixture serves a serial group (its launching session or a member): the group keeps no trace page of its members' own.</summary>
        public bool InGroup { get; init; }

        /// <summary>Whether the group attempt takes a trace (upstream's <c>recordings.trace</c> of the session plan): the session that launches the group then takes the screens.</summary>
        public bool Traced { get; init; }

        /// <summary>Whether this fixture starts the session that launches a serial group.</summary>
        public bool Launcher { get; init; }

        internal override bool LaunchesSerialGroup => Launcher;

        internal override bool CutsOnTargetFailure => false;

        /// <summary>The test's place among the registered ones (upstream's <c>declarationIndex</c>).</summary>
        public int DeclarationIndex { get; init; }

        /// <summary>Which run of the test this is under repeat-each, 0 for the first (upstream's <c>pair.repeat</c>).</summary>
        public int Repeat { get; init; }

        /// <summary>Whether the test shares its unnamed screenshot title (upstream's <c>screenshotTitleShared</c> of the pair's test).</summary>
        public bool TitleShared { get; init; }

        internal override bool ScreenshotTitleShared => TitleShared;

        internal override IReadOnlyList<string>? ScreenshotTitlePath => TitlePathOfRegistered();

        // A registered test's file is the run's virtual one, not the C# file its body is written in.
        internal override Func<string?, string?>? SnapshotTestFileOf => _ => file;

        private string[] TitlePathOfRegistered() =>
            [
                .. registered.Scopes.Select(scope => scope.Title ?? "").Where(title => title.Length > 0),
                registered.Title,
            ];

        /// <summary>The run's trace pages, for a test's own attempts.</summary>
        public EarlyTraces? Traces { get; init; }

        internal override EarlyTraces? EarlyTraces => Traces;

        /// <summary>The member's serial group (upstream's <c>serialId</c>); null for a test outside one.</summary>
        public string? SerialId { get; init; }

        // Upstream emits no test events for the session that launches a serial group, or for a suite hook's short attempt.
        internal override bool EmitsRunEvents => RunsTestAttempt;

        // The run emits an ordinary test's start and finish once per result, upstream's contract, so a retry is not another result.
        internal override bool EmitsTestLifecycle => InGroup;

        internal override E2E.Reports.TestIdentity? EventIdentity
        {
            get
            {
                var titlePath = TitlePathOfRegistered();
                return new E2E.Reports.TestIdentity(titlePath, Ids.TestId(file, titlePath), file, DeclarationIndex);
            }
        }

        internal override string? EventSerialId => SerialId;

        /// <summary>A serial group's launching session and a suite hook's short attempt run no test, so <c>failOnAppError</c> is not checked for them.</summary>
        internal override bool RunsTestAttempt => !LaunchesSerialGroup && !ReferenceEquals(registered, SuiteHooks);

        internal override bool? FailOnAppErrorOption(System.Reflection.MethodBase? testMethod) =>
            InMemoryRegistration.FailOnAppErrorOptionOf(registered);

        internal override SharedSerialSession? Shared => SharedSession;

        internal override string? SerialMemberId => MemberId;

        internal override VideoRecording? GivenVideo => PlannedVideo;

        internal override IReadOnlyList<string>? ArtifactDirSegments => GroupSegments;

        protected override ResolvedRecording Trace =>
            // The plan already holds the attempt's decision (`PairRecordings` of the group's attempt): the launching session takes the screens whenever it says traced, on any attempt.
            Launcher ? new ResolvedRecording(Traced ? RecordingMode.On : RecordingMode.Off, RecordingSource.Test)
            : InGroup ? base.Trace
            : registered.Trace is { } mode ? new ResolvedRecording(mode, RecordingSource.Test)
            : base.Trace;

        protected override E2EConfig Config => config;

        protected override IArtifactStore? ArtifactStore => options.ArtifactStore ?? base.ArtifactStore;

        // The test's own options win over the config's, as upstream's per-test options do.
        protected override TimeSpan TestTimeout => registered.Timeout ?? config.Timeout;

        protected override ResolvedRecording Video =>
            InGroup ? new ResolvedRecording(RecordingMode.Off, RecordingSource.Test)
            : registered.Video is { } mode ? new ResolvedRecording(mode, RecordingSource.Test)
            : base.Video;

        /// <summary>
        /// Starts the session a serial group attempt launches its engine session on (upstream's <c>launchSession</c> of <c>runSerialAttempt</c>, which has no
        /// attempt of its own around it): the session stays open for the members and the group's suite hooks, and its engine session is lent to the group.
        /// </summary>
        public async Task<E2ESession> OpenGroupSessionAsync(
            string title,
            int attempt,
            CancellationToken cancellationToken
        )
        {
            await StartSessionAsync(title, attempt, null, () => false, cancellationToken, repeat: Repeat)
                .ConfigureAwait(false);
            var session = TakeSession()!;
            // The group's own timeouts bound what runs in it: the members' tests and the hooks.
            _ = session.SetAttemptTimeout(Timeout.InfiniteTimeSpan);
            return session;
        }

        /// <summary>The suite hooks of a serial group run on the session that launched it.</summary>
        public ISuiteAttemptSession SuiteSessionOf(BuiltInTarget workerTarget, E2ESession session) =>
            new InMemorySuiteSession(session, AttemptBuiltIns(workerTarget, "a suite hook", session));

        internal override PreparedEngines Prepared => prepared;

        internal override HostReservations Reservations => reservations;

        // The sessions of a test registered in memory are the ones it says; the run schedules their setup tests itself.
        internal override (string? Restore, IReadOnlyList<string>? Saves, IReadOnlyList<string> Consumed) SessionNames(
            System.Reflection.MethodBase? testMethod
        ) => (registered.Session, registered.Saves, ConsumedBy(registered));

        internal override bool SetupsRunAheadOfTests => false;

        internal override bool OwnsWebWorker => false;

        protected override IReadOnlyDictionary<string, string?> RunEnvironment =>
            options.Env ?? PreparedEngines.ProcessEnvironment();

        internal override IReadOnlyDictionary<string, string?>? ServiceEnvironment => options.ServiceEnv;

        internal override string? TestFile => file;

        internal override SourceLocation? TestSourceOf(System.Reflection.MethodBase? testMethod) => registered.Source;

        // A run given an environment resolves CI against it, not against the process's, as its other settings do.
        internal override bool? Ci =>
            options.Env is { } env ? E2EConfig.IsCi(name => env.GetValueOrDefault(name)) : null;

        // Never asked for a config target that declares no engine: CreateEngineDefinition serves that one.
        protected override IEngine? CreateEngine() => TargetRuntime?.Engine ?? options.Engine ?? base.CreateEngine();

        protected override EngineHandle? CreateEngineHandle() => TargetRuntime?.Handle ?? options.EngineHandle;

        protected override IEngineDefinition? CreateEngineDefinition() =>
            TargetRuntime?.Definition
            ?? options.EngineDefinition
            ?? (
                Config.Target is { Engine: null, EngineHandle: null }
                && TargetRuntime is null or { Engine: null, Handle: null, Definition: null }
                && options is { Engine: null, EngineHandle: null }
                    ? Prepared.PlatformEngine(Config.Target)
                    : null
            );

        private InMemoryTargetEngine? TargetRuntime
        {
            get
            {
                var target = Config.Targets[0];
                if (options.TargetEngines is { } map && map.TryGetValue(target.Name, out var found))
                {
                    return found;
                }

                return null;
            }
        }

        internal override SessionTargetRuntime? ResolveSessionTarget(string name)
        {
            var targets = options.AllTargets ?? config.Targets;
            var target = targets.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, name, StringComparison.Ordinal)
            );
            if (target is null)
            {
                return null;
            }

            InMemoryTargetEngine? runtime = null;
            if (options.TargetEngines is { } map && map.TryGetValue(name, out var mapped))
            {
                runtime = mapped;
            }
            else if (options.TargetEngines is null)
            {
                runtime = new InMemoryTargetEngine(
                    options.Engine,
                    options.EngineHandle,
                    options.EngineFixtures,
                    options.EngineDefinition is null ? null : EngineDefinitions.Of(options.EngineDefinition)
                );
            }

            if (runtime?.Engine is not null || runtime?.Handle is not null || runtime?.Definition is not null)
            {
                return SessionTargetRuntime.Resolve(
                    target,
                    runtime.Engine,
                    runtime.Handle,
                    runtime.Definition,
                    config.ProjectRoot,
                    ServicesForTarget(config, target, ServiceEnvironment)
                );
            }

            var declaredEngine = target.Engine
                ?? (target.EngineHandle is null ? Prepared.PlatformEngine(target) : null);
            var definition = declaredEngine is null ? null : EngineDefinitions.Of(declaredEngine);
            var handle = definition is null ? target.EngineHandle : null;
            return SessionTargetRuntime.Resolve(
                target,
                null,
                handle,
                definition,
                config.ProjectRoot,
                ServicesForTarget(config, target, ServiceEnvironment)
            );
        }

        protected override string? ResultsDirectory => OutputLayout.Of(Config.ResolveOutput(options.Output)).Results;

        // The fixture's own settings read the run's environment, not the process's, when the run is given one.
        private string? FromEnv(string name) =>
            options.Env is { } env ? env.GetValueOrDefault(name) : Environment.GetEnvironmentVariable(name);

        private bool EnvOn(string name) =>
            FromEnv(name)?.Trim() is { } value
            && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

        protected override string? RunAgent => FromEnv("E2E_AGENT")?.Trim() is { Length: > 0 } name ? name : null;

        protected override bool Debug => EnvOn("E2E_DEBUG");

        protected override bool AiTrace => EnvOn("E2E_AI_TRACE");

        protected override bool UpdateSnapshots => FromEnv("E2E_UPDATE_SNAPSHOTS")?.Trim() == "1";

        protected override TimeSpan JudgmentTimeout => Default.JudgmentTimeout;

        protected override int MaxObservationBytes => Default.MaxObservationBytes;

        protected override int MaxInputTokens => Default.MaxInputTokens;

        protected override int MaxContextBytes => Default.MaxContextBytes;

        protected override IReadOnlyDictionary<string, System.Text.Json.JsonElement>? ProviderOptions =>
            Default.ProviderOptions;

        protected override int MaxModelCalls => Default.MaxModelCalls ?? E2EDefaults.MaxModelCalls;

        protected override int MaxSteps => Default.MaxSteps ?? E2EDefaults.MaxSteps;

        private AgentOptions Default => options.Agents?.GetValueOrDefault("default") ?? Config.Agent.CreateOptions();

        protected override IAgentModel? CreateModel() => Default.Model;

        protected override IAgentModel? CreateJudge() => Default.Judge;

        protected override IStepExecutor? AgentExecutor => Default.Executor;

        protected override string? AgentSystem => Default.System;

        protected override IReadOnlyDictionary<string, AgentTool>? AgentTools => Default.Tools;

        protected override IReadOnlyDictionary<string, AgentToolFactory>? AgentToolFactories => Default.ToolFactories;

        protected override string? AgentContext => Default.Context;

        protected override IReadOnlyDictionary<string, AgentOptions> CreateAgents()
        {
            var agents = Config
                .Agents.Where(pair => !string.Equals(pair.Key, "default", StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key, pair => pair.Value.CreateOptions(), StringComparer.Ordinal);
            foreach (var pair in options.Agents ?? new Dictionary<string, AgentOptions>())
            {
                if (!string.Equals(pair.Key, "default", StringComparison.Ordinal))
                {
                    agents[pair.Key] = pair.Value;
                }
            }

            return agents;
        }

        /// <summary>The built-in fixtures of the attempt the session just started is: the engine's, read now, and the ones the target alone decides.</summary>
        private BuiltInReader AttemptBuiltIns(BuiltInTarget workerTarget, string reader, E2ESession? session = null)
        {
            var engine = TargetRuntime?.Fixtures?.Read(session?.Context.Context)
                ?? options.EngineFixtures?.Read(session?.Context.Context)
                ?? new Dictionary<string, object?>();
            var attemptless = BuiltInFixtures.Of(workerTarget, new Dictionary<string, object?>());
            return name =>
                engine.TryGetValue(name, out var value) ? value
                : session is not null && name == "app" ? session.App
                : session is not null && name == "screen" ? session.Screen
                : session is not null && name == "context" ? session.Context.Context
                : session is not null && name == "launch" ? (Func<TestLaunchOptions, Task<Context>>)session.LaunchAsync
                : session is not null && name == "request" ? session.Request
                : attemptless.NeedsAttempt(name)
                    ? throw new ConfigurationException(
                        "UNSUPPORTED_CAPABILITY",
                        $"\"{name}\" is not available to {reader}"
                    )
                : attemptless.Attemptless(name);
        }

        /// <summary>
        /// Opens the short attempt suite hooks run in on an engine whose state outlives an attempt (upstream's <c>open</c> of <c>SuiteAttempt</c>, <c>run/suite-attempt.ts</c>):
        /// a session of its own, which no test owns, closed when the pass of hooks ends.
        /// </summary>
        public async Task<ISuiteAttemptSession> OpenSuiteAttemptAsync(
            BuiltInTarget workerTarget,
            CancellationToken cancellationToken
        )
        {
            await StartSessionAsync(SuiteHooksTitle, 1, null, () => false, cancellationToken, repeat: Repeat)
                .ConfigureAwait(false);
            var session = TakeSession()!;
            // The hook's own timeout bounds what runs in it, the short attempt's included, and moves with test.setTimeout.
            _ = session.SetAttemptTimeout(Timeout.InfiniteTimeSpan);
            return new InMemorySuiteSession(session, AttemptBuiltIns(workerTarget, "a suite hook", session));
        }

        /// <summary>Runs the test as attempt <paramref name="attempt"/> and closes its session. What the body throws is the test's error; the session's close failures are the cleanup's.</summary>
        public async Task<(
            Report? Report,
            Report1Document? Document,
            JsonObject? Node,
            ResolvedConfig? Resolved,
            Exception? Error,
            IReadOnlyList<Exception> Cleanup
        )> RunAsync(
            InMemoryTest test,
            int attempt,
            AttemptHooks registered,
            WorkerFixturePool workers,
            BuiltInTarget workerTarget,
            CancellationToken cancellationToken
        )
        {
            E2ESession? current = null;
            TestAttemptFixtures attemptFixtures;
            try
            {
                // A worker fixture is set up inside the first test that names it, and is no part of the test: what it launches is no test's to close.
                if (
                    test.WorkerFixtures.FirstOrDefault(fixture => fixture.Scope != FixtureScope.Worker) is { } notWorker
                )
                {
                    throw new ConfigurationException(
                        "TEST_SETUP_FAILED",
                        $"fixture \"{notWorker.Name}\" is listed as a worker fixture but declares scope {notWorker.Scope ?? "none"}"
                    );
                }

                IReadOnlyList<FixtureDefinition> chain = [.. test.Fixtures, .. test.WorkerFixtures];
                var named = new RegisteredTest
                {
                    Kind = "test",
                    Title = test.Title,
                    TitlePath = [test.Title],
                    Fn = fixtures =>
                        test.FixtureBody is { } withFixtures ? withFixtures(current!, fixtures) : test.Body(current!),
                    Names = [.. test.Names, .. test.WorkerFixtures.Select(fixture => fixture.Name)],
                    Fixtures = chain,
                };
                // A hook runs with the fixtures of the test it runs for (.NET-only: a scope's hook is shared by its tests, and a closure has no `test.extend()` of its own).
                TestHook WithFixtures(TestHook hook) =>
                    new()
                    {
                        Kind = hook.Kind,
                        Fn = hook.Fn,
                        Names = hook.Names,
                        Source = hook.Source,
                        Group = hook.Group,
                        DeclarationIndex = hook.DeclarationIndex,
                        Fixtures = chain,
                    };

                // Before the session launches: a fixture rule the test breaks fails the attempt with nothing set up (upstream's planAttemptFixtures).
                var plan = FixturePool.PlanAttemptFixtures(
                    workerTarget,
                    named,
                    new AttemptHooks(
                        [.. registered.BeforeEach.Select(WithFixtures)],
                        [.. registered.AfterEach.Select(WithFixtures)]
                    )
                );
                await StartSessionAsync(test.Title, attempt, null, () => false, cancellationToken, repeat: Repeat)
                    .ConfigureAwait(false);
                current = TakeSession();
                // An expected-failure mark the in-memory test sets is settled with the verdict, as an adapter sets its framework's mark.
                current!.ExpectedFailure = ExpectedFailureMarks.ExpectedFailureOption(
                    InMemoryRegistration.ExpectedFailureOptionOf(test)
                );
                // The attempt's signal, which its timeout aborts too: setup stops there (upstream's `attemptAbort.signal`).
                attemptFixtures = plan.Open(
                    AttemptBuiltIns(workerTarget, "this test's fixtures", current),
                    workers,
                    current!.TimeoutSignal
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A session that cannot start is the test's failure, with the exit code of its class, not an exception out of the run.
                return (null, null, null, null, ex, []);
            }

            var session = current!;
            Exception? error = null;
            // The phase a failure of the main work landed in (upstream's `phase`): fixture setup counts as `beforeEach`.
            var phaseEntered = "beforeEach";
            IReadOnlyList<Exception> cleanup;
            try
            {
                try
                {
                    // A test that fails on the app's uncaught errors needs a session that reports them; the refusal is the attempt's failure.
                    session.RequireFailOnAppError();
                    // The fixtures the test names are set up, then its beforeEach hooks and body run, under the test's own timeout.
                    using var leave = attemptFixtures.Enter() is var restore ? new Leaving(restore) : null;
                    Task MainWork() =>
                        attemptFixtures.RunAsync(
                            (phase, owner) =>
                            {
                                phaseEntered = phase;
                                // The code that starts steps from now on, as `StepRecorder.owner` names it.
                                session.Phase = phase == "beforeEach" ? StepPhase.BeforeEach : null;
                                session.Scope.Steps.Owner = owner;
                            },
                            session.TimeoutSignal
                        );
                    await CutBodyAsync(
                            session.BodyPolls is { } bodyPolls
                                ? PollScopes.RunInPollScope(bodyPolls, MainWork)
                                : MainWork(),
                            session,
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                    await session.SettleAttemptAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // Whatever the body throws fails the test, as upstream's runner reads any error a test throws.
                    error = ex;
                    session.FailurePhase = phaseEntered;
                    // Upstream's abandonNotAwaited: what the body left running is noted beside its error, before anything waits and lets it end.
                    await session.NoteNotAwaitedAsync(ex).ConfigureAwait(false);

                    await session.CaptureFailureEvidenceAsync(ex).ConfigureAwait(false);
                }

                try
                {
                    await session.QuiesceGuestsAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    error ??= ex;
                }

                // A step the body's timeout cut, or one failing as the deadline arrives, ends a moment after the timeout fires (.NET-only): wait for it before
                // the teardown's budget replaces the test's, which the step's verdict reads (`AttemptTimeout.TimeOutIfDue`), so the timeout stays its verdict.
                if (session.TimeoutSignal.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    await session
                        .Scope.Steps.WaitForRunningAsync(TimeSpan.FromSeconds(5), named: false)
                        .ConfigureAwait(false);
                }

                // An error the app threw during the body fails the test only once teardown is over, since one thrown there counts too and a teardown
                // failure comes first. The screen it threw on is the one to look at, so the evidence is taken now, before a teardown navigates away.
                if (error is null && !cancellationToken.IsCancellationRequested && FailsOnAppError(null))
                {
                    if (session.UncaughtAppErrorFailure() is { } appErrors)
                    {
                        session.NoteAppErrorAtBody();
                        await session.CaptureFailureEvidenceAsync(appErrors).ConfigureAwait(false);
                    }
                }

                // The body's phase is over: what it left running reads an ended budget from here, in this attempt's teardown too.
                _ = session.BodyPolls?.Close();

                // Upstream's enter('afterEach'): the hooks run under a budget of their own, so a body its timeout cut short can still drive the session.
                session.EnterTeardownBudget(cancellationToken);
                session.Phase = StepPhase.AfterEach;
                foreach (var step in attemptFixtures.Cleanup())
                {
                    try
                    {
                        // Each hook and teardown gets the cleanup timeout, and its steps a signal of their own: a hook that never returns must not hold the run, and
                        // a hook that overruns has its own operations cancelled, not the next hook's (upstream's `runHook` with an `AttemptTimeout`).
                        using var hookBudget = session.EnterHookBudget(cancellationToken, out var timedOut);
                        try
                        {
                            await RealmManager.RunHookAsync(step.Label, step.Run, timedOut).ConfigureAwait(false);
                        }
                        catch (Exception ex)
                            when (ex is not TestException { Code: "TEST_TIMEOUT" }
                                && string.Equals(
                                    ErrorSerializer.Classify(ex).Code,
                                    ErrorSerializer.Cancelled,
                                    StringComparison.Ordinal
                                )
                                && !cancellationToken.IsCancellationRequested
                                && hookBudget.TimeOutIfDue()
                            )
                        {
                            // A call the hook's deadline cut ended before the hook's own timer fired: it lost to the deadline, whichever timer came first.
                            throw new TestException("TEST_TIMEOUT", $"{step.Label} timed out");
                        }
                        finally
                        {
                            // The steps its timeout cut end a moment later (.NET-only, as the body's): recorded as cut, not as not awaited.
                            if (timedOut.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                            {
                                await session
                                    .Scope.Steps.WaitForRunningAsync(TimeSpan.FromSeconds(5), named: false)
                                    .ConfigureAwait(false);
                            }
                        }
                    }
                    catch (Exception ex)
                        when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                    {
                        // A caller cancel surfaces as cancellation, not as the hook's timeout.
                        cancellationToken.ThrowIfCancellationRequested();

                        // A failing hook or teardown fails the test unless the body already did, in its phase.
                        if (error is null)
                        {
                            error = ex;
                            session.FailurePhase = "afterEach";
                        }
                    }
                }

                // A failure the engine held from a path no step awaited, during the hooks, is the test's too (upstream's second settleAttempt, before the verdict).
                try
                {
                    await session.SettleAttemptAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    error ??= ex;
                }

                // A step the test's own timeout cut ends a moment after the timeout fires (.NET-only, as `StepRecorder.WaitForRunningAsync` says): it is recorded as cut, not as not awaited.
                if (session.TimeoutSignal.IsCancellationRequested)
                {
                    await session
                        .Scope.Steps.WaitForRunningAsync(TimeSpan.FromSeconds(5), named: false)
                        .ConfigureAwait(false);
                }

                // Soft failures fail the attempt once the body and hooks settled, before an app error can take the verdict from the failed assertion.
                // As upstream's `execute.ts`: they outrank a skip, and stand beside any other failure as a secondary error.
                if (session.CloseSoftFailures() is { } softFailure)
                {
                    if (error is null)
                    {
                        error = softFailure;
                    }
                    else if (error is SkipException || session.IsSkipOfTest(error))
                    {
                        error = softFailure;
                        session.FailurePhase = "body";
                    }
                    else
                    {
                        session.RecordSecondaryError(softFailure);
                    }
                }

                // Read once every hook and teardown settled, so an error the app threw during an `afterEach` counts too. The failure that came first, a
                // skip, or an interrupt stays the verdict. The clients the test launched and left open close first, so an error one reports while it
                // closes counts as it would have had the test disposed of it.
                // A step the beforeEach hooks, the fixtures, or the body left running fails the test at its call, named by the code that started it, and is cancelled when the session closes.
                // It is read first, so the app error cannot take the verdict from the line that started it.
                if (session.Scope.Steps.AbandonRunning() is { } notAwaited && error is null)
                {
                    error = notAwaited;
                    session.FailurePhase = "afterEach";
                }

                if (error is null && !cancellationToken.IsCancellationRequested && FailsOnAppError(null))
                {
                    await session.CloseGuestsAsync().ConfigureAwait(false);
                    if (session.UncaughtAppErrorFailure() is { } appErrors)
                    {
                        await session.CaptureFailureEvidenceAsync(appErrors).ConfigureAwait(false);
                        error = appErrors;
                        session.FailurePhase = session.AppErrorAtBody ? "body" : "afterEach";
                    }
                }

                // A setup test that passed saves the sessions it staged, after its hooks and its soft failures (upstream's `finishSetup`); a failed one saves nothing.
                if (test.Saves is not null)
                {
                    error ??= session.CloseSoftFailures();
                }

                if (test.Saves is not null && error is null)
                {
                    try
                    {
                        await session.FinishSetupAsync(true, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                        when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                    {
                        error = ex;
                    }
                }

                session.Complete(error, cancellationToken);
            }
            finally
            {
                cleanup = await session.CloseAsync().ConfigureAwait(false);
            }

            return (
                session.Report(),
                session.AttemptDocument(),
                session.AttemptNode(),
                session.ResolvedConfig(),
                session.SettledError,
                cleanup
            );
        }
    }

    /// <summary>
    /// Runs the body (or a <c>beforeEach</c> hook) against the test's own timeout (upstream's <c>cutBody</c> race, <c>run/execute.ts</c>): work still running when it fires
    /// is given up on and fails with <c>TEST_TIMEOUT</c>, though what it awaits is not the test's own session.
    /// </summary>
    private static Task CutBodyAsync(Task running, E2ESession session, CancellationToken cancellationToken) =>
        CutAsync(running, session.TimeoutSignal, session.TestTimeoutError, cancellationToken, session);

    /// <summary>A task that never ends: what a cut waits on when no session can stray.</summary>
    private static readonly Task NeverTask = new TaskCompletionSource().Task;

    /// <summary>Awaits <paramref name="running"/> until it ends or <paramref name="cut"/> fires: then it is given up on, and a cancelled caller surfaces as cancellation, anything else as <paramref name="cutBy"/>.</summary>
    private static async Task CutAsync(
        Task running,
        CancellationToken cut,
        Func<Exception> cutBy,
        CancellationToken caller,
        E2ESession? session = null
    )
    {
        var gone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = cut.Register(() => gone.TrySetResult()).ConfigureAwait(false);
        if (await Task.WhenAny(running, gone.Task, session?.StrayLanded ?? NeverTask).ConfigureAwait(false) == running)
        {
            await running.ConfigureAwait(false);
            return;
        }

        // A task nobody observed faulted while the body ran: the body is cut with its rejection (upstream's `strayFailure` calling `attemptAbort.abort()`, then `cutBody`).
        if (!gone.Task.IsCompleted && session?.TakeStray() is { } stray)
        {
            _ = running.ContinueWith(static task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            await session.Budget.AbortAsync().ConfigureAwait(false);
            caller.ThrowIfCancellationRequested();
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(stray).Throw();
        }

        // What the work does after it was cut is nobody's to observe.
        _ = running.ContinueWith(static task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
        caller.ThrowIfCancellationRequested();
        throw cutBy();
    }

    /// <summary>The sessions a test restores or starts contexts from (upstream's <c>consumedSessions</c>).</summary>
    private static IReadOnlyList<string> ConsumedBy(InMemoryTest test) =>
        [
            .. (test.Session is { } restored ? [restored] : (IEnumerable<string>)[])
                .Concat(test.Sessions)
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>
    /// The order the tests run in: the setup tests that save a session a test lists, or a setup test that runs lists, each after the setup tests that save the sessions
    /// it restores, then the other tests, each in declaration order. A setup test whose sessions nothing lists does not run.
    /// </summary>
    private static IReadOnlyList<int> ScheduleSetups(IReadOnlyList<InMemoryTest> tests)
    {
        var needed = tests.Where(test => test.Saves is null).SelectMany(ConsumedBy).ToHashSet(StringComparer.Ordinal);
        var chosen = new HashSet<int>();
        for (var grew = true; grew; )
        {
            grew = false;
            for (var index = 0; index < tests.Count; index++)
            {
                if (tests[index].Saves is { } saves && !chosen.Contains(index) && saves.Any(needed.Contains))
                {
                    chosen.Add(index);
                    grew |= ConsumedBy(tests[index]).Aggregate(false, (added, name) => needed.Add(name) | added);
                    grew = true;
                }
            }
        }

        // A producer runs before the setup tests that restore what it saves; a cycle keeps declaration order.
        var order = new List<int>();
        var pending = chosen.Order().ToList();
        while (pending.Count > 0)
        {
            var next = pending.FirstOrDefault(
                index =>
                    ConsumedBy(tests[index])
                        .All(name =>
                            !pending.Any(other => other != index && tests[other].Saves?.Contains(name) == true)
                        ),
                pending[0]
            );
            order.Add(next);
            pending.Remove(next);
        }

        return [.. order, .. Enumerable.Range(0, tests.Count).Where(index => tests[index].Saves is null)];
    }

    private static int AgentCodeExit(string code) =>
        ErrorSerializer.ExitCodeForCategory(AgentError.CategoryByCode.GetValueOrDefault(code, "test"));

    /// <summary>What a reporter's <c>ReportFilesAsync</c> has left once the run is forced to stop (upstream's <c>FORCED_REPORT_FILES_MS</c>).</summary>
    private static readonly TimeSpan ForcedReportFiles = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Writes the files every reporter's <see cref="Reporter.ReportFilesAsync"/> renders, atomically and each within <paramref name="timeout"/>, and answers
    /// the rows naming the ones with a label (the file part of upstream's <c>finishReporters</c>, <c>run/reporter-host.ts</c>). A forced stop leaves each
    /// reporter a few seconds more. A reporter that throws or runs out of time, and a file that cannot be written, is one line on stderr; it can never change
    /// the run's outcome.
    /// </summary>
    internal static async Task<IReadOnlyList<ReporterSummaryRow>> WriteReportFilesAsync(
        IReadOnlyList<Reporter> reporters,
        FinishedRun finished,
        TimeSpan timeout,
        CancellationToken force,
        RunnerOutput? output = null
    )
    {
        var budget = Time.BudgetText((long)timeout.TotalMilliseconds);
        const string forced = "abandoned: the run was forced to stop";
        var outcomes = await Task.WhenAll(
                reporters.Select(
                    async Task<IReadOnlyList<ReporterSummaryRow>> (reporter) =>
                    {
                        using var context = output is null
                            ? null
                            : HostRun.InContext(output, HostRun.InteractiveOf(reporter), OutputPassing.Finishing);
                        using var abandon = new CancellationTokenSource(timeout);
                        await using var onForce = force
                            .Register(() => abandon.CancelAfter(ForcedReportFiles))
                            .ConfigureAwait(false);
                        IReadOnlyList<ReportFileRequest> files;
                        try
                        {
                            var running = Task.Run(
                                () => reporter.ReportFilesAsync(finished, abandon.Token),
                                CancellationToken.None
                            );
                            var gone = new TaskCompletionSource();
                            using var registration = abandon.Token.Register(() => gone.TrySetResult());
                            if (await Task.WhenAny(running, gone.Task).ConfigureAwait(false) != running)
                            {
                                _ = running.ContinueWith(
                                    static task => _ = task.Exception,
                                    TaskContinuationOptions.OnlyOnFaulted
                                );
                                AbandonedWork.LeaveWorkBehind();
                                Warn(
                                    output,
                                    reporter,
                                    force.IsCancellationRequested ? forced : $"did not finish within {budget}"
                                );
                                return [];
                            }

                            files = await running.ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (abandon.IsCancellationRequested)
                        {
                            AbandonedWork.LeaveWorkBehind();
                            Warn(
                                output,
                                reporter,
                                force.IsCancellationRequested ? forced : $"did not finish within {budget}"
                            );
                            return [];
                        }
                        catch (Exception ex)
                        {
                            Warn(output, reporter, $"failed: {ex.Message}");
                            return [];
                        }

                        // Every entry is checked before any is written, as upstream's `files.every(isReportFile)`.
                        if (
                            files is null
                            || files.Any(file => string.IsNullOrEmpty(file?.Path) || file.Content is null)
                        )
                        {
                            Warn(output, reporter, "returned something other than report files; wrote none");
                            return [];
                        }

                        List<ReporterSummaryRow> rows = [];
                        foreach (var file in files)
                        {
                            try
                            {
                                var target = Path.GetFullPath(file.Path, finished.ProjectRoot);
                                if (
                                    !string.IsNullOrEmpty(finished.ReportPath)
                                    && target == Path.GetFullPath(finished.ReportPath)
                                )
                                {
                                    Warn(output, reporter, $"cannot write {file.Path}: it is the run's report");
                                    continue;
                                }

                                await WriteReport
                                    .WriteTextReportAsync(target, file.Content, CancellationToken.None)
                                    .ConfigureAwait(false);
                                if (!string.IsNullOrEmpty(file.Label))
                                {
                                    var relative = Path.GetRelativePath(finished.ProjectRoot, target);
                                    var shown = relative.Length == 0 ? target : relative;
                                    rows.Add(
                                        new ReporterSummaryRow(
                                            file.Label,
                                            file.Note is { Length: > 0 } ? $"{shown} {file.Note}" : shown
                                        )
                                    );
                                }
                            }
                            catch (Exception ex) when (ex is not OperationCanceledException)
                            {
                                Warn(output, reporter, $"could not write {file.Path}: {ex.Message}");
                            }
                        }

                        return rows;
                    }
                )
            )
            .ConfigureAwait(false);
        return [.. outcomes.SelectMany(rows => rows)];
    }

    /// <summary>How long a reporter's <c>OnRunFinishedAsync</c> may take before the run stops waiting for it (upstream's <c>REPORTER_TIMEOUT_MS</c>).</summary>
    public static readonly TimeSpan ReporterTimeout = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Awaits every reporter's <c>OnRunFinishedAsync</c> at once, each within <paramref name="timeout"/> and until <paramref name="force"/> (a forced
    /// stop of the run), and collects the rows they return. A reporter that throws, runs out of time, or returns a row without a label and text is one
    /// line on stderr; it can never change the run's outcome. Giving up on a reporter that is still running sets <see cref="AbandonedWork.LeftWorkBehind"/>.
    /// </summary>
    internal static async Task<IReadOnlyList<ReporterSummaryRow>> RunReportersAsync(
        IReadOnlyList<Reporter> reporters,
        FinishedRun finished,
        TimeSpan timeout,
        CancellationToken force,
        RunnerOutput? output = null
    )
    {
        var budget = Time.BudgetText((long)timeout.TotalMilliseconds);
        const string forced = "abandoned: the run was forced to stop";
        var outcomes = await Task.WhenAll(
                reporters.Select(
                    async Task<IReadOnlyList<ReporterSummaryRow>> (reporter) =>
                    {
                        if (force.IsCancellationRequested)
                        {
                            Warn(output, reporter, forced);
                            return [];
                        }

                        using var context = output is null
                            ? null
                            : HostRun.InContext(output, HostRun.InteractiveOf(reporter), OutputPassing.Finishing);
                        using var abandon = CancellationTokenSource.CreateLinkedTokenSource(force);
                        abandon.CancelAfter(timeout);
                        try
                        {
                            // On the thread pool, so a reporter that blocks before it returns a task cannot hold the budget off (a JavaScript promise cannot block its own timer).
                            var running = Task.Run(
                                () => reporter.OnRunFinishedAsync(finished, abandon.Token),
                                CancellationToken.None
                            );

                            // The reporter may ignore its token; the run stops waiting for it all the same.
                            var gone = new TaskCompletionSource();
                            using var registration = abandon.Token.Register(() => gone.TrySetResult());
                            if (await Task.WhenAny(running, gone.Task).ConfigureAwait(false) != running)
                            {
                                _ = running.ContinueWith(
                                    static task => _ = task.Exception,
                                    TaskContinuationOptions.OnlyOnFaulted
                                );
                                AbandonedWork.LeaveWorkBehind();
                                Warn(
                                    output,
                                    reporter,
                                    force.IsCancellationRequested ? forced : $"did not finish within {budget}"
                                );
                                return [];
                            }

                            var result = await running.ConfigureAwait(false);
                            if (result is null)
                            {
                                return [];
                            }

                            var rows = result.Where(row => row is { Label.Length: > 0, Text.Length: > 0 }).ToList();
                            if (rows.Count < result.Count)
                            {
                                Warn(
                                    output,
                                    reporter,
                                    $"returned {result.Count - rows.Count} row(s) without a label and text; dropped"
                                );
                            }

                            return rows;
                        }
                        catch (OperationCanceledException) when (abandon.IsCancellationRequested)
                        {
                            // A reporter that honors its token ends cancelled: that is the run giving up on it, not a failure of its own.
                            AbandonedWork.LeaveWorkBehind();
                            Warn(
                                output,
                                reporter,
                                force.IsCancellationRequested ? forced : $"did not finish within {budget}"
                            );
                            return [];
                        }
                        catch (Exception ex)
                        {
                            Warn(output, reporter, $"failed: {ex.Message}");
                            return [];
                        }
                    }
                )
            )
            .ConfigureAwait(false);
        return [.. outcomes.SelectMany(rows => rows)];
    }

    /// <summary>
    /// The reporters' last hooks, once the report is final (upstream's <c>finishReporters</c>, <c>run/reporter-host.ts</c>): every report file is
    /// written, then every <c>OnRunFinishedAsync</c> runs, then every <c>OnSummaryAsync</c> gets the rows of both, in <paramref name="reporters"/>
    /// order. The runner prints the rows first, where upstream's <c>list</c> reporter prints them, unless an interactive reporter overrides
    /// <c>OnSummaryAsync</c> and so shows them.
    /// </summary>
    internal static async Task FinishReportersAsync(
        IReadOnlyList<Reporter> reporters,
        FinishedRun finished,
        TimeSpan timeout,
        CancellationToken force,
        RunnerOutput? output = null
    )
    {
        var fileRows = await Task.WhenAll(
                reporters.Select(reporter => WriteReportFilesAsync([reporter], finished, timeout, force, output))
            )
            .ConfigureAwait(false);
        var finishedRows = await Task.WhenAll(
                reporters.Select(reporter => RunReportersAsync([reporter], finished, timeout, force, output))
            )
            .ConfigureAwait(false);
        IReadOnlyList<ReporterSummaryRow> rows =
        [
            .. fileRows.Zip(finishedRows).SelectMany(pair => pair.First.Concat(pair.Second)),
        ];

        // What the hooks left unfinished prints ahead of their rows.
        output?.Release();
        if (!reporters.Any(ShowsRowsOf))
        {
            foreach (var row in rows)
            {
                E2E.OutputCapture.Out.WriteLine($"{row.Label}  {row.Text}");
            }
        }

        await SummarizeAsync(reporters, rows, finished, timeout, force, output).ConfigureAwait(false);
        output?.Release();
    }

    // The last part of upstream's `finishReporters`: each `onSummary` is called in turn, and the task of none is waited for before the next call.
    private static async Task SummarizeAsync(
        IReadOnlyList<Reporter> reporters,
        IReadOnlyList<ReporterSummaryRow> rows,
        FinishedRun finished,
        TimeSpan timeout,
        CancellationToken force,
        RunnerOutput? output
    )
    {
        List<Task> pending = [];
        foreach (var reporter in reporters)
        {
            using var context = output is null
                ? null
                : HostRun.InContext(output, HostRun.InteractiveOf(reporter), OutputPassing.Printed);
            var abandon = new CancellationTokenSource(timeout);
            var onForce = force.Register(() => abandon.CancelAfter(ForcedReportFiles));

            // .NET-only: on the thread pool, as the other hooks, so a reporter that blocks before it returns a task cannot hold the budget off.
            var call = Task.Factory.StartNew(
                () => reporter.OnSummaryAsync(rows, finished, abandon.Token),
                CancellationToken.None,
                TaskCreationOptions.DenyChildAttach,
                TaskScheduler.Default
            );
            var returned = await Task.WhenAny(call, Task.Delay(Timeout.Infinite, abandon.Token)).ConfigureAwait(false);
            pending.Add(EndSummaryAsync(reporter, returned == call ? call.Unwrap() : call, abandon, onForce));
        }

        // .NET-only: upstream's process stays alive while a promise has work left, but a test process may exit, so the tasks are awaited, bounded.
        await Task.WhenAll(pending).ConfigureAwait(false);

        async Task EndSummaryAsync(
            Reporter reporter,
            Task running,
            CancellationTokenSource abandon,
            CancellationTokenRegistration onForce
        )
        {
            try
            {
                await running.WaitAsync(abandon.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (abandon.IsCancellationRequested)
            {
                _ = running.ContinueWith(static task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
                AbandonedWork.LeaveWorkBehind();
                Warn(
                    output,
                    reporter,
                    force.IsCancellationRequested
                        ? "abandoned: the run was forced to stop"
                        : $"did not finish within {Time.BudgetText((long)timeout.TotalMilliseconds)}"
                );
            }
            catch (Exception ex)
            {
                Warn(output, reporter, $"threw in onSummary: {ex.Message}");
            }
            finally
            {
                await onForce.DisposeAsync().ConfigureAwait(false);
                abandon.Dispose();
            }
        }
    }

    // An interactive reporter with an `onSummary` of its own shows the rows, as upstream's `list` does.
    private static bool ShowsRowsOf(Reporter reporter)
    {
        try
        {
            return reporter.Interactive
                && new Func<IReadOnlyList<ReporterSummaryRow>, FinishedRun, CancellationToken, Task>(
                    reporter.OnSummaryAsync
                )
                    .Method
                    .DeclaringType != typeof(Reporter);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void Warn(RunnerOutput? output, Reporter reporter, string detail)
    {
        // A Name that throws is the reporter's fault; it must not cost the other reporters their rows.
        string name;
        try
        {
            name = reporter.Name;
        }
        catch (Exception)
        {
            name = reporter.GetType().Name;
        }

        // The detail quotes what the reporter threw, which may hold a secret.
        var line = $"e2e: reporter \"{name}\" {detail}";
        // Both the values the process learned during the run and the configured ones of the reporter's own run.
        line = Secrecy.Redact(line);
        E2E.OutputCapture.Error.WriteLine((output ?? RunnerOutput.Process)?.Redact(line) ?? line);
    }
}
