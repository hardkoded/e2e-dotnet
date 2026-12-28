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
/// <see cref="Reporter.OnEvent"/> sees the run's start and the same instances run <see cref="Reporter.OnRunFinishedAsync"/> at its end.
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
    private readonly IDisposable? _output;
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
                    new RunEventSubscriber(NameOf(reporter), Handing(reporter)) { Viewer = ShowsRunOf(reporter) }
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

        _output = OutputCapture.Install();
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
        if (runEvent.Fact is OutputEvent { Target: null } said && !RunEvents.ShowsRun)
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
    /// test methods of the assembly, one per method however many cases the framework expands it to. A test the framework ignores, or a filter left out,
    /// is not counted; a test the framework cases expand, or that skips itself while it runs, is counted as the method it is. The file is the
    /// full name of the test's class, as a session names it (see <see cref="E2ESessionOptions.TestFile"/>). Each test is planned on its
    /// fixture's target (<see cref="E2EFixture.PlaceAsync"/>), else <paramref name="target"/>; one its <c>[Platforms]</c> or <c>[Targets]</c> keep
    /// off that target is filtered, as upstream's <c>standing</c> has it.
    /// </summary>
    public static void Planned(
        string target,
        IReadOnlyList<DiscoveredTest> discovered,
        IReadOnlyDictionary<string, string> excluded,
        string projectRoot
    )
    {
        ArgumentNullException.ThrowIfNull(discovered);
        ArgumentNullException.ThrowIfNull(excluded);
        static int RepeatsOf(DiscoveredTest test) =>
            test.Saves is null && test.SkipReason is null && !test.Fixme ? Math.Max(1, test.Repeat) : 1;
        var counted = discovered
            .Where(test =>
                (test.SkipReason is null || test.Fixme) && test.OffTarget is null && !excluded.ContainsKey(test.Key)
            )
            .ToList();
        var files = counted
            .GroupBy(test => (File: FileOf(test), Target: test.Target?.Name ?? target))
            .Select(group => (group.Key.File, group.Key.Target, Tests: group.Sum(RepeatsOf)))
            .ToList();
        var repeatEach = counted
            .Where(test => test.Saves is null && test.SkipReason is null && !test.Fixme)
            .Select(RepeatsOf)
            .DefaultIfEmpty(1)
            .Max();
        var total = files.Sum(file => file.Tests);
        RunEvents.Emit(new PlanEvent(total, files));
        RunEvents.Emit(
            new CollectedEvent(total, files, repeatEach, CollectedOf(target, discovered, excluded, projectRoot))
        );
    }

    // Upstream's `collectedTests`, from what reflection found.
    private static List<CollectedTestInfo> CollectedOf(
        string target,
        IReadOnlyList<DiscoveredTest> discovered,
        IReadOnlyDictionary<string, string> excluded,
        string projectRoot
    ) =>
        [
            .. discovered.Select(test =>
            {
                var filtered = excluded.GetValueOrDefault(test.Key) ?? test.OffTarget?.Reason;
                return new CollectedTestInfo
                {
                    TestId = Ids.TestId(FileOf(test), [test.Title]),
                    Target = test.Target?.Name ?? target,
                    File = FileOf(test),
                    Kind = test.Saves is null ? TestKind.Test : TestKind.Setup,
                    Title = test.Title,
                    TitlePath = [test.TypeName, test.Title],
                    Tags = [.. test.Tags.Distinct(StringComparer.Ordinal)],
                    Source = StepProgressWire.SourceOf(
                        BuildReport.ProjectSource(projectRoot, test.Source, FileOf(test))
                    ),
                    SerialId = test.Serial ? AttemptReport.SerialIdOf(FileOf(test)) : null,
                    Disposition =
                        filtered is not null ? Disposition.Filtered
                        : test.SkipReason is not null || test.Fixme ? Disposition.Skip
                        : Disposition.Run,
                    Reason = filtered ?? test.SkipReason,
                };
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
            .SelectMany(test =>
                Enumerable.Repeat(
                    ((test.Target ?? fallback).Trace.Mode, (test.Target ?? fallback).Video.Mode, test.Retries),
                    test.Saves is null ? Math.Max(1, test.Repeat) : 1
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
    /// <see cref="Reporter.OnRunFinishedAsync"/> runs on it and the rows they return print. A reporter can never change the run's outcome, so a failure is one line on stderr.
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

                var fileRows = await Runner
                    .WriteReportFilesAsync(
                        _reporters,
                        finished,
                        timeout ?? Runner.ReporterTimeout,
                        force,
                        _runnerOutput
                    )
                    .ConfigureAwait(false);
                var rows = fileRows.Concat(
                    await Runner
                        .RunReportersAsync(
                            _reporters,
                            finished,
                            timeout ?? Runner.ReporterTimeout,
                            force,
                            _runnerOutput
                        )
                        .ConfigureAwait(false)
                );
                // What the hooks left unfinished prints ahead of their rows.
                _runnerOutput?.Release();
                foreach (var row in rows)
                {
                    E2E.OutputCapture.Out.WriteLine($"{row.Label}  {row.Text}");
                }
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
            try
            {
                // What is held goes out while the reporters still listen, and the capture stays for what they print as they are told of it.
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
        finally
        {
            _output?.Dispose();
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
