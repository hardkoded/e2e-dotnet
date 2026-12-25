// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;

// The public report types share their names with the internal records of the run, so this lives beside them.
namespace E2E.Reports;

/// <summary>What a rerun's collection found: the tests it collected by id, and the files it discovered but could not collect (upstream's <c>RerunCollection</c>).</summary>
/// <param name="TestIds">The id of every test collection found, a setup no selected test needed among them.</param>
/// <param name="UncollectedFiles">The files the run found but could not collect. The port finds tests by reflection, so it has none.</param>
internal sealed record RerunCollection(IReadOnlySet<string> TestIds, IReadOnlySet<string> UncollectedFiles);

/// <summary>
/// The report a <c>--last-failed</c> rerun selected from, with the JSON it was read from (.NET-only: the typed <see cref="Report"/> is what upstream
/// holds; the port writes the <c>carried</c> block from the previous document's own JSON, so a carried result is the run before's, byte for byte, and the
/// typed form need not write the wire form back).
/// </summary>
/// <param name="Report">The typed report.</param>
/// <param name="Document">The document it was read from.</param>
internal sealed record PreviousRun(Report Report, JsonObject Document)
{
    /// <summary>The <c>carried</c> block as the schema spells it: the wire form the previous document had for each result and error of <paramref name="carried"/>, which <see cref="LastRun.CarryForward"/> took from it.</summary>
    public JsonObject Carried(ReportCarried carried)
    {
        ArgumentNullException.ThrowIfNull(carried);
        var run = (JsonObject)Document["run"]!;
        var before = run["carried"] as JsonObject;
        return new JsonObject
        {
            ["results"] = new JsonArray([
                .. carried.Results.Select(result =>
                    Locate(
                        result,
                        Report.Run.Results,
                        run["results"]!.AsArray(),
                        Report.Run.Carried?.Results,
                        before?["results"]?.AsArray()
                    )
                ),
            ]),
            ["serialGroups"] = new JsonArray([
                .. carried.SerialGroups.Select(group =>
                    Locate(
                        group,
                        Report.Run.SerialGroups,
                        run["serialGroups"]!.AsArray(),
                        Report.Run.Carried?.SerialGroups,
                        before?["serialGroups"]?.AsArray()
                    )
                ),
            ]),
            ["errors"] = new JsonArray([
                .. carried.Errors.Select(error =>
                    Locate(
                        error,
                        Report.Run.Errors,
                        run["errors"]!.AsArray(),
                        Report.Run.Carried?.Errors,
                        before?["errors"]?.AsArray()
                    )
                ),
            ]),
        };
    }

    // The node at the place the item has in the typed list; the lists were read from the document in order.
    private static JsonNode? Locate<T>(
        T item,
        IReadOnlyList<T> list,
        JsonArray nodes,
        IReadOnlyList<T>? carriedList,
        JsonArray? carriedNodes
    )
        where T : class
    {
        for (var index = 0; index < list.Count; index++)
        {
            if (ReferenceEquals(list[index], item))
            {
                return nodes[index]!.DeepClone();
            }
        }

        for (var index = 0; carriedList is not null && index < carriedList.Count; index++)
        {
            if (ReferenceEquals(carriedList[index], item))
            {
                return carriedNodes![index]!.DeepClone();
            }
        }

        throw new InvalidOperationException("A carried item is not one of the previous run's.");
    }
}

/// <summary>
/// What <c>--last-failed</c> reads back from the previous run's report (upstream's <c>run/last-run.ts</c>). A
/// carried block's <c>serialGroups</c> are the groups its carried results' attempts live on, and <see cref="ReportArtifactPaths"/> reads their attempts too.
/// <see cref="FileDurationsOf"/>, <see cref="PreviousFileDurationsAsync"/> and <see cref="FileDurationKey"/> read how long each file took (upstream's timings history); the port has no scheduler, since the test framework owns the order of files, so nothing in the run calls them yet. <see cref="ReadWithRerunsAsync"/> is uncalled too: the port writes no <c>report-with-reruns.json</c>.
/// </summary>
internal static class LastRun
{
    /// <summary>Skips that stand for a test the run could not carry out, as opposed to one it chose not to.</summary>
    internal static readonly HashSet<SkipCause> UndeliveredSkips =
    [
        SkipCause.SetupFailed,
        SkipCause.SerialPredecessorFailed,
        SkipCause.HookFailed,
        SkipCause.InfrastructureUnavailable,
        SkipCause.FailureLimit,
        SkipCause.TimeLimit,
    ];

