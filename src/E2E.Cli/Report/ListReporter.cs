// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text.Json;
using E2E.Reports;

namespace E2E.Cli.Report;

/// <summary>Where the list reporter writes (upstream's <c>ListReporterOutput</c>).</summary>
internal interface IListReporterOutput
{
    void Write(string line);

    /// <summary>Raw control write for live window rendering (upstream's optional <c>raw</c>); null to disable it.</summary>
    Action<string>? Raw => null;
}

/// <summary>Options of a <see cref="ListReporter"/> (upstream's <c>ListReporterOptions</c>).</summary>
internal sealed record ListReporterOptions
{
    /// <summary>Paint the live window; defaults to whether the console is a terminal. Only an output with a <see cref="IListReporterOutput.Raw"/> channel paints.</summary>
    public bool? Live { get; init; }

    /// <summary>Emit ANSI colors; defaults to whether the console is a terminal and <c>NO_COLOR</c> is unset.</summary>
    public bool? Colors { get; init; }

    /// <summary>Redacts the text a code frame prints, when the run has secrets; null leaves code frame lines as they are.</summary>
    public Func<string, string>? Redact { get; init; }
}

/// <summary>
/// Renders the run's event stream as the CLI's human-readable output (upstream's <c>report/list.ts</c>). The reporter is one sink on
/// the run's single event spine, so it can only show what every other sink receives.
/// <para>
/// Ported: the run header, the setup steps (a process prints once it is ready, with its wait), a file block per file with its test lines, the <c>Failed Tests</c> and
/// <c>Skipped After Failure</c> sections with their evidence rows, the run
/// errors, and the summary rows (<c>Test Files</c>, <c>Tests</c>, <c>AI</c>, <c>Cache</c>, <c>Repeats</c>, <c>Warnings</c>, <c>Errors</c>,
/// <c>Start at</c>, <c>Duration</c>, <c>Report</c>, <c>Traces</c>, <c>Screenshots</c>, <c>AI trace</c>), a test's console output, and the live window
/// (<see cref="LiveWindow"/> and <see cref="RunningTree"/>). Without a live window each finished agent step prints at once and a test prints as it
/// finishes; with one, the steps wait under their test in the file block. A failure also prints its code frame and its video rows. An exploration
/// (<see cref="ExploreEvent"/>) shows as its <see cref="ExploreView"/>: its own rows in the live window, its record and findings at the end. Not ported:
/// serial groups.
/// </para>
/// </summary>
internal sealed partial class ListReporter
{
    /// <summary>Indentation under a badge line, matching vitest's banner padding.</summary>
    private const string BadgePadding = "      ";

    private const string FDown = "↓";

    private const string FRight = "→";

    /// <summary>Indentation of the <c>→ first error line</c> under a failed test in a file block.</summary>
    private const int ErrorGlanceIndent = 7;

    /// <summary>Indentation of a test row and of a streamed step line (upstream's <c>TEST_INDENT</c>).</summary>
    private const string TestIndent = "   ";

    /// <summary>Indentation of a replay notice under its test (upstream's <c>STEP_INDENT</c>).</summary>
    private const string StepIndent = "     ";

    /// <summary>How many <c>screen.screenshot</c> files the summary names before it counts the rest.</summary>
    private const int ShownScreenshots = 10;

    private readonly IListReporterOutput _output;

    /// <summary>.NET-only: held while an event is handled and while the live window's timer repaints, since those are different threads.</summary>
    private readonly object _gate = new();

    private readonly LiveWindow _window;
    private readonly RunningTree _tree;

    /// <summary>Whether a live window paints; without one, finished steps stream permanently (upstream's <c>live</c>).</summary>
    private readonly bool _live;

    /// <summary>The redactor a code frame's lines pass through, when the run has secrets.</summary>
    private readonly Func<string, string>? _redact;

    /// <summary>The stream and source of the output line printed last, while nothing else printed since (upstream's <c>lastOutput</c>).</summary>
    private string? _lastOutput;

    /// <summary>Output not yet ended by a newline, by stream and source: a line written in pieces prints once whole (upstream's <c>pendingOutput</c>).</summary>
    private readonly Dictionary<string, PendingOutput> _pendingOutput = new(StringComparer.Ordinal);
    private readonly Colors _pc;
    private readonly TimeProvider _time;
    private readonly string _separator;
    private string? _projectRoot;
    private string? _artifactsRoot;

    /// <summary>Selected targets in declaration order; decides each badge's color.</summary>
    private IReadOnlyList<string> _targets = [];

    /// <summary>When the run was launched (<c>run-started</c>): what a run that never reached <c>plan</c> reports.</summary>
    private DateTimeOffset _launchedAt;

    /// <summary>When the run began executing (<c>plan</c>): the summary's <c>Start at</c> and the origin of <c>Duration</c>.</summary>
    private DateTimeOffset? _startedAt;

    /// <summary>File groups keyed by target and file, in first-seen order.</summary>
    private readonly Dictionary<(string Target, string File), FileGroup> _groups = [];
    private readonly List<FileGroup> _groupOrder = [];
    private readonly List<Failure> _failures = [];

    /// <summary>The tests a test filter left out, for the <c>Left out</c> row (upstream's <c>leftOut</c>).</summary>
    private readonly List<(string TestId, string? Filter)> _leftOut = [];

    /// <summary>The first cleanup failure of each test whose cleanup failed, for the <c>Cleanup</c> row (upstream's <c>cleanupFailures</c>).</summary>
    private readonly List<(string Title, ReportError Error)> _cleanupFailures = [];

    /// <summary>The <c>Failed</c> rows <see cref="Rows"/> prints last (upstream's <c>closingRows</c>).</summary>
    private List<string> _closingRows = [];

    /// <summary>Pairs that have started and whose result is still to come, by <see cref="PairKey"/> (upstream's <c>pairs</c>).</summary>
    private readonly Dictionary<string, RunningTest> _pairs = new(StringComparer.Ordinal);

    // A serial group waits here until each of its members' results has read its details.
    private readonly Dictionary<string, (ReportSerialGroup Group, int Remaining)> _pendingSerial = new(
        StringComparer.Ordinal
    );

    /// <summary>The model and agent the header names, which a recording's model is compared with (upstream's <c>configuredModel</c>).</summary>
    private ConfiguredModel? _configuredModel;

    /// <summary>Skipped tests that followed a failure, for the <c>Skipped After Failure</c> section and the <c>Warnings</c> row.</summary>
    private readonly List<Failure> _skippedFailures = [];

    /// <summary>Every finished test's run, for the <c>Repeats</c> summary of a <c>--repeat-each</c> run.</summary>
    private readonly List<(string Key, string Label, RepeatRun Run)> _runs = [];

    /// <summary>Run-level errors, printed once at the end.</summary>
    private readonly List<ReportError> _errors = [];

    private bool _interrupted;

    /// <summary>The setup steps in flight, ticking in the live window in the order they started (upstream's <c>inFlight</c>).</summary>
    private readonly OrderedDictionary<SetupStep, SetupInFlight> _inFlight = [];

    /// <summary>Since when the service processes in flight are not counted into <c>_startupMs</c> yet (upstream's <c>startupSince</c>).</summary>
    private long _startupSince;

    /// <summary>The time waited for service and app processes, counting time two start at once only once, split out of the summary's <c>Duration</c> (upstream's <c>startupMs</c>).</summary>
    private long _startupMs;
    private readonly Format.AiUsage _runUsage = Format.EmptyUsage();
    private readonly Dictionary<string, int> _runModels = new(StringComparer.Ordinal);
    private readonly Format.CacheTally _runCache = Format.EmptyCacheTally();

    /// <summary>Report-relative paths of every <c>screen.screenshot</c> file, in result order, for the <c>Screenshots</c> row.</summary>
    private readonly List<string> _screenshots = [];

    /// <summary>The configured models as the header names them; the summary's <c>AI</c> row names the models the steps reported instead.</summary>
    private string? _models;

    /// <summary>
    /// The exploration an <c>e2e explore</c> run reports through <see cref="ExploreEvent"/>; while present, its view stands in for the one synthetic
    /// test's file block, live rows, failure entry, and test counters.
    /// </summary>
    private ExploreView? _explore;

    /// <summary>The target the exploration's test started on, kept past the test's end for the record.</summary>
    private string? _exploredTarget;

    public ListReporter(
        IListReporterOutput? output = null,
        ListReporterOptions? options = null,
        TimeProvider? timeProvider = null
    )
    {
        _output = output ?? DefaultOutput;
        _time = timeProvider ?? TimeProvider.System;
        _live = (options?.Live ?? !Console.IsOutputRedirected) && _output.Raw is not null;
        _pc = new Colors(
            options?.Colors
                ?? (
                    _live
                    || (
                        !Console.IsOutputRedirected
                        && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"))
                    )
                )
        );
        _separator = _pc.Dim(" > ");
        _redact = options?.Redact;
        _launchedAt = _time.GetLocalNow();
        _tree = new RunningTree(_pc, Badge);
        _window = new LiveWindow(_live ? _output.Raw : null, RenderWindow, _time, _gate);
    }

    /// <summary>The reporter as an event sink: one dispatch per fact (upstream's <c>handle</c>).</summary>
    public void Handle(RunEventFact fact)
    {
        lock (_gate)
        {
            Dispatch(fact);
        }
    }

