// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;
using ReportDocument = E2E.Reports.Report;
using ReportedCleanup = E2E.Reports.AttemptCleanup;
using ReportedKind = E2E.Reports.ResultKind;
using ReportedStatus = E2E.Reports.ResultStatus;

namespace E2E;

/// <summary>One settled test on one target and agent: its test id, and the working tree it last passed against (upstream's <c>Settled</c>).</summary>
/// <param name="TestId">The id of the test, which a later run drops the entry by once collection no longer finds it.</param>
/// <param name="Tree">The git tree of every tracked and untracked file git does not ignore, the directories a run writes left out: two working trees hold the same files when this is the same.</param>
internal sealed record SettledTest(string TestId, string Tree);

/// <summary>What a <c>since-last-run.json</c> holds: the tests a config's runs settled (upstream's <c>LastRunRecord</c>).</summary>
internal record LastRunRecord
{
    /// <summary>The digest of the config whose runs settled the tests: a pass under one config says nothing of another that shares its output.</summary>
    public required string ConfigDigest { get; init; }

    /// <summary>That config's file, project-relative and POSIX, since the digest leaves out what two files may differ by, such as an engine's options; null for a config object.</summary>
    public string? ConfigFile { get; init; }

    /// <summary>The settled tests by result id (test, target, and agent).</summary>
    public required IReadOnlyDictionary<string, SettledTest> SettledTests { get; init; }
}

/// <summary>What a <c>--since-last-run</c> run measured before it selects: the working tree as it found it, and the last run's record (upstream's <c>SinceLastRun</c>).</summary>
internal sealed record SinceLastRun : LastRunRecord
{
    /// <summary>The working tree as a git tree, as <see cref="SettledTest.Tree"/> is.</summary>
    public required string Tree { get; init; }

    /// <summary>Why there is no record to measure from, as a notice says it; null with one.</summary>
    public string? Missing { get; init; }
}

/// <summary>What a run's report does not say of the tests it owes another run (upstream's <c>RunOwes</c>).</summary>
/// <param name="Pairs">The pairs the run selected, which say what session each test starts from and which setup saves it.</param>
/// <param name="FailedSkips">The result ids of the tests that skipped themselves after a failure, in a run <c>failOnSkippedFailure</c> fails for it (<see cref="SinceLastRunRecord.FailedSkipIds"/>); none otherwise.</param>
internal sealed record RunOwes(IReadOnlyList<TestTargetPair> Pairs, IReadOnlySet<string> FailedSkips);

/// <summary>
/// <c>--since-last-run</c>: a run leaves out every test that has passed against the working tree as it is, whatever git ref the checkout
/// sits on. A run with the flag records the working tree as a git tree object and keeps <c>&lt;output&gt;/since-last-run.json</c>
/// (<c>since-last-run-1</c>): every test that has passed, with the tree it passed against. The next one runs the tests whose tree is another,
/// and the ones the record does not hold. No configured test filter is called. Advisory like the timings history: a file that is not a
/// record is no record, and every test runs (upstream's <c>run/since-last-run.ts</c>).
/// </summary>
internal static class SinceLastRunRecord
{
    /// <summary>The <c>schemaVersion</c> of a <c>since-last-run.json</c>; the shape is <c>schema/since-last-run-v1.schema.json</c>.</summary>
    private const string SchemaVersion = "since-last-run-1";

    /// <summary>Past this a file is not ours to read: a real one holds about 250 bytes a test and target.</summary>
    private const long MaxRecordBytes = 64 * 1024 * 1024;

    /// <summary>The most time recording the working tree may take: it hashes every file that is untracked or edited since the index last saw it (upstream's <c>RECORD_BUDGET_MS</c>).</summary>
    internal static readonly TimeSpan RecordBudget = TimeSpan.FromMilliseconds(120_000);

