// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.ReportCtrf.CtrfKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportCtrf;

/// <summary>Upstream's <c>describe('serial group members')</c> inside <c>describe('renderCtrfReport')</c> (<c>tests/unit/report-ctrf.test.ts</c>).</summary>
public sealed class RenderCtrfReportSerialGroupMembersTests
{
    private static readonly P.SkipInfo EarlierFailed = new()
    {
        Cause = P.SkipCause.SerialPredecessorFailed,
        Reason = "earlier failed",
    };

    private static readonly P.SkipInfo SerialGroupFailed = new()
    {
        Cause = P.SkipCause.SerialPredecessorFailed,
        Reason = "an earlier test in the serial group failed",
    };

    /// <summary>A group of two: <c>adds</c> (test-1) then <c>pays</c> (test-2), over the given attempts.</summary>
    private static P.ReportSerialGroup Group(IReadOnlyList<P.ReportSerialAttempt> attempts, P.ResultStatus status) =>
        new()
        {
            Id = "group-1",
            SerialId = "checkout",
            DeclarationIndex = 0,
            File = "tests/checkout.e2e.ts",
            Source = new P.ReportSource
            {
                File = "tests/checkout.e2e.ts",
                Line = 1,
                Column = 1,
            },
            TitlePath = ["checkout"],
            TargetId = "web",
            Platform = "web",
            Agent = "default",
            Repeat = 0,
            MemberTestIds = ["test-1", "test-2"],
            Status = status,
            Attempts = attempts,
        };

    private static P.ReportSerialMember Member(
        string testId,
        string? id = null,
        P.AttemptStatus status = P.AttemptStatus.Passed,
        long durationMs = 1000,
        P.ReportError? error = null,
        P.FailureEvidence? failure = null,
        P.SkipInfo? skip = null,
        IReadOnlyList<P.ReportStep>? steps = null
    ) =>
        new()
        {
            Id = id ?? $"{testId}-member",
            Index = testId == "test-1" ? 0 : 1,
            TestId = testId,
            Status = status,
            StartedAt = At,
            DurationMs = durationMs,
            Steps = steps ?? [],
            Error = error,
            Failure = failure,
            Skip = skip,
        };

    private static P.ReportSerialAttempt GroupAttempt(
        string id,
        IReadOnlyList<P.ReportSerialMember> members,
        int index = 0,
        P.AttemptStatus status = P.AttemptStatus.Passed,
        P.ReportError? error = null,
        bool cutRetry = false,
        IReadOnlyList<P.ArtifactRecord>? artifacts = null
    ) =>
        new()
        {
            Id = id,
            Index = index,
            Status = status,
            CutRetry = cutRetry,
            StartedAt = At,
            DurationMs = 2000,
            Members = members,
            Artifacts = artifacts ?? [],
            Cleanup = P.AttemptCleanup.Complete,
        };

    private static IReadOnlyList<P.ReportResult> MemberResults(
        P.ReportSerialGroup serial,
        P.ResultStatus first,
        P.ResultStatus second,
        P.SkipInfo? skip = null
    ) =>
        [
            Result(
                id: "result-1",
                testId: "test-1",
                file: "tests/checkout.e2e.ts",
                titlePath: ["checkout", "adds"],
                serialGroupId: serial.Id,
                status: first,
                attempts: []
            ),
            Result(
                id: "result-2",
                testId: "test-2",
                declarationIndex: 1,
                file: "tests/checkout.e2e.ts",
                titlePath: ["checkout", "pays"],
                serialGroupId: serial.Id,
                status: second,
                skip: skip,
                attempts: []
            ),
        ];

    private static P.Report DocOf(P.ReportSerialGroup serial, IReadOnlyList<P.ReportResult> results) =>
        Doc(run => run with { SerialGroups = [serial], Results = results });

    private static JsonArray Tests(
        P.ReportSerialGroup serial,
        IReadOnlyList<P.ReportResult> results,
        P.CtrfReportOptions? options = null
    ) => TestsOf(DocOf(serial, results), options);

    private static P.ReportError Failed(string message = "expected \"Sign in\" to be visible") =>
        Error(message: message);

    private static P.ReportError Interrupted() => Error(P.ErrorCategory.Interrupted, "INTERRUPTED");

    private static void LacksFields(JsonNode? test, params string[] fields)
    {
        foreach (var field in fields)
        {
            Assert.False(test!.AsObject().ContainsKey(field), field);
        }
    }

