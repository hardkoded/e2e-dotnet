// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// One test process's run, as a run fixture drives it (.NET-only: upstream's runner owns the run's start, plan, and end, and builds the reporters from
/// its config; a .NET test framework has no such owner, so the run fixtures of <c>E2E.NUnit</c> and <c>E2E.XUnit.V3</c> call this when the first test is about to
/// start and when the last is done). The reporters are built when the run begins and subscribed to the process's events, so a reporter's
/// <see cref="Reporter.OnEvent"/> sees the run's start and the same instances run <see cref="Reporter.OnRunFinishedAsync"/> and <see cref="Reporter.OnSummaryAsync"/> at its end.
/// </summary>
internal sealed class HostRun : IDisposable
{
    private static string? _rerunDir;

    // The run errors `Failed` emitted, kept for a run that stopped before any report file holds them (.NET-only: upstream's runner reads `run.errors` of the report it builds in every case).
    private static readonly List<Reports.ReportError> FailedErrors = [];

    private static Func<string, string> _redactEngineLine = static line => line;

    /// <summary>Redacts the progress lines the process's engines write with the secrets of the config its fixtures run with (CLAUDE.md: provider text is redacted).</summary>
    internal static void RedactEngineLinesWith(E2EConfig config) =>
        Volatile.Write(ref _redactEngineLine, Redactor.For(config.AllSecrets).Redact);

    private static readonly Lazy<PreparedEngines> PreparedOnce = new(() =>
    {
        // A process whose run fixture never ran still gives its prepared engines back when it exits.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => FinishPreparedAsync().GetAwaiter().GetResult();
        return new PreparedEngines();
    });

    private static readonly Lazy<HostReservations> ReservationsOnce = new(() =>
        new HostReservations(
            (engine, target) =>
            {
                var prepared = PreparedOnce.Value;
                var allocation = prepared.AllocationOf(target);
                return new HostFixedAllocation(
                    prepared.ReservedResources(engine),
                    allocation?.Workers ?? 0,
                    allocation?.Limit
                );
            }
        )
    );

    private readonly IReadOnlyList<Reporter> _reporters;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly RunnerOutput? _runnerOutput;
    private (E2EConfig Config, HostSelection Selection)? _selected;

    private HostRun(IReadOnlyList<Reporter> reporters, IReadOnlyList<Secret> secrets, bool ownsStreams)
    {
        _reporters = reporters;
        if (reporters.Count > 0)
        {
            _runnerOutput = RunnerOutput.ClaimProcessOutput(secrets, ownsStreams);
        }

        foreach (var reporter in reporters)
        {
            _subscriptions.Add(
                RunEvents.Subscribe(
                    new RunEventSubscriber(NameOf(reporter), Handing(reporter))
                    {
                        Viewer = ShowsRunOf(reporter),
                        Output = _runnerOutput,
                    }
                )
            );
        }

        if (_runnerOutput is null)
        {
            return;
        }

        if (ownsStreams)
        {
            // Upstream's `runner (printing)` sink: a run that owns its streams prints its own output once no reporter shows it.
            _subscriptions.Add(
                RunEvents.Subscribe(new RunEventSubscriber("runner (printing)", PrintUnshownOutput) { Printing = true })
            );
        }

        // Never given back: a reporter may leave a timer or a task that prints after the run (upstream's process keeps its output claimed).
        _ = OutputCapture.Install();
    }

    // Upstream's `handing` and `inContext` (run/reporter-host.ts): where what a reporter prints while it is told of an event goes.
    private Action<RunEvent> Handing(Reporter reporter)
    {
        var interactive = InteractiveOf(reporter);
        return runEvent =>
        {
            using var passing = InContext(
                _runnerOutput!,
                interactive,
                runEvent.Fact is OutputEvent ? OutputPassing.Redacted : OutputPassing.Captured
            );
            reporter.OnEvent(runEvent);
        };
    }

    /// <summary>
    /// Upstream's <c>inContext</c>: an interactive reporter's prints are written as they are, anyone else's pass as <paramref name="otherwise"/>.
    /// </summary>
    internal static IDisposable InContext(RunnerOutput output, bool interactive, OutputPassing otherwise) =>
        output.PassingAs(interactive ? OutputPassing.Written : otherwise);

