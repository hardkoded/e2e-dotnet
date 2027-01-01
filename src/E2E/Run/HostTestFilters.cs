// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>One instance of a test class that the framework builds, as <see cref="E2EFixture.PlaceAsync"/> builds it too (.NET-only).</summary>
/// <param name="Fixture">The class to build: the closed type of a generic test class.</param>
/// <param name="Arguments">Its constructor arguments.</param>
/// <param name="Placeholders">Whether a null or default among them stands for an object planning does not pass, so what the instance answers is only an estimate.</param>
internal sealed record FixtureConstruction(Type Fixture, object?[] Arguments, bool Placeholders = false);

/// <summary>
/// A test a framework adapter found by reflection, as the host-side test filters read it. .NET-only: upstream collects tests by running the
/// test files (<c>collectModule</c>), and a .NET assembly has no source file to run.
/// </summary>
/// <param name="Key">The adapter's own name for the test; <see cref="HostTestFilters.ExcludeAsync"/> answers with it.</param>
/// <param name="Namespace">The namespace of the test class; empty for none.</param>
/// <param name="TypeName">The simple name of the test class.</param>
/// <param name="Title">The test's title.</param>
/// <param name="Tags">The categories or traits of the test, its class, and its enclosing classes.</param>
/// <param name="SkipReason">Why the test is skipped outright (<c>[Ignore]</c>, or the reason <c>fixme</c> of a test marked <c>[Fixme]</c>); null when it is not.</param>
/// <param name="Fixme">Whether the test is registered fixme with the host's <c>[Fixme]</c> (upstream's <c>test.fixme(title, fn)</c>); it runs far enough to report the cause <c>fixme</c>.</param>
/// <param name="Serial">Whether the test is a member of a serial group; a fixme test in one is a collection error.</param>
/// <param name="OnlyMarkers">The ids of the <c>[Only]</c> markers on the test and the fixtures around it, outermost first (upstream's <c>describe.only</c> and <c>test.only</c> on the test's path); <see cref="HostTestFilters.FocusedTests"/> narrows them, and the run keeps only focused tests.</param>
/// <param name="Retries">How often the test framework runs the test again after a failure, as its retry attribute says.</param>
/// <param name="Scope">The test's <c>[Platforms]</c> and <c>[Targets]</c> (upstream's <c>platforms</c> and <c>targets</c> options), or why they are refused at collection; null for none.</param>
/// <param name="FailError">Why the test's <c>fail</c> marks are refused at collection (a bad value, or a mark on, inside, or around a serial group); null when they are fine.</param>
/// <param name="Saves">The sessions the test saves when it is a setup test (<see cref="ISessionSetup"/>); null for an ordinary test (upstream's <c>kind: 'setup'</c> and <c>sessions</c>).</param>
/// <param name="Session">The saved session the test restores (<see cref="E2ESessionAttribute"/>; upstream's <c>session</c> option); null starts clean.</param>
/// <param name="Fixture">The test class, from which <see cref="E2EFixture.PlaceAsync"/> reads where the test runs.</param>
/// <param name="Method">The test method, of <paramref name="Fixture"/>.</param>
/// <param name="Constructions">Each instance of <paramref name="Fixture"/> the framework builds (NUnit <c>[TestFixture(...)]</c>, TUnit <c>[Arguments]</c> and data sources, xUnit fixtures), which may name different targets; asked only when the test is placed, and answering null when the adapter cannot list them all. Empty, or null here, when the framework passes no arguments.</param>
/// <param name="Target">The target the test's fixture runs on; null until placed, or when the run has no need to tell (one target, no <c>[Platforms]</c> or <c>[Targets]</c>).</param>
/// <param name="OffTarget">Why the test's <c>[Platforms]</c> or <c>[Targets]</c> keep it off <paramref name="Target"/>; null when it runs on it.</param>
/// <param name="Estimated">Whether <paramref name="Target"/> was read from an instance built with stand-in arguments (<see cref="FixtureConstruction.Placeholders"/>): the plan shows it, and selection takes the test for one of unknown target.</param>
/// <param name="Source">The line that declares the test (upstream's <c>source</c>); null when the framework and the symbols name none.</param>
/// <param name="Repeat">How many times the test runs, from the framework's repeat attribute (NUnit <c>[Repeat(n)]</c>, TUnit <c>[Repeat(n)]</c>); 1 when it runs once (.NET-only: upstream's <c>--repeat-each</c> through the test framework).</param>
internal sealed record DiscoveredTest(
    string Key,
    string Namespace,
    string TypeName,
    string Title,
    IReadOnlyList<string> Tags,
    string? SkipReason = null,
    bool Fixme = false,
    bool Serial = false,
    string? FailError = null,
    IReadOnlyList<string>? OnlyMarkers = null,
    TestTargetOptions? Scope = null,
    IReadOnlyList<string>? Saves = null,
    string? Session = null,
    int Retries = 0,
    SourceLocation? Source = null,
    int Repeat = 1,
    Type? Fixture = null,
    MethodInfo? Method = null,
    Func<IEnumerable<FixtureConstruction>?>? Constructions = null,
    TargetConfig? Target = null,
    SkipInfo? OffTarget = null,
    bool Estimated = false
)
{
    /// <summary>Whether the test, or a fixture around it, carries <c>[Only]</c>.</summary>
    public bool Only => OnlyMarkers is { Count: > 0 };
}

