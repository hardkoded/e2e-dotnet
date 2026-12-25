// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Report;
using E2E.Internal;
using E2E.Reports;
using static E2E.Cli.Tests.ReportList.ListReporterKit;
using AttemptStatus = E2E.Internal.AttemptStatus;

namespace E2E.Cli.Tests.ListReporter;

/// <summary>
/// Upstream: packages/e2e/tests/integration/list-reporter.test.ts, describe('list reporter output'). The first <c>it</c>, the tally of a <c>--repeat-each</c> run, needs the runner; <c>ReportList/RepeatsRowTests</c> is its partial port, from events.
/// </summary>
public sealed class ListReporterOutputTests
{
    // Partial: upstream runs a project through the built runner with a list and a JUnit reporter; the port has no runner driving a list reporter and no
    // JUnit reporter, so the events carry the report's JSON shapes (the failed test's error and the hook failure's skip reason), and the list output
    // and their JSON shapes are checked. The JUnit lines are not checked.
    [Fact]
    public void Partial_Reports_aggregate_connection_failures_in_list_output_JSON_JUnit_and_hook_skip_reasons()
    {
        var aggregate = new AggregateException(
            "",
            new Exception("connect ECONNREFUSED ::1:3000"),
            new Exception("connect ECONNREFUSED 127.0.0.1:3000")
        );
        const string reason = "connect ECONNREFUSED ::1:3000; connect ECONNREFUSED 127.0.0.1:3000";
        var failure = ErrorSerializer.Serialize(aggregate);
        Assert.Equal(("ERROR", reason), (failure.Code, failure.Message));
        var hook = RealmManager.HookFailureError("beforeAll", aggregate);
        Assert.Equal(("HOOK_FAILED", $"beforeAll failed: {reason}"), (hook.Code, hook.Message));

        var output = new Capture();
        var reporter = PlainReporter(output);
        reporter.Handle(RunStarted());
        reporter.Handle(Plan(("tests/connection.e2e.ts", 1), ("tests/hook.e2e.ts", 1)));
        reporter.Handle(
            Finished(
                Result(
                    ResultStatus.Failed,
                    id: "connection",
                    file: "tests/connection.e2e.ts",
                    title: ["connection refused"],
                    attempts:
                    [
                        Attempt(error: new ReportError(failure.Code, failure.Message), status: AttemptStatus.Failed),
                    ]
                )
            )
        );
        reporter.Handle(
            Finished(
                Result(
                    ResultStatus.Skipped,
                    id: "hook",
                    file: "tests/hook.e2e.ts",
                    title: ["never runs"],
                    attempts: [],
                    skipReason: hook.Message,
                    cause: "HookFailed"
                )
            )
        );
        reporter.Handle(
            new RunErrorEvent(
                new Reports.ReportError
                {
                    Category = Reports.ErrorCategory.Test,
                    Code = hook.Code,
                    Message = hook.Message,
                    Phase = Reports.ErrorPhase.BeforeAll,
                }
            )
        );
        reporter.Handle(RunFinished(ReportRunStatus.Failed, 1, ".e2e/report.json"));

        Assert.Contains($"ERROR: {reason}", output.Lines);
        Assert.Contains(output.Lines, line => line.Contains($"beforeAll failed: {reason}", StringComparison.Ordinal));
    }

    // Partial: upstream runs a project through the built runner with a fake engine whose attempt end throws, and also checks the exit code (3).
    // The port has no runner, so the test hands the reporter the result such a run records: a passed test whose attempt's cleanup failed, with
    // the engine's cleanup-phase error beside it.
    [Fact]
    public void Partial_Shows_a_cleanup_failure_under_a_passed_test_and_in_the_summary_not_a_green_summary_with_exit_3()
    {
        var output = new Capture();
        var reporter = PlainReporter(output);
        reporter.Handle(RunStarted());
        reporter.Handle(Plan(("tests/close-fail.e2e.ts", 1)));
        var closeFailed = Attempt() with
        {
            Cleanup = AttemptCleanup.Failed,
            SecondaryErrors = [new ReportError("ENGINE_FAILURE", "attempt end failed: close exploded", "cleanup")],
        };
        reporter.Handle(
            Finished(
                Result(
                    ResultStatus.Passed,
                    file: "tests/close-fail.e2e.ts",
                    title: ["taps a node"],
                    attempts: [closeFailed]
                )
            )
        );
        reporter.Handle(RunFinished(ReportRunStatus.Failed, 3, ".e2e/report.json"));

        Assert.Contains(output.Lines, line =>
            line.Contains("✓ |chromium| tests/close-fail.e2e.ts > taps a node", StringComparison.Ordinal)
        );
        Assert.Contains("     → cleanup failed: ENGINE_FAILURE: attempt end failed: close exploded", output.Lines);
        Assert.Contains(
            "    Cleanup  1 cleanup failure: ENGINE_FAILURE: attempt end failed: close exploded",
            output.Lines
        );
    }
}
