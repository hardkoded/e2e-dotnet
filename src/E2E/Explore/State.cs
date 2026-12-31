// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace E2E;

/// <summary>The step a finding was reported in, read when the tool started (upstream's <c>{ step }</c>).</summary>
internal readonly record struct ReportedIn(int? Step);

/// <summary>A step as <see cref="ExploreState.BeginStep"/> opened it, and the charter the agent runs (upstream's <c>OpenedStep &amp; { charter }</c>).</summary>
internal sealed record BegunStep(int Index, string Title, string Instruction, string Charter);

/// <summary>A finding as the tool reports it. The state assigns its identity, position, and time.</summary>
internal sealed record FindingInput(
    ReportExploreFindingKind Kind,
    int Severity,
    string Title,
    string Expected,
    string Actual,
    IReadOnlyList<string> Reproduction,
    string? Path = null,
    string? ArtifactId = null,
    string? ObservationRevision = null
);

/// <summary>
/// The record of one exploration: the goal, its budgets, the change it plans from, the steps the agent planned and ran, and the findings it reported.
/// One instance is shared by the planner, the explorer's finding tool, the exploration body, and the progress listeners,
/// and its snapshot is <see cref="ExploreOutcome.Explore"/>. The state is the report boundary: every free text is bounded
/// to the report's ceilings here, and nowhere else. Text from the model may echo a secret value, so it is redacted here, before
/// it is cut, before it reaches the outcome, the report, a progress event, or the next step's parameters. Each change is announced to
/// the listeners <see cref="Subscribe"/> registered, as <see cref="ExploreProgress"/>.
/// </summary>
internal sealed class ExploreState(
    string goal,
    ExploreBudgets budgets,
    TimeProvider? time = null,
    Func<string, string>? redact = null,
    ReportExploreChange? change = null
)
{
    /// <summary>Ceilings the report keeps, as upstream's schema does.</summary>
    public const int MaxTitleChars = 200;

    private const int MaxInstructionChars = 2_000;
    private const int MaxSummaryChars = 4_000;
    private const int MaxDetailChars = 2_000;
    private const int MaxReproductionSteps = 20;
    private const int MaxReproductionChars = 500;
    private const int MaxPathChars = 2_048;

    private readonly object _gate = new();
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly List<ReportExploreStep> _steps = [];
    private readonly List<ReportExploreFinding> _findings = [];
    private readonly List<ExploreListener> _listeners = [];
    private ReportExploreEnded _ended = ReportExploreEnded.Aborted;
    private string? _summary;
    private OpenStepRecord? _open;
    private bool _closed;

    public string Goal { get; } = goal;

    public ExploreBudgets Budgets { get; } = budgets;

    /// <summary>Replaces secret values in text the model wrote (upstream's <c>state.redact</c>).</summary>
    public Func<string, string> Redact { get; } = redact ?? (static text => text);

    /// <summary>The code change it plans from, with <c>--changed-since</c>.</summary>
    public ReportExploreChange? Change { get; } = change;

    public IReadOnlyList<ReportExploreStep> Steps
    {
        get
        {
            lock (_gate)
            {
                return [.. _steps];
            }
        }
    }

    public IReadOnlyList<ReportExploreFinding> Findings
    {
        get
        {
            lock (_gate)
            {
                return [.. _findings];
            }
        }
    }

    /// <summary>Why exploration stopped. <see cref="ReportExploreEnded.Aborted"/> until <see cref="End"/> says otherwise.</summary>
    public ReportExploreEnded Ended
    {
        get
        {
            lock (_gate)
            {
                return _ended;
            }
        }
    }

    /// <summary>The agent's closing assessment, once it gave one.</summary>
    public string? Summary
    {
        get
        {
            lock (_gate)
            {
                return _summary;
            }
        }
    }

    /// <summary>The findings of kind <see cref="ReportExploreFindingKind.Issue"/>.</summary>
    public IReadOnlyList<ReportExploreFinding> Issues =>
        [.. Findings.Where(finding => finding.Kind == ReportExploreFindingKind.Issue)];

    /// <summary>
    /// Registers a listener for every change from here on. A listener runs synchronously, in order, as upstream's does. Unlike
    /// upstream, a change made inside a locked mutator (<see cref="BeginStep"/>, <see cref="EndStep"/>, <see cref="AddFinding"/>,
    /// <see cref="End"/>) is announced while the state holds its lock, to keep that order across threads. <see cref="Start"/> and
    /// <see cref="Planning"/> are announced without it. Keep a listener quick, and do not let it throw.
    /// </summary>
    public void Subscribe(ExploreListener listener)
    {
        lock (_gate)
        {
            _listeners.Add(listener);
        }
    }

    /// <summary>Announces the exploration beginning: the goal and its budgets.</summary>
    public void Start() => Notify(new ExploreProgress.Started(Goal, Budgets));

    /// <summary>Announces that the planner is deciding what comes next: a step, or the closing assessment.</summary>
    public void Planning(bool closing) => Notify(new ExploreProgress.Planning(closing));

    /// <summary>
    /// Opens the next step. The index is one-based. The step comes back as the report records it, with the charter the agent
    /// runs: the planned one whole when it fits the ceiling, else the recorded one.
    /// </summary>
    public BegunStep BeginStep(string title, string instruction)
    {
        lock (_gate)
        {
            if (_open is not null)
            {
                throw new InvalidOperationException(
                    "exploration step " + _open.Index.ToString(CultureInfo.InvariantCulture) + " is still open"
                );
            }

            var now = Now();
            _open = new OpenStepRecord(
                _steps.Count + 1,
                Clip(Redact(title), MaxTitleChars),
                Clip(Redact(instruction), MaxInstructionChars),
                now
            );
            var step = new OpenedStep(_open.Index, _open.Title, _open.Instruction);
            Notify(new ExploreProgress.StepStarted(step));
            var planned = Clip(instruction, MaxInstructionChars);
            return new BegunStep(
                step.Index,
                step.Title,
                step.Instruction,
                planned == instruction.Trim() ? planned : step.Instruction
            );
        }
    }

    /// <summary>Closes the open step with its outcome.</summary>
    public ReportExploreStep EndStep(ReportExploreStepStatus status, string? summary = null, string? errorCode = null)
    {
        lock (_gate)
        {
            var open = _open ?? throw new InvalidOperationException("no exploration step is open");
            _open = null;
            var step = new ReportExploreStep(
                open.Index,
                open.Title,
                open.Instruction,
                status,
                open.StartedAt,
                TimeSpan.FromMilliseconds(Math.Max(0, (Now() - open.StartedAt).Ticks / TimeSpan.TicksPerMillisecond)),
                string.IsNullOrEmpty(summary) ? null : Clip(Redact(summary), MaxSummaryChars),
                errorCode
            );
            _steps.Add(step);
            Notify(new ExploreProgress.StepFinished(step));
            return step;
        }
    }

    /// <summary>The index of the step in progress, if one is open.</summary>
    public int? OpenStep
    {
        get
        {
            lock (_gate)
            {
                return _open?.Index;
            }
        }
    }

    /// <summary>Whether the record takes no more findings.</summary>
    public bool Closed
    {
        get
        {
            lock (_gate)
            {
                return _closed;
            }
        }
    }

    /// <summary>
    /// Records one finding against the step it was reported in, the step in progress unless given, with its evidence screenshot's
    /// artifact id when one was kept. Refused once the record is closed, as the verdict is already given.
    /// </summary>
    public ReportExploreFinding AddFinding(FindingInput input, ReportedIn? reportedIn = null)
    {
        // Redacted before the lock, so a slow match never holds the listeners up.
        var title = Redact(input.Title);
        var expected = Redact(input.Expected);
        var actual = Redact(input.Actual);
        var reproduction = input.Reproduction.Take(MaxReproductionSteps).Select(Redact).ToList();
        lock (_gate)
        {
            if (_closed)
            {
                throw new InvalidOperationException("the exploration is over; no finding can be recorded");
            }

            var now = Now();
            var finding = new ReportExploreFinding(
                Guid.CreateVersion7(now).ToString(),
                _findings.Count,
                reportedIn is { } given ? given.Step : _open?.Index,
                input.Kind,
                input.Severity,
                Clip(title, MaxTitleChars),
                Clip(expected, MaxDetailChars),
                Clip(actual, MaxDetailChars),
                [.. reproduction.Select(entry => Clip(entry, MaxReproductionChars))],
                now,
                input.Path is null ? null : Clip(Redact(input.Path), MaxPathChars),
                input.ArtifactId,
                input.ObservationRevision
            );
            _findings.Add(finding);
            Notify(new ExploreProgress.FindingReported(finding));
            return finding;
        }
    }

    /// <summary>Closes the record: why exploration stopped and, when the agent gave one, its closing assessment.</summary>
    public void End(ReportExploreEnded ended, string? summary = null)
    {
        lock (_gate)
        {
            _ended = ended;
            _summary = string.IsNullOrWhiteSpace(summary) ? null : Clip(Redact(summary), MaxSummaryChars);
            Notify(new ExploreProgress.Finished(ended, _summary));
        }
    }

    /// <summary>Takes no more findings: the exploration is over, however it ended.</summary>
    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
        }
    }

    /// <summary>
    /// How many steps in a row made no progress, newest first: failed or blocked without recording a finding. A failed step that
    /// reported a defect did its job, and a step that ended at its budget is a time-boxed charter, not a failure; neither breaks
    /// the streak nor adds to it.
    /// </summary>
    public int ConsecutiveFailures()
    {
        lock (_gate)
        {
            var productive = _findings.Select(finding => finding.Step).ToHashSet();
            var count = 0;
            for (var index = _steps.Count - 1; index >= 0; index--)
            {
                var step = _steps[index];
                if (step.Status == ReportExploreStepStatus.Passed)
                {
                    break;
                }

                if (step.Status == ReportExploreStepStatus.Exhausted || productive.Contains(step.Index))
                {
                    continue;
                }

                count++;
            }

            return count;
        }
    }

    public ReportExplore Snapshot()
    {
        lock (_gate)
        {
            return new ReportExplore(Goal, Budgets, _ended, [.. _steps], [.. _findings], _summary, Change);
        }
    }

    /// <summary>
    /// Trims and bounds free text so the report stays inside its ceilings. Counted in code points, as upstream's schema counts,
    /// so a cut never splits a surrogate pair.
    /// </summary>
    public static string Clip(string text, int max)
    {
        var trimmed = text.Trim();
        var runes = trimmed.EnumerateRunes().ToList();
        if (runes.Count <= max)
        {
            return trimmed;
        }

        var cut = new StringBuilder();
        foreach (var rune in runes.Take(max - 1))
        {
            cut.Append(rune.ToString());
        }

        return cut.Append('…').ToString();
    }

    private void Notify(ExploreProgress progress)
    {
        ExploreListener[] listeners;
        lock (_gate)
        {
            listeners = [.. _listeners];
        }

        foreach (var listener in listeners)
        {
            listener(progress);
        }
    }

    // Whole milliseconds, as upstream's `Date` keeps and report.json writes, so the record and the report agree.
    private DateTimeOffset Now()
    {
        var now = _time.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
    }

    private sealed record OpenStepRecord(int Index, string Title, string Instruction, DateTimeOffset StartedAt);
}
