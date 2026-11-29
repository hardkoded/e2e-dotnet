// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.ReportCtrf.CtrfKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportCtrf;

/// <summary>Upstream's <c>describe('run-level errors')</c> inside <c>describe('renderCtrfReport')</c> (<c>tests/unit/report-ctrf.test.ts</c>).</summary>
public sealed class RenderCtrfReportRunLevelErrorsTests
{
    [Fact]
    public void Lists_a_startup_failure_in_results_errors_and_counts_no_test_so_the_summary_has_nothing_failed()
    {
        var error = Error(
            P.ErrorCategory.Infrastructure,
            "APP_UNREACHABLE",
            "http://127.0.0.1:3000 did not answer",
            P.ErrorPhase.Launch
        );

        var document = Render(Doc(run => run with { Status = ReportRunStatus.Error, ExitCode = 3, Errors = [error] }));

        var expected = JsonNode.Parse(
            $$"""[{ "message": "APP_UNREACHABLE (launch): http://127.0.0.1:3000 did not answer", "extra": { "{{Key}}": { "code": "APP_UNREACHABLE", "category": "infrastructure", "phase": "launch" } } }]"""
        );
        Assert.True(JsonNode.DeepEquals(expected, document["results"]!["errors"]), document.ToJsonString());
        Assert.Empty(document["results"]!["tests"]!.AsArray());
        Matches(document["results"]!["summary"], """{ "tests": 0, "failed": 0 }""");
        Matches(document["extra"]![Key], """{ "status": "error", "exitCode": 3 }""");
    }

    [Fact]
    public void Keeps_a_teardown_failure_after_a_passing_test_out_of_the_tests_and_their_counts()
    {
        var error = Error(P.ErrorCategory.Test, "HOOK_FAILED", "afterAll threw", P.ErrorPhase.AfterAll);

        var document = Render(
            Doc(run =>
                run with
                {
                    Status = ReportRunStatus.Failed,
                    ExitCode = 1,
                    Errors = [error],
                    Results = [Result()],
                }
            )
        );

        Assert.Single(document["results"]!["tests"]!.AsArray());
        Matches(document["results"]!["summary"], """{ "tests": 1, "passed": 1, "failed": 0 }""");
        Assert.Single(document["results"]!["errors"]!.AsArray());
    }
}