    [Fact]
    public void Lists_only_a_member_its_own_artifacts_never_a_sibling_failure_screenshot_and_the_group_video_under_each_member_that_ran()
    {
        var ownShot = Artifact("adds-shot", producerStepId: "adds-step");
        var named = Artifact("adds-named");
        var failShot = Artifact("pays-failure");
        var screen = Artifact("pays-screen", P.ArtifactKind.Log, "text/plain");
        var paysStep = Artifact("pays-step-shot");
        var video = Artifact(
            "group-video",
            P.ArtifactKind.Video,
            "video/webm",
            "checkout/video.webm",
            redaction: P.ArtifactRedaction.Incomplete
        );
        var attempt = GroupAttempt(
            "group-attempt-1",
            [
                Member("test-1", steps: [Step("adds-step", artifacts: ["adds-named"])]),
                Member(
                    "test-2",
                    status: P.AttemptStatus.Failed,
                    error: Failed("card declined"),
                    failure: new P.FailureEvidence { Screenshot = "pays-failure", Screen = "pays-screen" },
                    steps: [Step("pays-step", status: P.StepStatus.Failed, artifacts: ["pays-step-shot"])]
                ),
            ],
            status: P.AttemptStatus.Failed,
            artifacts: [ownShot, named, failShot, screen, paysStep, video]
        );
        var serial = Group([attempt], P.ResultStatus.Failed);

        var tests = Tests(
            serial,
            MemberResults(serial, P.ResultStatus.Passed, P.ResultStatus.Failed),
            new P.CtrfReportOptions { ArtifactsDir = ".e2e/results" }
        );

        var adds = tests[0]!;
        var pays = tests[1]!;
        List<string?> Names(JsonNode test) =>
            [.. (test["attachments"]?.AsArray() ?? []).Select(file => (string?)file!["name"])];
        Assert.Equal(["screenshot-adds-shot", "screenshot-adds-named", "video-group-video"], Names(adds));
        Assert.Equal(
            ["screenshot-pays-failure", "log-pays-screen", "screenshot-pays-step-shot", "video-group-video"],
            Names(pays)
        );
        var attachments = adds["attachments"]!.AsArray();
        Matches(
            attachments[^1]!["extra"]![Key],
            """{ "kind": "video", "redaction": "incomplete", "scope": "serial-group" }"""
        );
        Assert.False(attachments[0]!["extra"]![Key]!.AsObject().ContainsKey("scope"));
        // Nothing the group attempt made is lost: together the members list every artifact.
        var listed = new HashSet<string?>([.. Names(adds), .. Names(pays)]);
        Assert.Equal(attempt.Artifacts.Count, listed.Count);
        Matches(adds, """{ "attemptId": "test-1-member", "status": "passed", "duration": 1000 }""");
        Matches(pays, """{ "attemptId": "test-2-member", "status": "failed", "message": "card declined" }""");
    }

    [Fact]
    public void Takes_a_member_flaky_from_its_own_records_not_from_the_group_status_it_inherits()
    {
        var first = GroupAttempt(
            "group-attempt-1",
            [Member("test-1"), Member("test-2", status: P.AttemptStatus.Failed, error: Failed("card declined"))],
            status: P.AttemptStatus.Failed,
            error: Failed("card declined")
        );
        var second = GroupAttempt(
            "group-attempt-2",
            [Member("test-1", "test-1-member-2"), Member("test-2", "test-2-member-2")],
            index: 1
        );
        var serial = Group([first, second], P.ResultStatus.Flaky);

        var document = Render(DocOf(serial, MemberResults(serial, P.ResultStatus.Flaky, P.ResultStatus.Flaky)));

        var tests = document["results"]!["tests"]!.AsArray();
        var adds = tests[0]!;
        var pays = tests[1]!;
        Matches(adds, """{ "status": "passed", "rawStatus": "flaky", "attemptId": "test-1-member-2", "retries": 1 }""");
        LacksFields(adds, "flaky");
        // The group attempt's error is the sibling's: a member that passed carries none of it.
        Matches(adds["retryAttempts"]![0], """{ "status": "passed" }""");
        LacksFields(adds["retryAttempts"]![0], "message", "trace");
        Matches(
            pays,
            """{ "status": "passed", "rawStatus": "flaky", "flaky": true, "attemptId": "test-2-member-2", "retries": 1 }"""
        );
        Matches(pays["retryAttempts"]![0], """{ "status": "failed", "message": "card declined" }""");
        Matches(document["results"]!["summary"], """{ "passed": 2, "flaky": 1 }""");
    }