    /// <summary>The id <c>--last-failed</c> names a result by: its test, target, and agent, whichever its repeat.</summary>
    private static string RerunId(ReportResult result) => Ids.ResultId(result.TestId, result.TargetId, result.Agent);

    /// <summary>Whether a run error is a failed <c>beforeAll</c> or <c>afterAll</c>, the failures <c>--last-failed</c> runs the scope of again.</summary>
    internal static bool IsSuiteHookFailure(ReportError error) =>
        error.Phase is ErrorPhase.BeforeAll or ErrorPhase.AfterAll;

    /// <summary>Whether a run error is a rejection no test carries (<c>UNHANDLED_REJECTION</c>).</summary>
    private static bool IsStrayRejection(ReportError error) => error.Code == "UNHANDLED_REJECTION";

    /// <summary>Whether a result is one <c>--last-failed</c> runs again: it did not pass, or the run never got to it.</summary>
    private static bool DidNotPass(ReportResult result) =>
        result.Status switch
        {
            ResultStatus.Failed or ResultStatus.TimedOut or ResultStatus.Interrupted => true,
            ResultStatus.Skipped => result.Skip is { } skip && UndeliveredSkips.Contains(skip.Cause),
            _ => false,
        };

    /// <summary>
    /// Whether a failed suite hook covered a result: same file and target, and declared inside the hook's describe. A hook failure is a run
    /// error no result carries, so a test whose body passed there still has to run again. An error that names no scope covers every test,
    /// since nothing narrower is known to be safe.
    /// </summary>
    private static bool InHookScope(ReportResult result, ReportError error) =>
        error.Scope is not { } scope
        || (
            result.File == scope.File
            && result.TargetId == scope.TargetId
            && result.TitlePath.Count > scope.TitlePath.Count
            && scope.TitlePath.Select((title, index) => result.TitlePath[index] == title).All(same => same)
        );

    private static ConfigurationException NoLastRun(string message, Exception? cause = null) =>
        cause is null
            ? new ConfigurationException("NO_LAST_RUN", message)
            : new ConfigurationException("NO_LAST_RUN", message, cause);

    /// <summary>
    /// The previous run's report, read from where this run will write its own. It is what <c>--last-failed</c> selects from, and reporters receive it as
    /// <see cref="FinishedRun.LastRun"/> so one can fold the rerun into it. A missing or unreadable report is <c>NO_LAST_RUN</c>.
    /// </summary>
    public static async Task<Report> ReadLastRunAsync(
        string reportPath,
        CancellationToken cancellationToken = default
    ) => (await ReadPreviousRunAsync(reportPath, cancellationToken).ConfigureAwait(false)).Report;