/// <summary>
/// What the filters decided for a run (.NET-only): the tests left out with their reasons, for each test to skip itself, and the report's
/// part of it, which upstream's runner builds: the skipped <see cref="Results"/> of the tests left out, what each filter decided, and the change judged.
/// </summary>
/// <param name="Excluded">The reason each test left out gives, by <see cref="DiscoveredTest.Key"/>; a test left out on some of its targets only is by <see cref="HostTestFilters.LeftOutKey"/>. Read it with <see cref="HostTestFilters.ReasonFor"/>.</param>
/// <param name="Results">One skipped result per (test, target) pair left out (upstream's skipped record of a filtered pair).</param>
/// <param name="Filters">What each filter decided (<c>run.filters</c>); empty when no filter ran.</param>
/// <param name="Changes">The change judged, or why no filter ran (<c>run.changes</c>); null when there was nothing to judge by.</param>
/// <param name="Previous">The report a <c>--last-failed</c> rerun selected from; null for any other run.</param>
/// <param name="Collected">The tests the host found, which decide what a rerun still carries; set with <paramref name="Previous"/>.</param>
/// <param name="RerunDir">The directory the rerun's attempts go in, inside each test's (<c>rerun-&lt;n&gt;</c>); set with <paramref name="Previous"/>.</param>
/// <param name="Relevance">The highest score any filter gave each test, by the test's key (<c>Type.FullName.method</c>); empty when no filter scored one.</param>
/// <param name="SinceLastRun">What <c>--since-last-run</c> measured, once it selected: the run's results then settle the record the next such run measures from; null for a run without the flag.</param>
/// <param name="Pairs">The pairs the filters left selected, which say what session each test starts from and which setup saves it, for the <c>--since-last-run</c> record (upstream's <c>selectedPairs</c>).</param>
/// <param name="CollectedIds">The id of every test the host found (upstream's <c>rerunCollection.testIds</c>), which the <c>--since-last-run</c> record keeps its tests to.</param>
/// <param name="Keys">The <see cref="DiscoveredTest.Key"/> of each test in <paramref name="Pairs"/>, by its id.</param>
/// <param name="Targets">The targets the fixtures of the tests run on, which the results name; null when the tests were not placed, and the results ran on whatever target the run's first session describes.</param>
internal sealed record HostSelection(
    IReadOnlyDictionary<string, string> Excluded,
    IReadOnlyList<ReportResult> Results,
    IReadOnlyList<ReportFilter> Filters,
    ReportChanges? Changes,
    PreviousRun? Previous = null,
    RerunCollection? Collected = null,
    string? RerunDir = null,
    IReadOnlyDictionary<string, double>? Relevance = null,
    SinceLastRun? SinceLastRun = null,
    IReadOnlyList<TestTargetPair>? Pairs = null,
    IReadOnlySet<string>? CollectedIds = null,
    IReadOnlyDictionary<string, string>? Keys = null,
    IReadOnlyList<TargetConfig>? Targets = null
);

/// <summary>
/// Wires the test filters into a framework adapter's run (upstream's host applies <c>filterSelection</c> after <c>select</c>; .NET-only
/// name). The adapter hands over the tests it found by reflection once, before the first test. The seam collects them, selects, runs
/// <see cref="TestFilters.FilterSelection"/>, and returns the tests the filters left out, each with its reason, for the test to skip itself.
/// </summary>
internal static class HostTestFilters
{
    /// <summary>The environment variable that names the base ref when the host gives none (<c>--changed-since</c>).</summary>
    public const string ChangedSinceVariable = "E2E_CHANGED_SINCE";