    /// <summary>
    /// Records the working tree and reads the last run's record, for the project of <paramref name="config"/>. A project outside a git
    /// repository, or a working tree git cannot record in <paramref name="budget"/> (2 minutes unless given) or at all, is
    /// <c>SINCE_LAST_RUN_UNAVAILABLE</c>; a cancel of <paramref name="interrupt"/> surfaces as a cancellation (upstream rejects with <c>INTERRUPTED</c>).
    /// </summary>
    public static Task<SinceLastRun> MeasureSinceLastRunAsync(
        ResolvedConfig config,
        CancellationToken interrupt,
        TimeSpan? budget = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        return Git.WithGitBudgetAsync(
            interrupt,
            budget ?? RecordBudget,
            async token =>
            {
                var root = await Git.RepositoryRootAsync(Paths.OnDiskPath(config.ProjectRoot), token)
                    .ConfigureAwait(false);
                // What one run wrote under the output and the cache is no change for the next to judge.
                var treeTask = RecordWorkingTreeAsync(root, [config.Output, config.Cache.Directory], token);
                var record = ReadRecord(OutputLayout.Of(config.Output).SinceLastRun);
                var tree = await treeTask.ConfigureAwait(false);

                // A pass with the screenshots ignored compared none of them, so it is a record of its own: it settles no test for a run that compares.
                // So is a pass that let the app's uncaught errors by, on each target failOnAppError turns on; the config digest leaves that setting out.
                var failing = config
                    .Targets.Where(target => target.FailOnAppError)
                    .Select(target => target.Name)
                    .ToList();
                var marks = new List<string>();
                if (config.IgnoreSnapshots)
                {
                    marks.Add("ignoreSnapshots");
                }

                if (failing.Count > 0)
                {
                    marks.Add($"failOnAppError {JsonSerializer.Serialize(failing)}");
                }

                var configDigest =
                    marks.Count == 0
                        ? config.ConfigDigest
                        : Ids.Sha256Hex(string.Join('\n', [config.ConfigDigest, .. marks]));
                var configFile = config.ConfigPath is null
                    ? null
                    : Path.GetRelativePath(config.ProjectRoot, config.ConfigPath)
                        .Replace(Path.DirectorySeparatorChar, '/');
                if (record.Missing is { } missing)
                {
                    return new SinceLastRun
                    {
                        Tree = tree,
                        ConfigDigest = configDigest,
                        ConfigFile = configFile,
                        SettledTests = new Dictionary<string, SettledTest>(),
                        Missing = missing,
                    };
                }

                var found = record.Found!;
                var other =
                    found.ConfigDigest == configDigest && found.ConfigFile == configFile
                        ? null
                        : "the last run's record is of another config";
                return new SinceLastRun
                {
                    Tree = tree,
                    ConfigDigest = configDigest,
                    ConfigFile = configFile,
                    SettledTests = other is null ? found.SettledTests : new Dictionary<string, SettledTest>(),
                    Missing = other,
                };
            },
            (why, cause) =>
                new ConfigurationException(
                    "SINCE_LAST_RUN_UNAVAILABLE",
                    $"--since-last-run could not record the working tree in a git repository: {why}",
                    cause
                )
        );
    }