    private static void PrintUnshownOutput(RunEvent runEvent)
    {
        // A run of the runner inside this one captures its own output and prints it itself, so it is not printed twice.
        if (runEvent.Fact is OutputEvent { Target: null } said && !RunEvents.ShowsRun && !OutputCapture.InOwnedRun)
        {
            E2E.OutputCapture.Error.Write(said.Text);
        }
    }

    /// <summary>
    /// Builds the reporters of the config and subscribes them to the run's events. A config that cannot load, or a reporter that cannot be built, is one line on stderr:
    /// a reporter can never change the run's outcome. <paramref name="config"/> is called once.
    /// </summary>
    public static HostRun Begin(Func<E2EConfig> config, bool ownsStreams = false, IReadOnlyList<Secret>? secrets = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        try
        {
            var loaded = config();
            // `secrets` are what the caller knows beside the config, such as the accounts a command read from the environment.
            return new HostRun(Reporters.Create(loaded), [.. loaded.AllSecrets, .. secrets ?? []], ownsStreams);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            E2E.OutputCapture.Error.WriteLine($"e2e: reporters failed: {ex.Message}");
            return new HostRun([], [], ownsStreams);
        }
    }

    /// <summary>A run over reporters that are already built, listening from now on. .NET-only: a test hands in the reporter objects, as upstream's config does, where a run fixture builds them from the config's type names.</summary>
    internal static HostRun Begin(
        IReadOnlyList<Reporter> reporters,
        IReadOnlyList<Secret>? secrets = null,
        bool ownsStreams = false
    )
    {
        ArgumentNullException.ThrowIfNull(reporters);
        return new HostRun(reporters, secrets ?? [], ownsStreams);
    }

    /// <summary>
    /// The engines the fixtures of this process prepared: a declared engine is prepared once for every test of the process, and
    /// <see cref="FinishPreparedAsync"/> finishes them when the run ends. .NET-only: upstream's runner owns the prepare of every target.
    /// </summary>
    internal static PreparedEngines Prepared => PreparedOnce.Value;

    /// <summary>The process's host reservations, fixed to what <see cref="Prepared"/> reserved for each engine. .NET-only: upstream's runner builds one per run.</summary>
    internal static HostReservations Reservations => ReservationsOnce.Value;

    /// <summary>
    /// The run ended: finishes every engine the process prepared, within one cleanup budget, and reports each failure on stderr. Upstream's <c>finish</c>
    /// runs once per run and target, after the last worker is gone. A run fixture calls this in its teardown. Never throws.
    /// </summary>
    public static Task FinishPreparedAsync() =>
        Prepared.FinishAsync(
            new FinishScope
            {
                RunId = AttemptReport.RunId,
                Env = PreparedEngines.ProcessEnvironment(),
                CleanupTimeout = E2EDefaults.CleanupTimeout,
                Notice = (target, line) =>
                    E2E.OutputCapture.Error.WriteLine($"e2e: {target}: {Volatile.Read(ref _redactEngineLine)(line)}"),
                OnFailure = failure => E2E.OutputCapture.Error.WriteLine($"e2e: cleanup failed: {failure.Message}"),
            }
        );

    /// <summary>
    /// The directory the attempts of this process go in, inside each test's, when the run is a <c>--last-failed</c> rerun (.NET-only: upstream's runner hands
    /// <c>rerunDir</c> to the workers it starts; a .NET test framework starts the tests, so the run fixture sets it once, before the first test). Null for any other run.
    /// </summary>
    internal static string? RerunDir
    {
        get => Volatile.Read(ref _rerunDir);
        set => Volatile.Write(ref _rerunDir, value);
    }