    private static readonly HashSet<string> IgnoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin",
        "obj",
        "node_modules",
        ".git",
        ".vs",
        ".e2e",
    };

    /// <summary>The environment variable that asks for a <c>--last-failed</c> rerun when the host does not (<c>1</c> or <c>true</c>).</summary>
    public const string LastFailedVariable = "E2E_LAST_FAILED";

    /// <summary>Whether the run is a <c>--last-failed</c> rerun: <paramref name="configured"/>, else <c>E2E_LAST_FAILED</c> set to <c>1</c> or <c>true</c>.</summary>
    public static bool ResolveLastFailed(bool configured, Func<string, string?>? environment = null) =>
        configured
        || (environment ?? Environment.GetEnvironmentVariable)(LastFailedVariable)?.Trim() is { } value
            && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    /// <summary>The environment variable that asks for a <c>--since-last-run</c> run when the host does not (<c>1</c> or <c>true</c>). .NET-only: upstream has the flag.</summary>
    public const string SinceLastRunVariable = "E2E_SINCE_LAST_RUN";

    /// <summary>Whether the run is a <c>--since-last-run</c> run: <paramref name="configured"/>, else <c>E2E_SINCE_LAST_RUN</c> set to <c>1</c> or <c>true</c>.</summary>
    public static bool ResolveSinceLastRun(bool configured, Func<string, string?>? environment = null) =>
        configured
        || (environment ?? Environment.GetEnvironmentVariable)(SinceLastRunVariable)?.Trim() is { } value
            && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a <c>--since-last-run</c> record exists where this run would settle it, so a run without the flag takes the tests it saw fail out of it (.NET-only: upstream's runner always selects).</summary>
    public static bool HasSinceLastRunRecord(E2EConfig config) =>
        File.Exists(OutputLayout.Of(config.Output).SinceLastRun);

    /// <summary>The base ref to measure the change from: <paramref name="configured"/>, else <c>E2E_CHANGED_SINCE</c>; null when neither is set.</summary>
    public static string? ResolveChangedSince(string? configured, Func<string, string?>? environment = null)
    {
        var value = string.IsNullOrWhiteSpace(configured)
            ? (environment ?? Environment.GetEnvironmentVariable)(ChangedSinceVariable)
            : configured;
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>The key of a test left out on one of the targets its class is built on, while it runs on another (.NET-only).</summary>
    internal static string LeftOutKey(string key, string target) => key + "\n" + target;

    /// <summary>
    /// Why the filters left the instance of a test out; null when it runs. <paramref name="target"/>, the name of the target the instance runs on,
    /// is asked only for a test left out on some of its targets (.NET-only: upstream's scheduler runs only the selected pairs).
    /// </summary>
    internal static string? ReasonFor(IReadOnlyDictionary<string, string> excluded, string key, Func<string> target)
    {
        if (excluded.TryGetValue(key, out var reason))
        {
            return reason;
        }

        var prefix = LeftOutKey(key, "");
        return excluded.Keys.Any(each => each.StartsWith(prefix, StringComparison.Ordinal))
            ? excluded.GetValueOrDefault(LeftOutKey(key, target()))
            : null;
    }

    /// <summary>
    /// The tests the filters left out, by <see cref="DiscoveredTest.Key"/>, with the reason each filter gave, and the part of the report that
    /// says so. Nothing is left out when the filters left none out or none ran. The selection is made once for the whole run. A
    /// <paramref name="lastFailed"/> rerun reads the report the previous run left where this run will write its own, and leaves out the tests that
    /// run did not fail; the filters then run only when <paramref name="changedSince"/> names a base ref, and without asking (upstream's <c>filterSelection</c>).
    /// </summary>
    public static async Task<HostSelection> ExcludeAsync(
        E2EConfig config,
        IReadOnlyList<ITestFilter> filters,
        string? changedSince,
        IReadOnlyList<DiscoveredTest> discovered,
        Action<string> notice,
        CancellationToken cancellationToken,
        bool lastFailed = false,
        bool ordered = false,
        bool sinceLastRun = false
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(discovered);
        ArgumentNullException.ThrowIfNull(notice);
        // Refused before anything runs, as upstream's `validateRunOptions` does.
        var since = TestFilters.ChangeBase(changedSince, sinceLastRun);
        // A target read with stand-in arguments may be another one in the run, so it leaves no test out here.
        discovered =
        [
            .. discovered.Select(test => test.Estimated ? test with { Target = null, OffTarget = null } : test),
        ];
        var targets = PlacedTargets(config, discovered);
        var resolved = Resolve(config, filters, targets: targets);

        // Each line also goes to the run's events (upstream's runner emits the filter's notices as `notice` events with target `filter`).
        void Say(RunNotice said)
        {
            notice(ReportFormat.NoticeLine(said));
            RunEvents.Emit(new NoticeEvent("filter", said.Level, said.Source, said.Message));
        }

        // With no filter nothing judges a file, so the tree is not walked.
        var files = filters.Count == 0 ? [] : SourceFiles(config.ProjectRoot);
        var collection = Collect(
            discovered,
            files,
            config.AllSecrets.Select(secret => (secret.Name, secret.Value)).ToList(),
            out var keys,
            [.. config.Targets.Select(target => target.Name)],
            targets is { Count: > 1 }
        );

        // The previous run's report is read where this run will write its own, before anything replaces it; no report is NO_LAST_RUN.
        var previous = lastFailed
            ? await LastRun
                .ReadPreviousRunAsync(ReportFile.PathFor(OutputLayout.Of(config.Output).Results), cancellationToken)
                .ConfigureAwait(false)
            : null;
        var selectionFilters = new SelectionFilters
        {
            LastFailed = previous is null ? null : LastRun.LastFailedIds(previous.Report),
        };
        var first = Selector.Select(collection, resolved, selectionFilters, passWithNoTests: true);
        var filtered = since is null
            ? new FilteredSelection(first, [], null, new Dictionary<string, double>())
            : await TestFilters
                .FilterSelection(
                    first,
                    new FilterSelectionOptions
                    {
                        Config = resolved,
                        Since = since,
                        CancellationToken = cancellationToken,
                        Notice = Say,
                        Collection = collection,
                        SelectionFilters = selectionFilters,
                        Step = (name, work) => FilterStepAsync(name, config.AllSecrets, work),
                    }
                )
                .ConfigureAwait(false);

        // The notice follows the filters' own summaries, and only a framework that orders its tests by relevance says it (upstream's runner always does).
        if (ordered && TestFilters.RankingNotice(filtered.Selection, filtered.Relevance) is { } ranking)
        {
            Say(new RunNotice(new FilterNoticeSource(), NoticeLevel.Info, ranking));
        }

        var relevance = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (id, score) in filtered.Relevance)
        {
            if (keys.TryGetValue(id, out var key))
            {
                relevance[key] = score;
            }
        }

        var excluded = new Dictionary<string, string>(StringComparer.Ordinal);
        var results = new List<ReportResult>();
        // The tests that run: the ids of the tests with at least one pair with disposition run.
        var running = filtered
            .Selection.Pairs.Where(pair => pair.Disposition == Disposition.Run)
            .Select(pair => pair.Test.Id)
            .ToHashSet(StringComparer.Ordinal);
        // A [Fixme] test is reported from collection too (upstream's nonRunResult: skipped, selected, no attempt), so no session starts for it;
        // every (test, target) pair left out has a result, as upstream reports every pair, except a setup test: upstream's runner drops setup
        // tests from the non-run results (run/runner.ts: only a pair whose test is not a setup test and does not run is reported). A test that
        // still runs on another target is left out on this one alone.
        foreach (var pair in filtered.Selection.Pairs.Where(pair => pair.Skip is { Cause: "filtered" or "fixme" }))
        {
            var key = keys[pair.Test.Id];
            _ = excluded.TryAdd(
                running.Contains(pair.Test.Id) ? LeftOutKey(key, pair.Target.Name) : key,
                pair.Skip!.Reason
            );
            // Upstream's non-run results cover only pairs whose test is not a setup test (run/runner.ts), so a left-out setup test has no result.
            if (pair.Test.Kind != TestKind.Setup)
            {
                results.Add(LeftOutResult(pair.Test, pair.Target, pair.Skip, config.ProjectRoot));
            }
        }

        // The tree the rerun starts from keeps the files the report it reruns names, and its own attempts go in a directory no earlier run wrote into.
        string? rerunDir = null;
        if (previous is not null)
        {
            var resultsRoot = OutputLayout.Of(config.Output).Results;
            await ArtifactPaths
                .PruneArtifactsAsync(resultsRoot, LastRun.ReportArtifactPaths(previous.Report), cancellationToken)
                .ConfigureAwait(false);
            rerunDir = await ArtifactPaths.NextRerunDirAsync(resultsRoot).ConfigureAwait(false);
        }

        return new HostSelection(
            excluded,
            results,
            filtered.Records,
            filtered.Changes,
            previous,
            previous is null
                ? null
                : new RerunCollection(
                    new HashSet<string>(collection.Tests.Select(test => test.Id), StringComparer.Ordinal),
                    new HashSet<string>(StringComparer.Ordinal),
                    new HashSet<string>(config.Targets.Select(target => target.Name), StringComparer.Ordinal)
                ),
            rerunDir,
            relevance,
            filtered.SinceLastRun,
            filtered.Selection.Pairs,
            new HashSet<string>(collection.Tests.Select(test => test.Id), StringComparer.Ordinal),
            keys,
            targets
        );
    }

    /// <summary>
    /// The target of a test no fixture placed: the run's <see cref="E2EConfig.Target"/>, else the first one declared, so a run whose fixtures
    /// each name their own of several targets needs no <c>E2E_TARGET</c>.
    /// </summary>
    internal static TargetConfig DefaultTarget(E2EConfig config)
    {
        try
        {
            return config.Target;
        }
        catch (ConfigurationException refused) when (refused.Code == "TARGET_REQUIRED")
        {
            return config.Targets[0];
        }
    }

    // The targets the tests run on, by name. Null, for the run's own target alone, when the config declares one target, or when the tests come
    // from no framework class (the in-memory run). A test whose class could not be placed may run on any target, so it takes them all, the default first.
    private static IReadOnlyList<TargetConfig>? PlacedTargets(
        E2EConfig config,
        IReadOnlyList<DiscoveredTest> discovered
    )
    {
        var unplaced = discovered.Any(test => test is { Fixture: not null, Target: null });
        if (discovered.All(test => test.Target is null) && (config.Targets.Count == 1 || !unplaced))
        {
            return null;
        }

        var placed = discovered.Where(test => test.Target is not null).Select(test => test.Target!);
        if (unplaced)
        {
            placed = [DefaultTarget(config), .. placed, .. config.Targets];
        }

        return [.. placed.DistinctBy(target => target.Name)];
    }

    /// <summary>
    /// Reports one <c>[Fixme]</c> test the run fixture did not collect (an <c>[Explicit]</c> fixture runs alone, so discovery skips it), as skipped and
    /// selected with no attempt, so the host skips it before its session starts (.NET-only: upstream reports every fixme test from collection).
    /// </summary>
    public static async Task ReportFixmeAsync(
        E2EConfig config,
        DiscoveredTest test,
        TargetConfig runsOn,
        string? resultsRoot,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(runsOn);
        var selection = await ExcludeAsync(
                config,
                [],
                null,
                [test with { Target = runsOn }],
                _ => { },
                cancellationToken
            )
            .ConfigureAwait(false);
        await WriteReportAsync(config, selection, cancellationToken, resultsRoot).ConfigureAwait(false);
    }

    /// <summary>
    /// Reports a test whose session its setup test did not produce as skipped with the cause <c>setup-failed</c> and no attempt, so the host skips it
    /// before its session starts (upstream's scheduler skips such a pair with <see cref="Units.SetupFailedSkip"/>).
    /// </summary>
    public static async Task ReportSetupFailedAsync(
        E2EConfig config,
        DiscoveredTest test,
        SetupFailedException failure,
        TargetConfig runsOn,
        string? resultsRoot,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(failure);
        ArgumentNullException.ThrowIfNull(runsOn);
        var collection = Collect(
            [test],
            [],
            config.AllSecrets.Select(secret => (secret.Name, secret.Value)).ToList(),
            out _
        );
        var result = LeftOutResult(
            collection.Tests[0],
            Resolve(config, [], target: runsOn).Targets[0],
            Units.SetupFailedSkip(failure.Session, failure.SetupTestId),
            config.ProjectRoot
        );
        var selection = new HostSelection(
            new Dictionary<string, string>(StringComparer.Ordinal),
            [result],
            [],
            null,
            Targets: [runsOn]
        );
        await WriteReportAsync(config, selection, cancellationToken, resultsRoot).ConfigureAwait(false);
    }

    /// <summary>
    /// Reports a test its <c>platforms</c> or <c>targets</c> keep off the target as skipped, not selected, with no attempt (upstream's
    /// <c>nonRunResult</c> of an off-target pair).
    /// </summary>
    public static async Task ReportOffTargetAsync(
        E2EConfig config,
        DiscoveredTest test,
        OffTargetException offTarget,
        TargetConfig runsOn,
        string? resultsRoot,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(offTarget);
        var collection = Collect(
            [test],
            SourceFiles(config.ProjectRoot),
            config.AllSecrets.Select(secret => (secret.Name, secret.Value)).ToList(),
            out _
        );
        var result = LeftOutResult(
            collection.Tests[0],
            Resolve(config, [], target: runsOn).Targets[0],
            offTarget.Skip,
            config.ProjectRoot
        ) with
        {
            Platform = offTarget.Platform,
        };
        // An off-target setup test is a non-run result too, which upstream drops; the report is still written.
        var selection = test.Saves is null
            ? new HostSelection(new Dictionary<string, string>(StringComparer.Ordinal), [result], [], null)
            : new HostSelection(
                new Dictionary<string, string>(StringComparer.Ordinal) { [test.Key] = offTarget.Skip.Reason },
                [],
                [],
                null
            );
        await WriteReportAsync(config, selection, cancellationToken, resultsRoot, runsOn).ConfigureAwait(false);
    }

    // One filter's call as the `filter` setup step: started as it begins, finished with how long it took and, for a call that did not answer, how it ended.
    private static async Task<FilterCall> FilterStepAsync(
        string name,
        IReadOnlyList<Secret> secrets,
        Func<Task<FilterCall>> work
    )
    {
        var step = new FilterSetupStep(name);
        RunEvents.Emit(new SetupEvent(step, SetupState.Started));
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        // What a filter prints is the runner's own output, redacted with the secrets of the config whose filter it is: another run fixture of
        // the process may hold the newest claim.
        var output = RunnerOutput.Process is { } claimed ? RunnerOutput.For(secrets, claimed.OwnsStreams) : null;
        FilterCall? call = null;
        try
        {
            using (output?.PassingAs(OutputPassing.Captured))
            {
                call = await work().ConfigureAwait(false);
            }
        }
        finally
        {
            // A call that timed out or was cancelled is abandoned and may still write. Its output is never given back: what is held stays held,
            // and what it writes after the run is over is still redacted, as upstream's process keeps its output claimed.
            if (call is null or { Outcome: FilterOutcome.TimedOut })
            {
                _ = output is null ? null : OutputCapture.Install();
            }
            else
            {
                output?.Dispose();
            }
        }

        RunEvents.Emit(
            new SetupEvent(
                step,
                SetupState.Finished,
                (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                call.Outcome switch
                {
                    FilterOutcome.Failed => SetupOutcome.Failed,
                    FilterOutcome.TimedOut => SetupOutcome.TimedOut,
                    _ => null,
                }
            )
        );
        return call;
    }

    // A test left out ran no attempt, so the reason sits on the result, and the summary does not count a filtered test as selected (a fixme one is, as upstream's nonRunResult has it).
    private static ReportResult LeftOutResult(
        CollectedTest test,
        ResolvedTarget target,
        SkipInfo skip,
        string projectRoot
    ) =>
        new()
        {
            // The id the in-memory host's executed row gets (class as the file, method as the title, target). A framework run's report
            // renames it (AsItsSessionNamesIt).
            Id = AttemptReport.ResultId(
                test.Id[..test.Id.LastIndexOf("::", StringComparison.Ordinal)],
                test.Title,
                target.Name
            ),
            TestId = test.Id,
            File = test.File,
            Source = BuildReport.ProjectSource(projectRoot, test.Source, test.File)
                ?? new SourceLocation("unknown", 0, 0),
            // A fixme result is the one a session would have reported, so its title is the test's full name, as a session's is.
            TitlePath = skip.Cause is "fixme" or "setup-failed"
                ? [test.Id[..test.Id.LastIndexOf("::", StringComparison.Ordinal)] + "." + test.Title]
                : test.TitlePath,
            DeclarationIndex = test.DeclarationIndex,
            TargetId = target.Name,
            Platform = target.Platform,
            Tags = test.Tags,
            Selected = skip.Cause is "fixme" or "setup-failed",
            Status = ResultStatus.Skipped,
            Skip = new ReportSkip(skip.Cause, skip.Reason, skip.Filter, skip.RelatedId),
        };

    /// <summary>
    /// Puts what the filters decided into the run's <c>report.json</c> (<c>run.changes</c>, <c>run.filters</c>, and a skipped result per test
    /// left out), so the reporters can say so. Nothing is written when no filter had a say. The report is a courtesy: a failure is one line on stderr.
    /// </summary>
    public static async Task WriteReportAsync(
        E2EConfig config,
        HostSelection selection,
        CancellationToken cancellationToken,
        string? resultsRoot = null,
        TargetConfig? runsOn = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(selection);
        // A left-out setup test has no result, so `Excluded` says a filter had a say when no result does.
        if (
            selection.Changes is null
            && selection.Results.Count == 0
            && selection.Excluded.Count == 0
            && selection.Previous is null
        )
        {
            return;
        }

        try
        {
            var redactor = Redactor.For(config.AllSecrets);
            selection = selection with
            {
                Results = [.. selection.Results.Select(result => AsItsSessionNamesIt(result, redactor.Redact))],
            };
            ReportTarget Describe(TargetConfig declared) =>
                new(
                    declared.Name,
                    0,
                    declared.Platform,
                    BuildReport.DescribeTarget(null),
                    Redactor.For(config.AllSecrets).Redact(TargetApps.DeclaredAppIdentity(declared, config.ProjectRoot))
                );
            var placed = selection.Targets?.Select(Describe).ToList();
            var target = placed?[0] ?? Describe(runsOn ?? DefaultTarget(config));
            await ReportFile
                .WriteLeftOutAsync(
                    selection,
                    target,
                    config.ProjectRoot,
                    resultsRoot ?? OutputLayout.Of(config.Output).Results,
                    Resolve(config, [], target: runsOn ?? DefaultTarget(config), targets: selection.Targets),
                    cancellationToken,
                    placed
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            E2E.OutputCapture.Error.WriteLine(
                "[e2e] could not write " + ReportFile.FileName + " for the tests the filters left out: " + ex.Message
            );
        }
    }

    /// <summary>
    /// Gives the left-out result of the test <paramref name="method"/> of the class <paramref name="file"/> on <paramref name="target"/> the id and title
    /// path of an executed row, from <paramref name="title"/>, the instance's cache title (.NET-only: only the instance knows its fixture arguments, its
    /// theory row and an overridden <c>CacheTitle</c>). A theory left out gets a row for each case that skips, as upstream has one for each test.
    /// The report is a courtesy: a failure is one line on stderr.
    /// </summary>
    public static async Task TitleLeftOutAsync(
        E2EConfig config,
        string file,
        string method,
        string title,
        string target,
        string? resultsRoot,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        try
        {
            await ReportFile
                .TitleLeftOutAsync(
                    resultsRoot ?? OutputLayout.Of(config.Output).Results,
                    Ids.TestId(file, [method]),
                    target,
                    AttemptReport.ResultId(file, DefaultCacheTitle(file, method), target),
                    AttemptReport.ResultId(file, title, target),
                    Redactor.For(config.AllSecrets).Redact(title),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            E2E.OutputCapture.Error.WriteLine(
                "[e2e] could not write " + ReportFile.FileName + " for the tests the filters left out: " + ex.Message
            );
        }
    }

    // The adapters' default CacheTitle of a test that takes no arguments, in a class built with none.
    private static string DefaultCacheTitle(string file, string method) => file + "." + method;

    // A framework run's report names a test as its session would: the cache title as the title path and in the id, and the source file.
    private static ReportResult AsItsSessionNamesIt(ReportResult result, Func<string, string> redact)
    {
        var separator = result.TestId.LastIndexOf("::", StringComparison.Ordinal);
        var file = result.TestId[..separator];
        var title = DefaultCacheTitle(file, result.TestId[(separator + 2)..]);
        return result with
        {
            Id = AttemptReport.ResultId(file, title, result.TargetId),
            TitlePath = [redact(title)],
            File = result.Source.File,
        };
    }

    /// <summary>A one-target <see cref="ResolvedConfig"/> from the loaded config (.NET-only: the port has no resolver). <paramref name="agents"/> are the agents built in code, which the digest takes in place of the file's <c>agents</c>; <paramref name="target"/> is the one a session runs on, where the config declares several (default <see cref="E2EConfig.Target"/>); <paramref name="targets"/> are the several a run's fixtures run on, which win over it.</summary>
    internal static ResolvedConfig Resolve(
        E2EConfig config,
        IReadOnlyList<ITestFilter> filters,
        IReadOnlyDictionary<string, AgentOptions>? agents = null,
        TargetConfig? target = null,
        IReadOnlyList<TargetConfig>? targets = null
    )
    {
        ResolvedTarget[] resolved =
        [
            .. (targets ?? [target ?? config.Target]).Select(each =>
                ResolvedConfig.ResolveTarget(each, config.ProjectRoot)
            ),
        ];

        // Upstream's resolve checks every target's engine secrets at load, so a typo fails before a run starts, even in a target the run does not use.
        ResolvedConfig.CheckEngineSecrets(
            [.. config.Targets.Select(each => ResolvedConfig.ResolveTarget(each, config.ProjectRoot))],
            config.Secrets,
            config.Credentials
        );
        ResolvedConfig.CheckBasicAuthSecrets(
            [.. config.Targets.Select(each => ResolvedConfig.ResolveTarget(each, config.ProjectRoot))],
            config.Secrets,
            config.Credentials
        );
        // The needs check runs with the other load checks, so a target with a need that is not a service fails here too, even on a
        // runtime config path that the config resolver did not run (the mcp session, programmatic services).
        ResolvedConfig.CheckTargetNeeds(config);
        return new()
        {
            ProjectRoot = config.ProjectRoot,
            ConfigPath = config.ConfigPath,
            Output = config.Output,
            Cache = config.Cache,
            IgnoreSnapshots = config.IgnoreSnapshots,
            Ci = config.Ci,
            ToPass = config.ToPass,
            PollIntervals = config.PollIntervals,
            ToHaveScreenshot = config.ToHaveScreenshot,
            Targets = resolved,
            Filters = ResolvedConfig.ResolveTestFilters(filters),
            ConfigDigest = ResolvedConfig.ComputeConfigDigest(config, agents),
            AllSecrets = [.. config.AllSecrets.Select(secret => (secret.Name, secret.Value))],
        };
    }

    /// <summary>
    /// The title as it registers (upstream's <c>Collector.title</c>, <c>collect/registry.ts</c>): validated as written, redacted with the run's
    /// secrets, normalized to NFC, and validated again when redaction changed it, since a marker can be longer than the value it replaces.
    /// Throws when the title is invalid. The result ids keep the raw title (see the Upstream parity section of the PR).
    /// </summary>
    internal static string RegisteredTitle(string raw, IEnumerable<(string Name, string Value)> secrets)
    {
        if (Ids.ValidateTitle(raw) is { } rawError)
        {
            throw new ArgumentException(rawError, nameof(raw));
        }

        var normalized = JavaScriptNormalize.Normalize(raw, NormalizationForm.FormC);
        var title = JavaScriptNormalize.Normalize(Redactor.For(secrets).Redact(raw), NormalizationForm.FormC);
        if (title != normalized && Ids.ValidateTitle(title) is { } error)
        {
            throw new ArgumentException(error + " once secret values are redacted", nameof(raw));
        }

        return title;
    }

    /// <summary>Whether each test's unnamed screenshot title is shared with another test of the same dashed stem, over the tests that can run on a common target (upstream's <c>sharedScreenshotTitles</c>, <c>collect/collect.ts</c>): a test is shared when its group has more than one test and some other test in the group has a different title path and a target scope that is not disjoint from this test's scope.</summary>
    private static bool[] SharedScreenshotTitles(IReadOnlyList<DiscoveredTest> tests)
    {
        // The title path of a discovered test: the describe titles, then the test title.
        IReadOnlyList<string> TitlePathOf(DiscoveredTest test) => [test.TypeName, test.Title];

        // Whether two tests have the same title path.
        bool SameTitlePath(DiscoveredTest left, DiscoveredTest right) =>
            TitlePathOf(left).SequenceEqual(TitlePathOf(right));

        // Whether the other test's scope declares platforms (<c>other.scope.platforms?.length !== 0</c> in upstream).
        bool DeclaresPlatforms(DiscoveredTest test)
        {
            var platforms = test.Scope?.Platforms;
            return platforms is null || platforms.Count > 0;
        }

        // Whether the two tests' target scopes are disjoint (upstream's <c>scopesDisjoint</c>).
        bool ScopesAreDisjoint(DiscoveredTest left, DiscoveredTest right) =>
            DisjointLists(left.Scope?.Platforms, right.Scope?.Platforms)
            || DisjointLists(left.Scope?.Targets, right.Scope?.Targets);

        // Whether the two platform lists share no entry, or one of them is absent or empty (upstream's <c>disjointLists</c>).
        bool DisjointLists(IReadOnlyList<string>? left, IReadOnlyList<string>? right)
        {
            if (left is null || right is null || left.Count == 0 || right.Count == 0)
            {
                return false;
            }

            return !left.Any(entry => right.Contains(entry));
        }

        var groups = new Dictionary<string, List<DiscoveredTest>>();
        var entries = new List<(DiscoveredTest Test, List<DiscoveredTest> Group)>();
        foreach (var test in tests)
        {
            var titlePath = TitlePathOf(test);
            var title = ScreenshotContext.UnnamedScreenshotTitle(titlePath, false);
            if (!groups.TryGetValue(title, out var group))
            {
                group = [];
                groups[title] = group;
            }

            group.Add(test);
            entries.Add((test, group));
        }

        var shared = new bool[entries.Count];
        for (var index = 0; index < entries.Count; index++)
        {
            var test = entries[index].Test;
            var group = entries[index].Group;
            shared[index] =
                group.Count > 1
                && group.Any(other =>
                    !SameTitlePath(test, other) && DeclaresPlatforms(other) && !ScopesAreDisjoint(other, test)
                );
        }

        return shared;
    }

    internal static Collection Collect(
        IReadOnlyList<DiscoveredTest> discovered,
        IReadOnlyList<string> sourceFiles,
        IReadOnlyList<(string Name, string Value)> secrets,
        out Dictionary<string, string> keys,
        IReadOnlyList<string>? targetNames = null,
        bool unknownTargets = false
    )
    {
        keys = new Dictionary<string, string>(StringComparer.Ordinal);
        var redactor = Redactor.For(secrets);
        var tests = new List<CollectedTest>();
        // A test placed on several targets comes once for each (upstream pairs one collected test with each of its targets).
        var placements = discovered.GroupBy(test => test.Key, StringComparer.Ordinal).ToList();
        var focused = FocusedTests([.. placements.Select(placement => placement.First())]);
        // Upstream's sharedScreenshotTitles: a test whose dashed stem is shared with another test that can run on a common target
        // gets its own digest in an unnamed screenshot's name.
        var shared = SharedScreenshotTitles(discovered);
        var sharedOfKey = new Dictionary<string, bool>(StringComparer.Ordinal);
        for (var sharedIndex = 0; sharedIndex < discovered.Count; sharedIndex++)
        {
            sharedOfKey[discovered[sharedIndex].Key] = shared[sharedIndex];
        }

        for (var index = 0; index < placements.Count; index++)
        {
            var test = placements[index].First();
            var file = FileOf(test, sourceFiles);

            // Each title is checked where it registers, as upstream's registry checks a test() title (the port's registration is discovery).
            _ = RegisteredTitle(test.Title, secrets);

            // Upstream's registerOne refuses a skip inside a serial group, so a file collects the same on every platform.
            if (test.Fixme && test.Serial)
            {
                throw new ConfigurationException(
                    "COLLECTION_ERROR",
                    "[Fixme] cannot be used inside a serial group, which skips as one unit; set skip on the serial describe instead"
                );
            }

            // Upstream's registry refuses a bad fail option, and fail on, inside, or around a serial group, at collection.
            if (test.FailError is not null)
            {
                throw new ConfigurationException("COLLECTION_ERROR", test.FailError);
            }

            // Upstream's registry refuses a bad platforms or targets option, and resolveOptions a target name the config does not declare.
            if (test.Scope?.Error is not null)
            {
                throw new ConfigurationException("COLLECTION_ERROR", test.Scope.Error);
            }

            // Checked against every target the config declares, not the ones the run kept: a test scoped to a target this run left out is valid, and unselected.
            if (targetNames is not null)
            {
                RequireConfiguredTargets(test.Title, file, test.Scope?.Targets ?? [], targetNames);
            }

            // The id a session reports for the test: its class and method (.NET-only: the report names a test by what the framework runs).
            var id = Ids.TestId(
                test.Namespace.Length == 0 ? test.TypeName : test.Namespace + "." + test.TypeName,
                [test.Title]
            );
            keys[id] = test.Key;
            var declared = test.Tags;
            var tags = declared.Select(tag => Registry.RedactTag(tag, redactor)).ToList();
            tests.Add(
                new CollectedTest
                {
                    Kind = test.Saves is null ? TestKind.Test : TestKind.Setup,
                    FixtureTargets = test.Target is null
                        ? null
                        : [.. placements[index].Select(placed => placed.Target!.Name)],
                    TargetUnknown = unknownTargets && test.Target is null,
                    Sessions = test.Saves ?? [],
                    Title = test.Title,
                    TitlePath = [test.TypeName, test.Title],
                    DeclarationIndex = tests.Count,
                    Tags = [.. tags.Distinct(StringComparer.Ordinal)],
                    MatchesOriginalTag = tags.SequenceEqual(declared, StringComparer.Ordinal)
                        ? null
                        : tag => declared.Contains(tag, StringComparer.Ordinal),
                    File = file,
                    Source = test.Source,
                    Id = id,
                    Mode = test.Fixme ? TestMode.Fixme : TestMode.Normal,
                    Focused = focused[index],
                    ScreenshotTitleShared = sharedOfKey[test.Key],
                    Options = new ResolvedTestOptions(
                        test.Scope?.Platforms,
                        test.Scope?.Targets,
                        [],
                        test.Session,
                        ["default"],
                        test.SkipReason is null
                            ? null
                            : TextRules.RecordedText(
                                test.SkipReason,
                                Redactor.For(secrets).Redact,
                                TextRules.MaxSkipReasonBytes
                            ),
                        false,
                        FailOnAppError: test.Scope?.FailOnAppError
                    )
                    {
                        Sessions = test.Scope?.Sessions ?? [],
                    },
                }
            );
        }

        return new Collection
        {
            Files =
            [
                .. tests
                    .Select(test => test.File)
                    .Distinct(StringComparer.Ordinal)
                    .Select(file => new CollectedFile { File = file }),
            ],
            Tests = tests,
        };
    }

    /// <summary>Refuses a <c>targets</c> name the config does not declare (upstream's <c>configuredNames</c>).</summary>
    internal static void RequireConfiguredTargets(
        string title,
        string file,
        IReadOnlyList<string> targets,
        IReadOnlyList<string> targetNames
    )
    {
        foreach (var name in targets)
        {
            if (!targetNames.Contains(name))
            {
                throw new ConfigurationException(
                    "COLLECTION_ERROR",
                    $"test \"{title}\" in {file} names target \"{name}\", which targets does not define; configured: {string.Join(", ", targetNames)}"
                        + Suggestions.DidYouMean(name, targetNames)
                );
            }
        }
    }

    /// <summary>
    /// Which tests <c>[Only]</c> focuses (upstream's <c>focusedTests</c>, <c>collect/collect.ts</c>), by Playwright's rule: a test marked
    /// <c>only</c> is focused, and so is a test inside a focused group unless something inside that group (its innermost focused one) is
    /// marked <c>only</c> too, which narrows the focus to it. A skipped test stays focused. Every discovered test is selected here (the
    /// port has no line selection), so none is left out before the narrowing.
    /// </summary>
    internal static bool[] FocusedTests(IReadOnlyList<DiscoveredTest> tests)
    {
        var markers = tests.Select(test => test.OnlyMarkers ?? []).ToList();

        // A focused group with a marker below it on some test's path keeps only that marker's tests.
        var narrowed = new HashSet<string>(
            markers.SelectMany(onPath => onPath.Take(onPath.Count - 1)),
            StringComparer.Ordinal
        );
        return
        [
            .. markers.Select(
                (onPath, index) =>
                    onPath.Count > 0
                    && (
                        string.Equals(onPath[^1], tests[index].Key, StringComparison.Ordinal)
                        || !narrowed.Contains(onPath[^1])
                    )
            ),
        ];
    }

    /// <summary>
    /// The <c>[Only]</c> markers on the test and the fixtures around it, outermost first (.NET-only: each adapter owns its attribute type,
    /// and this walk is shared). A fixture marker is the fixture's full name, the test's is <paramref name="key"/>, so
    /// <see cref="FocusedTests"/> can tell a marker on the test itself from one on a group.
    /// </summary>
    internal static IReadOnlyList<string> OnlyMarkers(Type type, MethodInfo method, Type onlyAttribute, string key)
    {
        var markers = new List<string>();
        if (method.IsDefined(onlyAttribute, true))
        {
            markers.Add(key);
        }

        for (var around = (Type?)type; around is not null; around = around.DeclaringType)
        {
            if (around.IsDefined(onlyAttribute, true))
            {
                markers.Insert(0, "type:" + around.FullName);
            }
        }

        return markers;
    }

    /// <summary>
    /// The project-relative path of the file that declares the test class, by layout (.NET-only: reflection names no file). The file is
    /// <c>&lt;TypeName&gt;.cs</c> in a folder that follows the namespace. Of the files with that name under the project root, the one whose
    /// folders match the most trailing namespace parts wins; with none, the namespace folders themselves are the guess. A class that lives
    /// in a file of another name, or several classes in one file, give a wrong path.
    /// </summary>
    internal static string FileOf(DiscoveredTest test, IReadOnlyList<string> sourceFiles)
    {
        // A nested class lives in the file of its outermost class.
        var outer = test.TypeName.Split('+')[0];
        var name = outer + ".cs";
        var parts = test.Namespace.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var best = (File: (string?)null, Score: -1);
        foreach (
            var file in sourceFiles.Where(file => string.Equals(Path.GetFileName(file), name, StringComparison.Ordinal))
        )
        {
            var folders = file.Split('/')[..^1];
            var score = 0;
            while (
                score < parts.Length
                && score < folders.Length
                && string.Equals(folders[^(score + 1)], parts[^(score + 1)], StringComparison.Ordinal)
            )
            {
                score++;
            }

            if (score > best.Score)
            {
                best = (file, score);
            }
        }

        return best.File ?? string.Join('/', [.. parts, name]);
    }

    /// <summary>Every <c>.cs</c> file under <paramref name="root"/>, as project-relative POSIX paths, build output and VCS folders left out.</summary>
    internal static IReadOnlyList<string> SourceFiles(string root)
    {
        var found = new List<string>();
        if (!Directory.Exists(root))
        {
            return found;
        }

        var pending = new Stack<string>([root]);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var file in Directory.EnumerateFiles(directory, "*.cs"))
            {
                found.Add(Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'));
            }

            foreach (
                var child in Directory
                    .EnumerateDirectories(directory)
                    .Where(child =>
                        !IgnoredDirectories.Contains(Path.GetFileName(child))
                        && !new DirectoryInfo(child).Attributes.HasFlag(FileAttributes.ReparsePoint)
                    )
            )
            {
                pending.Push(child);
            }
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }
}
