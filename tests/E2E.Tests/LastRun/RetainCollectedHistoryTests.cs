// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Reports;
using static E2E.Tests.LastRun.LastRunDocuments;
using Last = E2E.Reports.LastRun;

namespace E2E.Tests.LastRun;

/// <summary>
/// Upstream's <c>describe('retainCollectedHistory')</c> (<c>tests/unit/last-run.test.ts</c>): the results and serial groups a rerun's
/// collection still has, with a retired member's failure and artifacts dropped and a group's verdict recomputed over what is left.
/// </summary>
public sealed class RetainCollectedHistoryTests
{
    // The upstream helpers of the describe: the member, artifact, skip, and error rows.
    private static JsonObject Member(string testId, string status, JsonObject? skip = null)
    {
        var member = Result(
            ("id", $"attempt:member:{testId}"),
            ("testId", testId),
            ("status", status),
            ("steps", new JsonArray()),
            ("secondaryErrors", new JsonArray())
        );
        if (skip is not null)
        {
            member["skip"] = skip;
        }

        return member;
    }

    private static JsonObject Artifact(string id) =>
        Result(
            ("id", id),
            ("kind", "screenshot"),
            ("mediaType", "image/png"),
            ("producer", Result(("kind", "attempt")))
        );

    private static JsonObject Skip(string cause, string reason) => Result(("cause", cause), ("reason", reason));

    private static JsonObject Blocked() =>
        Skip("serial-predecessor-failed", "\"signs in\" failed in this group attempt");

    private static JsonObject Crashed() => Skip("infrastructure-unavailable", "worker crashed");

    private static JsonObject ExplicitSkip() => Skip("explicit", "not today");

    private static JsonObject Error(string code, string message, string? phase = null) =>
        phase is null
            ? Result(("code", code), ("message", message))
            : Result(("code", code), ("phase", phase), ("message", message));

    // The result rows a <c>retained</c> document derives from the last attempt's members, and the document and collection it builds.
    private static (JsonObject Document, RerunCollection Collection) RetainedDocument(params JsonObject[] attempts)
    {
        var last = attempts[attempts.Length - 1];
        var rows = new List<JsonObject>();
        var lastMembers = (JsonArray)last["members"]!;
        for (var index = 0; index < lastMembers.Count; index++)
        {
            var member = lastMembers[index]!.AsObject();
            rows.Add(
                Result(
                    ("id", (string?)member["testId"]!),
                    ("status", (string?)member["status"]!),
                    ("serialGroupId", "group"),
                    ("attempts", new JsonArray())
                )
            );
        }

        var group = Result(
            ("id", "group"),
            ("status", (string?)last["status"]!),
            ("memberTestIds", new JsonArray([.. rows.Select(row => (string?)row["id"]!)])),
            ("attempts", new JsonArray([.. attempts]))
        );
        var document = Document(rows, [], Result(("serialGroups", new JsonArray(group))));
        var collection = new RerunCollection(
            new HashSet<string>(["a"], StringComparer.Ordinal),
            new HashSet<string>(),
            new HashSet<string>(["web"], StringComparer.Ordinal)
        );
        return (document, collection);
    }

    // The row a <c>history</c> document's result has, with the serial group id.
    private static JsonObject HistoryRow(string id, string status, JsonObject? skip = null)
    {
        var row = Result(("id", id), ("status", status), ("serialGroupId", "group"), ("attempts", new JsonArray()));
        if (skip is not null)
        {
            row["skip"] = skip;
        }

        return row;
    }

    private static string StatusName(E2E.Reports.ResultStatus status) =>
        status switch
        {
            E2E.Reports.ResultStatus.Passed => "passed",
            E2E.Reports.ResultStatus.Flaky => "flaky",
            E2E.Reports.ResultStatus.Failed => "failed",
            E2E.Reports.ResultStatus.TimedOut => "timed-out",
            E2E.Reports.ResultStatus.Interrupted => "interrupted",
            E2E.Reports.ResultStatus.Skipped => "skipped",
            _ => throw new InvalidOperationException($"Unknown result status {status}."),
        };

