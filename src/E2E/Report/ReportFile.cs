// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using E2E.Internal;
using FinishedRun = E2E.Reports.FinishedRun;
using GitInfo = E2E.Reports.GitInfo;
using LastRun = E2E.Reports.LastRun;
using PreviousRun = E2E.Reports.PreviousRun;
using Report = E2E.Reports.Report;
using RerunCollection = E2E.Reports.RerunCollection;

namespace E2E;

/// <summary>
/// <c>report.json</c>, the report-1 document of the run. .NET-only: upstream's runner builds the document once, when the run ends
/// (<c>report/build.ts</c>), and writes it with its <c>file</c> reporter. A test framework runs the port's attempts as sessions of its own,
/// with no run around them that ends, so each session adds its attempt to the process's run and the whole document is written again, atomically.
/// The file is complete after every attempt; its <c>finishedAt</c> and <c>status</c> are those of the attempts so far, not final. Sessions
/// that share an output directory but not a process overwrite one another's document.
/// </summary>
internal static class ReportFile
{
    /// <summary>The file the document goes to, in the output directory beside <c>results/</c>.</summary>
    public const string FileName = "report.json";

    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, RunState> Runs = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, Lazy<Task<GitInfo?>>> Detections = new(StringComparer.Ordinal);

    private sealed class Entry(ReportResult result)
    {
        public ReportResult Result { get; set; } = result;

        /// <summary>The result as the document spells it, redacted; null until the next write builds it.</summary>
        public JsonNode? Node { get; set; }

        /// <summary>The revision of the secrets beside the session (<see cref="Secrecy.BesideRevision"/>) when <see cref="Node"/> was built.</summary>
        public int NodeRevision { get; set; }

        public Func<string, string> Redact { get; set; } = text => text;
    }

    private sealed class RunState(string runId, string projectRoot, DateTimeOffset startedAt, Task<GitInfo?> git)
    {
        public string ProjectRoot { get; } = projectRoot;

        public SemaphoreSlim Write { get; } = new(1, 1);

        public string RunId { get; } = runId;

        /// <summary>The earliest start of an attempt added so far: tests that run in parallel finish in any order.</summary>
        public DateTimeOffset StartedAt { get; set; } = startedAt;

        public Task<GitInfo?> Git { get; } = git;

        /// <summary>The resolved config the run holds, once the host (<see cref="WriteLeftOutAsync"/>) or a session (<see cref="WriteAsync"/>) passes one; the document's <c>project.configDigest</c> reads it.</summary>
        public ResolvedConfig? Config { get; set; }

        public Dictionary<string, Entry> Results { get; } = new(StringComparer.Ordinal);

        /// <summary>The serial groups the run ran, by group id, with the redactor of the session that last wrote each.</summary>
        public Dictionary<string, (ReportSerialGroup Group, Func<string, string> Redact)> SerialGroups { get; } =
            new(StringComparer.Ordinal);

        public List<ReportTarget> Targets { get; } = [];

        /// <summary>The errors of no test that ended the run (upstream's <c>runErrors</c>).</summary>
        public List<ReportError> RunErrors { get; } = [];

        /// <summary>A run error aborted the run (upstream's <c>runAborted</c>): the attempts it cut short do not make it exit 130.</summary>
        public bool Aborted { get; set; }

        public ReportExplore? Explore { get; set; }

        /// <summary>The file on disk lacks the last change to the run: its write failed or has not finished.</summary>
        public bool Behind { get; set; }

        /// <summary>Why the last write of the document failed; null when it succeeded.</summary>
        public string? WriteFailure { get; set; }

        /// <summary>The trace page written for each test that kept one, by result id, as a path from the project root (<see cref="FinishedRun.Traces"/>).</summary>
        public Dictionary<string, string> Traces { get; } = new(StringComparer.Ordinal);

        /// <summary>Set once a session of the run was cancelled by the user (upstream's <c>interruptController.signal.aborted</c>); read from the results the run holds.</summary>
        public bool Interrupted { get; set; }

        /// <summary>The run's limits: the largest any test's agents allowed.</summary>
        public ReportLimits? Limits { get; set; }

        /// <summary>The change the test filters judged (<c>run.changes</c>); null when no filter had a say.</summary>
        public ReportChanges? Changes { get; set; }