    [Fact]
    public void Counts_only_actual_member_retries_when_a_serial_retry_failed_to_launch()
    {
        var error = Failed("card declined");
        var first = GroupAttempt(
            "first",
            [Member("test-1"), Member("test-2", status: P.AttemptStatus.Failed, error: error)],
            status: P.AttemptStatus.Failed
        );
        var launch = error with { Phase = P.ErrorPhase.Launch, Message = "could not launch" };
        var cut = GroupAttempt(
            "cut",
            [
                Member("test-1", "cut-1", P.AttemptStatus.Failed, 0, error: launch),
                Member(
                    "test-2",
                    "cut-2",
                    P.AttemptStatus.Skipped,
                    0,
                    skip: new P.SkipInfo { Cause = P.SkipCause.SerialPredecessorFailed, Reason = "could not launch" }
                ),
            ],
            index: 1,
            status: P.AttemptStatus.Failed
        ) with
        {
            Error = launch,
            CutRetry = true,
        };
        var last = GroupAttempt("last", [Member("test-1", "last-1"), Member("test-2", "last-2")], index: 2);
        var serial = Group([first, cut, last], P.ResultStatus.Flaky);

        var document = Render(DocOf(serial, MemberResults(serial, P.ResultStatus.Flaky, P.ResultStatus.Flaky)));

        var tests = document["results"]!["tests"]!.AsArray();
        var adds = tests[0]!;
        var pays = tests[1]!;
        LacksFields(adds, "flaky");
        Matches(adds, """{ "retries": 1, "retryAttempts": [{ "status": "passed" }] }""");
        Matches(
            pays,
            """{ "flaky": true, "retries": 1, "retryAttempts": [{ "status": "failed", "message": "card declined" }] }"""
        );
        Matches(document["results"]!["summary"], """{ "flaky": 1 }""");
    }

    [Fact]
    public void Never_counts_a_member_flaky_when_it_failed_on_its_last_attempt_too()
    {
        var first = GroupAttempt(
            "group-attempt-1",
            [
                Member("test-1", status: P.AttemptStatus.Failed, error: Failed()),
                Member("test-2", status: P.AttemptStatus.Skipped, durationMs: 0, skip: EarlierFailed),
            ],
            status: P.AttemptStatus.Failed
        );
        var second = GroupAttempt(
            "group-attempt-2",
            [
                Member("test-1", "test-1-member-2", P.AttemptStatus.Failed, error: Failed()),
                Member("test-2", "test-2-member-2", P.AttemptStatus.Skipped, 0, skip: EarlierFailed),
            ],
            index: 1,
            status: P.AttemptStatus.Failed
        );
        var serial = Group([first, second], P.ResultStatus.Failed);

        var adds = Tests(serial, MemberResults(serial, P.ResultStatus.Failed, P.ResultStatus.Skipped))[0]!;

        Matches(adds, """{ "status": "failed", "retries": 1 }""");
        LacksFields(adds, "flaky");
    }

    [Fact]
    public void Counts_a_retry_the_run_cut_after_a_member_was_skipped_in_cutAttempts_never_in_retryAttempts()
    {
        var first = GroupAttempt(
            "group-attempt-1",
            [Member("test-1"), Member("test-2", status: P.AttemptStatus.Failed, error: Failed("card declined"))],
            status: P.AttemptStatus.Failed
        );
        var second = GroupAttempt(
            "group-attempt-2",
            [
                Member("test-1", "test-1-member-2", P.AttemptStatus.Failed, error: Failed()),
                Member("test-2", "test-2-member-2", P.AttemptStatus.Skipped, 0, skip: SerialGroupFailed),
            ],
            index: 1,
            status: P.AttemptStatus.Failed
        );
        var third = GroupAttempt(
            "group-attempt-3",
            [
                Member("test-1", "test-1-member-3"),
                Member("test-2", "test-2-member-3", P.AttemptStatus.Interrupted, error: Interrupted()),
            ],
            index: 2,
            status: P.AttemptStatus.Interrupted,
            cutRetry: true
        );
        var serial = Group([first, second, third], P.ResultStatus.Failed);

        var pays = Tests(
            serial,
            MemberResults(serial, P.ResultStatus.Failed, P.ResultStatus.Skipped, SerialGroupFailed)
        )[1]!;

        Matches(pays, $$"""{ "status": "skipped", "retries": 1, "extra": { "{{Key}}": { "cutAttempts": 1 } } }""");
        Assert.Equal(
            [("test-2-member", "failed")],
            pays["retryAttempts"]!
                .AsArray()
                .Select(attempt => ((string?)attempt!["attemptId"], (string?)attempt["status"]))
        );
    }