    /// <summary>
    /// The run began (<c>run-started</c>), describing the runner, machine, checkout, and CI run as the report does. The run's id is the process's: every report this process writes carries it. A run that explores
    /// one target as one agent names them: <paramref name="targets"/> are the targets it runs on, and <paramref name="agentName"/> the agent whose model it shows.
    /// </summary>
    public static async Task StartedAsync(
        E2EConfig config,
        IReadOnlyList<string>? targets = null,
        string agentName = "default",
        Func<string, string?>? env = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        // The checkout and the CI run carry text a person wrote, so both are redacted like the rest of what the run writes.
        var redact = Secrecy.StaticOutputLedger(config.AllSecrets).Redact;
        var git = GitInfoDetection.Redact(
            await ReportFile.DetectGitSafeAsync(config.ProjectRoot).ConfigureAwait(false),
            redact
        );
        var ci = CiDetection.Redact(
            await CiDetection.DetectAsync(env ?? Environment.GetEnvironmentVariable).ConfigureAwait(false),
            redact
        );
        var agent = config.Agents.GetValueOrDefault(agentName);
        var judge =
            agent?.Judge is { } judged && judged != agent.Model
                ? Secrecy.StaticOutputLedger(config.AllSecrets).Redact(ModelLabel(agent, judged))
                : null;
        RunEvents.Emit(
            new RunStartedEvent
            {
                RunId = AttemptReport.RunId,
                ProjectId = Path.GetFileName(Path.TrimEndingDirectorySeparator(config.ProjectRoot)),
                ProjectRoot = config.ProjectRoot,
                ArtifactsRoot = OutputLayout.Of(config.Output).Results,
                Runner = RunContext.RunnerInfo(),
                Environment = RunContext.MachineInfo(),
                Git = git,
                Ci = ci,
                Targets = targets ?? [.. config.Targets.Select(target => target.Name)],
                Agents = agentName == "default" ? null : [agentName],
                Model = agent?.Model is { } model
                    ? Secrecy.StaticOutputLedger(config.AllSecrets).Redact(ModelLabel(agent, model))
                    : null,
                Judge = judge,
            }
        );
    }

    /// <summary>
    /// Writes one line from outside the tests to the run's events (upstream's <c>notice</c> in <c>runner.ts</c>): the message redacted, under
    /// the target its source names, or the source's kind.
    /// </summary>
    public static void Notice(IReadOnlyList<Secret> secrets, RunNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var target = notice.Source switch
        {
            PrepareNoticeSource prepare => prepare.Target,
            WorkerNoticeSource worker => worker.Target,
            CollectNoticeSource => "collect",
            FilterNoticeSource => "filter",
            ServiceNoticeSource => "service",
            _ => "run",
        };
        RunEvents.Emit(new NoticeEvent(target, notice.Level, notice.Source, Redacted(secrets, notice.Message)));
    }

    /// <summary>
    /// A line of an engine's <c>prepare</c> for <paramref name="target"/> (upstream's <c>prepare</c> source). .NET-only: a test run with no
    /// reporter that shows it prints it on stderr, as upstream's list reporter would.
    /// </summary>
    public static void PrepareNotice(IReadOnlyList<Secret> secrets, string target, string line, NoticeLevel level)
    {
        Notice(secrets, new RunNotice(new PrepareNoticeSource(target), level, line));
        Unshown(secrets, target, line);
    }

    /// <summary>
    /// A line of a worker's engine (upstream's <c>worker</c> source): <c>worker 0:</c> in front, as upstream's worker labels it, since a
    /// .NET test process is one worker.
    /// </summary>
    public static void WorkerNotice(IReadOnlyList<Secret> secrets, string target, string line)
    {
        Notice(secrets, new RunNotice(new WorkerNoticeSource(target), NoticeLevel.Info, "worker 0: " + line));
        Unshown(secrets, target, line);
    }

    /// <summary>A line of a context <c>launch()</c> made, which names itself: upstream's <c>worker</c> source, with no worker label.</summary>
    public static void LaunchNotice(IReadOnlyList<Secret> secrets, string target, string line)
    {
        Notice(secrets, new RunNotice(new WorkerNoticeSource(target), NoticeLevel.Info, line));
        Unshown(secrets, target, line);
    }

    private static void Unshown(IReadOnlyList<Secret> secrets, string target, string line)
    {
        if (!RunEvents.ShowsRun)
        {
            E2E.OutputCapture.Error.WriteLine($"e2e: {target}: {Redacted(secrets, line)}");
        }
    }

    private static string Redacted(IReadOnlyList<Secret> secrets, string text) =>
        Secrecy.RedactError(E2E.Internal.Redactor.For(secrets).Redact(text));

