// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.ReportCtrf.CtrfKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportCtrf;

/// <summary>
/// Upstream's <c>describe('renderCtrfReport')</c> (<c>tests/unit/report-ctrf.test.ts</c>), without its nested <c>describe</c>s (their own classes) and without
/// the <c>serial group members</c> ones, since the port has no serial groups.
/// </summary>
public sealed class RenderCtrfReportTests
{
    private static string Iso(DateTimeOffset at) => at.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");

    [Fact]
    public void Renders_an_empty_run_as_a_CTRF_0_3_0_document_naming_e2e_its_run_id_and_the_run_in_extra()
    {
        var document = Render(
            Doc(run =>
                run with
                {
                    StartedAt = At,
                    FinishedAt = Later,
                    DurationMs = 5000,
                    Runner = new P.ReportRunner { Name = "e2e", Version = "1.2.3" },
                    Environment = new P.ReportEnvironment
                    {
                        Ci = true,
                        TrustNoticeShown = false,
                        Os = "darwin 25.1.0",
                        Arch = "arm64",
                        Runtime = "node",
                    },
                    Vcs = new P.VcsInfo(new string('a', 40), "main"),
                    Usage = new P.ReportUsage
                    {
                        ModelTokens = 10,
                        ModelCachedTokens = 4,
                        EstimatedCostUsd = 0.5,
                    },
                }
            )
        );

        Matches(
            document,
            $$"""
            {
              "reportFormat": "CTRF",
              "specVersion": "0.3.0",
              "reportId": "{{RunId}}",
              "timestamp": "{{Iso(Later)}}",
              "generatedBy": "e2e",
              "results": {
                "tool": { "name": "e2e", "version": "1.2.3" },
                "summary": { "tests": 0, "passed": 0, "failed": 0, "skipped": 0, "pending": 0, "other": 0, "flaky": 0, "suites": 0, "start": {{At.ToUnixTimeMilliseconds()}}, "stop": {{Later.ToUnixTimeMilliseconds()}}, "duration": 5000 },
                "tests": [],
                "environment": { "commit": "{{new string(
                'a',
                40
            )}}", "branchName": "main", "osPlatform": "darwin", "osRelease": "25.1.0" }
              },
              "extra": { "{{Key}}": { "runId": "{{RunId}}", "status": "passed", "exitCode": 0, "configDigest": "{{new string(
                '0',
                64
            )}}", "usage": { "modelTokens": 10, "modelCachedTokens": 4, "estimatedCostUsd": 0.5 } } }
            }
            """
        );
        Assert.False(document.ContainsKey("runId"));
        Assert.False(document["results"]!.AsObject().ContainsKey("errors"));
    }

    [Fact]
    public void Renders_a_passed_result_as_one_test_named_by_file_title_path_target_and_agent_keyed_by_the_result_id()
    {
        var tests = TestsOf(
            Doc(Result(agent: "buyer", repeat: 2, tags: ["smoke"], attempts: [Attempt(id: "attempt-a")]))
        );

        var expected = JsonNode.Parse(
            $$"""
            {
              "testId": "result-1",
              "attemptId": "attempt-a",
              "name": "tests/auth.e2e.ts > auth > signs in (repeat #2) [web] [buyer]",
              "status": "passed",
              "rawStatus": "passed",
              "duration": 1234,
              "start": {{At.ToUnixTimeMilliseconds()}},
              "stop": {{At.ToUnixTimeMilliseconds() + 1234}},
              "suite": ["tests/auth.e2e.ts", "auth"],
              "line": 3,
              "tags": ["smoke"],
              "labels": { "target": "web", "platform": "web", "agent": "buyer", "repeat": 2 },
              "type": "e2e",
              "filePath": "tests/auth.e2e.ts"
            }
            """
        );
        Assert.True(JsonNode.DeepEquals(expected, Assert.Single(tests)), tests.ToJsonString());
    }

    [Fact]
    public void Leaves_the_agent_out_of_the_name_when_it_is_default_and_types_a_setup_result_as_setup()
    {
        var tests = TestsOf(Doc(Result(kind: P.ResultKind.Setup)));

        Matches(
            Assert.Single(tests),
            """{ "name": "tests/auth.e2e.ts > auth > signs in [web]", "type": "setup", "labels": { "agent": "default", "repeat": 0 } }"""
        );
    }

