// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.SinceLastRun.PairKit;
using static E2E.Tests.SinceLastRun.SinceLastRunKit;
using Wire = E2E.Reports;

namespace E2E.Tests.SinceLastRun;

/// <summary>
/// Upstream's <c>describe('recordSinceLastRun')</c> (<c>tests/unit/since-last-run.test.ts</c>): what a run's report settles for the next.
/// </summary>
public sealed class RecordSinceLastRunTests : TempDirTests
{
    private static readonly string Head = new('c', 40);
    private static readonly string Old = new('a', 40);

    /// <summary>One result of a report, as upstream's row: a test by id, on <c>web</c> as agent <c>default</c>, selected, unless it says otherwise.</summary>
    private sealed record Row(
        string Id,
        Wire.ResultStatus Status = Wire.ResultStatus.Passed,
        Wire.ResultKind Kind = Wire.ResultKind.Test,
        Wire.SkipInfo? Skip = null,
        bool Selected = true,
        string File = "tests/a.e2e.ts",
        int Repeat = 0,
        string? SerialGroupId = null,
        IReadOnlyList<Wire.ReportAttempt>? Attempts = null
    );

    private static Wire.ReportResult ResultOf(Row row) =>
        new()
        {
            TestId = row.Id,
            Kind = row.Kind,
            TitlePath = [row.Id],
            File = row.File,
            TargetId = "web",
            Agent = "default",
            Repeat = row.Repeat,
            Selected = row.Selected,
            Status = row.Status,
            Skip = row.Skip,
            SerialGroupId = row.SerialGroupId,
            Attempts = row.Attempts ?? [],
        };

    private static Wire.Report ReportOf(
        IEnumerable<Row> results,
        IReadOnlyList<Wire.ReportError>? errors = null,
        IReadOnlyList<Wire.ReportSerialGroup>? groups = null
    ) =>
        new()
        {
            Run = new Wire.ReportRun
            {
                Results = [.. results.Select(ResultOf)],
                Errors = errors ?? [],
                SerialGroups = groups ?? [],
            },
        };

    private static E2E.SinceLastRun MeasuredOf(Dictionary<string, SettledTest>? settled = null) =>
        new()
        {
            Tree = Head,
            ConfigDigest = Digest,
            ConfigFile = "e2e.config.ts",
            SettledTests = settled ?? [],
            Missing = settled is null ? "none" : null,
        };

    /// <summary>A run that owes nothing its report does not say.</summary>
    private static readonly RunOwes NothingMore = new([], new HashSet<string>());

    private static Wire.SkipInfo SkipOf(Wire.SkipCause cause, string reason) =>
        new() { Cause = cause, Reason = reason };

    private static Row LeftOut(string id, Wire.SkipInfo skip) =>
        new(id, Wire.ResultStatus.Skipped, Skip: skip, Selected: false);

    private static JsonObject Read(string recordPath) => (JsonObject)JsonNode.Parse(File.ReadAllText(recordPath))!;

    private static Dictionary<string, string> TreesOf(JsonObject record) =>
        ((JsonObject)record["settled"]!).ToDictionary(
            entry => entry.Key,
            entry => (string)entry.Value!["tree"]!,
            StringComparer.Ordinal
        );

    private static string[] TestIdsOf(JsonObject record) =>
        [
            .. ((JsonObject)record["settled"]!)
                .Select(entry => (string)entry.Value!["testId"]!)
                .Order(StringComparer.Ordinal),
        ];

    private static Wire.ReportError HookFailure(string file) =>
        new()
        {
            Code = "HOOK_FAILED",
            Phase = Wire.ErrorPhase.AfterAll,
            Scope = new Wire.HookScope { File = file, TargetId = "web" },
        };

    private static IReadOnlyList<Wire.ReportAttempt> CleanupOf(Wire.AttemptCleanup state) =>
        [new Wire.ReportAttempt { Cleanup = state }];

