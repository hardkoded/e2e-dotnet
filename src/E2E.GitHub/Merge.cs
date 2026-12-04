// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;

namespace E2E.GitHub;

/// <summary>
/// A <c>--last-failed</c> rerun and the run it selected from, as one report (upstream's <c>merge.ts</c>). The rerun's document lists every test the run
/// before it passed as unselected, so the page would show only the few tests it ran again; folding the two gives the comment the whole suite: carried
/// results for the tests the rerun left out, the rerun's results for the rest, and a test that failed and then passed reads as flaky with both runs'
/// attempts, and the serial groups the folded members' attempts live on. Rendering only: nothing here is written back to a report file.
/// </summary>
internal static class Merge
{
    /// <summary>Statuses that count as a failure of the run. <c>--last-failed</c> also runs an interrupted test again, but that one reached no verdict.</summary>
    private static readonly HashSet<Reports.ResultStatus> FailedStatuses =
    [
        Reports.ResultStatus.Failed,
        Reports.ResultStatus.TimedOut,
    ];

    /// <summary>
    /// A test per target and agent, whatever its <c>--repeat-each</c> run: the identity <c>--last-failed</c> selects by, so a rerun without the flag runs
    /// once a test any repeat of which failed.
    /// </summary>
    private static string TestKey(Reports.ReportResult result) =>
        string.Join('\0', result.TestId, result.TargetId, result.Agent);

    /// <summary>Whether the run reached no verdict of its own for a result: it was interrupted, or skipped before it could run (upstream's <c>unreached</c>).</summary>
    private static bool Unreached(Reports.ReportResult result) =>
        result.Status == Reports.ResultStatus.Interrupted
        || (
            result.Status == Reports.ResultStatus.Skipped
            && result.Skip is { } skip
            && LastRun.UndeliveredSkips.Contains(skip.Cause)
        );

    /// <summary>
    /// The rerun's result with the run before's attempts in front of its own, numbered again from 0: the same test's result there, and the further
    /// repeats the rerun has no result of its own for. A pass after a failure there, or after a run that was already flaky, is flaky. A rerun that
    /// never reached the test (interrupted, or skipped by a failed setup, predecessor, or hook, or a run limit) keeps the verdict it had, failed, flaky,
    /// or passed, and the serial group its attempts live on; a kept verdict carries no skip. A serial member's attempts live on its group, so its
    /// result lists none, whatever it was before. A <c>test.todo</c> never runs, so a test that became one keeps none of its earlier attempts
    /// (upstream's <c>foldRerun</c>).
    /// </summary>
    private static Reports.ReportResult FoldRerun(
        Reports.ReportResult current,
        IReadOnlyList<Reports.ReportResult> history
    )
    {
        if (history.Count == 0 || current.Skip?.Cause == Reports.SkipCause.Todo)
        {
            return current;
        }

        var before = history.OrderBy(result => result.Repeat).ToList();
        var failure = before.LastOrDefault(result => FailedStatuses.Contains(result.Status));
        var wasFlaky = before.Exists(result => result.Status == Reports.ResultStatus.Flaky);
        var failedBefore = failure is not null || wasFlaky;
        Reports.ResultStatus? kept = failure?.Status
            ?? (
                wasFlaky ? Reports.ResultStatus.Flaky
                : before.Exists(result => result.Status == Reports.ResultStatus.Passed) ? Reports.ResultStatus.Passed
                : null
            );
        var unreached = Unreached(current);
        var status =
            current.Status == Reports.ResultStatus.Passed && failedBefore ? Reports.ResultStatus.Flaky
            : unreached && kept is { } held ? held
            : current.Status;
        var serialGroupId = current.SerialGroupId
            ?? (unreached ? before.LastOrDefault(result => result.SerialGroupId is not null)?.SerialGroupId : null);
        var attempts = serialGroupId is null
            ?
            [
                .. before
                    .SelectMany(result => result.Attempts)
                    .Concat(current.Attempts)
                    .Select((attempt, index) => attempt with { Index = index }),
            ]
            : new List<Reports.ReportAttempt>();
        return current with
        {
            Status = status,
            Attempts = attempts,
            Skip = status == Reports.ResultStatus.Skipped ? current.Skip : null,
            SerialGroupId = serialGroupId,
        };
    }