    [Fact]
    public void Counts_no_cut_retry_for_a_member_the_cut_retry_never_reached()
    {
        var first = GroupAttempt(
            "group-attempt-1",
            [Member("test-1"), Member("test-2", status: P.AttemptStatus.Failed, error: Failed("card declined"))],
            status: P.AttemptStatus.Failed
        );
        var cut = GroupAttempt(
            "group-attempt-2",
            [
                Member("test-1", "test-1-member-2", P.AttemptStatus.Interrupted, error: Interrupted()),
                Member("test-2", "test-2-member-2", P.AttemptStatus.Skipped, 0, skip: SerialGroupFailed),
            ],
            index: 1,
            status: P.AttemptStatus.Interrupted,
            cutRetry: true
        );
        var serial = Group([first, cut], P.ResultStatus.Failed);

        var pays = Tests(serial, MemberResults(serial, P.ResultStatus.Failed, P.ResultStatus.Failed))[1]!;

        Matches(pays, """{ "status": "failed", "attemptId": "test-2-member", "message": "card declined" }""");
        LacksFields(pays, "extra");
    }

    [Fact]
    public void Keeps_the_attempt_of_a_member_that_skipped_itself_which_ran()
    {
        var skip = new P.SkipInfo { Cause = P.SkipCause.Explicit, Reason = "not on this plan" };
        var attempt = GroupAttempt(
            "group-attempt-1",
            [
                Member("test-1"),
                Member(
                    "test-2",
                    status: P.AttemptStatus.Skipped,
                    durationMs: 7,
                    skip: skip,
                    steps: [Step("pays-step")]
                ),
            ]
        );
        var serial = Group([attempt], P.ResultStatus.Passed);

        var pays = Tests(serial, MemberResults(serial, P.ResultStatus.Passed, P.ResultStatus.Skipped, skip))[1]!;

        Matches(
            pays,
            $$"""
            {
              "status": "skipped",
              "attemptId": "test-2-member",
              "duration": 7,
              "start": {{At.ToUnixTimeMilliseconds()}},
              "message": "not on this plan",
              "steps": [{ "status": "passed" }]
            }
            """
        );
    }

    [Fact]
    public void Counts_a_member_flaky_from_its_own_records_in_a_group_that_failed()
    {
        var first = GroupAttempt(
            "group-attempt-1",
            [
                Member("test-1", status: P.AttemptStatus.Failed, error: Failed()),
                Member("test-2", status: P.AttemptStatus.Skipped, durationMs: 0, skip: EarlierFailed),
            ],
            status: P.AttemptStatus.Failed
        );
        var second = GroupAttempt(
            "group-attempt-2",
            [
                Member("test-1", "test-1-member-2"),
                Member("test-2", "test-2-member-2", P.AttemptStatus.Failed, error: Failed()),
            ],
            index: 1,
            status: P.AttemptStatus.Failed
        );
        var serial = Group([first, second], P.ResultStatus.Failed);

        var document = Render(DocOf(serial, MemberResults(serial, P.ResultStatus.Passed, P.ResultStatus.Failed)));

        Matches(document["results"]!["tests"]![0], """{ "status": "passed", "rawStatus": "passed", "flaky": true }""");
        Matches(document["results"]!["summary"], """{ "flaky": 1 }""");
    }

    [Fact]
    public void Counts_a_member_flaky_when_an_earlier_attempt_of_its_own_timed_out()
    {
        var first = GroupAttempt(
            "group-attempt-1",
            [
                Member("test-1", status: P.AttemptStatus.TimedOut, error: Error(code: "TEST_TIMEOUT")),
                Member("test-2", status: P.AttemptStatus.Skipped, durationMs: 0, skip: EarlierFailed),
            ],
            status: P.AttemptStatus.TimedOut
        );
        var second = GroupAttempt(
            "group-attempt-2",
            [Member("test-1", "test-1-member-2"), Member("test-2", "test-2-member-2")],
            index: 1
        );
        var serial = Group([first, second], P.ResultStatus.Flaky);

        var adds = Tests(serial, MemberResults(serial, P.ResultStatus.Flaky, P.ResultStatus.Flaky))[0]!;

        Matches(adds, """{ "flaky": true, "retries": 1 }""");
    }