    /// <summary>The tree each test is settled against once a run with the flag reported <paramref name="results"/>, by test id; a <c>[mobile]</c> suffix for that target.</summary>
    private async Task<Dictionary<string, string>> After(
        Dictionary<string, SettledTest>? before,
        IReadOnlyList<Row> results,
        IReadOnlyList<string> collected,
        IReadOnlyList<Wire.ReportError>? errors = null,
        RunOwes? owes = null
    )
    {
        var recordPath = Path.Combine(TempDir(), "since-last-run.json");
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            recordPath,
            MeasuredOf(before),
            ReportOf(results, errors),
            new HashSet<string>(collected),
            owes ?? NothingMore
        );
        var names = new[] { "web", "mobile" }
            .SelectMany(target =>
                collected.Select(testId =>
                    (Id: IdOf(testId, target), Name: target == "web" ? testId : $"{testId}[{target}]")
                )
            )
            .ToDictionary(entry => entry.Id, entry => entry.Name);
        return TreesOf(Read(recordPath))
            .ToDictionary(entry => names.GetValueOrDefault(entry.Key, entry.Key), entry => entry.Value);
    }

    [Fact]
    public async Task Settles_a_test_that_passed_a_retry_included_or_skipped_itself_against_the_working_tree_and_no_test_that_did_not()
    {
        Row[] results =
        [
            new("passed"),
            new("flaky", Wire.ResultStatus.Flaky),
            new("failed", Wire.ResultStatus.Failed),
            new("timed-out", Wire.ResultStatus.TimedOut),
            new("interrupted", Wire.ResultStatus.Interrupted),
            new("skipped", Wire.ResultStatus.Skipped, Skip: SkipOf(Wire.SkipCause.Explicit, "later")),
            new("unreached", Wire.ResultStatus.Skipped, Skip: SkipOf(Wire.SkipCause.FailureLimit, "stopped")),
            new("setup", Kind: Wire.ResultKind.Setup),
        ];
        var ids = results.Select(result => result.Id).ToList();
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["passed"] = Head,
                ["flaky"] = Head,
                ["skipped"] = Head,
            },
            await After(null, results, ids)
        );
        // One that was settled and did not pass now is settled no more.
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["passed"] = Head,
                ["flaky"] = Head,
                ["skipped"] = Head,
                ["setup"] = Old,
            },
            await After(SettledOf([.. ids.Select(id => (id, Old, (string?)null))]), results, ids)
        );
    }

    [Fact]
    public async Task Keeps_the_tree_of_a_test_the_run_did_not_select_and_drops_one_collection_no_longer_finds()
    {
        var before = SettledOf(
            ("unchanged", Head, null),
            ("grepped", Old, null),
            ("absent", Old, null),
            ("other-target", Old, "mobile"),
            ("deleted", Old, null)
        );
        Row[] results =
        [
            LeftOut(
                "unchanged",
                new Wire.SkipInfo
                {
                    Cause = Wire.SkipCause.Filtered,
                    Filter = "since-last-run",
                    Reason = "no file changed since the test last passed",
                }
            ),
            LeftOut("grepped", SkipOf(Wire.SkipCause.Filtered, "title does not match --grep")),
            // Left out without ever being seen to pass: settled by nothing.
            LeftOut("unsettled", SkipOf(Wire.SkipCause.Filtered, "title does not match --grep")),
        ];
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["unchanged"] = Head,
                ["grepped"] = Old,
                ["absent"] = Old,
                ["other-target[mobile]"] = Old,
            },
            await After(before, results, ["unchanged", "grepped", "absent", "other-target", "unsettled"])
        );
    }

    [Fact]
    public async Task Settles_no_test_a_repeat_failed_a_failed_hook_covers_or_its_platform_or_target_no_longer_runs()
    {
        Row[] results =
        [
            new("repeated", Repeat: 0),
            new("repeated", Wire.ResultStatus.Failed, Repeat: 1),
            new("hooked"),
            new("elsewhere", File: "tests/b.e2e.ts"),
            LeftOut("off-platform", SkipOf(Wire.SkipCause.PlatformUnavailable, "web only")),
            LeftOut("off-target", SkipOf(Wire.SkipCause.TargetUnavailable, "test declares targets [clean]")),
        ];
        var ids = new[] { "repeated", "hooked", "elsewhere", "off-platform", "off-target" };
        Assert.Equal(
            new Dictionary<string, string> { ["elsewhere"] = Head },
            await After(
                SettledOf([.. ids.Select(id => (id, Old, (string?)null))]),
                results,
                ids,
                [HookFailure("tests/a.e2e.ts")]
            )
        );
    }

    [Fact]
    public async Task Settles_no_test_that_starts_from_the_session_of_a_setup_the_run_owes_and_none_that_skipped_itself_after_a_failure_the_run_failed_for()
    {
        Row[] results =
        [
            new("seed", Kind: Wire.ResultKind.Setup, File: "tests/auth.setup.e2e.ts"),
            new("consumer"),
            new("second-context"),
            new("other-session"),
            new("plain"),
            new("skipped-after-failure", Wire.ResultStatus.Skipped, Skip: SkipOf(Wire.SkipCause.Explicit, "gave up")),
            new("skipped", Wire.ResultStatus.Skipped, Skip: SkipOf(Wire.SkipCause.Explicit, "not here")),
        ];
        // The setup's `afterAll` threw: its own test passed, and so did the test that used the session.
        var hook = HookFailure("tests/auth.setup.e2e.ts");
        TestTargetPair[] pairs =
        [
            Pair("seed", kind: TestKind.Setup, sessions: ["seeded"]),
            Pair("clean", kind: TestKind.Setup, sessions: ["other"]),
            Pair("consumer", session: "seeded"),
            // `second-context` starts a made context from the owed session, beside its own from a clean one.
            Pair("second-context", session: "other", contextSessions: ["seeded"]),
            Pair("other-session", session: "other"),
            Pair("plain"),
        ];
        var ids = results.Select(result => result.Id).ToList();
        var owes = new RunOwes(pairs, new HashSet<string> { IdOf("skipped-after-failure") });
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["other-session"] = Head,
                ["plain"] = Head,
                ["skipped"] = Head,
            },
            await After(null, results, ids, [hook], owes)
        );

        // A run without the flag takes the same tests out of a record.
        var recordPath = Path.Combine(TempDir(), "since-last-run.json");
        File.WriteAllText(recordPath, RecordOf(ids.Select(id => (IdOf(id), id, Old))));
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            recordPath,
            null,
            ReportOf(results, [hook]),
            new HashSet<string>(),
            owes
        );
        Assert.Equal(["other-session", "plain", "skipped"], TestIdsOf(Read(recordPath)));
    }

    /// <summary>A <c>since-last-run-1</c> document with no <c>configFile</c>, settling each <c>(result id, test id, tree)</c>.</summary>
    private static string RecordOf(IEnumerable<(string Id, string TestId, string Tree)> settled)
    {
        var entries = new JsonObject();
        foreach (var (id, testId, tree) in settled)
        {
            entries[id] = new JsonObject { ["testId"] = testId, ["tree"] = tree };
        }

        return Json(
            new JsonObject
            {
                ["schemaVersion"] = "since-last-run-1",
                ["configDigest"] = Digest,
                ["settled"] = entries,
            }
        );
    }

    [Fact]
    public async Task Settles_no_test_of_a_run_that_ended_with_an_error_no_result_carries_and_none_whose_cleanup_failed_after_it_passed()
    {
        Row[] passed =
        [
            new("a"),
            new("b"),
            new("skipped", Wire.ResultStatus.Skipped, Skip: SkipOf(Wire.SkipCause.Explicit, "not here")),
        ];
        var ids = passed.Select(result => result.Id).ToList();
        var before = SettledOf([.. ids.Select(id => (id, Old, (string?)null)), ("unselected", Old, null)]);
        // A rejection nothing awaited names no test: every test the run selected is owed a run, and one it did not select keeps its tree.
        Wire.ReportError stray = new() { Code = "UNHANDLED_REJECTION" };
        Assert.Equal(
            new Dictionary<string, string> { ["unselected"] = Old },
            await After(before, passed, [.. ids, "unselected"], [stray])
        );
        // A failed hook is placed by its scope, so it owes only the test it covers: `b`, moved to the hook's file.
        var hook = HookFailure("tests/b.e2e.ts");
        var scoped = passed
            .Select(result => result.Id == "b" ? result with { File = "tests/b.e2e.ts" } : result)
            .ToList();
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["a"] = Head,
                ["skipped"] = Head,
                ["unselected"] = Old,
            },
            await After(before, scoped, [.. ids, "unselected"], [hook])
        );

        Row[] results =
        [
            new("a", Attempts: CleanupOf(Wire.AttemptCleanup.Failed)),
            new("b", Attempts: CleanupOf(Wire.AttemptCleanup.Complete)),
            new("member", SerialGroupId: "group"),
            new("other-member", SerialGroupId: "clean-group"),
        ];
        Wire.ReportSerialGroup[] groups =
        [
            new() { Id = "group", Attempts = [new Wire.ReportSerialAttempt { Cleanup = Wire.AttemptCleanup.Failed }] },
            new()
            {
                Id = "clean-group",
                Attempts = [new Wire.ReportSerialAttempt { Cleanup = Wire.AttemptCleanup.Complete }],
            },
        ];
        var recordPath = Path.Combine(TempDir(), "since-last-run.json");
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            recordPath,
            MeasuredOf(),
            ReportOf(results, groups: groups),
            new HashSet<string>(results.Select(result => result.Id)),
            NothingMore
        );
        Assert.Equal(["b", "other-member"], TestIdsOf(Read(recordPath)));

        // A run without the flag takes the same tests out of a record.
        var unflagged = Path.Combine(TempDir(), "since-last-run.json");
        File.WriteAllText(unflagged, RecordOf(ids.Append("unselected").Select(id => (IdOf(id), id, Old))));
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            unflagged,
            null,
            ReportOf(passed, [stray]),
            new HashSet<string>(),
            NothingMore
        );
        Assert.Equal(["unselected"], TestIdsOf(Read(unflagged)));
    }

    [Fact]
    public async Task Owes_a_run_to_the_tests_of_a_setup_whose_cleanup_failed_to_a_selected_test_the_run_left_no_result_for_and_to_none_the_time_limit_did_not_cut()
    {
        TestTargetPair[] pairs =
        [
            Pair("seed", kind: TestKind.Setup, sessions: ["seeded"]),
            Pair("consumer", session: "seeded"),
            Pair("plain"),
            Pair("unreported"),
            Pair("filtered", disposition: Disposition.Filtered),
        ];
        // The setup saved its session and passed, then its cleanup failed.
        Row[] results =
        [
            new("seed", Kind: Wire.ResultKind.Setup, Attempts: CleanupOf(Wire.AttemptCleanup.Failed)),
            new("consumer"),
            new("plain"),
        ];
        var ids = new[] { "consumer", "plain", "unreported", "filtered" };
        var before = SettledOf([.. ids.Select(id => (id, Old, (string?)null))]);
        var owes = new RunOwes(pairs, new HashSet<string>());
        Assert.Equal(
            new Dictionary<string, string> { ["plain"] = Head, ["filtered"] = Old },
            await After(before, results, ids, [], owes)
        );

        // An engine that failed to prepare left no result: a plain run still takes the tests it selected out of the record.
        var recordPath = Path.Combine(TempDir(), "since-last-run.json");
        File.WriteAllText(recordPath, RecordOf(ids.Select(id => (IdOf(id), id, Old))));
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            recordPath,
            null,
            ReportOf([], [new Wire.ReportError { Code = "ENGINE_FAILURE" }]),
            new HashSet<string>(),
            owes
        );
        Assert.Equal(["filtered"], TestIdsOf(Read(recordPath)));

        // The time limit is carried by the results it cut or never reached: the tests that passed before it stay settled.
        Row[] cut =
        [
            new("a"),
            new("b", Wire.ResultStatus.Interrupted),
            new("c", Wire.ResultStatus.Skipped, Skip: SkipOf(Wire.SkipCause.TimeLimit, "stopped")),
        ];
        Assert.Equal(
            new Dictionary<string, string> { ["a"] = Head },
            await After(null, cut, ["a", "b", "c"], [new Wire.ReportError { Code = "RUN_TIMEOUT" }])
        );
    }

    [Fact]
    public async Task Writes_what_a_run_with_the_flag_settled_sorted_by_result_id_as_the_since_last_run_1_document_the_schema_describes()
    {
        var recordPath = Path.Combine(TempDir(), "out", "since-last-run.json");
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            recordPath,
            MeasuredOf(),
            ReportOf([new Row("b"), new Row("a")]),
            new HashSet<string> { "a", "b" },
            NothingMore
        );
        var written = Read(recordPath);
        var expected = new JsonObject
        {
            ["schemaVersion"] = "since-last-run-1",
            ["configDigest"] = Digest,
            ["configFile"] = "e2e.config.ts",
            ["settled"] = new JsonObject
            {
                [IdOf("a")] = new JsonObject { ["testId"] = "a", ["tree"] = Head },
                [IdOf("b")] = new JsonObject { ["testId"] = "b", ["tree"] = Head },
            },
        };
        Assert.True(JsonNode.DeepEquals(expected, written), written.ToJsonString());
        Assert.Equal(
            new[] { IdOf("a"), IdOf("b") }.Order(StringComparer.Ordinal),
            ((JsonObject)written["settled"]!).Select(entry => entry.Key)
        );
        Assert.True(JsonSchemaCheck.FromFile("since-last-run-v1.schema.json").IsValid(written));
    }

    [Fact]
    public async Task Takes_the_tests_a_run_without_the_flag_saw_fail_or_did_not_reach_out_of_the_record_and_settles_none_it_saw_pass()
    {
        var recordPath = Path.Combine(TempDir(), "since-last-run.json");
        File.WriteAllText(recordPath, RecordOf(new[] { "a", "b", "c" }.Select(id => (IdOf(id), id, Old))));
        Row[] results =
        [
            new("a", Wire.ResultStatus.Failed),
            new("b"),
            new("c", Wire.ResultStatus.Skipped, Skip: SkipOf(Wire.SkipCause.FailureLimit, "stopped")),
            new("d"),
        ];
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            recordPath,
            null,
            ReportOf(results),
            new HashSet<string>(),
            NothingMore
        );
        var expected = JsonNode.Parse(RecordOf([(IdOf("b"), "b", Old)]))!;
        Assert.True(JsonNode.DeepEquals(expected, Read(recordPath)), Read(recordPath).ToJsonString());

        // No record, or nothing it settles failed: no file is written.
        var none = Path.Combine(TempDir(), "since-last-run.json");
        await SinceLastRunRecord.RecordSinceLastRunAsync(
            none,
            null,
            ReportOf([new Row("a", Wire.ResultStatus.Failed)]),
            new HashSet<string>(),
            NothingMore
        );
        Assert.False(File.Exists(none));
    }
}