    /// <summary>
    /// A serial group the rerun ran again, with the attempts of the groups before it in front of its own: the same group in the run before, then the
    /// groups of further repeats its members fold in. A member's history is read off its group, so the first pass's failure stays visible under a member
    /// that passed on the rerun (upstream's <c>foldGroup</c>).
    /// </summary>
    private static Reports.ReportSerialGroup FoldGroup(
        Reports.ReportSerialGroup current,
        IReadOnlyList<Reports.ReportSerialGroup> before
    )
    {
        if (before.Count == 0)
        {
            return current;
        }

        return current with
        {
            Attempts =
            [
                .. before
                    .SelectMany(group => group.Attempts)
                    .Concat(current.Attempts)
                    .Select((attempt, index) => attempt with { Index = index }),
            ],
        };
    }

    /// <summary>The usage of two runs as one: their totals added, their per-step maxima the larger of the two, and the results counted again (upstream's <c>combineReportUsage</c>).</summary>
    internal static Reports.ReportUsage CombineReportUsage(
        Reports.ReportUsage a,
        Reports.ReportUsage b,
        int discoveredResults
    )
    {
        static T? Optional<T>(T? x, T? y, Func<T, T, T> add)
            where T : struct => x is null && y is null ? null : add(x ?? default, y ?? default);

        return new Reports.ReportUsage
        {
            DiscoveredResults = discoveredResults,
            MaxAgentContextBytes = Math.Max(a.MaxAgentContextBytes, b.MaxAgentContextBytes),
            MaxLedgerBytes = Math.Max(a.MaxLedgerBytes, b.MaxLedgerBytes),
            MaxObservationBytes = Math.Max(a.MaxObservationBytes, b.MaxObservationBytes),
            ArtifactBytes = a.ArtifactBytes + b.ArtifactBytes,
            Downloads = a.Downloads + b.Downloads,
            Events = a.Events + b.Events,
            ModelTokens = a.ModelTokens + b.ModelTokens,
            MaxModelCallsInStep = Math.Max(a.MaxModelCallsInStep, b.MaxModelCallsInStep),
            MaxActionStepsInStep = Math.Max(a.MaxActionStepsInStep, b.MaxActionStepsInStep),
            ModelCachedTokens = Optional(a.ModelCachedTokens, b.ModelCachedTokens, (x, y) => x + y),
            EstimatedCostUsd = Optional(a.EstimatedCostUsd, b.EstimatedCostUsd, (x, y) => x + y),
        };
    }

    /// <summary>
    /// Rows by id, a carried row standing for a test the run left out, except where the run's own row already holds a result: a folded report's row
    /// then has every attempt, and its carried row only the last run's (upstream's <c>rowsById</c>).
    /// </summary>
    private static Dictionary<string, T> RowsById<T>(
        IEnumerable<T> own,
        IEnumerable<T> carried,
        Func<T, string> id,
        Func<T, bool> selected
    )
    {
        var rows = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var row in carried)
        {
            rows[id(row)] = row;
        }

        foreach (var row in own)
        {
            if (selected(row) || !rows.ContainsKey(id(row)))
            {
                rows[id(row)] = row;
            }
        }