    /// <summary>
    /// Writes the working tree as a tree object without touching the checkout's index: a copy of the index, so unchanged files are not hashed
    /// again, takes every tracked file as it is and every untracked file git does not ignore, with nothing under <paramref name="written"/>. The
    /// object is unreferenced, as a <c>git stash create</c> commit is, so <c>git gc</c> prunes it once it is older than <c>gc.pruneExpire</c>,
    /// two weeks by default.
    /// </summary>
    private static async Task<string> RecordWorkingTreeAsync(
        string root,
        IReadOnlyList<string> written,
        CancellationToken token
    )
    {
        var index = Path.GetFullPath(
            Path.Combine(
                root,
                (await Git.GitOutputAsync(root, ["rev-parse", "--git-path", "index"], token).ConfigureAwait(false))
                    .TrimEnd('\n')
                    .TrimEnd('\r')
            )
        );
        var scratch = Directory.CreateTempSubdirectory("e2e-since-last-run-");
        try
        {
            var scratchIndex = Path.Combine(scratch.FullName, "index");
            var environment = new Dictionary<string, string?> { ["GIT_INDEX_FILE"] = scratchIndex };
            CopyIndex(index, scratchIndex);
            var repository = Paths.OnDiskPath(root);
            var leftOut = written
                .Select(Paths.OnDiskPath)
                .Where(directory => Paths.IsStrictlyInside(repository, directory))
                .Select(directory =>
                    Path.GetRelativePath(repository, directory).Replace(Path.DirectorySeparatorChar, '/')
                )
                .ToList();

            // Git skips a directory it ignores by itself, and refuses one named in a pathspec, an excluding one too. `--no-index`: a tracked file inside makes the directory no less ignored to `git add`.
            var excluded = new List<string>();
            foreach (var directory in leftOut)
            {
                var ignored = await Git.RunGitAsync(
                        root,
                        ["check-ignore", "--no-index", "--quiet", "--", directory],
                        token
                    )
                    .ConfigureAwait(false);
                if (ignored.ExitCode != 0)
                {
                    excluded.Add($":(exclude,literal){directory}");
                }
            }

            string[] everything = ["--", ".", .. excluded];

            // A sparse checkout refuses a path outside its cone without `--sparse`, which git older than 2.34 does not know.
            var sparseConfig = await Git.RunGitAsync(
                    root,
                    ["config", "--type=bool", "--get", "core.sparseCheckout"],
                    token
                )
                .ConfigureAwait(false);
            string[] sparse = sparseConfig.Stdout.Trim() == "true" ? ["--sparse"] : [];

            // A file under `written` that is committed came with the index: it leaves the tree too. `--force`: git refuses to unstage one whose staged content is neither HEAD's nor the file's.
            if (leftOut.Count > 0)
            {
                await Git.GitOutputAsync(
                        root,
                        [
                            "--literal-pathspecs",
                            "rm",
                            "-r",
                            "--cached",
                            "--force",
                            "--quiet",
                            "--ignore-unmatch",
                            .. sparse,
                            "--",
                            .. leftOut,
                        ],
                        token,
                        environment
                    )
                    .ConfigureAwait(false);
            }

            await Git.GitOutputAsync(root, ["add", "--all", .. sparse, .. everything], token, environment)
                .ConfigureAwait(false);
            var tree = (
                await Git.GitOutputAsync(root, ["write-tree"], token, environment).ConfigureAwait(false)
            ).Trim();
            return Git.CommitHash.IsMatch(tree) ? tree : throw new GitFailure("git write-tree printed no tree");
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Copies the checkout's index to <paramref name="to"/>, keeping its modification time, whole seconds down. Git hashes a file again only
    /// when the file is as new as the index that lists it, so a copy stamped now would trust the size and time of a file edited in the second
    /// the real index was written, and miss the edit. A repository with nothing staged yet has no index: <paramref name="to"/> is left absent and
    /// git starts an empty one.
    /// </summary>
    private static void CopyIndex(string from, string to)
    {
        FileInfo source;
        try
        {
            source = new FileInfo(from);
            if (!source.Exists)
            {
                return;
            }

            source.CopyTo(to, overwrite: true);
        }
        catch (Exception cause) when (cause is FileNotFoundException or DirectoryNotFoundException)
        {
            return;
        }

        var seconds = DateTimeOffset.FromUnixTimeSeconds(
            source.LastWriteTimeUtc.ToUniversalTime().Subtract(DateTime.UnixEpoch).Ticks / TimeSpan.TicksPerSecond
        );
        File.SetLastWriteTimeUtc(to, seconds.UtcDateTime);
    }

    private static readonly string NotARecord = $"the last run's record is not a {SchemaVersion} document";

    /// <summary>What <see cref="ReadRecord"/> found: the record, or why there is none to measure from.</summary>
    private sealed record RecordRead(LastRunRecord? Found, string? Missing);

    /// <summary>The record at <paramref name="recordPath"/>, or why there is none to measure from.</summary>
    private static RecordRead ReadRecord(string recordPath)
    {
        string text;
        try
        {
            var info = new FileInfo(recordPath);
            if (info.Exists && info.Length > MaxRecordBytes)
            {
                return new RecordRead(null, "the last run's record is too large to be one");
            }

            text = File.ReadAllText(recordPath);
        }
        catch (Exception cause) when (cause is FileNotFoundException or DirectoryNotFoundException)
        {
            return new RecordRead(null, "no run has recorded the working tree yet");
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return new RecordRead(null, $"the last run's record could not be read ({cause.Message})");
        }

        try
        {
            if (
                JsonNode.Parse(text) is JsonObject document
                && document["schemaVersion"] is JsonValue version
                && version.TryGetValue<string>(out var schemaVersion)
                && schemaVersion == SchemaVersion
                && document["configDigest"] is JsonValue digest
                && digest.TryGetValue<string>(out var configDigest)
                && ConfigDigestPattern.IsMatch(configDigest)
                && document["settled"] is JsonObject settledNode
            )
            {
                var hasFile = document.ContainsKey("configFile");
                string? configFile = null;
                var named =
                    !hasFile
                    || (
                        document["configFile"] is JsonValue file
                        && file.TryGetValue(out configFile)
                        && configFile.Length > 0
                    );
                var settled = new Dictionary<string, SettledTest>();
                foreach (var (id, entry) in settledNode)
                {
                    if (ReadSettled(entry) is { } read)
                    {
                        settled[id] = read;
                    }
                }

                if (named && document.Count == (hasFile ? 4 : 3) && settled.Count == settledNode.Count)
                {
                    return new RecordRead(
                        new LastRunRecord
                        {
                            ConfigDigest = configDigest,
                            ConfigFile = configFile,
                            SettledTests = settled,
                        },
                        null
                    );
                }
            }
        }
        catch (Exception cause) when (cause is JsonException or ArgumentException)
        {
            // A duplicate key throws ArgumentException on the first read of it: that is no record too.
            return new RecordRead(null, NotARecord);
        }

        return new RecordRead(null, NotARecord);
    }

    /// <summary>A config digest as <c>since-last-run-1</c> allows it: a SHA-256 in hex (upstream's <c>CONFIG_DIGEST</c>).</summary>
    private static readonly System.Text.RegularExpressions.Regex ConfigDigestPattern = new(
        @"\A[a-f0-9]{64}\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>The entry <paramref name="value"/> says, or null when it is not one (upstream's <c>isSettled</c>).</summary>
    private static SettledTest? ReadSettled(JsonNode? value) =>
        value is JsonObject { Count: 2 } entry
        && entry["testId"] is JsonValue id
        && id.TryGetValue<string>(out var testId)
        && testId.Length > 0
        && entry["tree"] is JsonValue tree
        && tree.TryGetValue<string>(out var treeId)
        && Git.CommitHash.IsMatch(treeId)
            ? new SettledTest(testId, treeId)
            : null;

    /// <summary>
    /// The tests of <paramref name="candidates"/> that have passed against the working tree <paramref name="measured"/> found, which a
    /// <c>--since-last-run</c> run leaves out. A test counts only when every target and agent <paramref name="pairs"/> runs it on settled it
    /// against that tree, since it is left out whole. Every other test runs: one that did not pass, is new, or last passed against another
    /// tree (upstream's <c>unchangedSinceLastRun</c>).
    /// </summary>
    public static IReadOnlyList<TestFilterCandidate> UnchangedSinceLastRun(
        IReadOnlyList<TestFilterCandidate> candidates,
        IReadOnlyList<TestTargetPair> pairs,
        SinceLastRun measured
    )
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(pairs);
        ArgumentNullException.ThrowIfNull(measured);
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in pairs)
        {
            if (pair.Test.Kind != TestKind.Test || pair.Disposition != Disposition.Run)
            {
                continue;
            }

            if (
                !measured.SettledTests.TryGetValue(
                    Ids.ResultId(pair.Test.Id, pair.Target.Name, pair.Agent),
                    out var settled
                )
                || settled.Tree != measured.Tree
            )
            {
                changed.Add(pair.Test.Id);
            }
        }

        return [.. candidates.Where(candidate => !changed.Contains(candidate.Id))];
    }

    /// <summary>The result ids of the results that skipped themselves after a failure: what <c>failOnSkippedFailure</c> fails a run for (upstream's <c>failedSkipIds</c>).</summary>
    public static IReadOnlySet<string> FailedSkipIds(
        IReadOnlyList<ReportResult> results,
        IReadOnlyList<ReportSerialGroup> serialGroups
    )
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(serialGroups);
        var groups = serialGroups.ToDictionary(group => group.Id, StringComparer.Ordinal);
        return results
            .Where(result => Records.FailureBeforeSkip(result, id => groups.GetValueOrDefault(id)) is not null)
            .Select(result => Ids.ResultId(result.TestId, result.TargetId, result.Agent))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The result ids of the tests a run owes another run: one that did not pass on every repeat, that a failed hook covers, whose cleanup failed
    /// after it passed, or that skipped itself after a failure the run failed for; and every test that starts from the session of a setup the run
    /// owes, a setup whose cleanup failed among them, as <c>--last-failed</c> selects them, since a setup runs only for a test that needs it. A run
    /// error no result carries, such as a rejection nothing awaited or an engine that failed to prepare, names no test, so the run owes every
    /// test it selected, with a result or without one. <c>RUN_TIMEOUT</c> is carried: the results say which tests the time limit cut or never
    /// reached. Any other test that skipped itself is owed none (upstream's <c>owedIds</c>).
    /// </summary>
    private static HashSet<string> OwedIds(ReportDocument document, RunOwes owes)
    {
        var run = document.Run;
        var owed = new HashSet<string>(E2E.Reports.LastRun.LastFailedIds(document), StringComparer.Ordinal);
        owed.UnionWith(owes.FailedSkips);
        var unplaced = run.Errors.Any(error =>
            !E2E.Reports.LastRun.IsSuiteHookFailure(error) && error.Code != "RUN_TIMEOUT"
        );
        var uncleaned = run
            .SerialGroups.Where(group => group.Attempts.Any(attempt => attempt.Cleanup == ReportedCleanup.Failed))
            .Select(group => group.Id)
            .ToHashSet(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var result in run.Results)
        {
            if (!result.Selected)
            {
                continue;
            }

            var id = Ids.ResultId(result.TestId, result.TargetId, result.Agent);
            reported.Add(id);
            var settles =
                result.Status is ReportedStatus.Passed or ReportedStatus.Flaky
                || (result.Status == ReportedStatus.Skipped && Records.SkippedItself(result.Skip?.Cause));
            var cleaned =
                !result.Attempts.Any(attempt => attempt.Cleanup == ReportedCleanup.Failed)
                && !(result.SerialGroupId is not null && uncleaned.Contains(result.SerialGroupId));
            // A setup is no test to settle: it is owed only so the tests that need its session are.
            if (!cleaned || (result.Kind == ReportedKind.Test && (unplaced || !settles)))
            {
                owed.Add(id);
            }
        }

        var owedSessions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in owes.Pairs)
        {
            if (
                pair.Test.Kind == TestKind.Setup
                && owed.Contains(Ids.ResultId(pair.Test.Id, pair.Target.Name, pair.Agent))
            )
            {
                foreach (var session in pair.Test.Sessions)
                {
                    owedSessions.Add($"{pair.Target.Name}\0{session}");
                }
            }
        }

        foreach (var pair in owes.Pairs)
        {
            if (pair.Test.Kind != TestKind.Test)
            {
                continue;
            }

            var id = Ids.ResultId(pair.Test.Id, pair.Target.Name, pair.Agent);
            var unreported = pair.Disposition == Disposition.Run && (unplaced || !reported.Contains(id));
            if (
                unreported
                || pair.Options.ConsumedSessions()
                    .Any(session => owedSessions.Contains($"{pair.Target.Name}\0{session}"))
            )
            {
                owed.Add(id);
            }
        }

        return owed;
    }