    private void Dispatch(RunEventFact fact)
    {
        switch (fact)
        {
            case RunStartedEvent started:
                RunStarted(started);
                break;
            case PlanEvent plan:
                Plan(plan);
                break;
            case NoticeEvent notice:
                foreach (var running in _inFlight.Values)
                {
                    if (Narrates(notice.Source, running.Step))
                    {
                        running.Narrated = true;
                    }
                }

                Print(
                    _pc.Dim("ℹ")
                        + " "
                        + Format.Bounded(
                            ReportFormat.NoticeLine(new RunNotice(notice.Source, notice.Level, notice.Message))
                        )
                );
                break;
            case SetupEvent setup:
                Setup(setup);
                break;
            case TestStartedEvent started:
                TestStarted(started);
                break;
            case StepProgressEvent step:
                Step(step);
                break;
            case OutputEvent output:
                if (output.Target is { } target)
                {
                    TestOutput(output, target);
                }
                else
                {
                    ProcessOutput(output.Stream, output.Text);
                }

                break;
            case TestFinishedEvent finished:
                TestFinished(finished.Result);
                break;
            case SerialGroupEvent serial:
                SerialGroup(serial);
                break;
            case ExploreEvent explore:
                ExploreProgress(explore.Progress);
                break;
            case RunErrorEvent error:
                _errors.Add(ErrorOf(error.Error));
                // A setup step that fails ends as a run error, with no `finished`.
                _inFlight.Clear();
                _window.Redraw();
                break;
            case RunInterruptedEvent interrupted:
                RunInterrupted(interrupted);
                break;
            case RunStoppedEvent stopped:
                Print(
                    _pc.Yellow(
                        $"stopped after {stopped.Failures} {(stopped.Failures == 1 ? "failure" : "failures")} (--max-failures {stopped.Limit}): the running tests end as interrupted, the rest are skipped"
                    )
                );
                break;
            case RunFinishedEvent finished:
                RunFinished(finished);
                break;
        }
    }

    /// <summary>Prints the rows reporters resolved with under the summary, in the summary's layout, then the run's <c>Failed</c> rows: the caller invokes this last, so they close the output.</summary>
    public void Rows(IReadOnlyList<(string Label, string Text)> rows)
    {
        lock (_gate)
        {
            PrintBlock([
                .. rows.Select(row => Format.PadTitle(_pc, Format.Bounded(row.Label)) + Format.Bounded(row.Text)),
            ]);
            PrintBlock(_closingRows);
            _closingRows = [];
        }
    }

    /// <summary>Prints <paramref name="lines"/>, then a blank line; nothing for none.</summary>
    private void PrintBlock(IReadOnlyList<string> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        foreach (var line in lines)
        {
            Print(line);
        }

        Print(string.Empty);
    }

    /// <summary>Writes one permanent line without disturbing the live window.</summary>
    private void Print(string line)
    {
        _lastOutput = null;
        _window.Erase();
        _output.Write(line);
        _window.Logged(line);
        _window.Redraw();
    }

    /// <summary>The clock the running tree ticks by, in milliseconds (upstream's <c>Date.now()</c>).</summary>
    private long NowMs() => _time.GetUtcNow().ToUnixTimeMilliseconds();

    /// <summary>A text-writing pair's pending output: its heading, the pair that wrote it, and the unfinished fragment.</summary>
    private sealed class PendingOutput(string heading, string? pair)
    {
        public string Heading { get; } = heading;

        public string? Pair { get; } = pair;

        public string Fragment { get; set; } = string.Empty;
    }

    /// <summary>
    /// Text a test wrote to stdout or stderr, printed above the live window under a <c>stdout | file › title</c> heading, as vitest does.
    /// Writes that follow one another from the same source share one heading; any other line in between brings it back. A write carries any
    /// piece of a line, so only lines a newline has ended print; the rest waits for the next write, the test's result, or the end of the run
    /// (upstream's <c>testOutput</c>).
    /// </summary>
    private void TestOutput(OutputEvent output, string target)
    {
        var pair = output.Pair is { } writer ? PairKey(writer.TestId, writer.Agent, target, writer.Repeat) : null;
        var running = pair is null ? null : _pairs.GetValueOrDefault(pair);
        var source = running is null
            ? Badge(target)
            : $"{Badge(running.Group.Target)} {Format.Bounded(running.Group.File)}{_separator}{running.Title}";
        SourcedOutput(output.Stream, source, pair, output.Text);
    }

    /// <summary>
    /// Text user code wrote in the runner's own process, printed like a test's output under a <c>stdout | runner</c> heading (upstream's
    /// <c>processOutput</c>). The runner hands it here already redacted, only while this reporter shows the run.
    /// </summary>
    public void ProcessOutput(OutputStream stream, string text)
    {
        lock (_gate)
        {
            SourcedOutput(stream, _pc.Dim("runner"), null, text);
        }
    }

    /// <summary>Prints what <see cref="ProcessOutput"/> left unfinished: the runner hands nothing more once the run's events are all dispatched (upstream's <c>endProcessOutput</c>).</summary>
    public void EndProcessOutput()
    {
        lock (_gate)
        {
            FlushOutput();
        }
    }

    /// <summary>Prints the lines <paramref name="text"/> ends under the heading of <paramref name="stream"/> and <paramref name="source"/>, holding the unfinished rest (upstream's <c>sourcedOutput</c>).</summary>
    private void SourcedOutput(OutputStream stream, string source, string? pair, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        var key = $"{stream}\0{source}";
        if (!_pendingOutput.TryGetValue(key, out var entry))
        {
            var name = stream == OutputStream.Stderr ? "stderr" : "stdout";
            var label = stream == OutputStream.Stderr ? _pc.Yellow(name) : _pc.Dim(name);
            entry = new PendingOutput($"{label} {_pc.Dim("|")} {source}", pair);
            _pendingOutput[key] = entry;
        }

        var lines = (entry.Fragment + text).Split('\n');
        entry.Fragment = lines[^1];
        if (entry.Fragment.Length == 0)
        {
            _pendingOutput.Remove(key);
        }

        PrintOutput(key, entry.Heading, lines[..^1]);
    }

    /// <summary>Prints finished output lines under their heading, unless the heading is the one printed last (upstream's <c>printOutput</c>).</summary>
    private void PrintOutput(string key, string heading, IReadOnlyList<string> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        if (_lastOutput != key)
        {
            Print(heading);
        }

        foreach (var line in lines)
        {
            Print(Format.Bounded(line));
        }

        _lastOutput = key;
    }

    /// <summary>Prints the unfinished output of <paramref name="pair"/>, or of every source when null (upstream's <c>flushOutput</c>).</summary>
    private void FlushOutput(string? pair = null)
    {
        foreach (var (key, entry) in _pendingOutput.ToList())
        {
            if (pair is not null && entry.Pair != pair)
            {
                continue;
            }

            _pendingOutput.Remove(key);
            PrintOutput(key, entry.Heading, [entry.Fragment]);
        }
    }

    /// <summary>
    /// The identity of one pair across <c>test-started</c>, <c>step</c>, and <c>test-finished</c>: a test runs once per agent it is pinned to, on
    /// each target, and once per <c>--repeat-each</c> run (upstream's <c>pairKey</c>).
    /// </summary>
    private static string PairKey(string testId, string agent, string target, int repeat) =>
        $"{testId}@{agent}@{target}@{repeat}";

    private string TitledAs(string title, string agent, int repeat)
    {
        var bare = Format.Bounded(title) + (repeat == 0 ? string.Empty : _pc.Dim(Format.RepeatSuffix(repeat)));
        return agent == "default" ? bare : bare + " " + _pc.Dim($"[{Format.Bounded(agent)}]");
    }

    /// <summary>A target's colored badge, <c>|web|</c> when colors are off (vitest's convention).</summary>
    private string Badge(string target)
    {
        var name = Format.Bounded(target);
        if (!_pc.Enabled)
        {
            return $"|{name}|";
        }

        var index = Math.Max(0, IndexOfTarget(target));
        return _pc.Black(_pc.BgBright(index, $" {name} "));
    }