    [Fact]
    public void Keeps_a_member_a_later_retry_skipped_as_skipped_standing_for_that_skipped_attempt_with_the_attempt_it_ran_and_failed_as_its_retryAttempts()
    {
        var failShot = Artifact("pays-failure");
        var first = GroupAttempt(
            "group-attempt-1",
            [
                Member("test-1"),
                Member(
                    "test-2",
                    status: P.AttemptStatus.Failed,
                    error: Failed("card declined"),
                    failure: new P.FailureEvidence { Screenshot = "pays-failure" }
                ),
            ],
            status: P.AttemptStatus.Failed,
            error: Failed("card declined"),
            artifacts: [failShot]
        );
        var second = GroupAttempt(
            "group-attempt-2",
            [
                Member("test-1", "test-1-member-2", P.AttemptStatus.Failed, error: Failed("cart empty")),
                Member("test-2", "test-2-member-2", P.AttemptStatus.Skipped, 0, skip: SerialGroupFailed),
            ],
            index: 1,
            status: P.AttemptStatus.Failed,
            error: Failed("cart empty")
        );
        var serial = Group([first, second], P.ResultStatus.Failed);

        var pays = Tests(
            serial,
            MemberResults(serial, P.ResultStatus.Failed, P.ResultStatus.Skipped, SerialGroupFailed),
            new P.CtrfReportOptions { ArtifactsDir = ".e2e/results" }
        )[1]!;

        Matches(
            pays,
            """{ "status": "skipped", "duration": 0, "message": "an earlier test in the serial group failed", "retries": 1 }"""
        );
        LacksFields(pays, "attemptId", "start", "attachments", "trace");
        Matches(
            pays["retryAttempts"],
            """
            [
              { "attempt": 1, "attemptId": "test-2-member", "status": "failed", "message": "card declined", "attachments": [{ "name": "screenshot-pays-failure" }] }
            ]
            """
        );
    }

    [Fact]
    public void Gives_a_member_the_group_never_reached_no_attempt_no_attachments_and_no_retries()
    {
        var video = Artifact("group-video", P.ArtifactKind.Video, "video/webm", url: "https://videos.example/v");
        var attempt = GroupAttempt(
            "group-attempt-1",
            [
                Member("test-1", status: P.AttemptStatus.Failed, error: Failed()),
                Member("test-2", status: P.AttemptStatus.Skipped, durationMs: 0, skip: SerialGroupFailed),
            ],
            status: P.AttemptStatus.Failed,
            artifacts: [video]
        );
        var serial = Group([attempt], P.ResultStatus.Failed);

        var pays = Tests(
            serial,
            MemberResults(serial, P.ResultStatus.Failed, P.ResultStatus.Skipped, SerialGroupFailed)
        )[1]!;

        Matches(
            pays,
            """{ "status": "skipped", "duration": 0, "message": "an earlier test in the serial group failed" }"""
        );
        LacksFields(pays, "attemptId", "start", "attachments", "retries", "retryAttempts");
    }

    [Fact]
    public void Leaves_a_group_attempt_that_never_reached_a_member_out_of_its_retryAttempts()
    {
        var first = GroupAttempt(
            "group-attempt-1",
            [
                Member("test-1", status: P.AttemptStatus.Failed, error: Failed()),
                Member("test-2", status: P.AttemptStatus.Skipped, durationMs: 0, skip: SerialGroupFailed),
            ],
            status: P.AttemptStatus.Failed
        );
        var second = GroupAttempt(
            "group-attempt-2",
            [Member("test-1", "test-1-member-2"), Member("test-2", "test-2-member-2")],
            index: 1
        );
        var serial = Group([first, second], P.ResultStatus.Flaky);

        var tests = Tests(serial, MemberResults(serial, P.ResultStatus.Flaky, P.ResultStatus.Flaky));

        Matches(tests[0], """{ "flaky": true, "retries": 1 }""");
        Matches(tests[1], """{ "attemptId": "test-2-member-2" }""");
        LacksFields(tests[1], "retryAttempts", "flaky");
    }
}