    /// <summary>
    /// The settled tests a run that <paramref name="measured"/> leaves for the next. A test the run selected and owes no other run is settled
    /// against the working tree it recorded. One the run did not select keeps the tree it had, so a run narrowed past it, as by <c>--grep</c>,
    /// leaves it where it last passed, and so does one left out for having passed against this tree. One the run owes a run, that no longer
    /// runs on its target's platform, or that collection no longer finds (<paramref name="collected"/>, by test id) is settled no more
    /// (upstream's <c>settledAfter</c>).
    /// </summary>
    private static Dictionary<string, SettledTest> SettledAfter(
        SinceLastRun measured,
        ReportDocument document,
        IReadOnlySet<string> collected,
        RunOwes owes
    )
    {
        var settled = measured
            .SettledTests.Where(entry => collected.Contains(entry.Value.TestId))
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
        foreach (var result in document.Run.Results)
        {
            if (result.Kind != ReportedKind.Test)
            {
                continue;
            }

            var id = Ids.ResultId(result.TestId, result.TargetId, result.Agent);
            if (result.Selected)
            {
                settled[id] = new SettledTest(result.TestId, measured.Tree);
            }
            else if (Records.IsOffTarget(result.Skip?.Cause))
            {
                settled.Remove(id);
            }
        }

        foreach (var id in OwedIds(document, owes))
        {
            settled.Remove(id);
        }

        return settled;
    }