    private int IndexOfTarget(string target)
    {
        for (var i = 0; i < _targets.Count; i++)
        {
            if (_targets[i] == target)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>A path relative to the project root when inside it, else as given.</summary>
    private string DisplayPath(string target)
    {
        var inside =
            _projectRoot is not null
            && target.StartsWith(_projectRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        return Format.Bounded(inside ? Path.GetRelativePath(_projectRoot!, target) : target);
    }

    private FileGroup Group(string file, string target)
    {
        if (!_groups.TryGetValue((target, file), out var group))
        {
            group = new FileGroup(file, target);
            _groups[(target, file)] = group;
            _groupOrder.Add(group);
        }

        return group;
    }

    private void RunStarted(RunStartedEvent started)
    {
        _projectRoot = started.ProjectRoot;
        _artifactsRoot = started.ArtifactsRoot;
        _targets = started.Targets;
        _launchedAt = _time.GetLocalNow();
        _configuredModel = started.Model is { } configured
            ? new ConfiguredModel(configured, started.Agents?.FirstOrDefault() ?? "default")
            : null;
        var version = typeof(ListReporter)
            .Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0]
            ?? "0.0.0";
        Print(string.Empty);
        Print(
            $"{_pc.Bold(_pc.Black(_pc.Cyan(" RUN ")))} {_pc.Cyan($"e2e v{version}")} {_pc.Gray(started.ProjectRoot)}"
        );
        List<string> details = [$"run {started.RunId}", $"targets: {string.Join(", ", started.Targets)}"];
        if (started.Agents is { } agents)
        {
            details.Add(
                $"{(agents.Count == 1 ? "agent" : "agents")}: {string.Join(", ", agents.Select(Format.Bounded))}"
            );
        }

        if (started.Ci is not null)
        {
            details.Add("CI");
        }

        Print(BadgePadding + _pc.Dim(string.Join(" · ", details)));
        if (started.Model is { } model)
        {
            _models = Format.Bounded(model);
            if (started.Judge is { } judge)
            {
                _models += " · judge " + Format.Bounded(judge);
            }

            Print(BadgePadding + _pc.Dim("model " + _models));
        }

        Print(string.Empty);
        _window.Start();
    }

    /// <summary>
    /// The plan is settled once collection and every target's setup are done, so its arrival is when the run starts executing and the clock
    /// starts: a browser downloaded moments earlier is not on it.
    /// </summary>
    private void Plan(PlanEvent plan)
    {
        _startedAt = _time.GetLocalNow();
        foreach (var planned in plan.Files)
        {
            Group(planned.File, planned.Target).Planned = planned.Tests;
        }

        _window.Redraw();
    }

    /// <summary>Acknowledged immediately, so a bounded teardown is not mistaken for a hang.</summary>
    private void RunInterrupted(RunInterruptedEvent interrupted)
    {
        _interrupted = true;
        var during =
            _inFlight.Count == 0
                ? null
                : string.Join(" and ", _inFlight.Values.Select(step => $"{step.Verb} {step.Subject}"));
        Print(
            _pc.Yellow(
                interrupted.Mode == InterruptMode.Forced ? "interrupted again: tearing every worker down now"
                : during is null ? "interrupted: stopping the running test and tearing down (interrupt again to force)"
                : $"interrupted while {during}: tearing down (interrupt again to force)"
            )
        );
    }

    /// <summary>
    /// The setup stretch before any test: the steps in flight tick in the live window; a finished process prints once with its wait, a finished collection, provisioning, or filter only when
    /// it narrated, and a filter that failed or timed out in yellow and never checked off. The process waits sum into the summary's startup split.
    /// </summary>
    private void Setup(SetupEvent setup)
    {
        var (verb, subject, done) = SetupWording(setup.Step);
        var process = setup.Step is ServiceSetupStep;
        var now = NowMs();
        if (setup.State == SetupState.Started)
        {
            if (process && !_inFlight.Values.Any(step => step.Step is ServiceSetupStep))
            {
                _startupSince = now;
            }

            _inFlight[setup.Step] = new SetupInFlight(setup.Step, verb, subject, now);
            _window.Redraw();
            return;
        }

        var known = _inFlight.TryGetValue(setup.Step, out var started);
        var narrated = started?.Narrated ?? false;
        _inFlight.Remove(setup.Step);
        if (process)
        {
            _startupMs += known ? Math.Max(0, now - _startupSince) : setup.DurationMs;
            _startupSince = now;
        }

        if (!process && !narrated)
        {
            _window.Redraw();
            return;
        }

        var time = Format.FormatTime(TimeSpan.FromMilliseconds(setup.DurationMs));
        if (setup.Outcome is { } outcome)
        {
            Print(
                $" {_pc.Yellow(Format.Cross)} {subject} {_pc.Yellow($"{(outcome == SetupOutcome.TimedOut ? "timed out" : "failed")} {time}")}"
            );
            return;
        }

        Print($" {_pc.Green(Format.Check)} {subject} {_pc.Dim($"{done} {time}")}");
    }

    // Whether a notice from this source narrates the step in flight, which then prints a done line (upstream's `narrates`).
    private static bool Narrates(NoticeSource source, SetupStep step) =>
        step switch
        {
            PrepareSetupStep prepare => source is PrepareNoticeSource from && from.Target == prepare.Target,
            FilterSetupStep filter => source is FilterNoticeSource from
                && (from.Name is null || from.Name == filter.Name),
            _ => true,
        };

    /// <summary>How one setup step is phrased (upstream's <c>setupWording</c>): the verb and subject while it runs, and the word for its completion.</summary>
    private static (string Verb, string Subject, string Done) SetupWording(SetupStep step) =>
        step switch
        {
            CollectSetupStep => ("collecting", "tests", "collected"),
            FilterSetupStep filter => ("running", $"filter \"{Format.Bounded(filter.Name)}\"", "done"),
            PrepareSetupStep prepare => (
                "preparing",
                $"{Format.Bounded(prepare.Engine)} engine for target \"{Format.Bounded(prepare.Target)}\"",
                "prepared"
            ),
            ServiceSetupStep service => ("starting", Format.Bounded(service.Label), "ready"),
            _ => throw new ArgumentOutOfRangeException(nameof(step)),
        };

    /// <summary>
    /// Upstream's <c>passingRunSteps</c>: the steps a passed or flaky result counts as not saved, its latest passing run's, since a retry
    /// may have saved what an earlier attempt did not.
    /// </summary>
    private static IReadOnlyList<StepRecord> PassingRunSteps(IReadOnlyList<ReportAttempt> runs, bool passed) =>
        passed ? runs.LastOrDefault(run => run.Status == E2E.Internal.AttemptStatus.Passed)?.Steps ?? [] : [];

    /// <summary>A finished test as the list reporter reads it: the event's identity and the port's own record of the result.</summary>
    private sealed record Finished(
        TestIdentity Test,
        (string Name, string Platform) Target,
        string ResultId,
        string Agent,
        int Repeat,
        ResultStatus Status,
        ReportSkip? Skip,
        IReadOnlyList<ReportAttempt> Attempts,
        ReportResult Record
    );

    private static Finished Recorded(RunEventResult published)
    {
        var record = published.Recorded
            ?? throw new ArgumentException(
                "The list reporter renders the port's own record of a result, which only a producer in this process sets.",
                nameof(published)
            );
        return new Finished(
            published.Test,
            published.Target,
            published.ResultId,
            published.Agent,
            published.Repeat,
            record.Status,
            record.Skip,
            record.Attempts,
            record
        );
    }

    /// <summary>Holds a serial group until each of its members' results has read its details (upstream's <c>serialGroup</c>).</summary>
    private void SerialGroup(SerialGroupEvent published)
    {
        // An event built from the public members alone has no record to render from: its members print with empty details, as for a group that never arrived.
        if (published.Recorded is not { } group)
        {
            return;
        }

        _pendingSerial[group.Id] = (group, group.MemberTestIds.Count);
    }

    /// <summary>
    /// The details behind one result. A serial member's come from its group; a group that never arrived (a stream out of contract) leaves them
    /// empty rather than failing the run (upstream's <c>detailsOf</c>).
    /// </summary>
    private ResultDetails DetailsOf(Finished result, bool passed, ConfiguredModel? configured)
    {
        if (result.Record.SerialGroupId is not { } groupId)
        {
            return DetailsOf(result.Attempts, passed, configured);
        }

        if (!_pendingSerial.TryGetValue(groupId, out var pending))
        {
            return DetailsOf([], passed, configured);
        }

        if (pending.Remaining <= 1)
        {
            _pendingSerial.Remove(groupId);
        }
        else
        {
            _pendingSerial[groupId] = (pending.Group, pending.Remaining - 1);
        }

        return SerialMemberDetails(pending.Group, result.Test.Id, passed, configured);
    }

    /// <summary>
    /// Details of one serial member, read from its group: member results carry no attempts of their own. Duration and usage sum over every group attempt
    /// the member ran in. The error is the member's own from the last attempt; a member that attempt never ran (skipped, or absent after a launch
    /// failure) inherits the attempt's error, since that is what stopped it (upstream's <c>serialMemberDetails</c>).
    /// </summary>
    private static ResultDetails SerialMemberDetails(
        ReportSerialGroup group,
        string testId,
        bool passed,
        ConfiguredModel? configured
    )
    {
        var runs = group
            .Attempts.Select(attempt =>
                (Attempt: attempt, Member: attempt.Members.FirstOrDefault(member => member.TestId == testId))
            )
            .ToList();
        var last = runs.LastOrDefault(run => run.Attempt.Status != E2E.Internal.AttemptStatus.Interrupted);
        if (last.Attempt is null && runs.Count > 0)
        {
            last = runs[^1];
        }

        var own = last.Member;
        var neverRan = own is null || own.Status == E2E.Internal.AttemptStatus.Skipped;
        var steps = runs.Select(run => (IEnumerable<StepRecord>)(run.Member?.Steps ?? [])).ToList();
        IReadOnlyList<StepRecord> passingSteps = passed
            ? runs.LastOrDefault(run => run.Member?.Status == E2E.Internal.AttemptStatus.Passed).Member?.Steps ?? []
            : [];
        return new ResultDetails
        {
            DurationMs = runs.Sum(run => run.Member?.DurationMs ?? 0),
            Usage = Format.StepsUsage(steps),
            Models = Format.StepsModelTally(steps),
            Cache = WithNotSaved(Format.StepsCacheTally(steps), passingSteps),
            Error = own?.Error ?? (neverRan ? last.Attempt?.Error : null),
            // The group's recording covers every member, so a failed member points at it.
            Videos =
            [
                .. group
                    .Attempts.SelectMany(attempt => attempt.Artifacts)
                    .Where(artifact => artifact.Kind == "video")
                    .Select(artifact => artifact.Url ?? artifact.Path)
                    .OfType<string>(),
            ],
            Screenshots =
            [
                .. runs.SelectMany(run => RequestedScreenshots(run.Member?.Steps ?? [], run.Attempt.Artifacts)),
            ],
            Failure = own?.Failure,
            ScreenPath = own is null ? null : ScreenPathOf(own.Failure, last.Attempt?.Artifacts),
            AppLog = AppLogSummaryOf(own?.AppLog ?? []),
            // The member's own and the shared session's, never another member's.
            CleanupErrors =
            [
                .. ReportRecords.CleanupErrorsOf(
                    runs.Select(run =>
                        (
                            run.Attempt.Cleanup,
                            (IReadOnlyList<ReportError>)
                                [.. run.Member?.SecondaryErrors ?? [], .. run.Attempt.SecondaryErrors]
                        )
                    )
                ),
            ],
            SkipReason = neverRan ? null : own!.Skip?.Reason,
            Replays = ListSteps.ReplayNotices(steps.Select(each => (IReadOnlyList<StepRecord>)[.. each]), configured),
        };
    }

    /// <summary>The details of an ordinary result: summed over its attempts, the error from the told one.</summary>
    private static ResultDetails DetailsOf(
        IReadOnlyList<ReportAttempt> attempts,
        bool passed,
        ConfiguredModel? configured
    )
    {
        var steps = attempts.Select(attempt => (IEnumerable<StepRecord>)attempt.Steps).ToList();

        // A retry the run interrupted tells nothing; the failure before it is the verdict.
        var told = attempts.LastOrDefault(attempt => attempt.Status != E2E.Internal.AttemptStatus.Interrupted)
            ?? attempts.LastOrDefault();
        return new ResultDetails
        {
            DurationMs = attempts.Sum(attempt => attempt.DurationMs),
            Usage = Format.StepsUsage(steps),
            Models = Format.StepsModelTally(steps),
            Cache = WithNotSaved(Format.StepsCacheTally(steps), PassingRunSteps(attempts, passed)),
            Error = told?.Error,
            Screenshots = [.. attempts.SelectMany(attempt => RequestedScreenshots(attempt.Steps, attempt.Artifacts))],
            Failure = told?.Failure,
            ScreenPath = ScreenPathOf(told?.Failure, told?.Artifacts),
            Videos = VideoPaths(attempts),
            AppLog = AppLogSummaryOf(told?.AppLog ?? []),
            CleanupErrors = [.. ReportRecords.CleanupErrorsOf(attempts)],
            SkipReason = told?.Status == E2E.Internal.AttemptStatus.Skipped ? null : told?.Skip?.Reason,
            Replays = ListSteps.ReplayNotices(attempts.Select(attempt => attempt.Steps), configured),
        };
    }

    private static Format.CacheTally WithNotSaved(Format.CacheTally counts, IReadOnlyList<StepRecord> steps)
    {
        counts.NotSaved = Format.NotSavedCount(steps);
        return counts;
    }

    /// <summary>Where each video these attempts kept is, in order: a report-relative path, or the URL of one a hosted service keeps (upstream's <c>videoPaths</c>).</summary>
    private static List<string> VideoPaths(IReadOnlyList<ReportAttempt> attempts) =>
        [
            .. attempts
                .SelectMany(attempt => attempt.Artifacts)
                .Where(artifact => artifact.Kind == "video")
                .Select(artifact => artifact.Url ?? artifact.Path)
                .OfType<string>(),
        ];

    /// <summary>The report path of the screen text a failure's evidence points at (upstream's <c>failureOf</c>).</summary>
    private static string? ScreenPathOf(FailureEvidence? failure, IReadOnlyList<ReportArtifact>? artifacts) =>
        failure?.Screen is { } screenId ? artifacts?.FirstOrDefault(artifact => artifact.Id == screenId)?.Path : null;

    /// <summary>Report-relative paths of the screenshots the <c>screen.screenshot</c> and <c>locator.screenshot</c> steps among <paramref name="steps"/> attached, in step order (upstream's <c>requestedScreenshots</c>).</summary>
    private static IEnumerable<string> RequestedScreenshots(
        IReadOnlyList<StepRecord> steps,
        IReadOnlyList<ReportArtifact> artifacts
    ) =>
        steps
            .Where(step => step.Api is "screen.screenshot" or "locator.screenshot")
            .SelectMany(step => step.Artifacts)
            .Select(id =>
                artifacts.FirstOrDefault(artifact => artifact.Id == id && artifact.Kind == "screenshot")?.Path
            )
            .OfType<string>();

    /// <summary>What went wrong in the app log, or null when nothing did (upstream's <c>appLogSummary</c>).</summary>
    private static AppLogSummary? AppLogSummaryOf(IReadOnlyList<AppLogRecord> appLog)
    {
        var appErrors = FailureText.AppErrorsOf(appLog);
        var errors = appErrors.Count;
        var warnings = appLog.Count(entry => entry.Level == AppLogLevel.Warning);
        List<string> parts = [];
        if (errors > 0)
        {
            parts.Add($"{errors} {(errors == 1 ? "error" : "errors")}");
        }

        if (warnings > 0)
        {
            parts.Add($"{warnings} {(warnings == 1 ? "warning" : "warnings")}");
        }

        return parts.Count == 0 ? null : new AppLogSummary(string.Join(", ", parts), appErrors);
    }

    /// <summary>A pair began executing: show it in the live window. A later start of the same pair keeps the steps it had (upstream's <c>testStarted</c>).</summary>
    private void TestStarted(TestStartedEvent started)
    {
        if (started.SerialId is not null)
        {
            foreach (var test in _pairs.Values)
            {
                var sameRun =
                    test.Group.Target == started.Target && test.Agent == started.Agent && test.Repeat == started.Repeat;
                if (test.SerialId == started.SerialId && sameRun)
                {
                    test.Executing = false;
                }
            }
        }

        var key = PairKey(started.TestId, started.Agent, started.Target, started.Repeat);
        _pairs[key] = new RunningTest(
            Group(started.File, started.Target),
            started.SerialId,
            started.Agent,
            started.Repeat,
            TitledAs(started.Title, started.Agent, started.Repeat),
            NowMs(),
            _pairs.GetValueOrDefault(key)?.Steps ?? []
        );
        _window.Redraw();
    }

    /// <summary>
    /// Tracks step progress of a running pair. With a live window the pair's finished agent steps accumulate under its row there and print once,
    /// nested under its line, when the file block prints - so every name appears exactly once in the scrollback. Without a window (CI logs)
    /// nothing is transient, so each finished agent step prints at once, prefixed with its test. Deterministic steps are fast and many, so they
    /// only ever show in the live window (upstream's <c>step</c>).
    /// </summary>
    private void Step(StepProgressEvent step)
    {
        if (!_pairs.TryGetValue(PairKey(step.TestId, step.Agent, step.Target, step.Repeat), out var running))
        {
            return;
        }

        var progress = step.Progress;
        // A stream without identity has one step open at a time, as before identity existed.
        var stepId = progress.Identity?.StepId ?? string.Empty;
        var open = running.Open.GetValueOrDefault(stepId);
        switch (progress.Phase)
        {
            case Reports.StepProgressPhase.Start:
            {
                var attemptIndex = progress.Identity?.AttemptIndex;
                if (attemptIndex < running.AttemptIndex)
                {
                    break;
                }

                running.AttemptIndex = attemptIndex;
                running.Open.Remove(stepId);
                var parent = running.Open.GetValueOrDefault(progress.Identity?.ParentStepId ?? string.Empty);
                var kind = progress.Kind ?? Reports.StepKind.Agent;
                var call = new StepCall(
                    progress.Api,
                    progress.Label ?? string.Empty,
                    progress.Identity?.Actor,
                    kind,
                    progress.Identity is { } identity
                        ? [.. parent?.Path ?? [attemptIndex ?? 0], identity.StepIndex]
                        : null,
                    parent is null ? [] : [.. parent.Groups, parent.Label]
                );
                running.Open[stepId] = new CurrentStep(call);
                if (kind == Reports.StepKind.Step)
                {
                    List(running, new ListedStep(call, null));
                }

                _window.Redraw();
                break;
            }
            case Reports.StepProgressPhase.Event:
            {
                if (progress.Event is { } counted)
                {
                    _explore?.Action(counted);
                }

                if (open is not { } current)
                {
                    break;
                }

                // The event ends whatever was announced; until the next announcement the model has the turn. A request the app
                // makes of its own accord ends nothing.
                var announced = progress.Event?.Kind != Reports.StepEventKind.Network && current.Activity is not null;
                if (announced)
                {
                    current.Activity = null;
                }
                var shown = progress.Event is { } stepEvent && ListModel.IsShownEvent(stepEvent);
                if (shown)
                {
                    current.Events.Add(progress.Event!);
                }

                if (shown || announced)
                {
                    _window.Redraw();
                }

                break;
            }

            case Reports.StepProgressPhase.Activity:
                if (open is { } announcing)
                {
                    announcing.Activity = progress.Activity;
                    _window.Redraw();
                }

                break;
            case Reports.StepProgressPhase.Replay:
                if (open is { } replaying)
                {
                    replaying.Replaying = progress.Active;
                    _window.Redraw();
                }

                break;
            case Reports.StepProgressPhase.End:
            {
                running.Open.Remove(stepId);
                var kind = progress.Kind ?? Reports.StepKind.Agent;

                // A step whose start was not shown (a timed-out attempt began it after the retry did) is listed by its own indexes, outside any Step.
                var call = open?.Call
                    ?? new StepCall(
                        progress.Api,
                        progress.Label ?? string.Empty,
                        progress.Identity?.Actor,
                        kind,
                        progress.Identity is { } identity ? [identity.AttemptIndex, identity.StepIndex] : null,
                        []
                    );
                var listed = new ListedStep(call, StepOutcome.Of(progress));
                List(running, listed);
                if (_live || !ListModel.PrintsAtEnd(kind))
                {
                    _window.Redraw();
                }
                else if (_explore is null)
                {
                    // Printed as it ends, away from the Step calls around it, so the line names them.
                    var context = string.Join(
                        _separator,
                        new[] { running.Title }
                            .Concat(listed.Groups.Select(title => ListSteps.FitLabel(title)))
                            .Append(string.Empty)
                            .Select(name => _pc.Dim(name))
                    );
                    Print(TestIndent + ListSteps.StepLine(_pc, listed, context));
                }

                break;
            }
        }
    }

    /// <summary>
    /// Lists a step under its running test: in the live window the kinds the scrollback keeps. An exploration's planner and charter steps show as
    /// the exploration's own rows (upstream's <c>list</c>).
    /// </summary>
    private void List(RunningTest running, ListedStep step)
    {
        if (_live && _explore is null && ListModel.ListsUnderTest(step.Kind))
        {
            ListModel.ListStep(running.Steps, step);
        }
    }

    /// <summary>The error a <c>run-error</c> event carries, as the banner reads it: the code, the message, the phase, and the category, in the report's spelling.</summary>
    private static ReportError ErrorOf(Reports.ReportError error) =>
        new(
            error.Code,
            error.Message,
            error.Phase is { } phase ? JsonNamingPolicy.CamelCase.ConvertName(phase.ToString()) : null
        )
        {
            Category = error.Category.ToString().ToLowerInvariant(),
            Source = error.Source is { } reportSource
                ? new E2E.Internal.SourceLocation(reportSource.File, reportSource.Line, reportSource.Column)
                : null,
        };

    private void TestFinished(RunEventResult published)
    {
        // Unselected pairs are report-only: they never print and the plan never counted them. The ones a filter left out are counted for the summary.
        if (published.Skip?.Filter is { } filter)
        {
            _leftOut.Add((published.Test.Id, filter));
        }

        if (!published.Selected)
        {
            return;
        }

        // The list reporter renders from the port's own record, which the producer in this process sets beside the report's public tree.
        var result = Recorded(published);

        var key = PairKey(result.Test.Id, result.Agent, result.Target.Name, result.Repeat);
        FlushOutput(key);
        var steps = ListModel.RecordedSteps(_pairs.GetValueOrDefault(key)?.Steps ?? []);
        _pairs.Remove(key);
        var group = Group(result.Test.File, result.Target.Name);
        // Read before `DetailsOf` releases the result's serial group.
        var skippedAfter = Records.FailureBeforeSkip(result.Record, id => _pendingSerial.GetValueOrDefault(id).Group);
        var configured = _configuredModel?.Agent == result.Agent ? _configuredModel : null;
        var details = DetailsOf(result, result.Status is ResultStatus.Passed or ResultStatus.Flaky, configured);
        _screenshots.AddRange(details.Screenshots);
        Format.AddUsage(_runUsage, details.Usage);
        Format.AddModelTally(_runModels, details.Models);
        Format.AddCacheTally(_runCache, details.Cache);
        var title = TitledAs(string.Join(" > ", result.Test.TitlePath), result.Agent, result.Repeat);
        var declared = result.Record.Source;
        int? declaredLine = declared.File == result.Test.File ? declared.Line : null;
        if (details.CleanupErrors.Count > 0)
        {
            _cleanupFailures.Add((title, details.CleanupErrors[0]));
        }

        if (_explore is not null)
        {
            // The exploration's verdict is its findings; any other error is a failure of its own, unless the run stopped it.
            _explore.Result(
                result
                    .Attempts.SelectMany(attempt => attempt.Artifacts)
                    .Select(artifact => (artifact.Id, artifact.Path))
            );
            if (
                details.Error is { } error
                && result.Status != ResultStatus.Interrupted
                && !_explore.IsVerdict(error.Code)
            )
            {
                _failures.Add(
                    new Failure(
                        result.ResultId,
                        group,
                        title,
                        declaredLine,
                        result.Status,
                        error,
                        details.Failure,
                        details.ScreenPath,
                        details.AppLog,
                        details.SkipReason,
                        details.Videos
                    )
                );
            }

            _window.Redraw();
            return;
        }

        var line = new TestLine
        {
            Title = title,
            DeclarationIndex = result.Test.DeclarationIndex,
            Status = result.Status,
            DurationMs = details.DurationMs,
            Usage = details.Usage,
            FirstErrorLine = details.Error is null ? null : Format.Bounded(details.Error.Message).Split('\n')[0],
            SkipReason = result.Skip is null ? null : Format.Bounded(result.Skip.Reason),
            ExpectedFailure = ExpectedFailureLine(result.Attempts),
            CleanupErrors = details.CleanupErrors,
            Steps = steps,
            Replays = details.Replays,
        };
        group.Lines.Add(line);

        // Without a live window each test prints as it finishes, so the file's block is the file line alone.
        if (!_live)
        {
            PrintTestRows(line, $"{Badge(group.Target)} {Format.Bounded(group.File)}{_separator}");
        }

        _runs.Add(
            (
                $"{result.Test.Id}@{result.Agent}@{result.Target.Name}",
                $"{Badge(group.Target)} {Format.Bounded(group.File)}{_separator}{TitledAs(string.Join(" > ", result.Test.TitlePath), result.Agent, 0)}",
                // A flaky run's final attempt passed; the code is the one its retry recovered from.
                new RepeatRun(
                    result.Repeat,
                    StatusName(result.Status),
                    details.Error?.Code
                        ?? result
                            .Attempts.LastOrDefault(attempt => attempt.Status != E2E.Internal.AttemptStatus.Passed)
                            ?.Error?.Code
                )
            )
        );
        if (Format.StatusBucket(result.Status) == "failed")
        {
            _failures.Add(
                new Failure(
                    result.ResultId,
                    group,
                    title,
                    declaredLine,
                    result.Status,
                    details.Error,
                    details.Failure,
                    details.ScreenPath,
                    details.AppLog,
                    details.SkipReason,
                    details.Videos
                )
            );
        }

        if (skippedAfter is not null)
        {
            _skippedFailures.Add(
                new Failure(
                    result.ResultId,
                    group,
                    title,
                    declaredLine,
                    result.Status,
                    skippedAfter.Error,
                    skippedAfter.Failure,
                    ScreenPathOf(skippedAfter.Failure, skippedAfter.Artifacts),
                    null,
                    null,
                    details.Videos
                )
            );
        }

        if (group.Planned is { } planned && group.Lines.Count >= planned)
        {
            PrintGroup(group);
        }

        _window.Redraw();
    }

    /// <summary>Counters over every reported result; the total is the plan's once it has arrived.</summary>
    private Format.Counters TestCounters()
    {
        var counters = Format.Tally(_groupOrder.SelectMany(group => group.Lines).Select(line => line.Status));
        counters.Total = _groupOrder.Sum(group => group.Planned ?? group.Lines.Count);
        return counters;
    }

    /// <summary>Counters over test files; a file lands in an outcome once its block has printed.</summary>
    private Format.Counters FileCounters()
    {
        var counters = Format.EmptyCounters();
        foreach (var group in _groupOrder)
        {
            counters.Total++;
            if (group.Printed)
            {
                counters.Add(Format.FileOutcome(Format.Tally(group.Lines.Select(line => line.Status))));
            }
        }

        return counters;
    }

    /// <summary>
    /// Prints one file's block: the file line with its counts, then, when the file failed, was interrupted, had a flaky pass, or is the
    /// run's only file, one line per test with its finished agent steps nested, as vitest lists tests for a failed module. With a live window
    /// the block is also the only permanent record of a file's agent steps, so a file that has any lists its tests too. Without one each test
    /// already printed as it finished, so the block is the file line alone.
    /// </summary>
    private void PrintGroup(FileGroup group)
    {
        if (group.Printed)
        {
            return;
        }

        group.Printed = true;
        var counts = Format.Tally(group.Lines.Select(line => line.Status));
        var outcome = Format.FileOutcome(counts);
        var symbol = outcome switch
        {
            "failed" => _pc.Red(Format.Pointer),
            "interrupted" => _pc.Yellow(Format.Pointer),
            "skipped" => _pc.Dim(_pc.Gray(FDown)),
            _ => _pc.Green(Format.Check),
        };
        List<string> stateParts = [_pc.Dim($"{counts.Total} test{(counts.Total == 1 ? string.Empty : "s")}")];
        if (counts.Failed > 0)
        {
            stateParts.Add(_pc.Red($"{counts.Failed} failed"));
        }

        if (counts.Interrupted > 0)
        {
            stateParts.Add(_pc.Yellow($"{counts.Interrupted} interrupted"));
        }

        if (counts.Flaky > 0)
        {
            stateParts.Add(_pc.Yellow($"{counts.Flaky} flaky"));
        }

        if (counts.Skipped > 0)
        {
            stateParts.Add(_pc.Yellow($"{counts.Skipped} skipped"));
        }

        var durationMs = group.Lines.Sum(line => line.DurationMs);
        var ai = Format.AiSegment(Format.SumUsage(group.Lines.Select(line => line.Usage)));
        List<string> parts =
        [
            $" {symbol} {Badge(group.Target)} {Format.Bounded(group.File)}",
            $"{_pc.Dim("(")}{string.Join(_pc.Dim(" | "), stateParts)}{_pc.Dim(")")}",
        ];

        // A file whose tests all skipped never ran; `0ms` would only invite a question.
        if (durationMs > 0)
        {
            parts.Add(_pc.Dim(Format.FormatTime(TimeSpan.FromMilliseconds(durationMs))));
        }

        if (ai is not null)
        {
            parts.Add(_pc.Dim(ai));
        }

        Print(string.Join(" ", parts));
        var verbose =
            counts.Failed > 0
            || counts.Interrupted > 0
            || counts.Flaky > 0
            || _groups.Count == 1
            || group.Lines.Any(line => line.Replays.Count > 0)
            || group.Lines.Any(line => line.CleanupErrors.Count > 0)
            || (_live && group.Lines.Any(line => line.Steps.Count > 0));
        if (!verbose || !_live)
        {
            return;
        }

        foreach (var line in group.Lines.OrderBy(line => line.DeclarationIndex))
        {
            PrintTestRows(line, string.Empty);
        }
    }

    /// <summary>Prints a test's row, prefixed with <paramref name="context"/>, then its finished agent steps and replay notices (upstream's <c>printTestRows</c>).</summary>
    private void PrintTestRows(TestLine line, string context)
    {
        foreach (var rendered in TestLineRows(line, context))
        {
            Print(rendered);
        }

        foreach (var step in line.Steps)
        {
            Print(StepIndent + ListSteps.StepLine(_pc, step, depth: step.Groups.Count));
        }

        foreach (var replay in line.Replays)
        {
            Print(StepIndent + ListSteps.ReplayLine(_pc, replay));
        }
    }

    /// <summary>One test row, its title after <paramref name="context"/>, plus the first error line for a failure.</summary>
    private List<string> TestLineRows(TestLine line, string context)
    {
        var title = context + line.Title;
        var duration = _pc.Dim(Format.FormatTime(TimeSpan.FromMilliseconds(line.DurationMs)));
        var segment = Format.AiSegment(line.Usage);
        var ai = segment is null ? string.Empty : " " + _pc.Dim(segment);
        switch (line.Status)
        {
            case ResultStatus.Passed:
                return
                [
                    $"   {_pc.Green(Format.Check)} {title}{ExpectedTag(line)} {duration}{ai}",
                    .. ExpectedFailureLines(line),
                    .. CleanupLines(line),
                ];
            case ResultStatus.Flaky:
                return
                [
                    $"   {_pc.Yellow(Format.Check)} {title} {_pc.Yellow("(flaky)")}{ExpectedTag(line)} {duration}{ai}",
                    .. ExpectedFailureLines(line),
                    .. CleanupLines(line),
                ];
            case ResultStatus.Skipped:
            {
                // `test.skip` without a message records the bare word; repeating it adds nothing.
                var reason = line.SkipReason is null or "skipped"
                    ? string.Empty
                    : _pc.Dim(_pc.Gray($" [{line.SkipReason}]"));
                return [$"   {_pc.Dim(_pc.Gray(FDown))} {title}{reason}"];
            }

            case ResultStatus.Interrupted:
                return [$"   {_pc.Yellow(Format.Cross)} {title} {_pc.Yellow("(interrupted)")} {duration}{ai}"];
            default:
            {
                var status =
                    line.Status == ResultStatus.Failed ? string.Empty : _pc.Red($" ({StatusName(line.Status)})");
                List<string> rows = [$"   {_pc.Red($"{Format.Cross} {title}")}{status} {duration}{ai}"];
                if (line.FirstErrorLine is { } first)
                {
                    // A glance line; the `Failed Tests` section carries the whole message.
                    var glance = Format.FitColumns(first, Format.TerminalColumns() - ErrorGlanceIndent);
                    rows.Add($"     {_pc.Red($"{FRight} {glance}")}");
                }

                return rows;
            }
        }
    }

    /// <summary>The list row's mark for a result whose <c>test.fail</c> mark covered its last attempt's failure (upstream's <c>expectedFailureLine</c>).</summary>
    private static (string Reason, string ErrorLine)? ExpectedFailureLine(IReadOnlyList<ReportAttempt> attempts)
    {
        if (ReportRecords.ExpectedFailureOf(attempts) is not { Error: { } error } mark)
        {
            return null;
        }

        var first = Format.Bounded($"{error.Code}: {error.Message}").Split('\n')[0];
        return (Format.Bounded(mark.Reason), first);
    }

    /// <summary>The <c> (failed as expected)</c> tag after the title of a test whose <c>test.fail</c> mark covered its failure.</summary>
    private string ExpectedTag(TestLine line) =>
        line.ExpectedFailure is null ? string.Empty : " " + _pc.Dim("(failed as expected)");

    /// <summary>The reason and the covered failure's first line under a test that failed as expected.</summary>
    private List<string> ExpectedFailureLines(TestLine line)
    {
        if (line.ExpectedFailure is not { } mark)
        {
            return [];
        }

        var glance = Format.FitColumns(
            $"{mark.Reason}: {mark.ErrorLine}",
            Format.TerminalColumns() - ErrorGlanceIndent
        );
        return [$"     {_pc.Dim($"{FRight} {glance}")}"];
    }

    /// <summary>One yellow glance line per cleanup failure under the test (upstream's <c>cleanupLines</c>).</summary>
    private List<string> CleanupLines(TestLine line) =>
        [
            .. line.CleanupErrors.Select(error =>
                $"     {_pc.Yellow($"{FRight} cleanup failed: {Format.Bounded(error.Code)}: {Format.Bounded(error.Message).Split('\n')[0]}")}"
            ),
        ];

    /// <summary>A result status as the report spells it: <c>timed-out</c> for a timeout.</summary>
    private static string StatusName(ResultStatus status) =>
        status == ResultStatus.TimedOut ? "timed-out" : status.ToString().ToLowerInvariant();

    /// <summary>
    /// vitest's padded summary, shared by the live window and the final report: files, tests, model usage, the trace cache's part, run errors,
    /// start time, and elapsed time. The clock rows wait for <c>plan</c>; the final summary of a run that never got there (a config or collection
    /// failure, a failed download) counts from the launch instead, so the time it took to fail is still on record.
    /// </summary>
    private List<string> SummaryRows(bool final)
    {
        var files = FileCounters();
        var tests = TestCounters();
        List<string> rows = _explore is not null
            ? [.. _explore.SummaryRows()]
            :
            [
                Format.PadTitle(_pc, "Test Files")
                    + (files.Total == 0 ? EmptyState("no test files", "none started") : Format.StateString(_pc, files)),
                Format.PadTitle(_pc, "Tests")
                    + (
                        tests.Total == 0
                            ? EmptyState("no tests executed", "none executed")
                            : Format.StateString(_pc, tests)
                    ),
            ];
        if (LeftOutText() is { } leftOut)
        {
            rows.Add(Format.PadTitle(_pc, "Left out") + leftOut);
        }

        if (Format.UsageText(_runUsage) is { } ai)
        {
            var models = Format.ModelsText(_runModels) ?? _models;
            rows.Add(
                Format.PadTitle(_pc, "AI")
                    + $"{ai} · {_runUsage.Calls} model calls{(models is null ? string.Empty : " · " + models)}"
            );
        }

        if (Format.CacheText(_pc, _runCache) is { } cache)
        {
            rows.Add(Format.PadTitle(_pc, "Cache") + cache);
        }

        if (final)
        {
            rows.AddRange(RepeatRows());
        }

        if (_skippedFailures.Count > 0)
        {
            rows.Add(Format.PadTitle(_pc, "Warnings") + _pc.Yellow($"{_skippedFailures.Count} skipped after failure"));
        }

        if (_errors.Count > 0)
        {
            rows.Add(
                Format.PadTitle(_pc, "Errors")
                    + _pc.Bold(_pc.Red($"{_errors.Count} error{(_errors.Count == 1 ? string.Empty : "s")}"))
            );
        }

        if (final && _cleanupFailures.Count > 0)
        {
            var (first, rest) = (_cleanupFailures[0], _cleanupFailures.Count - 1);
            var message = Format.Bounded(first.Error.Message).Split('\n')[0];
            rows.Add(
                Format.PadTitle(_pc, "Cleanup")
                    + _pc.Yellow(
                        $"{_cleanupFailures.Count} cleanup failure{(_cleanupFailures.Count == 1 ? string.Empty : "s")}: {Format.Bounded(first.Error.Code)}: {message}{(rest == 0 ? string.Empty : $" (+{rest} more)")}"
                    )
            );
        }

        DateTimeOffset? clockStart = _startedAt ?? (final ? _launchedAt : null);
        if (clockStart is { } startedAt)
        {
            rows.Add(Format.PadTitle(_pc, "Start at") + Format.FormatClock(startedAt));
            rows.Add(
                Format.PadTitle(_pc, "Duration")
                    + Format.DurationText(_pc, _time.GetLocalNow() - startedAt, TimeSpan.FromMilliseconds(_startupMs))
            );
        }

        return rows;
    }

    /// <summary>
    /// The <c>Left out</c> row: how many tests each test filter left out, as its line counts them (<c>35 tests by affected</c>, <c>35 by affected, 3 by
    /// areas</c>); null when none did (upstream's <c>leftOutText</c>).
    /// </summary>
    private string? LeftOutText()
    {
        var counts = LeftOut
            .LeftOutTests(_leftOut)
            .Select(pair => (Name: Format.Bounded(pair.Key), Count: pair.Value))
            .ToList();
        return counts.Count switch
        {
            0 => null,
            1 => $"{counts[0].Count} test{(counts[0].Count == 1 ? string.Empty : "s")} by {counts[0].Name}",
            _ => string.Join(", ", counts.Select(entry => $"{entry.Count} by {entry.Name}")),
        };
    }

    /// <summary>
    /// The <c>Repeats</c> row of a <c>--repeat-each</c> run: how many tests passed every run, then one line per test that did not, naming the
    /// runs that failed.
    /// </summary>
    private List<string> RepeatRows()
    {
        var groups = Repeats.RepeatGroups(_runs, entry => entry);
        if (groups.Count == 0)
        {
            return [];
        }

        // A test is listed when it missed a run: a flake first, then one the run cut short.
        var missed = groups
            .Where(group => group.Passed < group.Runs.Count)
            .OrderByDescending(group => group.Unstable)
            .ToList();
        var summary = Repeats.RepeatSummary(groups);
        return
        [
            Format.PadTitle(_pc, "Repeats")
                + (missed.Any(group => group.Unstable) ? _pc.Yellow(summary) : _pc.Green(summary)),
            .. missed.Select(group =>
                $"{Format.PadTitle(_pc, string.Empty)}{(group.Unstable ? _pc.Yellow(Format.Cross) : _pc.Dim(_pc.Gray(FDown)))} {group.Label}  {_pc.Dim(Repeats.RepeatLine(group))}"
            ),
        ];
    }

    /// <summary>The block's rows for <paramref name="room"/> screen rows under the permanent log: the running tree, then the summary (upstream's <c>renderWindow</c>).</summary>
    private List<string> RenderWindow(int room) =>
        _explore is not null
            ?
            [
                .. _explore.LiveRows(
                    ExploreBadge(),
                    _pairs.Values.FirstOrDefault(test => test.Executing)?.Current?.Events,
                    SummaryRows(false),
                    NowMs(),
                    room
                ),
            ]
            : _tree.Render(
                [.. _pairs.Values.Where(test => test.Executing)],
                SummaryRows(false),
                NowMs(),
                room,
                [.. _inFlight.Values]
            );

    /// <summary>
    /// The badge of the explored target: an exploration runs on exactly one, the one its test started on. <c>targets</c> lists every configured target,
    /// so the first of those is only right when <c>--target</c> named it (upstream's <c>exploreBadge</c>).
    /// </summary>
    private string ExploreBadge()
    {
        _exploredTarget ??= _pairs.Values.FirstOrDefault(test => test.Executing)?.Group.Target;
        return Badge(_exploredTarget ?? _targets.FirstOrDefault() ?? string.Empty);
    }

    /// <summary>
    /// One moment of an exploration. The first creates the view and, without a live window, prints the header; from then on a finished step and a
    /// finding each print at once without one, and the window shows them with one (upstream's <c>exploreProgress</c>).
    /// </summary>
    private void ExploreProgress(global::E2E.ExploreProgress progress)
    {
        if (progress is global::E2E.ExploreProgress.Started started)
        {
            _explore = new ExploreView(_pc, started, _time);
            if (!_live)
            {
                Print(_explore.Header(ExploreBadge()));
            }

            _window.Redraw();
            return;
        }

        if (_explore is not { } view)
        {
            return;
        }

        view.Progress(progress);
        if (!_live)
        {
            if (progress is global::E2E.ExploreProgress.StepFinished && view.LastStep is { } last)
            {
                foreach (var line in view.StepLines(last))
                {
                    Print(line);
                }
            }
            else if (progress is global::E2E.ExploreProgress.FindingReported reported)
            {
                Print(view.FindingLine(reported.Finding));
            }
        }

        _window.Redraw();
    }

    /// <summary>
    /// An exploration's permanent record: the header and, with a live window, the steps it was the only home of; then the findings with their
    /// evidence, and the closing assessment (upstream's <c>printExplore</c>).
    /// </summary>
    private void PrintExplore()
    {
        if (_explore is not { } view)
        {
            return;
        }

        foreach (
            var line in view.Record(ExploreBadge(), _live)
                .Concat(view.FindingsSection(DisplayPath, _artifactsRoot))
                .Concat(view.Assessment())
        )
        {
            Print(line);
        }
    }

    /// <summary>A zero counter's label: the plain text, or the interrupt when that is why nothing is counted.</summary>
    private string EmptyState(string none, string cut) =>
        _interrupted ? _pc.Yellow($"{cut} (interrupted)") : _pc.Dim(none);

    /// <summary>vitest's <c>Failed Tests</c> section: a banner, then each failure with its evidence.</summary>
    private void PrintFailures(
        string heading,
        IReadOnlyList<Failure> failures,
        IReadOnlyDictionary<string, string> pages
    )
    {
        if (failures.Count == 0)
        {
            return;
        }

        Print(string.Empty);
        Print(ErrorBanner($"{heading} {failures.Count}"));
        Print(string.Empty);
        for (var index = 0; index < failures.Count; index++)
        {
            var failure = failures[index];
            Print(
                $"{_pc.Bold(_pc.BgRed(failure.Status == ResultStatus.Skipped ? " SKIP " : " FAIL "))} {Badge(failure.Group.Target)} {Format.Bounded(failure.Group.File)}{_separator}{failure.Title}"
            );
            if (failure.Error is null)
            {
                Print(_pc.Red($"{_pc.Bold(StatusName(failure.Status))}: no error was recorded"));
            }
            else
            {
                var lines = Format.Bounded(failure.Error.Message).Split('\n');
                Print(_pc.Red($"{_pc.Bold(Format.Bounded(failure.Error.Code))}: {lines[0]}"));
                foreach (var line in lines.Skip(1))
                {
                    Print(_pc.Red(line));
                }

                PrintFailureLocation(failure.Error.Source);
            }

            if (failure.SkipReason is { } skipReason)
            {
                Print(_pc.Yellow($" {_pc.Dim(Format.Pointer)} {_pc.Dim("skipped")} {Format.Bounded(skipReason)}"));
            }

            PrintEvidence(failure.Evidence, failure.ScreenPath, pages.GetValueOrDefault(failure.Id), failure.AppLog);
            PrintVideos(failure.Videos);
            var marker = $"[{index + 1}/{failures.Count}]";
            var (before, after) = Format.Rule(marker, RuleAlign.Right);
            Print(string.Empty);
            Print(_pc.Red(_pc.Dim($"{before}{marker}{after}")));
            Print(string.Empty);
        }
    }

    /// <summary>A full-width red rule with a centered <c>FAIL</c>-style label.</summary>
    private string ErrorBanner(string message)
    {
        var label = _pc.Bold(_pc.BgRed($" {message} "));
        var (before, after) = Format.Rule(label, RuleAlign.Center);
        return $"{_pc.Red(before)}{label}{_pc.Red(after)}";
    }

    /// <summary>
    /// What the runner saw when the failure landed: the location, the nodes closest to what a failed locator asked for, and where the
    /// trace page is (else the screen text).
    /// </summary>
    private void PrintEvidence(FailureEvidence? failure, string? screenPath, string? page, AppLogSummary? appLog)
    {
        void Row(string label, string text) => Print(_pc.Cyan($" {_pc.Dim(Format.Pointer)} {_pc.Dim(label)} {text}"));
        if (failure?.Url is { } url)
        {
            Row("at", Format.Bounded(url));
        }

        foreach (var candidate in failure?.Candidates ?? [])
        {
            Row("on screen", Format.Bounded(candidate));
        }

        if (appLog is not null)
        {
            Row("app", $"{appLog.Tally} logged");
            foreach (var (label, text) in appLog.Errors.Shown)
            {
                Print($"   {_pc.Red($"{Format.Cross} {label}:")} {Format.Bounded(text)}");
            }

            if (appLog.Errors.More is { } more)
            {
                Print(_pc.Dim($"   {more}"));
            }
        }

        // The page tells the screen too, and every step before it.
        if (page is not null)
        {
            Row("trace", Format.Bounded(page));
        }
        else if (screenPath is not null)
        {
            Row("screen", DisplayPath(_artifactsRoot is null ? screenPath : Path.Combine(_artifactsRoot, screenPath)));
        }
    }

    /// <summary>Where to watch a failed attempt: one line per recording it kept.</summary>
    private void PrintVideos(IReadOnlyList<string> videos)
    {
        foreach (var video in videos)
        {
            var hosted = HostedUrl().IsMatch(video);
            var shown = hosted
                ? Format.Bounded(video)
                : DisplayPath(_artifactsRoot is null ? video : Path.Combine(_artifactsRoot, video));
            Print(_pc.Cyan($" {_pc.Dim(Format.Pointer)} {_pc.Dim("video")} {shown}"));
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex("^https?://")]
    private static partial System.Text.RegularExpressions.Regex HostedUrl();

    /// <summary>
    /// Names the user's failing line and renders a code frame around it (upstream's <c>printFailureLocation</c>). Upstream finds the line in the
    /// error's stack (<c>userFrame</c>); the port's error carries it already, as <c>Source</c> (<c>Source.Locate</c>), relative to the project root.
    /// </summary>
    private void PrintFailureLocation(E2E.Internal.SourceLocation? source)
    {
        if (source is null || _projectRoot is null)
        {
            return;
        }

        // Upstream's `userFrame` takes only frames inside the project root; a location outside it is not framed.
        var file = Path.GetFullPath(source.File, _projectRoot);
        var relative = Path.GetRelativePath(_projectRoot, file);
        if (
            relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative)
        )
        {
            return;
        }

        Print(
            _pc.Cyan(
                $" {_pc.Dim(Format.Pointer)} {Format.Bounded(DisplayPath(file))}:{_pc.Dim($"{source.Line}:{source.Column}")}"
            )
        );
        // The lines are read and redacted (when the run has a redactor) before the frame is rendered, so the caret is computed
        // from the redacted line.
        string[]? lines = null;
        try
        {
            lines = File.ReadAllLines(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lines = null;
        }

        if (lines is not null && _redact is not null)
        {
            for (var i = 0; i < lines.Length; i++)
            {
                lines[i] = _redact(lines[i]);
            }
        }

        var frameLines = lines is null ? [] : CodeFrame.Render(lines, source.Line, source.Column, _pc);
        foreach (var line in frameLines)
        {
            Print("    " + line);
        }
    }

    /// <summary>
    /// Run-level errors never arrive as results: they abort before, between, or after test execution. Without this the console shows
    /// only a bare exit code and the reason lives solely in report.json.
    /// </summary>
    private void PrintErrors()
    {
        if (_errors.Count == 0)
        {
            return;
        }

        Print(string.Empty);
        Print(ErrorBanner($"Run Errors {_errors.Count}"));
        Print(string.Empty);
        foreach (var error in _errors)
        {
            var phase = error.Phase is null ? string.Empty : _pc.Dim($" ({Format.Bounded(error.Phase)})");
            Print(
                $"{_pc.Bold(_pc.BgRed(" ERROR "))} {Format.Bounded(error.Category)} error {_pc.Dim(Format.Bounded(error.Code))}{phase}"
            );
            foreach (var line in Format.Bounded(error.Message).Split('\n'))
            {
                Print(_pc.Red(line));
            }

            // Upstream's printFailureLocation: a run error names the line that threw.
            PrintFailureLocation(error.Source);

            Print(string.Empty);
        }
    }

    private void RunFinished(RunFinishedEvent finished)
    {
        if (finished.Status == ReportRunStatus.Interrupted)
        {
            _interrupted = true;
        }

        _window.Stop();
        FlushOutput();

        // An interrupted or crashed run leaves files without their full result set; print what they have so nothing that ran goes unreported.
        foreach (var group in _groupOrder.Where(group => !group.Printed && group.Lines.Count > 0).ToList())
        {
            PrintGroup(group);
        }

        PrintExplore();
        var pages = finished.Traces ?? new Dictionary<string, string>();
        PrintFailures("Failed Tests", _failures, pages);
        PrintFailures("Skipped After Failure", _skippedFailures, pages);
        PrintErrors();
        Print(string.Empty);
        foreach (var row in SummaryRows(true))
        {
            Print(row);
        }

        // The report is for scripts, so a run names it only when it is missing.
        if (finished.ReportPath is null)
        {
            Print(Format.PadTitle(_pc, "Report") + _pc.Dim("(not written)"));
        }

        if (pages.Count > 0)
        {
            // A page is `<results>/<test>/trace.md`; the row names the results directory.
            var page = pages.Values.First().Replace('\\', '/');
            var dir = Path.GetDirectoryName(Path.GetDirectoryName(page) ?? string.Empty)?.Replace('\\', '/')
                ?? string.Empty;
            Print(
                Format.PadTitle(_pc, "Traces")
                    + $"{Format.Bounded(dir)}/ {_pc.Dim($"({pages.Count} {(pages.Count == 1 ? "page" : "pages")}, trace.md in each test's directory)")}"
            );
        }

        PrintScreenshots();
        if (finished.AiTracePath is { } aiTrace)
        {
            var shown = DisplayPath(aiTrace);
            Print(Format.PadTitle(_pc, "AI trace") + $"{shown} {_pc.Dim("(OpenTelemetry, OTLP JSON)")}");
        }

        Print(string.Empty);
        _closingRows = FailedRows(pages);
    }

    /// <summary>
    /// The <c>Failed</c> rows closing the output: each failed test's location and title, its error's first line, and its trace page. Last, so a run
    /// piped through <c>tail</c> still names what broke (upstream's <c>failedRows</c>).
    /// </summary>
    private List<string> FailedRows(IReadOnlyDictionary<string, string> pages)
    {
        List<string> rows = [];
        for (var index = 0; index < _failures.Count; index++)
        {
            var failure = _failures[index];

            // The failing line when the test file itself threw, else the test's declaration.
            var line =
                failure.Error?.Source is { } source && source.File == failure.Group.File
                    ? source.Line
                    : failure.DeclaredLine;
            var location = Format.Bounded(failure.Group.File) + (line is { } number ? $":{number}" : string.Empty);
            rows.Add(
                $"{Format.PadTitle(_pc, index == 0 ? "Failed" : string.Empty)}{_pc.Red(Format.Cross)} {Badge(failure.Group.Target)} {location}{_separator}{failure.Title}"
            );
            if (failure.Error is { } error)
            {
                rows.Add(
                    $"{Format.PadTitle(_pc, string.Empty)}  {_pc.Red($"{Format.Bounded(error.Code)}: {Format.Bounded(error.Message).Split('\n')[0]}")}"
                );
            }

            if (pages.GetValueOrDefault(failure.Id) is { } page)
            {
                rows.Add($"{Format.PadTitle(_pc, string.Empty)}  {_pc.Dim("trace")} {Format.Bounded(page)}");
            }
        }

        return rows;
    }

    /// <summary>The <c>Screenshots</c> row: each <c>screen.screenshot</c> file, so a caller never has to search the results directory.</summary>
    private void PrintScreenshots()
    {
        var shown = _screenshots
            .Take(ShownScreenshots)
            .Select(relative => DisplayPath(_artifactsRoot is null ? relative : Path.Combine(_artifactsRoot, relative)))
            .ToList();
        for (var index = 0; index < shown.Count; index++)
        {
            Print(Format.PadTitle(_pc, index == 0 ? "Screenshots" : string.Empty) + shown[index]);
        }

        var rest = _screenshots.Count - shown.Count;
        if (rest > 0)
        {
            Print(Format.PadTitle(_pc, string.Empty) + _pc.Dim($"and {rest} more (the report lists every artifact)"));
        }
    }

    /// <summary>What a test line and a failure entry need from a result's execution.</summary>
    private sealed record ResultDetails
    {
        public required long DurationMs { get; init; }

        public required Format.AiUsage Usage { get; init; }

        /// <summary>The models its steps reported, with their call counts.</summary>
        public required Dictionary<string, int> Models { get; init; }

        public required Format.CacheTally Cache { get; init; }

        public ReportError? Error { get; init; }

        /// <summary>Report-relative paths of the screenshots <c>screen.screenshot</c> took, in attempt order.</summary>
        public required IReadOnlyList<string> Screenshots { get; init; }

        /// <summary>What the runner saw when the last failure landed.</summary>
        public FailureEvidence? Failure { get; init; }

        /// <summary>The report path of the screen text the failure points at.</summary>
        public string? ScreenPath { get; init; }

        /// <summary>What the app logged during the told attempt that went wrong.</summary>
        public AppLogSummary? AppLog { get; init; }

        /// <summary>Why the told attempt skipped itself, when it failed anyway.</summary>
        public string? SkipReason { get; init; }

        /// <summary>Cleanup-phase secondary errors of attempts whose cleanup failed; shown under a passed or flaky test.</summary>
        public IReadOnlyList<ReportError> CleanupErrors { get; init; } = [];

        /// <summary>Where the recordings the attempts kept are: report-relative paths, or hosted URLs.</summary>
        public IReadOnlyList<string> Videos { get; init; } = [];

        /// <summary>Recording mismatches under the test (upstream's <c>replays</c>).</summary>
        public IReadOnlyList<ReplayNotice> Replays { get; init; } = [];
    }

    /// <summary>The app log lines that say something went wrong: the tally, and the errors a failure block quotes (upstream's <c>AppLogSummary</c>).</summary>
    /// <param name="Tally"><c>2 errors, 1 warning</c>.</param>
    /// <param name="Errors">The errors the block quotes.</param>
    private sealed record AppLogSummary(string Tally, FailureText.AppErrors Errors);

    /// <summary>One failed pair, held for the <c>Failed Tests</c> section. <c>DeclaredLine</c> is the line the test is declared on, where its file's run names it.</summary>
    private sealed record Failure(
        string Id,
        FileGroup Group,
        string Title,
        int? DeclaredLine,
        ResultStatus Status,
        ReportError? Error,
        FailureEvidence? Evidence,
        string? ScreenPath,
        AppLogSummary? AppLog,
        string? SkipReason,
        IReadOnlyList<string> Videos
    );

    /// <summary>Upstream's <c>DEFAULT_OUTPUT</c>: a line to stdout. A C# interface needs a class to implement it, hence <see cref="StdoutOutput"/>.</summary>
    private static readonly IListReporterOutput DefaultOutput = new StdoutOutput();

    private sealed class StdoutOutput : IListReporterOutput
    {
        public Action<string>? Raw { get; } = text => Console.Out.Write(text);

        public void Write(string line) => Console.Out.WriteLine(line);
    }
}