        /// <summary>
        /// The id of the target the left-out tests named when no session had described one (it has no engine to describe); the first session
        /// takes its place, since a fixture can run on a target of another name than the config's.
        /// </summary>
        public string? Placeholder { get; set; }

        /// <summary>The ids of the targets only an off-target skip has named, which the first session on each describes.</summary>
        public HashSet<string> Undescribed { get; } = new(StringComparer.Ordinal);

        /// <summary>What each test filter decided (<c>run.filters</c>), in order.</summary>
        public IReadOnlyList<ReportFilter> Filters { get; set; } = [];

        /// <summary>The report a <c>--last-failed</c> rerun selected from; null for any other run. Reporters get it as <see cref="FinishedRun.LastRun"/>, and the document carries what it owed.</summary>
        public PreviousRun? Previous { get; set; }

        /// <summary>What the rerun's collection found, which decides what the document still carries; set with <see cref="Previous"/>.</summary>
        public RerunCollection? Collected { get; set; }
    }

    /// <summary>Where the document of the run whose results go to <paramref name="resultsRoot"/> is written.</summary>
    public static string PathFor(string resultsRoot) =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(resultsRoot))!, FileName);

    /// <summary>
    /// The commit of the project at <paramref name="projectRoot"/>, asked of the version control once per process and root, so a run of many
    /// sessions starts no process per session. A lookup that failed is not kept: the next call asks again. <paramref name="detect"/> is for tests.
    /// </summary>
    internal static async Task<GitInfo?> DetectGit(string projectRoot, Func<string, Task<GitInfo?>>? detect = null)
    {
        // The lazy keeps two sessions that ask together from both starting a lookup; the task inside keeps no exception, so a failure is evicted below.
        var detection = Detections.GetOrAdd(projectRoot, root => new Lazy<Task<GitInfo?>>(async () =>
            detect is null
                ? await GitInfoDetection.DetectAsync(root, EnvironmentVariables()).ConfigureAwait(false)
                : await detect(root).ConfigureAwait(false)
        ));
        try
        {
            return await detection.Value.ConfigureAwait(false);
        }
        catch (Exception)
        {
            Detections.TryRemove(new KeyValuePair<string, Lazy<Task<GitInfo?>>>(projectRoot, detection));
            throw;
        }
    }

    /// <summary>The project's root: the one given, else the parent of the results directory (the output directory).</summary>
    public static string ProjectRootOf(string? projectRoot, string resultsRoot) =>
        projectRoot ?? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(resultsRoot))!;

    /// <summary>
    /// How a run stands, from its results alone (upstream's <c>statusOf</c> of the exit code that <c>verdictExitCodes</c> implies). A
    /// blocked run reads <c>error</c> here and <c>blocked</c> once <see cref="BuildReport.DeriveRunStatus"/> has read its results.
    /// <paramref name="interrupted"/> is the run's interrupt flag: when set the exit codes include 130, whatever the results say
    /// (upstream's <c>currentExitCode</c> adds 130 when <c>interruptController.signal.aborted</c>).
    /// </summary>
    internal static (ReportRunStatus Status, int ExitCode) StatusOf(
        IEnumerable<ReportResult> results,
        bool interrupted = false
    )
    {
        var exitCode = ErrorSerializer.CombineExitCodes(
            interrupted ? [.. VerdictExitCodes(results), 130] : VerdictExitCodes(results)
        );
        return (
            exitCode switch
            {
                0 => ReportRunStatus.Passed,
                1 => ReportRunStatus.Failed,
                130 => ReportRunStatus.Interrupted,
                _ => ReportRunStatus.Error,
            },
            exitCode
        );
    }

    /// <summary>Whether a session cancelled by the user ended an attempt of <paramref name="result"/>: a retry the run interrupted counts, though the verdict keeps the failure before it.</summary>
    private static bool WasInterrupted(ReportResult result) =>
        result.Attempts.Any(attempt => attempt.Status == AttemptStatus.Interrupted);

    /// <summary>The exit codes the verdicts imply: a failed result exits 1, or its attempts' error category when that is worse. An attempt whose cleanup failed adds its cleanup errors' codes, even when the test passed (upstream's <c>verdictExitCodes</c>).</summary>
    private static IEnumerable<int> VerdictExitCodes(IEnumerable<ReportResult> results)
    {
        foreach (var result in results)
        {
            switch (result.Status)
            {
                case ResultStatus.Failed or ResultStatus.TimedOut:
                    yield return 1;
                    foreach (var error in result.Attempts.Select(attempt => attempt.Error).OfType<ReportError>())
                    {
                        yield return ErrorSerializer.ExitCodeForCategory(error.Category);
                    }

                    break;
                case ResultStatus.Interrupted:
                    yield return 130;
                    break;
            }

            foreach (var cleanupError in ReportRecords.CleanupErrorsOf(result.Attempts))
            {
                yield return ErrorSerializer.ExitCodeForCategory(cleanupError.Category);
            }
        }
    }

    /// <summary>
    /// The document of the attempt in <paramref name="report"/> (a single-attempt report, as <see cref="AttemptReport.Build"/> returns it) alone, as a
    /// run of one result, redacted by <paramref name="redact"/>.
    /// </summary>
    public static async Task<JsonObject> SingleAsync(
        Report1Document report,
        string? projectRoot,
        string resultsRoot,
        Func<string, string> redact,
        ResolvedConfig? config = null
    )
    {
        var result = report.Run.Results[0];
        projectRoot = ProjectRootOf(projectRoot, resultsRoot);
        var (status, exitCode) = StatusOf([result], WasInterrupted(result));
        var document = BuildReport.Build(
            new BuildReportOptions
            {
                RunId = report.Run.Id,
                ProjectRoot = projectRoot,
                StartedAt = result.Attempts[0].StartedAt ?? DateTimeOffset.UtcNow,
                Status = status,
                ExitCode = exitCode,
                Results = [result],
                ReportTargets = report.Run.Targets,
                Explore = report.Run.Explore,
                Limits = report.Run.Limits,
                Git = await GitOf(DetectGit(projectRoot)).ConfigureAwait(false),
                Redact = redact,
                Ci = await CiDetection.DetectAsync(Environment.GetEnvironmentVariable).ConfigureAwait(false),
                Config = config,
            }
        );
        var node = ReportWire.Result(
            document.Run.Results[0],
            result.Platform,
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot))
        );
        ReportWire.Redact(node, redact);
        return ReportWire.Document(
            document,
            new Dictionary<string, JsonNode>(StringComparer.Ordinal) { [result.Id] = node }
        );
    }

    /// <summary><c>FinishedRun.Redact</c>: the config's fixed secret values; a run whose config never loaded declared none. Upstream's <c>redactStaticSecrets</c>.</summary>
    private static Func<string, string> RedactStaticSecrets(ResolvedConfig? config) =>
        config is null ? static text => text : Secrecy.StaticOutputLedger(config.AllSecrets).RedactFragments;

    /// <summary>
    /// Adds the test in <paramref name="report"/> (the single result <see cref="RunReport.Add"/> returned, with every attempt the test has had) to the
    /// run, and writes the document of the run to <c>report.json</c> beside <paramref name="resultsRoot"/>. <paramref name="redact"/> is the
    /// redactor of that test's attempts. <paramref name="config"/> is the resolved config of the session that ran it, whose digest the document's
    /// <c>project.configDigest</c> carries (upstream's <c>config?.configDigest</c>, <c>report/build.ts</c>); null keeps the one the run holds.
    /// </summary>
    public static async Task WriteAsync(
        Report1Document report,
        string projectRoot,
        string resultsRoot,
        Func<string, string> redact,
        ResolvedConfig? config = null,
        CancellationToken cancellationToken = default
    )
    {
        resultsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot));
        var state = StateOf(resultsRoot, report.Run.Id, projectRoot, StartOf(report));
        await state.Write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // A serial group's report adds one result for each of its members.
            foreach (var result in report.Run.Results)
            {
                state.Results[result.Id] = new Entry(result) { Redact = redact };
            }

            // The serial groups the report holds replace those the run kept under the same ids: a group's record grows as its members finish.
            foreach (var group in report.Run.SerialGroups)
            {
                state.SerialGroups[group.Id] = (group, redact);
            }

            if (StartOf(report) is var earliest && earliest < state.StartedAt)
            {
                state.StartedAt = earliest;
            }

            ReplacePlaceholder(state, report.Run.Targets[0]);
            // A session describes the engine of a target an off-target skip had only named.
            foreach (var target in report.Run.Targets.Where(target => state.Undescribed.Remove(target.Id)))
            {
                var at = state.Targets.FindIndex(known => known.Id == target.Id);
                if (at >= 0)
                {
                    state.Targets[at] = target with { Index = state.Targets[at].Index };
                }
            }

            foreach (
                var target in report.Run.Targets.Where(target =>
                    state.Targets.TrueForAll(known => known.Id != target.Id)
                )
            )
            {
                state.Targets.Add(target);
            }

            state.Config = config ?? state.Config;
            state.Explore = report.Run.Explore ?? state.Explore;
            state.Limits = report.Run.Limits is { } limits ? state.Limits?.Max(limits) ?? limits : state.Limits;
            await WriteStateAsync(state, resultsRoot, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            state.Write.Release();
        }
    }

    /// <summary>
    /// Records an error that ended the run on the run whose results go to <paramref name="resultsRoot"/> and writes its document again
    /// (upstream's <c>recordRunError</c>, or <c>abortRun</c> when <paramref name="abort"/>). Nothing is written when no test started there.
    /// </summary>
    public static async Task RecordRunErrorAsync(
        string resultsRoot,
        ReportError error,
        bool abort,
        CancellationToken cancellationToken = default
    )
    {
        resultsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot));
        RunState? state;
        lock (Gate)
        {
            Runs.TryGetValue(resultsRoot, out state);
        }

        if (state is null)
        {
            return;
        }

        await state.Write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            state.RunErrors.Add(error);
            state.Aborted |= abort;
            await WriteStateAsync(state, resultsRoot, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            E2E.OutputCapture.Error.WriteLine("[e2e] could not write " + FileName + ": " + ex.Message);
        }
        finally
        {
            state.Write.Release();
        }
    }

    /// <summary>
    /// Writes what the trace file's flush interval still holds back, and, when the file could not be written, writes the document of the
    /// run again with that error. Upstream's <c>writeAiTrace</c> (<c>run/runner.ts</c>), which runs before the report is written; here
    /// each session has written the report already.
    /// </summary>
    public static async Task<ReportError?> WriteAiTraceAsync(
        string resultsRoot,
        CancellationToken cancellationToken = default
    )
    {
        resultsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot));
        var output = Path.GetDirectoryName(resultsRoot)!;
        _ = AiTrace.WrittenPath(output);
        var failure = AiTrace.WriteFailure(output);
        RunState? state;
        lock (Gate)
        {
            Runs.TryGetValue(resultsRoot, out state);
        }

        if (failure is null || state is null)
        {
            return failure;
        }

        await state.Write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteStateAsync(state, resultsRoot, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The disk that refused the trace may refuse the report as well.
            E2E.OutputCapture.Error.WriteLine("[e2e] could not write " + FileName + ": " + ex.Message);
        }
        finally
        {
            state.Write.Release();
        }

        return failure;
    }

    // When the report's first attempt started: a member of a serial group lists none, so its group's attempt tells.
    private static DateTimeOffset StartOf(Report1Document report) =>
        report
            .Run.Results.SelectMany(result => result.Attempts.Select(attempt => attempt.StartedAt))
            .Concat(report.Run.SerialGroups.SelectMany(group => group.Attempts.Select(attempt => attempt.StartedAt)))
            .OfType<DateTimeOffset>()
            .DefaultIfEmpty(DateTimeOffset.UtcNow)
            .Min();

    /// <summary>
    /// Adds what the test filters left out to the run whose results go to <paramref name="resultsRoot"/>, and writes the document: the skipped,
    /// unselected result of each test left out, <c>run.filters</c>, and <c>run.changes</c> (.NET-only: upstream's runner holds them when it builds the report;
    /// a test left out starts no session, so no session would add it). The run exists from here, so a run whose every test was left out still has its document.
    /// </summary>
    public static async Task WriteLeftOutAsync(
        HostSelection selection,
        ReportTarget target,
        string projectRoot,
        string resultsRoot,
        ResolvedConfig? config = null,
        CancellationToken cancellationToken = default,
        IReadOnlyList<ReportTarget>? placed = null
    )
    {
        resultsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot));
        var state = StateOf(resultsRoot, AttemptReport.RunId, projectRoot, DateTimeOffset.UtcNow);
        await state.Write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Placed results name their own targets, which stay; a session on one of them describes it.
            foreach (var each in placed ?? [])
            {
                if (state.Targets.TrueForAll(known => known.Id != each.Id))
                {
                    state.Targets.Add(each with { Index = state.Targets.Count });
                    state.Undescribed.Add(each.Id);
                }
            }

            // A test its platforms or targets keep off a target names that target, of which there may be several; no session may describe it.
            var offTarget = selection.Results.Where(result => Records.IsOffTarget(result.Skip?.Cause)).ToList();
            if (offTarget.Count > 0 && state.Targets.TrueForAll(known => known.Id != target.Id))
            {
                state.Targets.Add(target with { Index = state.Targets.Count });
                state.Undescribed.Add(target.Id);
            }

            foreach (var result in offTarget.Where(result => !HasRun(state, result.Id)))
            {
                state.Results[result.Id] = new Entry(result with { TargetId = target.Id });
            }

            // A session has described the target already: the tests the filters left out ran on it.
            var described = state.Targets.Find(known =>
                known.Id != state.Placeholder && !state.Undescribed.Contains(known.Id)
            );
            var named = described ?? target;
            if (
                placed is null
                && described is null
                && (offTarget.Count == 0 || selection.Results.Count > offTarget.Count)
            )
            {
                if (state.Targets.TrueForAll(known => known.Id != target.Id))
                {
                    state.Targets.Insert(0, target);
                }

                state.Placeholder = target.Id;
                state.Undescribed.Remove(target.Id);
            }

            foreach (var result in selection.Results.Except(offTarget).Where(result => !HasRun(state, result.Id)))
            {
                var ran = placed is null ? named : state.Targets.Find(known => known.Id == result.TargetId) ?? named;
                state.Results[result.Id] = new Entry(result with { TargetId = ran.Id, Platform = ran.Platform });
            }

            // A session of the run has passed its own already: that one knows the agents built in code, so it stays.
            state.Config ??= config;
            // A selection that judged nothing (a [Fixme] test an [Explicit] fixture runs alone) keeps what the run's own selection already put there.
            state.Changes = selection.Changes ?? state.Changes;
            state.Filters = selection.Filters.Count == 0 ? state.Filters : selection.Filters;
            state.Previous = selection.Previous ?? state.Previous;
            state.Collected = selection.Collected ?? state.Collected;
            await WriteStateAsync(state, resultsRoot, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            state.Write.Release();
        }
    }

    // A left-out result has the id of its executed one, which it never replaces: a later selection of the process (a second run fixture, a
    // test run that hosts another) must not drop the attempts. A serial group's member lists none, so its group tells.
    private static bool HasRun(RunState state, string id) =>
        state.Results.TryGetValue(id, out var held)
        && (held.Result.Attempts.Count > 0 || held.Result.SerialGroupId is not null);

    /// <summary>
    /// Renames a result with no attempt of the test <paramref name="testId"/> on <paramref name="targetId"/> to <paramref name="id"/> and
    /// <paramref name="title"/>, and writes the document (.NET-only, see <see cref="HostTestFilters.TitleLeftOutAsync"/>). The result under
    /// <paramref name="defaultId"/> goes; one that another case of the test already renamed stays. Nothing is written when the run holds no such result.
    /// </summary>
    public static async Task TitleLeftOutAsync(
        string resultsRoot,
        string testId,
        string targetId,
        string defaultId,
        string id,
        string title,
        CancellationToken cancellationToken = default
    )
    {
        resultsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot));
        RunState? state;
        lock (Gate)
        {
            Runs.TryGetValue(resultsRoot, out state);
        }

        if (state is null || id == defaultId)
        {
            return;
        }

        await state.Write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The row under the default id is the one just written for this case, else another case of the test left its copy.
            var leftOut = state
                .Results.OrderByDescending(held => held.Key == defaultId)
                .Select(held => held.Value.Result)
                .FirstOrDefault(result =>
                    result.TestId == testId
                    && result.TargetId == targetId
                    && result is { Status: ResultStatus.Skipped, Attempts.Count: 0, SerialGroupId: null }
                );
            if (leftOut is null)
            {
                return;
            }

            var changed = !HasRun(state, defaultId) && state.Results.Remove(defaultId);
            if (!state.Results.ContainsKey(id))
            {
                state.Results[id] = new Entry(leftOut with { Id = id, TitlePath = [title] });
                changed = true;
            }

            if (changed)
            {
                await WriteStateAsync(state, resultsRoot, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            state.Write.Release();
        }
    }

    /// <summary>
    /// Records where the trace page of the result <paramref name="resultId"/> is, as a path from the project root, or that it has none now (null) in the run whose
    /// results go to <paramref name="resultsRoot"/>. The run keeps the union over its tests, which a reporter reads as <see cref="FinishedRun.Traces"/>.
    /// A run that no session has added a result to yet has nothing to record it in.
    /// </summary>
    public static void SetTrace(string resultsRoot, string resultId, string? path)
    {
        resultsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot));
        RunState? state;
        lock (Gate)
        {
            Runs.TryGetValue(resultsRoot, out state);
        }

        if (state is null)
        {
            return;
        }

        lock (state.Traces)
        {
            if (path is null)
            {
                state.Traces.Remove(resultId);
            }
            else
            {
                state.Traces[resultId] = path;
            }
        }
    }

    // The target of the first session stands for the one the left-out tests named: they ran on it, whatever name the config gave.
    private static void ReplacePlaceholder(RunState state, ReportTarget real)
    {
        if (state.Placeholder is not { } placeholder)
        {
            return;
        }

        state.Placeholder = null;
        state.Targets.RemoveAll(each => each.Id == placeholder);
        state.Targets.Insert(0, real with { Index = 0 });
        foreach (var entry in state.Results.Values.Where(entry => entry.Result.TargetId == placeholder))
        {
            entry.Result = entry.Result with { TargetId = real.Id, Platform = real.Platform };
            entry.Node = null;
        }
    }

    private static RunState StateOf(string resultsRoot, string runId, string projectRoot, DateTimeOffset startedAt)
    {
        lock (Gate)
        {
            if (!Runs.TryGetValue(resultsRoot, out var state))
            {
                state = Runs[resultsRoot] = new RunState(runId, projectRoot, startedAt, DetectGit(projectRoot));
            }

            return state;
        }
    }

    // The caller holds the run's write gate.
    private static async Task WriteStateAsync(RunState state, string resultsRoot, CancellationToken cancellationToken)
    {
        state.Behind = true;
        // Read from the results the run holds: a rerun that replaces an interrupted result clears the flag, while the retries of a test stay in its result.
        state.Interrupted = state.Results.Values.Any(entry => WasInterrupted(entry.Result));
        var (status, exitCode) = StatusOf(
            state.Results.Values.Select(entry => entry.Result),
            state.Interrupted && !state.Aborted
        );
        // Upstream writes the trace as the run finishes and records its failure on the run; here each session has added its records by now.
        var traceFailure = AiTrace.WriteFailure(Path.GetDirectoryName(resultsRoot)!);
        List<ReportError> runErrors = traceFailure is null ? [.. state.RunErrors] : [.. state.RunErrors, traceFailure];
        if (runErrors.Count > 0)
        {
            exitCode = ErrorSerializer.CombineExitCodes(
                runErrors
                    .Select(error => ErrorSerializer.ExitCodeForCategory(error.Category))
                    .Append(exitCode)
                    .Where(code => code != 130 || !state.Aborted)
            );
            status = exitCode is 1 or 130 ? status : ReportRunStatus.Error;
        }

        var document = BuildReport.Build(
            new BuildReportOptions
            {
                RunId = state.RunId,
                ProjectRoot = state.ProjectRoot,
                Config = state.Config,
                ReportTargets = state.Targets,
                StartedAt = state.StartedAt,
                Status = status,
                ExitCode = exitCode,
                RunErrors = runErrors,
                Results = [.. state.Results.Values.Select(entry => entry.Result)],
                SerialGroups = [.. state.SerialGroups.Values.Select(held => held.Group)],
                Explore = state.Explore,
                Limits = state.Limits,
                Git = await GitOf(state.Git).ConfigureAwait(false),
                // The sessions' redactors know the secrets each learned, so the run-level git and CI text goes through them all.
                Redact = text => state.Results.Values.Aggregate(text, (current, entry) => entry.Redact(current)),
                Ci = await CiDetection.DetectAsync(Environment.GetEnvironmentVariable).ConfigureAwait(false),
                Changes = state.Changes,
                Filters = state.Filters,
            }
        );

        // A result that gained no attempt keeps its wire form: only the test this call is about is built again.
        var nodes = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        var revision = Secrecy.BesideRevision;
        foreach (var result in document.Run.Results)
        {
            var entry = state.Results[result.Id];

            // A value another session learned after the node was built may sit in the result's text: build it again with the redactor.
            if (entry.Node is null || entry.NodeRevision != revision)
            {
                var node = ReportWire.Result(result, result.Platform, resultsRoot);
                ReportWire.Redact(node, entry.Redact);
                entry.Node = node;
                entry.NodeRevision = revision;
            }

            nodes[result.Id] = entry.Node;
        }

        // A serial group is built again with the redactor of the session that wrote it, since the members' steps may hold a secret that session learned.
        var groupNodes = document
            .Run.SerialGroups.Select(group =>
            {
                var node = ReportWire.SerialGroup(group, resultsRoot);
                ReportWire.Redact(node, state.SerialGroups[group.Id].Redact);
                return (JsonNode)node;
            })
            .ToList();
        var wire = ReportWire.Document(document, nodes, serialGroups: groupNodes);

        // What the report this run reran owed and this run did not run again is carried, and stays owed until a run carries it out.
        if (
            state.Previous is { } previous
            && state.Collected is { } collected
            && LastRun.CarryForward(previous.Report, CurrentOf(document), collected) is { } carried
        )
        {
            wire["run"]!["carried"] = previous.Carried(carried);
        }

        try
        {
            await WriteReport.WriteJsonReportAsync(PathFor(resultsRoot), wire, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            state.WriteFailure = ex.Message;
            throw;
        }

        state.WriteFailure = null;
        state.Behind = false;
    }

    // The part of this run's document that deciding what to carry reads, in the public form (.NET-only: upstream's builder holds the typed document).
    private static Reports.Report CurrentOf(Report1Document document) =>
        new()
        {
            Run = new Reports.ReportRun
            {
                Targets = [.. document.Run.Targets.Select(target => new Reports.ReportTarget { Id = target.Id })],
                Results =
                [
                    .. document.Run.Results.Select(result => new Reports.ReportResult
                    {
                        Id = result.Id,
                        TestId = result.TestId,
                        TargetId = result.TargetId,
                        Agent = result.Agent,
                        File = result.File,
                        TitlePath = result.TitlePath,
                        Selected = result.Selected,
                        Status = Enum.Parse<Reports.ResultStatus>(result.Status.ToString()),
                    }),
                ],
                Errors = [],
            },
        };

    /// <summary>
    /// What became of the <c>report.json</c> of the run whose results go to <paramref name="resultsRoot"/> (upstream's <c>writeCanonicalReport</c>,
    /// <c>run/runner.ts</c>; here each session has written it already): its path, or the run error of a last write that failed, with
    /// <paramref name="redact"/> applied. Both are null when no session wrote one.
    /// </summary>
    public static (string? Path, ReportError? Failure) Written(string resultsRoot, Func<string, string> redact)
    {
        resultsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot));
        RunState? state;
        lock (Gate)
        {
            Runs.TryGetValue(resultsRoot, out state);
        }

        if (state is null)
        {
            return (null, null);
        }

        if (state.WriteFailure is not { } reason)
        {
            return (state.Behind ? null : PathFor(resultsRoot), null);
        }

        var message = redact("the canonical report could not be written: " + reason);
        return (null, new ReportError("REPORT_WRITE_FAILED", message, "report") { Category = "infrastructure" });
    }

    /// <summary>
    /// The document of the run whose results go to <paramref name="resultsRoot"/>, read back from <c>report.json</c>, that file's path, and
    /// the trace pages the run kept; all null when the document cannot be read or its last write failed. .NET-only: upstream's runner holds the document it built.
    /// </summary>
    public static async Task<(Report? Report, string? Path, IReadOnlyDictionary<string, string>? Traces)> ReadRunAsync(
        string resultsRoot
    )
    {
        resultsRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resultsRoot));
        var path = PathFor(resultsRoot);
        RunState? state;
        lock (Gate)
        {
            Runs.TryGetValue(resultsRoot, out state);
        }

        try
        {
            var text = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            var report = ReportSerializer.Read(JsonNode.Parse(text)!.AsObject());

            // A file this process could not replace is an earlier run's, or lacks what came after it.
            if (
                state is null
                || state.Behind
                || !string.Equals(report.Run.Id, AttemptReport.RunId, StringComparison.Ordinal)
            )
            {
                return (null, null, null);
            }

            lock (state.Traces)
            {
                return (report, path, state.Traces.Count == 0 ? null : new Dictionary<string, string>(state.Traces));
            }
        }