    /// <summary>
    /// Keeps <c>&lt;output&gt;/since-last-run.json</c> (<paramref name="recordPath"/>) in step with a run's report. A run with the flag
    /// (<paramref name="measured"/>) writes what <see cref="SettledAfter"/> leaves. A run without it only takes out of an existing record the
    /// tests it owes a run, the ones it did not reach among them, so the next run with the flag does not leave out a test this one saw fail. Like
    /// the timings history the record only narrows a later run, so a failed write is said on stderr and fails nothing (upstream's
    /// <c>recordSinceLastRun</c>).
    /// </summary>
    public static async Task RecordSinceLastRunAsync(
        string recordPath,
        SinceLastRun? measured,
        ReportDocument document,
        IReadOnlySet<string> collected,
        RunOwes owes,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(document);
        try
        {
            if (measured is not null)
            {
                await WriteRecordAsync(
                        recordPath,
                        measured.ConfigDigest,
                        measured.ConfigFile,
                        SettledAfter(measured, document, collected, owes),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                return;
            }

            var record = ReadRecord(recordPath);
            if (record.Found is not { } found)
            {
                return;
            }

            var owed = OwedIds(document, owes);
            var settled = found
                .SettledTests.Where(entry => !owed.Contains(entry.Key))
                .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
            if (settled.Count == found.SettledTests.Count)
            {
                return;
            }

            await WriteRecordAsync(recordPath, found.ConfigDigest, found.ConfigFile, settled, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            await Console
                .Error.WriteAsync($"e2e: the --since-last-run record could not be written: {cause.Message}\n")
                .ConfigureAwait(false);
        }
    }

    /// <summary>Writes a <c>since-last-run-1</c> document, its entries sorted by result id (upstream's <c>writeRecord</c>).</summary>
    private static Task WriteRecordAsync(
        string recordPath,
        string configDigest,
        string? configFile,
        IReadOnlyDictionary<string, SettledTest> settled,
        CancellationToken cancellationToken
    )
    {
        var entries = new JsonObject();
        foreach (var (id, entry) in settled.OrderBy(entry => entry.Key, CodePointComparer.Instance))
        {
            entries[id] = new JsonObject { ["testId"] = entry.TestId, ["tree"] = entry.Tree };
        }

        var document = new JsonObject { ["schemaVersion"] = SchemaVersion, ["configDigest"] = configDigest };
        if (configFile is not null)
        {
            document["configFile"] = configFile;
        }

        document["settled"] = entries;
        return WriteReport.WriteJsonReportAsync(recordPath, document, cancellationToken);
    }
}