    [Fact]
    public void Counts_suites_from_the_tests_the_file_lists_not_from_results_the_selection_left_out()
    {
        var other = Result(
            id: "result-2",
            file: "tests/other.e2e.ts",
            selected: false,
            status: P.ResultStatus.Skipped,
            skip: new P.SkipInfo { Cause = P.SkipCause.Filtered, Reason = "not selected" },
            attempts: []
        );

        Matches(Render(Doc(Result(), other))["results"]!["summary"], """{ "tests": 1, "suites": 1 }""");
    }

    [Fact]
    public void Points_filePath_and_line_at_the_declaration_when_an_imported_module_declares_the_test_and_counts_suites_by_collected_file()
    {
        var cases = new P.ReportSource
        {
            File = "tests/cases.ts",
            Line = 6,
            Column = 1,
        };
        var cart = Result(id: "result-1", file: "tests/cart.e2e.ts", source: cases);
        var checkout = Result(id: "result-2", file: "tests/checkout.e2e.ts", source: cases);

        var document = Render(Doc(cart, checkout));

        Matches(
            document["results"]!["tests"],
            """[{ "filePath": "tests/cases.ts", "line": 6, "suite": ["tests/cart.e2e.ts", "auth"] }, { "filePath": "tests/cases.ts", "line": 6, "suite": ["tests/checkout.e2e.ts", "auth"] }]"""
        );
        Matches(document["results"]!["summary"], """{ "tests": 2, "suites": 2 }""");
    }

    [Fact]
    public void Counts_one_suite_for_a_file_whose_tests_sit_in_two_describe_blocks()
    {
        var checkout = Result(id: "result-1", titlePath: ["checkout", "pays"]);
        var account = Result(id: "result-2", titlePath: ["account", "logs in"]);

        Matches(Render(Doc(checkout, account))["results"]!["summary"], """{ "tests": 2, "suites": 1 }""");
    }

    [Fact]
    public void Leaves_a_result_the_selection_did_not_choose_out_and_keeps_one_a_filter_left_out_as_skipped_with_the_filter_named()
    {
        var unselected = Result(
            id: "result-2",
            selected: false,
            status: P.ResultStatus.Skipped,
            skip: new P.SkipInfo { Cause = P.SkipCause.Filtered, Reason = "file not selected" },
            attempts: []
        );
        var filtered = Result(
            id: "result-3",
            selected: false,
            status: P.ResultStatus.Skipped,
            skip: new P.SkipInfo
            {
                Cause = P.SkipCause.Filtered,
                Reason = "4% likely affected",
                Filter = "jev",
            },
            attempts: []
        );

        var document = Render(Doc(unselected, filtered));

        var tests = document["results"]!["tests"]!.AsArray();
        var test = Assert.Single(tests)!.AsObject();
        Matches(
            test,
            $$"""{ "testId": "result-3", "status": "skipped", "rawStatus": "skipped", "duration": 0, "message": "left out by filter jev: 4% likely affected", "extra": { "{{Key}}": { "skipCause": "filtered" } } }"""
        );
        Assert.False(test.ContainsKey("attemptId"));
        Assert.False(test.ContainsKey("start"));
        Matches(document["results"]!["summary"], """{ "tests": 1, "skipped": 1, "suites": 1 }""");
    }