#pragma warning disable CA1031 // The report is a record: one that cannot be read never changes what the run ends with.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            E2E.OutputCapture.Error.WriteLine("[e2e] could not read " + FileName + ": " + ex.Message);
            return (null, null, null);
        }
    }

    /// <summary>
    /// What each run this process wrote a report for looks like to a reporter (upstream's <c>FinishedRun</c>): the document read back from
    /// <c>report.json</c>, so a reporter that uploads it ships the file byte for byte. A run whose file cannot be read is left out.
    /// </summary>
    public static async Task<IReadOnlyList<FinishedRun>> FinishedRunsAsync(
        CancellationToken cancellationToken = default
    )
    {
        List<(string ResultsRoot, RunState State)> runs;
        lock (Gate)
        {
            runs = [.. Runs.Select(pair => (pair.Key, pair.Value))];
        }

        List<FinishedRun> finished = [];
        foreach (var (resultsRoot, state) in runs)
        {
            // The last write of the run is done once it can take the gate.
            await state.Write.WaitAsync(cancellationToken).ConfigureAwait(false);
            state.Write.Release();
            var path = PathFor(resultsRoot);
            try
            {
                await WriteAiTraceAsync(resultsRoot, cancellationToken).ConfigureAwait(false);
                var report = ReportSerializer.Read(
                    JsonNode
                        .Parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false))!
                        .AsObject()
                );
                // Each test's own redaction, one after the other: a text a reporter adds is cleaned of every secret the run's sessions held.
                var redact = RedactStaticSecrets(state.Config);
                Dictionary<string, string> traces;
                lock (state.Traces)
                {
                    traces = new Dictionary<string, string>(state.Traces, StringComparer.Ordinal);
                }

                finished.Add(
                    new FinishedRun(
                        report,
                        report.Run.Status,
                        report.Run.ExitCode,
                        state.ProjectRoot,
                        path,
                        resultsRoot
                    )
                    {
                        Traces = traces,
                        AiTracePath = AiTrace.WrittenPath(Path.GetDirectoryName(resultsRoot)!),
                        OutputDir = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(resultsRoot))!,
                        Redact = redact,
                        LastRun = state.Previous?.Report,
                    }
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                E2E.OutputCapture.Error.WriteLine(
                    $"e2e: the report of run {state.RunId} could not be read for the reporters: {ex.Message}"
                );
            }
        }

        return finished;
    }

    /// <summary>
    /// The result ids of the results of the run that wrote <paramref name="resultsRoot"/> that skipped themselves after a failure (upstream's
    /// <c>failedSkipIds</c> over the run's <c>results</c> and <c>serialGroups</c>); empty for a run this process wrote no report for.
    /// </summary>
    internal static IReadOnlySet<string> FailedSkipIds(string resultsRoot)
    {
        lock (Gate)
        {
            return Runs.TryGetValue(resultsRoot, out var state)
                ? SinceLastRunRecord.FailedSkipIds(
                    [.. state.Results.Values.Select(entry => entry.Result)],
                    [.. state.SerialGroups.Values.Select(entry => entry.Group)]
                )
                : new HashSet<string>(StringComparer.Ordinal);
        }
    }

    /// <summary>The commit of the project at <paramref name="projectRoot"/>, or null when it cannot be told (see <see cref="DetectGit"/>).</summary>
    internal static Task<GitInfo?> DetectGitSafeAsync(string projectRoot) => GitOf(DetectGit(projectRoot));

    // Detection never fails a run: a task that faulted reads as no commit.
    private static async Task<GitInfo?> GitOf(Task<GitInfo?> detection)
    {
        try
        {
            return await detection.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    private static Dictionary<string, string?> EnvironmentVariables() =>
        Environment
            .GetEnvironmentVariables()
            .Cast<DictionaryEntry>()
            .ToDictionary(pair => (string)pair.Key, pair => (string?)pair.Value, StringComparer.Ordinal);
}
