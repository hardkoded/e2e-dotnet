// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;

namespace E2E.Tests.ReportOutcome;

/// <summary>Upstream's <c>describe('serial verdict attempt')</c> (<c>tests/unit/report-outcome.test.ts</c>).</summary>
public sealed class SerialVerdictAttemptTests
{
    private static readonly DateTimeOffset ReportAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Reports.ReportSerialAttempt SerialAttempt(
        int index,
        Reports.AttemptStatus status,
        long durationMs
    ) =>
        new()
        {
            Id = "attempt-1",
            Index = index,
            Status = status,
            StartedAt = ReportAt,
            DurationMs = 1234,
            Cleanup = Reports.AttemptCleanup.Complete,
            Members =
            [
                new Reports.ReportSerialMember
                {
                    Id = $"member-{index}",
                    Index = 0,
                    TestId = "test-1",
                    Status = Reports.AttemptStatus.Passed,
                    StartedAt = ReportAt,
                    DurationMs = durationMs,
                },
            ],
        };

    private static Outcome SerialOutcome(
        IReadOnlyList<Reports.ReportSerialAttempt> attempts,
        Reports.ResultStatus status = Reports.ResultStatus.Passed
    )
    {
        var group = new Reports.ReportSerialGroup
        {
            Id = "group-1",
            SerialId = "checkout",
            DeclarationIndex = 0,
            File = "tests/checkout.e2e.ts",
            Source = new Reports.ReportSource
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
            MemberTestIds = ["test-1"],
            Status = Reports.ResultStatus.Failed,
            Attempts = attempts,
        };
        var result = new Reports.ReportResult
        {
            Id = "result-1",
            TestId = "test-1",
            Status = status,
            SerialGroupId = group.Id,
            Attempts = [],
        };
        return Outcome.Of(result, new Dictionary<string, Reports.ReportSerialGroup> { [group.Id] = group });
    }

    [Fact]
    public void Retains_the_earlier_passed_member_when_an_older_report_has_an_interrupted_retry()
    {
        var result = SerialOutcome([
            SerialAttempt(0, Reports.AttemptStatus.Failed, 1200),
            SerialAttempt(1, Reports.AttemptStatus.Interrupted, 300),
        ]);

        Assert.Equal(1200, result.DurationMs);
        Assert.Equal(1200, result.Verdict.DurationMs);
        Assert.Equal(300, result.Final.DurationMs);
        Assert.Equal([1200L, 300L], result.Attempts.Select(attempt => attempt.DurationMs));
    }

    [Fact]
    public void Keeps_a_failed_retry_launch_in_the_group_history_without_counting_it_as_a_member_failure()
    {
        var failed = SerialAttempt(0, Reports.AttemptStatus.Failed, 1250);
        var error = new Reports.ReportError
        {
            Category = Reports.ErrorCategory.Test,
            Code = "ASSERTION_FAILED",
            Message = "cart failed",
        };
        failed = failed with
        {
            Members = [failed.Members[0] with { Status = Reports.AttemptStatus.Failed, Error = error }],
        };
        var retry = SerialAttempt(1, Reports.AttemptStatus.Failed, 0);
        var launch = error with { Message = "launch failed" };
        retry = retry with
        {
            CutRetry = true,
            Members = [retry.Members[0] with { Status = Reports.AttemptStatus.Failed, Error = launch }],
        };

        var result = SerialOutcome(
            [failed, retry, SerialAttempt(2, Reports.AttemptStatus.Passed, 40)],
            Reports.ResultStatus.Flaky
        );

        Assert.Same(launch, result.Attempts[1].Error);
        Assert.Equal(1, result.FailedAttempts);
        Assert.Same(error, result.LastFailed?.Error);
        Assert.Null(
            FailureText.AttemptsLine(
                new Reports.ReportResult
                {
                    Id = "result-1",
                    TestId = "test-1",
                    Status = Reports.ResultStatus.Flaky,
                    Attempts = [],
                },
                result
            )
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_the_runner_decision_when_a_failed_retry_cutRetry_is(bool cutRetry)
    {
        var error = new Reports.ReportError
        {
            Category = Reports.ErrorCategory.Test,
            Code = "ASSERTION_FAILED",
            Message = "member assertion failed",
        };
        var launchError = error with { Message = "retry launch failed" };
        var original = SerialAttempt(0, Reports.AttemptStatus.Failed, 1250);
        original = original with
        {
            Members = [original.Members[0] with { Status = Reports.AttemptStatus.Failed, Error = error }],
        };
        var retry = SerialAttempt(1, Reports.AttemptStatus.Failed, 0);
        retry = retry with
        {
            CutRetry = cutRetry,
            Members = [retry.Members[0] with { Status = Reports.AttemptStatus.Failed, Error = launchError }],
        };

        var result = SerialOutcome([original, retry], Reports.ResultStatus.Failed);

        Assert.Equal(cutRetry ? 1250 : 0, result.DurationMs);
        Assert.Same(cutRetry ? error : launchError, result.Verdict.Error);
        Assert.Same(launchError, result.Final.Error);
        Assert.Equal(2, result.Attempts.Count);
    }

    [Theory]
    [InlineData(Reports.SkipCause.SerialPredecessorFailed, "\"signs in\" failed in this group attempt")]
    [InlineData(Reports.SkipCause.Explicit, "first attempt only")]
    public void Does_not_count_a_skip_as_a_failure_when_a_sibling_triggers_a_retry(
        Reports.SkipCause cause,
        string reason
    )
    {
        var loginFailed = new Reports.ReportError
        {
            Category = Reports.ErrorCategory.Test,
            Code = "ASSERTION_FAILED",
            Message = "login failed",
        };
        var skipped = SerialAttempt(0, Reports.AttemptStatus.Failed, 0);
        skipped = skipped with
        {
            Error = loginFailed,
            Members =
            [
                skipped.Members[0] with
                {
                    Status = Reports.AttemptStatus.Skipped,
                    Skip = new Reports.SkipInfo { Cause = cause, Reason = reason },
                },
            ],
        };

        var result = SerialOutcome(
            [skipped, SerialAttempt(1, Reports.AttemptStatus.Passed, 40)],
            Reports.ResultStatus.Flaky
        );

        Assert.Equal(0, result.FailedAttempts);
        Assert.Null(result.LastFailed);
        Assert.Null(result.Attempts[0].Error);
    }
}