    /// <summary>Finds the tests of the run (the <c>collect</c> setup step, with how long it took).</summary>
    public static T Collect<T>(Func<T> find)
    {
        ArgumentNullException.ThrowIfNull(find);
        var step = new CollectSetupStep();
        RunEvents.Emit(new SetupEvent(step, SetupState.Started));
        var started = Stopwatch.GetTimestamp();
        var found = find();
        RunEvents.Emit(
            new SetupEvent(step, SetupState.Finished, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds)
        );
        return found;
    }

    /// <summary>
    /// What the run is about to execute (<c>plan</c>), once collection and selection are done. Partial: an estimate from the tests found by reflection, which are the
    /// test methods of the assembly, one per method however many cases the framework expands it to. As upstream's <c>plannedFiles</c> and <c>collectedTests</c>,
    /// a test a filter left out, or one its <c>[Platforms]</c> or <c>[Targets]</c> keep off its target, is <c>filtered</c> and leaves the files; a test the
    /// framework ignores or marks <c>[Fixme]</c> is <c>skip</c> and counts, and a test the framework cases expand, or that skips itself while it runs, is
    /// counted as the method it is. The file is the full name of the test's class, as a session names it (see <see cref="E2ESessionOptions.TestFile"/>). Each
    /// test is planned on its fixture's target (<see cref="E2EFixture.PlaceAsync"/>), else <paramref name="target"/>. <c>Total</c> counts every test found,
    /// each run of a repeated test that runs; <c>Files</c> leaves out the filtered ones. <paramref name="selection"/> gives each test's pair when the run made
    /// one, so a filter that left out a <c>[Fixme]</c> test reports it filtered as upstream does.
    /// </summary>
    public static void Planned(
        string target,
        IReadOnlyList<DiscoveredTest> discovered,
        IReadOnlyDictionary<string, string> excluded,
        string projectRoot,
        HostSelection? selection = null,
        IReadOnlyList<Secret>? secrets = null
    )
    {
        ArgumentNullException.ThrowIfNull(discovered);
        ArgumentNullException.ThrowIfNull(excluded);
        var selected = SelectedOf(selection);
        var plan = discovered
            .Select(test =>
            {
                var onTarget = test.Target?.Name ?? target;
                var pairs = selected.GetValueOrDefault(test.Key);
                var chosen = pairs?.FirstOrDefault(each => each.Target == onTarget) ?? pairs?.FirstOrDefault();
                var (disposition, reason) = chosen is null
                    ? StandingOf(test, excluded)
                    : (chosen.Disposition, chosen.Reason);
                return (Test: test, Target: onTarget, Disposition: disposition, Reason: reason);
            })
            .ToList();
        static int Repeats((DiscoveredTest Test, string Target, Disposition Disposition, string? Reason) entry) =>
            entry.Disposition == Disposition.Run && entry.Test.Saves is null ? Math.Max(1, entry.Test.Repeat) : 1;
        var files = plan.Where(entry => entry.Disposition != Disposition.Filtered)
            .GroupBy(entry => (File: FileOf(entry.Test), entry.Target))
            .Select(group => (group.Key.File, group.Key.Target, Tests: group.Sum(Repeats)))
            .ToList();
        var repeatEach = plan.Where(entry => entry.Disposition == Disposition.Run && entry.Test.Saves is null)
            .Select(Repeats)
            .DefaultIfEmpty(1)
            .Max();
        var total = plan.Sum(Repeats);
        RunEvents.Emit(new PlanEvent(total, files));
        RunEvents.Emit(
            new CollectedEvent(total, files, repeatEach, CollectedOf(plan, projectRoot, Redactor.For(secrets ?? [])))
        );
    }

    // The selection's pairs, by the key the adapter gave each test: upstream's `plannedFiles` and `collectedTests` read each pair's disposition.
    private static Dictionary<string, List<SelectedStanding>> SelectedOf(HostSelection? selection)
    {
        var selected = new Dictionary<string, List<SelectedStanding>>(StringComparer.Ordinal);
        if (selection?.Pairs is not { } pairs || selection.Keys is not { } keys)
        {
            return selected;
        }

        foreach (var pair in pairs)
        {
            if (!keys.TryGetValue(pair.Test.Id, out var key))
            {
                continue;
            }

            if (!selected.TryGetValue(key, out var standing))
            {
                standing = [];
                selected[key] = standing;
            }

            standing.Add(new SelectedStanding(pair.Target.Name, pair.Disposition, pair.Skip?.Reason));
        }

        return selected;
    }