    [Fact]
    public void Represents_a_flaky_result_by_its_passing_attempt_with_the_failed_one_before_it_in_retryAttempts()
    {
        var tests = TestsOf(
            Doc(
                Result(
                    status: P.ResultStatus.Flaky,
                    attempts:
                    [
                        Attempt(
                            id: "attempt-1",
                            index: 0,
                            status: P.AttemptStatus.Failed,
                            durationMs: 900,
                            error: Error(message: "button missing")
                        ),
                        Attempt(
                            id: "attempt-2",
                            index: 1,
                            status: P.AttemptStatus.Passed,
                            startedAt: Later,
                            durationMs: 1100
                        ),
                    ]
                )
            )
        );

        var test = Assert.Single(tests)!.AsObject();
        Matches(
            test,
            $$"""{ "status": "passed", "rawStatus": "flaky", "flaky": true, "attemptId": "attempt-2", "duration": 1100, "start": {{Later.ToUnixTimeMilliseconds()}}, "retries": 1 }"""
        );
        Assert.False(test.ContainsKey("message"));
        var expected = JsonNode.Parse(
            $$"""
            [{
              "attempt": 1,
              "attemptId": "attempt-1",
              "status": "failed",
              "duration": 900,
              "start": {{At.ToUnixTimeMilliseconds()}},
              "stop": {{At.ToUnixTimeMilliseconds() + 900}},
              "message": "button missing",
              "trace": "ASSERTION_FAILED: button missing",
              "extra": { "{{Key}}": { "status": "failed" } }
            }]
            """
        );
        Assert.True(JsonNode.DeepEquals(expected, test["retryAttempts"]), test["retryAttempts"]!.ToJsonString());
    }

    [Fact]
    public void Counts_flaky_passes_in_the_summary_as_passed_and_flaky()
    {
        var flaky = Result(
            status: P.ResultStatus.Flaky,
            attempts: [Attempt(status: P.AttemptStatus.Failed, error: Error()), Attempt(id: "attempt-2", index: 1)]
        );

        var document = Render(Doc(flaky, Result(id: "result-2")));

        Matches(document["results"]!["summary"], """{ "tests": 2, "passed": 2, "flaky": 1, "failed": 0 }""");
    }

    [Fact]
    public void Maps_a_failed_product_verdict_to_failed_with_its_message_and_the_JUnit_failure_body_as_trace()
    {
        var step = Step(status: P.StepStatus.Failed, actor: "launch-1", error: Error(message: "cart is empty"));
        var tests = TestsOf(
            Doc(
                Result(
                    status: P.ResultStatus.Failed,
                    attempts:
                    [
                        Attempt(
                            status: P.AttemptStatus.Failed,
                            error: Error(message: "cart is empty", phase: P.ErrorPhase.Body),
                            steps: [step]
                        ),
                    ]
                )
            )
        );

        var test = Assert.Single(tests)!.AsObject();
        Matches(
            test,
            """{ "status": "failed", "rawStatus": "failed", "message": "cart is empty", "trace": "ASSERTION_FAILED (body) on launch-1: cart is empty" }"""
        );
        Assert.False(test.ContainsKey("extra"));
        Assert.False(test.ContainsKey("retries"));
        Assert.False(test.ContainsKey("retryAttempts"));
    }

    [Fact]
    public void Names_the_session_of_the_step_that_ended_the_attempt_as_junit_does_not_of_a_later_failed_teardown_step()
    {
        var body = Step(
            id: "body",
            status: P.StepStatus.Failed,
            actor: "launch-1",
            error: Error(code: "ASSERTION_FAILED", phase: P.ErrorPhase.Body)
        );
        var teardown = Step(
            id: "teardown",
            status: P.StepStatus.Failed,
            actor: "launch-2",
            phase: P.StepPhase.AfterEach,
            error: Error(code: "ENGINE_CRASHED", phase: P.ErrorPhase.AfterEach)
        );

        var tests = TestsOf(
            Doc(
                Result(
                    status: P.ResultStatus.Failed,
                    attempts:
                    [
                        Attempt(
                            status: P.AttemptStatus.Failed,
                            steps: [body, teardown],
                            error: Error(phase: P.ErrorPhase.Body)
                        ),
                    ]
                )
            )
        );

        Assert.Equal(
            "ASSERTION_FAILED (body) on launch-1: expected \"Sign in\" to be visible",
            (string?)Assert.Single(tests)!["trace"]
        );
    }

    [Fact]
    public void Keeps_a_harness_failure_failed_so_a_CI_check_reading_failed_counts_goes_red_and_names_its_category()
    {
        var error = Error(
            category: P.ErrorCategory.Infrastructure,
            code: "ENGINE_CRASHED",
            message: "browser went away"
        );

        var tests = TestsOf(
            Doc(
                Result(status: P.ResultStatus.Failed, attempts: [Attempt(status: P.AttemptStatus.Failed, error: error)])
            )
        );

        Matches(
            Assert.Single(tests),
            $$"""{ "status": "failed", "rawStatus": "failed", "message": "browser went away", "trace": "ENGINE_CRASHED: browser went away", "extra": { "{{Key}}": { "errorCategory": "infrastructure" } } }"""
        );
    }