    /// <summary><see cref="ReadLastRunAsync"/> with the document it read (.NET-only, see <see cref="PreviousRun"/>).</summary>
    public static async Task<PreviousRun> ReadPreviousRunAsync(
        string reportPath,
        CancellationToken cancellationToken = default
    )
    {
        string text;
        try
        {
            text = await File.ReadAllTextAsync(reportPath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw NoLastRun(
                $"--last-failed needs the report of a previous run, and none is at {reportPath}; run once without the flag first"
            );
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw NoLastRun(
                $"--last-failed could not read the previous run's report at {reportPath}: {ex.Message}",
                ex
            );
        }

        JsonNode? document;
        try
        {
            document = JsonNode.Parse(text);
        }
        catch (JsonException ex)
        {
            throw NoLastRun($"--last-failed found no report in {reportPath}: {ex.Message}", ex);
        }

        var holdsSomethingElse =
            $"--last-failed needs a report-1 document at {reportPath}, which holds something else; run once without the flag to write one";
        if (document is not JsonObject root || !IsReport(root))
        {
            throw NoLastRun(holdsSomethingElse);
        }

        try
        {
            return new PreviousRun(ReportSerializer.Read(root), root);
        }
        catch (Exception ex)
            when (ex is JsonException or InvalidOperationException or NotSupportedException or FormatException)
        {
            throw NoLastRun(holdsSomethingElse, ex);
        }
    }

    /// <summary>
    /// The runs before a <c>--last-failed</c> rerun, folded into one: the <c>report-with-reruns.json</c> the last run wrote when it was a rerun itself, and
    /// null when there is none, or it is not a report of the same run as <paramref name="lastRun"/> (<c>report.json</c>): a run that stopped part way, or a
    /// file left by another tool. Like the timings history the file only adds to the report, so one that cannot be read is no history.
    /// </summary>
    public static async Task<Report?> ReadWithRerunsAsync(
        string filePath,
        Report lastRun,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(lastRun);
        try
        {
            var text = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
            if (JsonNode.Parse(text) is not JsonObject root || !IsReport(root) || !IsFoldable(root))
            {
                return null;
            }

            var document = ReportSerializer.Read(root);
            return document.Run.Id == lastRun.Run.Id ? document : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // The usage totals the fold adds up, each a number in a report-1 document.
    private static readonly string[] UsageFields =
    [
        "maxAgentContextBytes",
        "maxLedgerBytes",
        "maxObservationBytes",
        "artifactBytes",
        "downloads",
        "events",
        "modelTokens",
        "maxModelCallsInStep",
        "maxActionStepsInStep",
    ];

    // Whether a report holds what the fold reads beyond what IsReport checks: the run's project, start, and usage, each result's test, target, agent, and
    // repeat, and each serial group's id, repeat, and members. A history file without them is no history, rather than a fold that throws part way.
    private static bool IsFoldable(JsonObject document)
    {
        var run = (JsonObject)document["run"]!;
        var carried = run["carried"] as JsonObject;
        var results = ((JsonArray)run["results"]!).Concat((carried?["results"] as JsonArray) ?? []);
        var groups = ((JsonArray)run["serialGroups"]!).Concat((carried?["serialGroups"] as JsonArray) ?? []);
        return Text(run, "id") is not null
            && run["project"] is JsonObject project
            && Text(project, "id") is not null
            && Text(run, "startedAt") is not null
            && (IsNumber(run["durationMs"]) || Text(run, "finishedAt") is not null)
            && run["usage"] is JsonObject usage
            && UsageFields.All(field => IsNumber(usage[field]))
            && results.All(result =>
                result is JsonObject row
                && Text(row, "testId") is not null
                && Text(row, "targetId") is not null
                && Text(row, "agent") is not null
                && IsNumber(row["repeat"])
            )
            && groups.All(group => group is JsonObject row && IsFoldableGroup(row));
    }

    // Whether a serial group has the id, repeat, and attempt members the fold and the tally read.
    private static bool IsFoldableGroup(JsonObject group) =>
        Text(group, "id") is not null
        && IsNumber(group["repeat"])
        && group["attempts"] is JsonArray attempts
        && attempts.All(attempt =>
            attempt is JsonObject row
            && row["members"] is JsonArray members
            && members.All(member =>
                member is JsonObject m && Text(m, "testId") is not null && Text(m, "status") is not null
            )
        );

    private static bool IsNumber(JsonNode? node) => node is JsonValue value && value.TryGetValue<double>(out _);

    // Whether a result stands for a test its run did not carry out whole: left out by a filter, never reached, or with an attempt cut short, which a retry
    // after a failure leaves under the earlier verdict. A test its platforms or targets list keeps off the target is not left out: no run of that target
    // would ever carry it out, so it does not make its file partial.
    private static bool LeftUnmeasured(ReportResult result) =>
        (!result.Selected && result.Skip?.Cause is not (SkipCause.PlatformUnavailable or SkipCause.TargetUnavailable))
        || result.Status == ResultStatus.Interrupted
        || result.Attempts.Any(attempt => attempt.Status == AttemptStatus.Interrupted)
        || (result.Skip is { } skip && UndeliveredSkips.Contains(skip.Cause));

    /// <summary>
    /// How long each file took for each target in a report, keyed by <c>target::file</c>: every attempt of every result and serial group summed. A file has
    /// an entry only when the run carried out all of it, once: a file with a test a filter or <c>--last-failed</c> left out, or one an interrupt or a limit
    /// cut short, would read as faster than it is, and a repeat past the first would read as slower. A file with no attempt has none either.
    /// </summary>
    public static IReadOnlyDictionary<string, long> FileDurationsOf(Report report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var cutShort = report.Run.SerialGroups.Where(group =>
            group.Attempts.Any(attempt => attempt.Status == AttemptStatus.Interrupted)
        );
        var partial = report
            .Run.Results.Where(LeftUnmeasured)
            .Select(result => FileDurationKey(result.TargetId, result.File))
            .Concat(cutShort.Select(group => FileDurationKey(group.TargetId, group.File)))
            .ToHashSet();
        var durations = new Dictionary<string, long>();
        foreach (var (key, attempts, repeat) in Units(report))
        {
            if (attempts.Count == 0 || repeat > 0 || partial.Contains(key))
            {
                continue;
            }

            durations[key] = durations.GetValueOrDefault(key) + attempts.Sum(attempt => attempt);
        }

        return durations;
    }

    // Every result and serial group as its duration key, the durations of its attempts, and its repeat.
    private static IEnumerable<(string Key, IReadOnlyList<long> Attempts, int Repeat)> Units(Report report)
    {
        foreach (var result in report.Run.Results)
        {
            yield return (
                FileDurationKey(result.TargetId, result.File),
                [.. result.Attempts.Select(attempt => attempt.DurationMs)],
                result.Repeat
            );
        }

        foreach (var group in report.Run.SerialGroups)
        {
            yield return (
                FileDurationKey(group.TargetId, group.File),
                [.. group.Attempts.Select(attempt => attempt.DurationMs)],
                group.Repeat ?? 0
            );
        }
    }

    /// <summary>
    /// How long each file took for each target in the previous run, read from its report (see <see cref="FileDurationsOf"/>). No readable report is no
    /// history, never an error.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, long>> PreviousFileDurationsAsync(
        string reportPath,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return FileDurationsOf(await ReadLastRunAsync(reportPath, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new Dictionary<string, long>();
        }
    }

    /// <summary>The key <see cref="FileDurationsOf"/> files one target's file under.</summary>
    public static string FileDurationKey(string targetName, string file) => $"{targetName}::{file}";

    /// <summary>
    /// The result ids of a report's tests that did not pass: failed, timed out, interrupted, or skipped because a setup, a serial predecessor, a hook, the
    /// worker, or the failure limit stopped it, every selected test in the scope of a <c>beforeAll</c> or <c>afterAll</c> that failed, until a run where that hook
    /// passes, every selected test when the run reported <c>UNHANDLED_REJECTION</c> (no single test can be blamed for certain), except a setup, whose
    /// consumers the run may have left out, and every test the report carries from an earlier run that it did not run again. An explicit skip and a filtered test
    /// passed in the sense that matters here: nothing to run again. The ids are <c>ResultId(testId, target, agent)</c>, so a test is named per target and agent
    /// whichever of its <c>--repeat-each</c> runs did not pass.
    /// </summary>
    public static IReadOnlySet<string> LastFailedIds(Report document)
    {
        var hookFailures = document.Run.Errors.Where(IsSuiteHookFailure).ToList();
        var stray = document.Run.Errors.Any(IsStrayRejection);
        bool Rerun(ReportResult result) =>
            DidNotPass(result)
            || (
                result.Selected
                && (
                    (stray && result.Kind != ResultKind.Setup)
                    || hookFailures.Exists(error => InHookScope(result, error))
                )
            );
        var ids = new HashSet<string>(document.Run.Results.Where(Rerun).Select(RerunId), StringComparer.Ordinal);
        foreach (var result in document.Run.Carried?.Results ?? [])
        {
            ids.Add(RerunId(result));
        }

        return ids;
    }

    /// <summary>
    /// Every artifact file a report points at, by its report path (relative to the results directory): the files of the attempts of its results, and of
    /// what it carries. What a <c>--last-failed</c> rerun keeps of the tree when it starts. An artifact that is only a link has no path.
    /// </summary>
    public static IReadOnlySet<string> ReportArtifactPaths(Report document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var results = document.Run.Results.Concat(document.Run.Carried?.Results ?? []);
        var groups = document.Run.SerialGroups.Concat(document.Run.Carried?.SerialGroups ?? []);
        return new HashSet<string>(
            results
                .SelectMany(result => result.Attempts)
                .Select(attempt => attempt.Artifacts)
                .Concat(groups.SelectMany(group => group.Attempts).Select(attempt => attempt.Artifacts))
                .SelectMany(artifacts => artifacts)
                .Select(artifact => artifact.Path)
                .OfType<string>(),
            StringComparer.Ordinal
        );
    }

    /// <summary>Whether two suite hook failures are the same hook's: one phase, one scope.</summary>
    private static bool SameHook(ReportError a, ReportError b)
    {
        if (a.Phase != b.Phase)
        {
            return false;
        }

        if (a.Scope is null || b.Scope is null)
        {
            return a.Scope is null && b.Scope is null;
        }

        return a.Scope.File == b.Scope.File
            && a.Scope.TargetId == b.Scope.TargetId
            && a.Scope.TitlePath.SequenceEqual(b.Scope.TitlePath);
    }

    /// <summary>
    /// What a <c>--last-failed</c> rerun carries forward from the report it selected from: every result that report owed a rerun and this run did not run,
    /// as the run that last ran it reported it; the suite hook failures whose scope still holds one of them; and the rejections no test carries. A result is
    /// owed when it did not pass, when it is in the scope of a failed <c>beforeAll</c> or <c>afterAll</c> this run did not see pass, or when a part of the
    /// report it came from reported <c>UNHANDLED_REJECTION</c> and it is no setup: a hook whose scope this run ran again without it failing is resolved, and
    /// one that failed again is this run's own error, which still makes its left-out tests owed. A test this run did not run is one it collected
    /// (<paramref name="collected"/>, by test id), on a target the config still has, that it did not select: left out by a filter, on a target or agent the run
    /// did not ask for, or a setup no selected test needed, which the report lists no row for. A test in a file the run found but could not collect is still
    /// there and stays carried. A test the run no longer collects cannot run again and is dropped. A test this run selected is no longer carried, whatever its
    /// outcome: its own result says it now. The result and error objects returned are those of <paramref name="lastRun"/>. Null when nothing is carried.
    /// </summary>
    public static ReportCarried? CarryForward(Report lastRun, Report current, RerunCollection collected)
    {
        var selected = new HashSet<string>(
            current.Run.Results.Where(result => result.Selected).Select(RerunId),
            StringComparer.Ordinal
        );
        var targets = new HashSet<string>(current.Run.Targets.Select(target => target.Id), StringComparer.Ordinal);
        bool StillThere(ReportResult result) =>
            collected.TestIds.Contains(result.TestId) || collected.UncollectedFiles.Contains(result.File);
        bool NotRun(ReportResult result) =>
            !selected.Contains(RerunId(result)) && StillThere(result) && targets.Contains(result.TargetId);

        var failedAgain = current.Run.Errors.Where(IsSuiteHookFailure).ToList();
        var hooks = lastRun.Run.Errors.Concat(lastRun.Run.Carried?.Errors ?? []).Where(IsSuiteHookFailure).ToList();
        bool ReportedAgain(ReportError error) => failedAgain.Exists(again => SameHook(again, error));
        bool PassedAgain(ReportError error) =>
            !ReportedAgain(error)
            && current.Run.Results.Any(result =>
                result.Selected && result.Status != ResultStatus.Skipped && InHookScope(result, error)
            );
        var unresolved = hooks.Where(error => !PassedAgain(error)).ToList();

        // Each part of the earlier report owes its tests on its own: the run, and what it carried from further back.
        var results = new List<ReportResult>();
        var strays = new Dictionary<string, ReportError>(StringComparer.Ordinal);
        var strayOrder = new List<string>();
        void Owe(IReadOnlyList<ReportResult> partResults, IReadOnlyList<ReportError> partErrors)
        {
            var partStrays = partErrors.Where(IsStrayRejection).ToList();
            var owed = partResults
                .Where(result =>
                    result.Selected
                    && NotRun(result)
                    && (
                        (partStrays.Count > 0 && result.Kind != ResultKind.Setup)
                        || DidNotPass(result)
                        || unresolved.Exists(error => InHookScope(result, error))
                    )
                )
                .ToList();
            results.AddRange(owed);
            if (owed.Count == 0)
            {
                return;
            }

            // The same rejection carried from further back is owed once, by its message.
            foreach (var stray in partStrays)
            {
                if (!strays.ContainsKey(stray.Message))
                {
                    strayOrder.Add(stray.Message);
                }

                strays[stray.Message] = stray;
            }
        }

        Owe(lastRun.Run.Results, lastRun.Run.Errors);
        if (lastRun.Run.Carried is { } carried)
        {
            Owe(carried.Results, carried.Errors);
        }

        if (results.Count == 0)
        {
            return null;
        }

        var hookErrors = unresolved
            .Where(error => !ReportedAgain(error) && results.Exists(result => InHookScope(result, error)))
            .ToList();
        var errors = hookErrors.Concat(strayOrder.Select(message => strays[message])).ToList();
        var groupIds = new HashSet<string>(
            results.Select(result => result.SerialGroupId).OfType<string>(),
            StringComparer.Ordinal
        );
        var currentGroupIds = new HashSet<string>(
            current.Run.SerialGroups.Select(group => group.Id),
            StringComparer.Ordinal
        );
        var serialGroups = lastRun
            .Run.SerialGroups.Concat(lastRun.Run.Carried?.SerialGroups ?? [])
            .Where(group => groupIds.Contains(group.Id) && !currentGroupIds.Contains(group.Id))
            .ToList();
        return new ReportCarried
        {
            Results = results,
            SerialGroups = serialGroups,
            Errors = errors,
        };
    }

    /// <summary>
    /// The shape the read relies on: a report-1 envelope whose every result has the fields read here. A hand-edited or truncated file that lacks them is
    /// not a report, rather than a crash on the first bad entry.
    /// </summary>
    internal static bool IsReport(JsonObject document) =>
        Text(document, "schemaVersion") == "report-1"
        && document["run"] is JsonObject run
        && IsRunPart(run)
        && (!run.ContainsKey("carried") || (run["carried"] is JsonObject carried && IsRunPart(carried)));

    // A run, or what one carries: results and errors of the shape read here, and its serial groups.
    private static bool IsRunPart(JsonObject part) =>
        part["results"] is JsonArray results
        && results.All(result => result is JsonObject row && IsResult(row))
        && part["errors"] is JsonArray errors
        && errors.All(error => error is JsonObject row && IsError(row))
        && part["serialGroups"] is JsonArray groups
        && groups.All(group => group is JsonObject row && HasAttempts(row));

    // Whether a result or serial group lists its attempts, each with its artifacts, the way a rerun reads them.
    private static bool HasAttempts(JsonObject value) =>
        value["attempts"] is JsonArray attempts
        && attempts.All(attempt => attempt is JsonObject row && HasArtifacts(row));

    // Whether an attempt lists its artifacts as records whose path, when there is one, is a string.
    private static bool HasArtifacts(JsonObject attempt) =>
        attempt["artifacts"] is JsonArray artifacts
        && artifacts.All(artifact =>
            artifact is JsonObject row
            && (!row.ContainsKey("path") || row["path"] is JsonValue { } path && path.TryGetValue<string>(out _))
        );

    private static bool IsResult(JsonObject result) =>
        Text(result, "id") is not null
        && Text(result, "status") is not null
        && Text(result, "file") is not null
        && result["titlePath"] is JsonArray
        && HasAttempts(result)
        && (!result.ContainsKey("skip") || (result["skip"] is JsonObject skip && Text(skip, "cause") is not null));

    private static bool IsError(JsonObject error) =>
        (!error.ContainsKey("phase") || Text(error, "phase") is not null)
        && (
            !error.ContainsKey("scope")
            || (
                error["scope"] is JsonObject scope
                && Text(scope, "file") is not null
                && Text(scope, "targetId") is not null
                && scope["titlePath"] is JsonArray
            )
        );

    // The string a property holds; null when it is absent or holds something else.
    private static string? Text(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