        return rows;
    }

    /// <summary>The counts the way the runner tallies them, over the folded results: the status counts are over the selected ones.</summary>
    private static Reports.ReportSummary Summarize(
        IReadOnlyList<Reports.ReportResult> results,
        IReadOnlyList<Reports.ReportSerialGroup> serialGroups,
        Reports.ReportSummary baseSummary
    )
    {
        int selected = 0,
            executed = 0,
            passed = 0,
            failed = 0,
            interrupted = 0,
            flaky = 0,
            skipped = 0;

        // A member that ran its body counts as executed though its attempts live on its group's.
        var ranMembers = new HashSet<(string Group, string TestId)>(
            serialGroups.SelectMany(group =>
                group
                    .Attempts.SelectMany(attempt => attempt.Members)
                    .Where(member => member.Ran)
                    .Select(member => (group.Id, member.TestId))
            )
        );
        foreach (var result in results)
        {
            if (
                result.Attempts.Count > 0
                || (result.SerialGroupId is { } groupId && ranMembers.Contains((groupId, result.TestId)))
            )
            {
                executed++;
            }

            if (!result.Selected)
            {
                continue;
            }

            selected++;
            switch (result.Status)
            {
                case Reports.ResultStatus.Passed:
                    passed++;
                    break;
                case Reports.ResultStatus.Flaky:
                    flaky++;
                    break;
                case Reports.ResultStatus.Interrupted:
                    interrupted++;
                    break;
                case var status when FailedStatuses.Contains(status):
                    failed++;
                    break;
                default:
                    skipped++;
                    break;
            }
        }

        return baseSummary with
        {
            Discovered = results.Count,
            Selected = selected,
            Executed = executed,
            Passed = passed,
            Failed = failed,
            Interrupted = interrupted,
            Flaky = flaky,
            Skipped = skipped,
        };
    }

    /// <summary>
    /// The rerun folded into the run it selected from. A result the rerun has under the same id is folded with it; a test the rerun left out keeps what the
    /// run before said, or what the rerun carries for it when an earlier run left it owed (<c>run.carried</c>). Results the rerun has no id for at all, the
    /// further repeats of a <c>--repeat-each</c> first pass a plain rerun ran once, fold into the rerun's first result of that test, or stay as carried rows
    /// when the rerun left the test out. A run before of another project leaves the rerun as it is. The outcome is the rerun's unless a carried result
    /// failed, as a test another filter kept out of the rerun can have, or the rerun carries a test it owed and never ran, a failure limit's skip among them,
    /// or a suite hook failure whose scope it did not run again (<c>run.carried</c>). Then the page is red, since the suite is not known to pass. A carried
    /// test the first pass interrupted reached no verdict: it leaves the outcome alone and the page reads interrupted, not green. The start is the run
    /// before's, so the footer's duration spans both. The rerun takes the run before's filter records and the change they judged, since the rows those
    /// filters left out are the run before's too. An <c>e2e explore</c> run before leaves the rerun as it is. The run before's shard (or that it had none) and
    /// merge provenance are kept, and so is each row that run gave another shard; a failure of one of those tests the rerun ran appears as a run error. The
    /// usage adds up both runs.
    /// </summary>
    public static Report FoldLastRun(Report current, Report lastRun)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(lastRun);

        // An exploration that wrote to the same output is not a pass of the suite.
        if (lastRun.Run.Project.Id != current.Run.Project.Id || lastRun.Run.Explore is not null)
        {
            return current;
        }

        var carried = current.Run.Carried;
        var carriedById = new OrderedDictionary<string, Reports.ReportResult>(StringComparer.Ordinal);
        foreach (var result in carried?.Results ?? [])
        {
            carriedById[result.Id] = result;
        }

        var currentIds = new HashSet<string>(current.Run.Results.Select(result => result.Id), StringComparer.Ordinal);

        // The run before's own carried rows stand for the tests it left out, over their filtered rows.
        // Sharding happens before --repeat-each, so ownership is independent of a repeat's result id.
        var otherShardKeys = new HashSet<string>(
            lastRun.Run.Results.Where(row => row.Skip?.OtherShard == true).Select(TestKey),
            StringComparer.Ordinal
        );
        bool BelongsToOtherShard(Reports.ReportResult row) => otherShardKeys.Contains(TestKey(row));
        var beforeById = RowsById(
            lastRun.Run.Results,
            (lastRun.Run.Carried?.Results ?? []).Where(row => !BelongsToOtherShard(row)),
            result => result.Id,
            result => result.Selected
        );

        var leftovers = new OrderedDictionary<string, List<Reports.ReportResult>>(StringComparer.Ordinal);
        foreach (var result in beforeById.Values.Where(result => !currentIds.Contains(result.Id)))
        {
            var key = TestKey(result);
            if (!leftovers.TryGetValue(key, out var list))
            {
                leftovers[key] = list = [];
            }

            list.Add(result);
        }

        var firstOfKey = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var result in current.Run.Results.OrderBy(result => result.Repeat))
        {
            firstOfKey.TryAdd(TestKey(result), result.Id);
        }

        var results = new List<Reports.ReportResult>();
        var otherShardFailures = new List<Reports.ReportError>();
        var otherShardGroupIds = new HashSet<string?>(
            (lastRun.Run.Carried?.Results ?? [])
                .Concat(carriedById.Values)
                .Where(BelongsToOtherShard)
                .Select(row => row.SerialGroupId),
            StringComparer.Ordinal
        );
        var currentGroups = current.Run.SerialGroups.ToDictionary(group => group.Id, StringComparer.Ordinal);

        // The groups of further repeats a serial member folds in, by the group its rerun result names.
        var absorbed = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var result in current.Run.Results)
        {
            beforeById.TryGetValue(result.Id, out var previous);
            if (BelongsToOtherShard(result))
            {
                if (result.SerialGroupId is not null)
                {
                    otherShardGroupIds.Add(result.SerialGroupId);
                }

                if (previous?.Skip?.OtherShard == true)
                {
                    results.Add(previous);
                }

                if (result.Selected && FailedStatuses.Contains(result.Status))
                {
                    otherShardFailures.Add(OtherShardFailure(result, currentGroups));
                }

                continue;
            }

            if (!result.Selected)
            {
                // A row the run before holds a result for has every attempt so far; a carried one only the last run's.
                var held = previous is { Selected: true } ? previous : null;
                results.Add(held ?? carriedById.GetValueOrDefault(result.Id) ?? previous ?? result);
                continue;
            }

            var key = TestKey(result);
            List<Reports.ReportResult> extra =
                firstOfKey[key] == result.Id && leftovers.TryGetValue(key, out var found) ? found : [];
            if (extra.Count > 0)
            {
                leftovers.Remove(key);
            }

            if (result.SerialGroupId is { } groupId)
            {
                if (!absorbed.TryGetValue(groupId, out var groups))
                {
                    absorbed[groupId] = groups = new HashSet<string>(StringComparer.Ordinal);
                }

                foreach (var repeat in extra)
                {
                    if (repeat.SerialGroupId is { } other && other != groupId)
                    {
                        groups.Add(other);
                    }
                }

                if (groups.Count == 0)
                {
                    absorbed.Remove(groupId);
                }
            }

            results.Add(FoldRerun(result, previous is null ? extra : [previous, .. extra]));
        }

        foreach (var extra in leftovers.Values)
        {
            results.AddRange(extra);
        }

        var referencedGroups = new HashSet<string?>(
            results.Select(result => result.SerialGroupId),
            StringComparer.Ordinal
        );
        var beforeGroups = RowsById(
            lastRun.Run.SerialGroups,
            lastRun.Run.Carried?.SerialGroups ?? [],
            group => group.Id,
            _ => true
        );
        var absorbedIds = new HashSet<string>(absorbed.Values.SelectMany(ids => ids), StringComparer.Ordinal);
        var carriedGroups = (carried?.SerialGroups ?? []).Where(group =>
            !currentGroups.ContainsKey(group.Id) && !beforeGroups.ContainsKey(group.Id)
        );
        var serialGroups = new List<Reports.ReportSerialGroup>(
            beforeGroups
                .Values.Where(group => !currentGroups.ContainsKey(group.Id) && !absorbedIds.Contains(group.Id))
                .Concat(carriedGroups)
                .Concat(
                    current.Run.SerialGroups.Select(group =>
                        FoldGroup(
                            group,
                            [
                                .. beforeGroups.TryGetValue(group.Id, out var own)
                                    ? new[] { own }
                                    : Array.Empty<Reports.ReportSerialGroup>(),
                                .. (absorbed.TryGetValue(group.Id, out var ids) ? ids : [])
                                    .Where(beforeGroups.ContainsKey)
                                    .Select(id => beforeGroups[id])
                                    .OrderBy(joined => joined.Repeat ?? 0),
                            ]
                        )
                    )
                )
                .Where(group => !otherShardGroupIds.Contains(group.Id) || referencedGroups.Contains(group.Id))
        );

        // A later rerun can leave a previously widened consumer owed through a filter.
        var carriedGroupMap = (carried?.SerialGroups ?? []).ToDictionary(group => group.Id, StringComparer.Ordinal);
        foreach (var row in carriedById.Values)
        {
            if (BelongsToOtherShard(row) && FailedStatuses.Contains(row.Status))
            {
                otherShardFailures.Add(OtherShardFailure(row, carriedGroupMap));
            }
        }

        var carriedErrors = carried?.Errors ?? [];
        var carriedFailure =
            carriedErrors.Count > 0
            || carriedById.Values.Any(result => result.Status != Reports.ResultStatus.Interrupted)
            || results.Exists(result => result.Selected && FailedStatuses.Contains(result.Status));
        return current with
        {
            Run = current.Run with
            {
                Status =
                    carriedFailure && current.Run.Status == ReportRunStatus.Passed
                        ? ReportRunStatus.Failed
                        : current.Run.Status,
                ExitCode = carriedFailure && current.Run.ExitCode == 0 ? 1 : current.Run.ExitCode,
                StartedAt = lastRun.Run.StartedAt,
                DurationMs = RunDuration(lastRun.Run) + RunDuration(current.Run),
                SerialGroups = serialGroups,
                Results = results,
                Errors = [.. current.Run.Errors, .. carriedErrors, .. otherShardFailures],
                Summary = Summarize(results, serialGroups, current.Run.Summary),
                Filters = lastRun.Run.Filters,
                Changes = lastRun.Run.Changes,
                Usage = CombineReportUsage(lastRun.Run.Usage, current.Run.Usage, results.Count),

                // The run that chose the tests decides the shard and merge provenance, so the rerun's own are dropped.
                Shard = lastRun.Run.Shard,
                Merge = lastRun.Run.Merge,
            },
        };
    }

    /// <summary>Reads the duration of a pass. Wall time is used for older reports (upstream's <c>runDuration</c>).</summary>
    private static long RunDuration(Reports.ReportRun run) =>
        run.DurationMs ?? (long)(((run.FinishedAt ?? run.StartedAt) - run.StartedAt).TotalMilliseconds);

    /// <summary>Show a failure that affected the rerun without adding the test to this shard's totals (upstream's <c>otherShardFailure</c>).</summary>
    private static Reports.ReportError OtherShardFailure(
        Reports.ReportResult result,
        IReadOnlyDictionary<string, Reports.ReportSerialGroup> groups
    )
    {
        var error = Reports.Outcome.Of(result, groups).Verdict.Error;
        var detail = error is null ? Reports.FailureText.KebabName(result.Status) : error.Message;
        var name = string.Join(" › ", result.TitlePath);
        return new Reports.ReportError
        {
            Category = error?.Category ?? Reports.ErrorCategory.Test,
            Code = error?.Code ?? "ERROR",
            Message = $"Rerun test assigned to another shard ({name}, repeat {result.Repeat + 1}): {detail}",
            Phase = Reports.ErrorPhase.Report,
            Source = error?.Source,
        };
    }
}