    [Fact]
    public void Maps_a_timed_out_result_to_failed_and_keeps_the_word_in_rawStatus()
    {
        var error = Error(code: "TEST_TIMEOUT", message: "took over 30s");

        var tests = TestsOf(
            Doc(
                Result(
                    status: P.ResultStatus.TimedOut,
                    attempts: [Attempt(status: P.AttemptStatus.TimedOut, error: error)]
                )
            )
        );

        Matches(
            Assert.Single(tests),
            """{ "status": "failed", "rawStatus": "timed-out", "message": "took over 30s" }"""
        );
    }

    [Fact]
    public void Maps_an_interrupted_result_to_other_with_why_the_run_stopped_counted_under_other()
    {
        var error = Error(P.ErrorCategory.Interrupted, "INTERRUPTED", "SIGINT");

        var document = Render(
            Doc(
                Result(
                    status: P.ResultStatus.Interrupted,
                    attempts: [Attempt(status: P.AttemptStatus.Interrupted, error: error)]
                )
            )
        );

        Matches(
            document["results"]!["tests"]![0],
            """{ "status": "other", "rawStatus": "interrupted", "message": "interrupted: SIGINT" }"""
        );
        Matches(document["results"]!["summary"], """{ "other": 1, "skipped": 0, "failed": 0 }""");
    }

    [Fact]
    public void Represents_a_failed_result_by_its_failed_attempt_and_counts_a_retry_the_run_cut_after_it_in_extra_not_in_retryAttempts()
    {
        var tests = TestsOf(
            Doc(
                Result(
                    status: P.ResultStatus.Failed,
                    attempts:
                    [
                        Attempt(
                            id: "attempt-1",
                            status: P.AttemptStatus.Failed,
                            error: Error(),
                            steps: [Step(api: "first.step")],
                            artifacts: [Artifact("first", url: "https://store.example/first")]
                        ),
                        Attempt(
                            id: "attempt-2",
                            index: 1,
                            status: P.AttemptStatus.Interrupted,
                            error: Error(P.ErrorCategory.Interrupted, "INTERRUPTED", "SIGINT"),
                            steps: [Step(api: "cut.step")],
                            artifacts: [Artifact("cut", url: "https://store.example/cut")]
                        ),
                    ]
                )
            )
        );

        var test = Assert.Single(tests)!.AsObject();
        Matches(
            test,
            $$"""{ "attemptId": "attempt-1", "status": "failed", "extra": { "{{Key}}": { "cutAttempts": 1 } } }"""
        );
        Assert.False(test.ContainsKey("retryAttempts"));

        // Steps and attachments are the represented attempt's, not the cut one's.
        Assert.Equal(["first.step tap Sign in"], test["steps"]!.AsArray().Select(step => (string?)step!["name"]));
        Assert.Equal(["screenshot-first"], test["attachments"]!.AsArray().Select(file => (string?)file!["name"]));
    }

    [Fact]
    public void Keeps_the_expected_failure_of_the_represented_attempt_when_a_retry_the_run_cut_after_it_set_none()
    {
        var marked = Attempt(
            id: "attempt-1",
            status: P.AttemptStatus.Failed,
            error: Error(code: "UNEXPECTED_PASS"),
            expectedFailure: new P.ExpectedFailureRecord { Reason = "known bug" }
        );
        var cut = Attempt(
            id: "attempt-2",
            index: 1,
            status: P.AttemptStatus.Interrupted,
            error: Error(P.ErrorCategory.Interrupted, "INTERRUPTED")
        );

        var tests = TestsOf(Doc(Result(status: P.ResultStatus.Failed, attempts: [marked, cut])));

        Matches(
            Assert.Single(tests),
            $$"""{ "attemptId": "attempt-1", "extra": { "{{Key}}": { "cutAttempts": 1, "expectedFailure": { "reason": "known bug" } } } }"""
        );
    }