    // The <c>history</c> helper: rows are the result rows, the attempts the group's attempt rows.
    private static (string[] ResultStatuses, E2E.Reports.ReportSummary Summary) History(
        IReadOnlyList<JsonObject> rows,
        JsonArray attempts,
        string status = "failed"
    )
    {
        var group = Result(
            ("id", "group"),
            ("file", "tests/a.e2e.ts"),
            ("targetId", "web"),
            ("status", status),
            ("memberTestIds", new JsonArray([.. rows.Select(row => (string?)row["id"]!)])),
            ("attempts", attempts)
        );
        var document = Document(rows, [], Result(("serialGroups", new JsonArray(group))));
        var collection = new RerunCollection(
            new HashSet<string>(["a", "c"], StringComparer.Ordinal),
            new HashSet<string>(),
            new HashSet<string>(["web"], StringComparer.Ordinal)
        );
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        return ([.. result.Run.Results.Select(result => StatusName(result.Status))], result.Run.Summary);
    }

    [Fact]
    public void Drops_a_retired_members_failure_and_artifacts_and_keeps_what_the_session_recorded()
    {
        var attempt = Result(
            ("id", "attempt"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "failed"))),
            ("artifacts", new JsonArray(Artifact("attempt:member:b:artifact:0"), Artifact("attempt-artifact:0")))
        );
        var (document, collection) = RetainedDocument(attempt);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, group.Status);
        Assert.Equal(["a"], group.MemberTestIds);
        var kept = Assert.Single(group.Attempts);
        Assert.Equal(E2E.Reports.AttemptStatus.Passed, kept.Status);
        Assert.Null(kept.Error);
        Assert.Equal(["attempt-artifact:0"], kept.Artifacts.Select(artifact => artifact.Id));
        Assert.Equal(["a"], kept.Members.Select(member => member.TestId));
        var settled = Assert.Single(result.Run.Results);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, settled.Status);
    }

    [Fact]
    public void Keeps_the_suite_failure_when_the_member_that_failed_before_it_retires()
    {
        var hook = Error("HOOK_FAILED", "reset failed", "afterAll");
        var cleanup = Error("ERROR", "close failed", "cleanup");
        var attempt = Result(
            ("id", "attempt"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            ("secondaryErrors", new JsonArray(hook, cleanup)),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "failed"))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(attempt);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Failed, group.Status);
        Assert.Equal(["a"], group.MemberTestIds);
        var kept = Assert.Single(group.Attempts);
        Assert.Equal(E2E.Reports.AttemptStatus.Failed, kept.Status);
        Assert.NotNull(kept.Error);
        Assert.Equal("HOOK_FAILED", kept.Error!.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.AfterAll, kept.Error!.Phase);
        Assert.Equal("reset failed", kept.Error!.Message);
        var keptCleanup = Assert.Single(kept.SecondaryErrors);
        Assert.Equal("ERROR", keptCleanup.Code);
        Assert.Equal("close failed", keptCleanup.Message);
        Assert.Equal(["a"], kept.Members.Select(member => member.TestId));
    }

    [Fact]
    public void Keeps_the_group_failed_when_a_retry_failed_on_a_remaining_member_after_the_retired_one_failed_first()
    {
        var first = Result(
            ("id", "first"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "failed"))),
            ("artifacts", new JsonArray())
        );
        var retry = Result(
            ("id", "retry"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed a")),
            ("members", new JsonArray(Member("a", "failed"), Member("b", "skipped", Blocked()))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(first, retry);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Failed, group.Status);
        var attempts = group.Attempts;
        Assert.Equal(2, attempts.Count);
        Assert.Equal(E2E.Reports.AttemptStatus.Passed, attempts[0].Status);
        Assert.Null(attempts[0].Error);
        Assert.Equal(E2E.Reports.AttemptStatus.Failed, attempts[1].Status);
        Assert.NotNull(attempts[1].Error);
        Assert.Equal("failed a", attempts[1].Error!.Message);
        var settled = Assert.Single(result.Run.Results);
        Assert.Equal(E2E.Reports.ResultStatus.Failed, settled.Status);
    }

    [Fact]
    public void Reports_the_group_flaky_when_a_remaining_member_failed_before_the_attempt_only_the_retired_one_failed()
    {
        var first = Result(
            ("id", "first"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed a")),
            ("members", new JsonArray(Member("a", "failed"), Member("b", "skipped", Blocked()))),
            ("artifacts", new JsonArray())
        );
        var retry = Result(
            ("id", "retry"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "failed"))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(first, retry);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Flaky, group.Status);
        var attempts = group.Attempts;
        Assert.Equal(2, attempts.Count);
        Assert.Equal(E2E.Reports.AttemptStatus.Failed, attempts[0].Status);
        Assert.Equal(E2E.Reports.AttemptStatus.Passed, attempts[1].Status);
        var settled = Assert.Single(result.Run.Results);
        Assert.Equal(E2E.Reports.ResultStatus.Flaky, settled.Status);
    }

    [Fact]
    public void Gives_a_remaining_member_that_passed_the_recomputed_verdict_of_its_group_and_leaves_the_others_their_own()
    {
        var first = Result(
            ("id", "first"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed a")),
            (
                "members",
                new JsonArray(
                    Member("a", "failed"),
                    Member("c", "skipped", Blocked()),
                    Member("b", "skipped", Blocked())
                )
            ),
            ("artifacts", new JsonArray())
        );
        var retry = Result(
            ("id", "retry"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            (
                "members",
                new JsonArray(Member("a", "passed"), Member("c", "skipped", ExplicitSkip()), Member("b", "failed"))
            ),
            ("artifacts", new JsonArray())
        );
        var rows = new List<JsonObject>
        {
            HistoryRow("a", "passed"),
            HistoryRow("c", "skipped", ExplicitSkip()),
            HistoryRow("b", "failed"),
        };
        var (statuses, summary) = History(rows, new JsonArray(first, retry));
        Assert.Equal(new[] { "flaky", "skipped" }, statuses);
        Assert.Equal(1, summary.Flaky);
        Assert.Equal(0, summary.Passed);

        var firstAgain = Result(
            ("id", "first"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            ("members", new JsonArray(Member("a", "passed"), Member("c", "passed"), Member("b", "failed"))),
            ("artifacts", new JsonArray())
        );
        var retryAgain = Result(
            ("id", "retry"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed c")),
            ("members", new JsonArray(Member("a", "passed"), Member("c", "failed"), Member("b", "skipped", Blocked()))),
            ("artifacts", new JsonArray())
        );
        var rowsAgain = new List<JsonObject>
        {
            HistoryRow("a", "passed"),
            HistoryRow("c", "failed"),
            HistoryRow("b", "skipped", Blocked()),
        };
        var (statusesAgain, summaryAgain) = History(rowsAgain, new JsonArray(firstAgain, retryAgain));
        Assert.Equal(new[] { "passed", "failed" }, statusesAgain);
        Assert.Equal(1, summaryAgain.Passed);
        Assert.Equal(1, summaryAgain.Failed);

        var settled = Result(
            ("id", "only"),
            ("status", "passed"),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "passed"))),
            ("artifacts", new JsonArray())
        );
        var rowsSettled = new List<JsonObject> { HistoryRow("a", "flaky"), HistoryRow("b", "passed") };
        var (statusesSettled, summarySettled) = History(rowsSettled, new JsonArray(settled), "passed");
        Assert.Equal(new[] { "flaky" }, statusesSettled);
        Assert.Equal(1, summarySettled.Flaky);
    }

    [Fact]
    public void Keeps_a_crash_on_the_attempt_while_a_remaining_member_never_ran_because_of_it()
    {
        var attempt = Result(
            ("id", "attempt"),
            ("status", "failed"),
            ("error", Error("WORKER_CRASHED", "worker crashed")),
            ("members", new JsonArray(Member("b", "skipped", Crashed()), Member("a", "skipped", Crashed()))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(attempt);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Failed, group.Status);
        var kept = Assert.Single(group.Attempts);
        Assert.Equal(E2E.Reports.AttemptStatus.Failed, kept.Status);
        Assert.NotNull(kept.Error);
        Assert.Equal("WORKER_CRASHED", kept.Error!.Code);
        Assert.Equal("worker crashed", kept.Error!.Message);
        Assert.Equal(["a"], group.MemberTestIds);
    }

    [Fact]
    public void Takes_the_verdict_of_a_later_run_that_was_interrupted_which_is_no_retry()
    {
        var first = Result(
            ("id", "first"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "failed"))),
            ("artifacts", new JsonArray())
        );
        var rerun = Result(
            ("id", "rerun"),
            ("status", "interrupted"),
            ("members", new JsonArray(Member("a", "interrupted"), Member("b", "skipped"))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(first, rerun);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, group.Status);
        var attempts = group.Attempts;
        Assert.Equal(2, attempts.Count);
        Assert.Equal(E2E.Reports.AttemptStatus.Passed, attempts[0].Status);
        Assert.Null(attempts[0].Error);
        Assert.Equal(E2E.Reports.AttemptStatus.Interrupted, attempts[1].Status);
    }

    [Fact]
    public void Takes_no_verdict_from_an_interrupted_retry()
    {
        var first = Result(
            ("id", "first"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "failed"))),
            ("artifacts", new JsonArray())
        );
        var retry = Result(
            ("id", "retry"),
            ("status", "interrupted"),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "interrupted"))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(first, retry);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, group.Status);
        var attempts = group.Attempts;
        Assert.Equal(2, attempts.Count);
        Assert.Equal(E2E.Reports.AttemptStatus.Passed, attempts[0].Status);
        Assert.Equal(E2E.Reports.AttemptStatus.Interrupted, attempts[1].Status);
    }

    [Fact]
    public void Clears_a_failure_an_earlier_rerun_kept_for_a_blocked_member_once_that_member_retires_too()
    {
        var attempt = Result(
            ("id", "attempt"),
            ("status", "failed"),
            ("error", Error("ERROR", "failed b")),
            ("members", new JsonArray(Member("a", "passed"), Member("c", "skipped", Blocked()))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(attempt);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, group.Status);
        var kept = Assert.Single(group.Attempts);
        Assert.Equal(E2E.Reports.AttemptStatus.Passed, kept.Status);
        Assert.Null(kept.Error);
        Assert.Equal(["a"], group.MemberTestIds);
    }

    [Fact]
    public void Keeps_an_interrupted_attempt_interrupted_when_the_member_it_cut_retires()
    {
        var attempt = Result(
            ("id", "attempt"),
            ("status", "interrupted"),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "interrupted"))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(attempt);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Interrupted, group.Status);
        var kept = Assert.Single(group.Attempts);
        Assert.Equal(E2E.Reports.AttemptStatus.Interrupted, kept.Status);
        Assert.Equal(["a"], group.MemberTestIds);
    }

    [Fact]
    public void Keeps_a_suite_hook_failure_on_the_attempt_when_a_member_that_did_not_fail_retires()
    {
        var error = Error("HOOK_FAILED", "afterAll failed", "afterAll");
        var attempt = Result(
            ("id", "attempt"),
            ("status", "failed"),
            ("error", error),
            ("members", new JsonArray(Member("a", "passed"), Member("b", "passed"))),
            ("artifacts", new JsonArray())
        );
        var (document, collection) = RetainedDocument(attempt);
        var result = Last.RetainCollectedHistory(Typed(document), collection);
        var group = Assert.Single(result.Run.SerialGroups);
        Assert.Equal(E2E.Reports.ResultStatus.Failed, group.Status);
        var kept = Assert.Single(group.Attempts);
        Assert.Equal(E2E.Reports.AttemptStatus.Failed, kept.Status);
        Assert.NotNull(kept.Error);
        Assert.Equal("HOOK_FAILED", kept.Error!.Code);
        Assert.Equal("afterAll failed", kept.Error!.Message);
        Assert.Equal(["a"], group.MemberTestIds);
    }
}