    // Upstream's `standing`, from what reflection found when the run made no selection (an unfiltered framework run): a test its platforms or targets
    // keep off its target is filtered; a [Fixme] test and one the framework ignores are skipped; a test a filter left out (the caller's exclusions) is
    // filtered; the rest run.
    private static (Disposition Disposition, string? Reason) StandingOf(
        DiscoveredTest test,
        IReadOnlyDictionary<string, string> excluded
    ) =>
        test.OffTarget is { } offTarget ? (Disposition.Filtered, offTarget.Reason)
        : test.Fixme
            ? (
                Disposition.Skip,
                excluded.GetValueOrDefault(test.Key) ?? test.SkipReason ?? E2E.Internal.Skip.FixmeReason(null)
            )
        : excluded.TryGetValue(test.Key, out var leftOut) ? (Disposition.Filtered, leftOut)
        : test.SkipReason is not null ? (Disposition.Skip, test.SkipReason)
        : (Disposition.Run, null);

    private sealed record SelectedStanding(string Target, Disposition Disposition, string? Reason);

    // Upstream's `collectedTests`, from what reflection found.
    private static List<CollectedTestInfo> CollectedOf(
        IReadOnlyList<(DiscoveredTest Test, string Target, Disposition Disposition, string? Reason)> plan,
        string projectRoot,
        Redactor redactor
    ) =>
        [
            .. plan.Select(entry => new CollectedTestInfo
            {
                TestId = Ids.TestId(FileOf(entry.Test), [entry.Test.Title]),
                Target = entry.Target,
                File = FileOf(entry.Test),
                Kind = entry.Test.Saves is null ? TestKind.Test : TestKind.Setup,
                Title = entry.Test.Title,
                TitlePath = [entry.Test.TypeName, entry.Test.Title],
                Tags =
                [
                    .. entry
                        .Test.Tags.Select(tag => Registry.RedactTag(tag, redactor))
                        .Distinct(StringComparer.Ordinal),
                ],
                Source = StepProgressWire.SourceOf(
                    BuildReport.ProjectSource(projectRoot, entry.Test.Source, FileOf(entry.Test))
                ),
                SerialId = entry.Test.Serial ? AttemptReport.SerialIdOf(FileOf(entry.Test)) : null,
                Disposition = entry.Disposition,
                Reason = entry.Reason,
            }),
        ];

    /// <summary>
    /// Upstream's <c>run</c> notices, which its runner says before the plan: a retry mode that will record nothing. A test framework
    /// owns retries, so the count is of the tests found by reflection that carry no retry attribute of the framework. Not ported: upstream's
    /// other notice, a target with no matching tests, since a config may declare targets this assembly's fixtures never name.
    /// </summary>
    public static void RunNotices(
        E2EConfig config,
        IReadOnlyList<DiscoveredTest> discovered,
        IReadOnlyDictionary<string, string> excluded
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(discovered);
        ArgumentNullException.ThrowIfNull(excluded);
        var fallback = HostTestFilters.DefaultTarget(config);
        var pairs = discovered
            .Where(test =>
                test.SkipReason is null && !test.Fixme && test.OffTarget is null && !excluded.ContainsKey(test.Key)
            )
            .Select(test => (Test: test, Target: RunningTarget(test, config, fallback, excluded)))
            .Where(entry => entry.Target is not null)
            .SelectMany(entry =>
                Enumerable.Repeat(
                    (entry.Target!.Trace.Mode, entry.Target.Video.Mode, entry.Test.Retries),
                    entry.Test.Saves is null ? Math.Max(1, entry.Test.Repeat) : 1
                )
            )
            .ToList();
        foreach (var message in RecordingNotices.Of(pairs, framework: true))
        {
            Notice(config.AllSecrets, new RunNotice(new RunNoticeSource(), NoticeLevel.Warning, message));
            Unshown(config.AllSecrets, "run", message);
        }
    }

