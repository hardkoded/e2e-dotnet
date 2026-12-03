// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.ReportStatus;

/// <summary>
/// The helpers of upstream's <c>tests/unit/report-status.test.ts</c>. As upstream's <c>build</c> does, <see cref="Build"/> asserts that
/// the document is valid report-1.
/// </summary>
internal static class ReportStatusBuilders
{
    public static readonly ReportError Blocked = new("STEP_BUDGET_EXHAUSTED", "the agent ran out of model calls");

    public static readonly ReportError ProductFailure = new("ASSERTION_FAILED", "expected the dashboard");

    public static readonly ReportError ReportWriteFailure = new(
        "REPORT_WRITE_FAILED",
        "the JUnit report could not be written: EACCES",
        "report"
    );

    /// <summary>A failed result for one test titled <paramref name="title"/>; two in one report need distinct titles, as a run gives each result its own id.</summary>
    public static ReportResult FailedResult(ReportError error, string title = "case") =>
        new()
        {
            Id = "result-" + title,
            File = "tests/case.e2e.ts",
            TitlePath = ["suite", title],
            Status = ResultStatus.Failed,
            Attempts =
            [
                new ReportAttempt
                {
                    Status = AttemptStatus.Failed,
                    DurationMs = 10,
                    Error = error,
                },
            ],
        };

    private static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// One attempt of serial group <c>g1</c> (upstream's <c>serialAttempt</c>): <c>first</c> passed, <c>second</c> failed with <paramref name="error"/>.
    /// </summary>
    public static ReportSerialAttempt SerialAttempt(ReportError error)
    {
        ReportSerialMember Member(int index, string testId) =>
            new()
            {
                Id = Guid.CreateVersion7().ToString(),
                Index = index,
                TestId = testId,
                StartedAt = At,
                DurationMs = 5,
            };

        return new ReportSerialAttempt
        {
            Id = Guid.CreateVersion7().ToString(),
            CutRetry = false,
            Status = AttemptStatus.Failed,
            StartedAt = At,
            DurationMs = 10,
            Members =
            [
                Member(0, "tests/case.e2e.ts::suite::first") with
                {
                    Status = AttemptStatus.Passed,
                },
                Member(1, "tests/case.e2e.ts::suite::second") with
                {
                    Status = AttemptStatus.Failed,
                    Error = error,
                },
            ],
        };
    }

    /// <summary>
    /// The member results and the group record of serial group <c>g1</c>, which failed on its last attempt with the errors given, one per attempt
    /// (upstream's <c>failedSerialGroup</c>).
    /// </summary>
    public static (
        IReadOnlyList<ReportResult> Results,
        IReadOnlyList<ReportSerialGroup> SerialGroups
    ) FailedSerialGroup(params ReportError[] errors)
    {
        ReportResult Member(string title, int index, ResultStatus status) =>
            FailedResult(ProductFailure, title) with
            {
                DeclarationIndex = index,
                Status = status,
                Attempts = [],
                SerialGroupId = "g1",
                TestId = "tests/case.e2e.ts::suite::" + title,
            };

        var group = new ReportSerialGroup
        {
            Id = "g1",
            SerialId = "suite",
            DeclarationIndex = 0,
            File = "tests/case.e2e.ts",
            TitlePath = ["suite"],
            TargetId = "web",
            Platform = "web",
            Agent = "default",
            Repeat = 0,
            MemberTestIds = ["tests/case.e2e.ts::suite::first", "tests/case.e2e.ts::suite::second"],
            Status = ResultStatus.Failed,
            Attempts = [.. errors.Select(SerialAttempt)],
        };
        return ([Member("first", 0, ResultStatus.Passed), Member("second", 1, ResultStatus.Failed)], [group]);
    }

    public static Report1Document Build(
        IReadOnlyList<ReportResult>? results = null,
        ReportRunStatus status = ReportRunStatus.Failed,
        int exitCode = 1,
        IReadOnlyList<ReportError>? runErrors = null,
        string? projectRoot = null,
        ReportLimits? limits = null,
        IReadOnlyList<ReportSerialGroup>? serialGroups = null
    ) =>
        Valid(
            BuildReport.Build(
                new BuildReportOptions
                {
                    RunId = Guid.CreateVersion7().ToString(),
                    StartedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    Status = status,
                    ExitCode = exitCode,
                    Results = results ?? [],
                    SerialGroups = serialGroups ?? [],
                    RunErrors = runErrors ?? [],
                    ProjectRoot = projectRoot,
                    Limits = limits,
                }
            )
        );

    private static Report1Document Valid(Report1Document document)
    {
        ReportSchema.AssertValidReport(ReportWire.Document(document, "results"));
        return document;
    }
}