    [Fact]
    public void Redacts_the_OS_string_before_splitting_it_so_a_value_spanning_the_space_is_caught()
    {
        var document = Render(
            Doc(run =>
                run with
                {
                    Environment = new P.ReportEnvironment
                    {
                        Os = "darwin 25.1.0",
                        Arch = "arm64",
                        Runtime = "node",
                    },
                }
            ),
            new P.CtrfReportOptions
            {
                Redact = text => text.Replace("darwin 25", "<secret:probe>", StringComparison.Ordinal),
            }
        );

        var environment = document["results"]!["environment"]!;
        Matches(environment, """{ "osPlatform": "<secret:probe>.1.0" }""");
        Assert.DoesNotContain("darwin", environment.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Says_failed_for_a_failed_result_with_no_attempt_or_error_of_its_own_as_junit_does()
    {
        var tests = TestsOf(Doc(Result(status: P.ResultStatus.Failed, attempts: [])));

        var test = Assert.Single(tests)!.AsObject();
        Matches(test, """{ "status": "failed", "message": "failed", "duration": 0 }""");
        Assert.False(test.ContainsKey("trace"));
    }

    [Fact]
    public void Marks_a_pass_under_test_fail_with_the_expected_failure_it_covered()
    {
        var attempt = Attempt(
            expectedFailure: new P.ExpectedFailureRecord
            {
                Reason = "known bug",
                Error = Error(code: "ASSERTION_FAILED", message: "still broken"),
            }
        );

        var tests = TestsOf(Doc(Result(attempts: [attempt])));

        Matches(
            Assert.Single(tests),
            $$"""{ "status": "passed", "extra": { "{{Key}}": { "expectedFailure": { "reason": "known bug", "code": "ASSERTION_FAILED", "message": "still broken" } } } }"""
        );
    }

    [Fact]
    public void Tells_the_test_step_a_step_ran_in_by_its_position_among_the_steps()
    {
        var steps = new[]
        {
            Step(id: "s0", index: 0, kind: P.StepKind.Step, api: "test.step", label: "Log in"),
            Step(id: "s1", index: 1, parent: 0),
        };

        var tests = TestsOf(Doc(Result(attempts: [Attempt(steps: steps)])));

        var rendered = Assert.Single(tests)!["steps"]!.AsArray();
        Assert.Equal(
            [("test.step Log in", "step", (int?)null), ("locator.tap tap Sign in", "locator", 0)],
            rendered.Select(step =>
                ((string)step!["name"]!, (string)step["extra"]![Key]!["kind"]!, (int?)step["extra"]![Key]!["parent"])
            )
        );
    }

    [Fact]
    public void Renders_the_represented_attempt_steps_with_CTRF_statuses_and_the_e2e_status_in_extra()
    {
        var steps = new[]
        {
            Step(
                id: "s0",
                status: P.StepStatus.Passed,
                cache: new P.StepCacheRecord
                {
                    Mode = P.CacheMode.SelfFinalized,
                    ReplayedActions = 1,
                    TotalActions = 1,
                }
            ),
            Step(
                id: "s1",
                kind: P.StepKind.Agent,
                api: "agent.act",
                label: "open the cart",
                status: P.StepStatus.Blocked,
                explanation: "no key"
            ),
            Step(id: "s2", api: "expect", label: "", status: P.StepStatus.TimedOut, error: Error(code: "STEP_TIMEOUT")),
            Step(id: "s3", status: P.StepStatus.Cancelled),
            Step(id: "s4", status: P.StepStatus.Failed),
        };

        var tests = TestsOf(
            Doc(
                Result(
                    status: P.ResultStatus.Failed,
                    attempts: [Attempt(status: P.AttemptStatus.Failed, steps: steps, error: Error())]
                )
            )
        );

        var expected = JsonNode.Parse(
            $$"""
            [
              { "name": "locator.tap tap Sign in", "status": "passed", "extra": { "{{Key}}": { "status": "passed", "kind": "locator", "durationMs": 100, "cache": "self-finalized" } } },
              { "name": "agent.act open the cart", "status": "other", "extra": { "{{Key}}": { "status": "blocked", "kind": "agent", "durationMs": 100, "explanation": "no key" } } },
              { "name": "expect", "status": "failed", "extra": { "{{Key}}": { "status": "timed-out", "kind": "locator", "durationMs": 100, "code": "STEP_TIMEOUT" } } },
              { "name": "locator.tap tap Sign in", "status": "other", "extra": { "{{Key}}": { "status": "cancelled", "kind": "locator", "durationMs": 100 } } },
              { "name": "locator.tap tap Sign in", "status": "failed", "extra": { "{{Key}}": { "status": "failed", "kind": "locator", "durationMs": 100 } } }
            ]
            """
        );
        var rendered = Assert.Single(tests)!["steps"];
        Assert.True(JsonNode.DeepEquals(expected, rendered), rendered!.ToJsonString());
    }

    [Fact]
    public void Keeps_the_error_on_an_earlier_attempt_that_failed_or_was_interrupted_and_none_on_one_that_was_skipped_or_passed()
    {
        var attempts = new[]
        {
            Attempt(
                id: "a1",
                index: 0,
                status: P.AttemptStatus.Interrupted,
                error: Error(P.ErrorCategory.Interrupted, "INTERRUPTED", "stopped")
            ),
            Attempt(id: "a2", index: 1, status: P.AttemptStatus.Skipped, error: Error(message: "not its own")),
            Attempt(id: "a3", index: 2, status: P.AttemptStatus.Passed, error: Error(message: "not its own either")),
            Attempt(id: "a4", index: 3, status: P.AttemptStatus.Failed, error: Error(message: "broke")),
            Attempt(id: "a5", index: 4),
        };

        var tests = TestsOf(Doc(Result(status: P.ResultStatus.Flaky, attempts: attempts)));

        var retried = Assert.Single(tests)!["retryAttempts"]!.AsArray();
        Assert.Equal(["stopped", null, null, "broke"], retried.Select(attempt => (string?)attempt!["message"]));
        Assert.Equal(
            [false, true, true, false],
            retried.Select(attempt => attempt!.AsObject().ContainsKey("trace") is false)
        );
    }

    [Fact]
    public void Writes_no_message_or_trace_for_a_passed_test_whose_attempt_carries_an_error()
    {
        var tests = TestsOf(Doc(Result(attempts: [Attempt(error: Error(message: "covered"))])));

        var test = Assert.Single(tests)!.AsObject();
        Assert.False(test.ContainsKey("message"));
        Assert.False(test.ContainsKey("trace"));
    }

    [Fact]
    public void Maps_every_earlier_attempt_status_for_retryAttempts_numbered_from_one()
    {
        var attempts = new[]
        {
            P.AttemptStatus.Failed,
            P.AttemptStatus.TimedOut,
            P.AttemptStatus.Interrupted,
            P.AttemptStatus.Skipped,
        }
            .Select((status, index) => Attempt(id: $"attempt-{index}", index: index, status: status))
            .Append(Attempt(id: "attempt-9", index: 4))
            .ToList();

        var tests = TestsOf(Doc(Result(status: P.ResultStatus.Flaky, attempts: attempts)));

        var test = Assert.Single(tests)!;
        Assert.Equal(
            [
                (1, "failed", "failed"),
                (2, "failed", "timed-out"),
                (3, "other", "interrupted"),
                (4, "skipped", "skipped"),
            ],
            test["retryAttempts"]!
                .AsArray()
                .Select(attempt =>
                    ((int)attempt!["attempt"]!, (string)attempt["status"]!, (string)attempt["extra"]![Key]!["status"]!)
                )
        );
        Assert.Equal(4, (int)test["retries"]!);
    }

    [Fact]
    public void Replaces_terminal_controls_in_text_from_the_report()
    {
        var tests = TestsOf(
            Doc(
                Result(
                    titlePath: ["auth", "signs \u001b[31min"],
                    status: P.ResultStatus.Failed,
                    attempts: [Attempt(status: P.AttemptStatus.Failed, error: Error(message: "red \u0007bell"))]
                )
            )
        );

        var test = Assert.Single(tests)!;
        Assert.Equal("tests/auth.e2e.ts > auth > signs in [web]", (string?)test["name"]);
        Assert.DoesNotContain("\u0007", (string)test["message"]!, StringComparison.Ordinal);
    }
}