    /// <summary>A failure that stopped the run before, between, or after its tests (<c>run-error</c>). The failure is the caller's to rethrow.</summary>
    public static void Failed(E2EConfig config, Exception failure)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(failure);
        try
        {
            var error = EventWire.Error(failure, config.ProjectRoot, Redactor.For(config.AllSecrets).Redact);
            lock (FailedErrors)
            {
                FailedErrors.Add(error);
            }

            RunEvents.Emit(new RunErrorEvent(error));
        }
#pragma warning disable CA1031 // Events are a courtesy: a failure to describe the failure must not hide it.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            E2E.OutputCapture.Error.WriteLine("[e2e] could not emit a run event: " + ex.Message);
        }
    }

    /// <summary>
    /// The run ended: every run this process wrote a report for is told to the reporters (<c>run-finished</c>), then each reporter's
    /// <see cref="Reporter.OnRunFinishedAsync"/> runs on it, the rows they return print, and each <see cref="Reporter.OnSummaryAsync"/> gets them. A reporter can never change the run's outcome, so a failure is one line on stderr.
    /// </summary>
    public async Task FinishAsync(TimeSpan? timeout = null, CancellationToken force = default)
    {
        if (_reporters.Count == 0 && !RunEvents.HasSubscribers && _selected is null && !HasFailedErrors())
        {
            return;
        }

        try
        {
            foreach (var finished in await ReportFile.FinishedRunsAsync().ConfigureAwait(false))
            {
                // Once the report is final, whether or not a test started: a run the filters left empty has still judged the change, and one that stopped before its tests owes them a run.
                await RecordSinceLastRunAsync(finished, force).ConfigureAwait(false);
                RunEvents.Emit(
                    new RunFinishedEvent
                    {
                        Status = finished.Status,
                        ExitCode = finished.ExitCode,
                        ReportPath = finished.ReportPath,
                        AiTracePath = finished.AiTracePath,
                        Traces = finished.Traces.Count == 0 ? null : finished.Traces,
                    }
                );
                // The run is over: what was held for a later write is told before the reporters' last hooks (upstream's `showThrough(undefined)`).
                _runnerOutput?.Release();
                RunEvents.Flush();
                PrintRunErrors(finished);
                if (_reporters.Count == 0)
                {
                    continue;
                }

                await Runner
                    .FinishReportersAsync(_reporters, finished, timeout ?? Runner.ReporterTimeout, force, _runnerOutput)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            E2E.OutputCapture.Error.WriteLine($"e2e: reporters failed: {ex.Message}");
        }

        PrintFailedErrors();
    }

    /// <summary>
    /// An interactive reporter prints run errors, and a run that stopped before its tests writes no file to read them in, so otherwise they go to stderr
    /// (upstream's <c>runner.ts</c>, after <c>run-finished</c>). Not ported: <c>quiet</c>, since the port's run has no such option.
    /// </summary>
    internal static void PrintRunErrors(FinishedRun finished)
    {
        if (RunEvents.ShowsRun)
        {
            return;
        }

        foreach (var error in finished.Report.Run.Errors)
        {
            E2E.OutputCapture.Error.Write(TerminalFormat.FailureLine(error.Code, error.Message));
            lock (FailedErrors)
            {
                FailedErrors.RemoveAll(kept => kept.Code == error.Code && kept.Message == error.Message);
            }
        }
    }

    /// <summary>
    /// The run errors <see cref="Failed"/> emitted that no report printed: a failure that stopped the run before any report file exists. Same rule as
    /// <see cref="PrintRunErrors"/>: nothing prints when a viewer shows the run.
    /// </summary>
    internal static void PrintFailedErrors()
    {
        Reports.ReportError[] kept;
        lock (FailedErrors)
        {
            kept = [.. FailedErrors];
            FailedErrors.Clear();
        }

        if (RunEvents.ShowsRun)
        {
            return;
        }

        foreach (var error in kept)
        {
            E2E.OutputCapture.Error.Write(TerminalFormat.FailureLine(error.Code, error.Message));
        }
    }

    // The target the test is counted on; null when the filters left it out there. A test no fixture placed for sure may run on any target its
    // [Targets] allow, so it is counted on the first of those it is not left out on, the planned one first.
    private static TargetConfig? RunningTarget(
        DiscoveredTest test,
        E2EConfig config,
        TargetConfig fallback,
        IReadOnlyDictionary<string, string> excluded
    )
    {
        var planned = test.Target ?? fallback;
        IEnumerable<TargetConfig> targets =
            test.Target is not null && !test.Estimated
                ? [planned]
                :
                [
                    planned,
                    .. config.Targets.Where(each =>
                        test.Scope?.Targets is not { } names || names.Contains(each.Name, StringComparer.Ordinal)
                    ),
                ];
        return targets.FirstOrDefault(each => !excluded.ContainsKey(HostTestFilters.LeftOutKey(test.Key, each.Name)));
    }

    private static bool HasFailedErrors()
    {
        lock (FailedErrors)
        {
            return FailedErrors.Count > 0;
        }
    }

    /// <summary>
    /// What the run selected, for the <c>--since-last-run</c> record to settle (.NET-only: upstream's runner holds <c>sinceLastRun</c> and
    /// <c>selectedPairs</c> itself). A run fixture calls this once the selection is made, whether or not the run has the flag.
    /// </summary>
    public void Selected(E2EConfig config, HostSelection selection)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(selection);
        _selected = (config, selection);
    }

    // Keeps `since-last-run.json` in step with the final report (upstream's `recordSinceLastRun` call in `finish`); it never fails the run.
    private async Task RecordSinceLastRunAsync(FinishedRun finished, CancellationToken force)
    {
        if (_selected is not { } chosen)
        {
            return;
        }

        var (config, selection) = chosen;

        // Only the report of this selection's own output: the process may hold the reports of other configs too.
        if (
            !string.Equals(
                Path.TrimEndingDirectorySeparator(finished.ArtifactsRoot),
                Path.TrimEndingDirectorySeparator(OutputLayout.Of(config.Output).Results),
                StringComparison.Ordinal
            )
        )
        {
            return;
        }

        if (selection.Pairs is null || selection.CollectedIds is null)
        {
            return;
        }

        var failedSkips = config.FailOnSkippedFailure
            ? ReportFile.FailedSkipIds(finished.ArtifactsRoot)
            : new HashSet<string>(StringComparer.Ordinal);
        await SinceLastRunRecord
            .RecordSinceLastRunAsync(
                OutputLayout.Of(config.Output).SinceLastRun,
                selection.SinceLastRun,
                finished.Report,
                selection.CollectedIds,
                new RunOwes(selection.Pairs, failedSkips),
                force
            )
            .ConfigureAwait(false);
    }

    /// <summary>Stops the reporters listening to the run's events.</summary>
    public void Dispose()
    {
        try
        {
            // What is held goes out while the reporters still listen.
            _runnerOutput?.Release();
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }

            _subscriptions.Clear();
        }
        finally
        {
            _runnerOutput?.Dispose();
        }
    }

    // The class a session names as its test file; a nested class is joined with `+`, as the runtime's full name does.
    private static string FileOf(DiscoveredTest test) =>
        test.Namespace.Length == 0 ? test.TypeName : test.Namespace + "." + test.TypeName;

    private static string ModelLabel(AgentConfig agent, string model) => agent.Provider + "/" + model;

    /// <summary>
    /// The reporter's <see cref="Reporter.Interactive"/>; a getter that throws is false. .NET-only guard, as <c>NameOf</c>'s: a property of a
    /// reporter of the user's must not end the run.
    /// </summary>
    internal static bool InteractiveOf(Reporter reporter)
    {
        try
        {
            return reporter.Interactive;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // A Name that throws is the reporter's fault; it must not cost the other reporters their events.
    // Upstream's `showing`: a reporter that is interactive and has an `onEvent`. A getter that throws is no viewer, as `NameOf` keeps a throwing `Name`.
    private static bool ShowsRunOf(Reporter reporter)
    {
        try
        {
            // The delegate binds the method that virtual dispatch runs, so a `new OnEvent` that hides the base one is no override.
            return reporter.Interactive
                && new Action<RunEvent>(reporter.OnEvent).Method.DeclaringType != typeof(Reporter);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string NameOf(Reporter reporter)
    {
        try
        {
            return reporter.Name;
        }
        catch (Exception)
        {
            return reporter.GetType().Name;
        }
    }
}
