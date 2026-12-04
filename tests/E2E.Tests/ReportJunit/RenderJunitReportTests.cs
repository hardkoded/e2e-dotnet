// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.ReportCtrf.CtrfKit;
using static E2E.Tests.ReportJunit.JunitKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportJunit;

/// <summary>Upstream's <c>describe('renderJunitReport')</c> (<c>tests/unit/report-junit.test.ts</c>).</summary>
public sealed class RenderJunitReportTests
{
    private static readonly P.ReportError Interrupt = Error(
        P.ErrorCategory.Interrupted,
        "INTERRUPTED",
        "run interrupted in phase body"
    );

    private static void Contains(string expected, string xml) =>
        Assert.True(xml.Contains(expected, StringComparison.Ordinal), $"expected {expected}\nin:\n{xml}");

    private static void DoesNotContain(string unexpected, string xml) =>
        Assert.DoesNotContain(unexpected, xml, StringComparison.Ordinal);

    [Fact]
    public void Renders_an_empty_run_as_a_declaration_and_a_root_with_zero_counts_and_no_suites_ending_in_a_newline()
    {
        var xml = RenderXml(Doc());

        Assert.StartsWith(Declaration + "<testsuites ", xml, StringComparison.Ordinal);
        Assert.EndsWith("</testsuites>\n", xml, StringComparison.Ordinal);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["name"] = "e2e",
                ["tests"] = "0",
                ["failures"] = "0",
                ["errors"] = "0",
                ["skipped"] = "0",
                ["time"] = "0.000",
            },
            RootAttributes(xml)
        );
        DoesNotContain("<testsuite ", xml);
    }

    [Fact]
    public void Leaves_a_result_the_selection_did_not_choose_out_of_the_suites_and_the_counts()
    {
        var unselected = Result(
            id: "result-2",
            testId: "test-2",
            file: "tests/agent/tests.e2e.ts",
            selected: false,
            status: P.ResultStatus.Skipped,
            skip: new P.SkipInfo
            {
                Cause = P.SkipCause.Filtered,
                Reason = "file not selected by a positional argument",
            },
            attempts: []
        );

        var xml = RenderXml(Doc(Result(), unselected));

        DoesNotContain("tests/agent/tests.e2e.ts", xml);
        AssertRoot(xml, ("tests", "1"), ("skipped", "0"));
    }

    [Fact]
    public void Renders_a_test_a_filter_left_out_as_a_skipped_case_naming_the_filter_and_its_reason_so_a_run_the_filters_left_empty_is_not_an_empty_file()
    {
        var leftOut = Result(
            id: "result-2",
            testId: "test-2",
            titlePath: ["pays"],
            file: "tests/billing.e2e.ts",
            selected: false,
            status: P.ResultStatus.Skipped,
            skip: new P.SkipInfo
            {
                Cause = P.SkipCause.Filtered,
                Reason = "Jev: 4% likely affected",
                Filter = "jev",
            },
            attempts: []
        );

        var xml = RenderXml(Doc(leftOut));

        Contains(
            string.Join(
                "\n",
                "  <testsuite name=\"tests/billing.e2e.ts\" tests=\"1\" failures=\"0\" errors=\"0\" skipped=\"1\" time=\"0.000\">",
                "    <testcase name=\"pays [web]\" classname=\"tests/billing.e2e.ts\" time=\"0.000\">",
                "      <skipped message=\"left out by filter jev: Jev: 4% likely affected\"/>",
                "    </testcase>",
                "  </testsuite>"
            ),
            xml
        );
        AssertRoot(xml, ("tests", "1"), ("skipped", "1"));
    }

    [Fact]
    public void Renders_a_passed_result_as_a_bare_testcase_named_by_title_path_and_target()
    {
        var xml = RenderXml(Doc(Result()));

        Contains("<testcase name=\"auth &gt; signs in [web]\" classname=\"tests/auth.e2e.ts\" time=\"1.234\"/>", xml);
        Contains(
            "<testsuite name=\"tests/auth.e2e.ts\" tests=\"1\" failures=\"0\" errors=\"0\" skipped=\"0\" time=\"1.234\">",
            xml
        );
        AssertRoot(xml, ("tests", "1"), ("failures", "0"), ("errors", "0"), ("skipped", "0"));
    }

    [Fact]
    public void Appends_the_agent_to_the_case_name_when_it_is_not_default_so_a_persona_sweep_keeps_one_case_per_persona()
    {
        var xml = RenderXml(Doc(Result(agent: "buyer"), Result(id: "result-2", agent: "admin")));

        Contains("<testcase name=\"auth &gt; signs in [web] [buyer]\"", xml);
        Contains("<testcase name=\"auth &gt; signs in [web] [admin]\"", xml);
        AssertRoot(xml, ("tests", "2"));
    }

    [Fact]
    public void Uses_the_final_attempt_for_time_and_notes_flaky_passes_in_system_out()
    {
        var xml = RenderXml(
            Doc(
                Result(
                    status: P.ResultStatus.Flaky,
                    attempts:
                    [
                        Attempt(index: 0, status: P.AttemptStatus.Failed, durationMs: 5000, error: Error()),
                        Attempt(id: "attempt-2", index: 1, durationMs: 800),
                    ]
                )
            )
        );

        Contains("time=\"0.800\">", xml);
        Contains("<system-out>flaky: 1 failed attempt before passing</system-out>", xml);
        DoesNotContain("<failure", xml);
        AssertRoot(xml, ("tests", "1"), ("failures", "0"), ("errors", "0"));
    }

    [Fact]
    public void Times_a_failed_test_by_its_failed_attempt_when_the_run_interrupted_its_retry()
    {
        var xml = RenderXml(
            Doc(
                Result(
                    status: P.ResultStatus.Failed,
                    attempts:
                    [
                        Attempt(index: 0, status: P.AttemptStatus.Failed, durationMs: 5000, error: Error()),
                        Attempt(id: "attempt-2", index: 1, status: P.AttemptStatus.Interrupted, durationMs: 20),
                    ]
                )
            )
        );

        Contains("time=\"5.000\">", xml);
    }

    [Theory]
    [InlineData(P.AttemptStatus.Interrupted)]
    [InlineData(P.AttemptStatus.Failed)]
    public void Times_a_failed_serial_member_by_its_verdict_when_a_retry_was_cut(P.AttemptStatus status)
    {
        var failed = status == P.AttemptStatus.Failed;
        var group = Group(
            ["test-1"],
            [
                GroupAttempt(
                    "attempt-1",
                    0,
                    P.AttemptStatus.Failed,
                    1300,
                    [Member("member-1", 0, "test-1", P.AttemptStatus.Failed, 1250, Error())]
                ),
                GroupAttempt(
                    "attempt-2",
                    1,
                    status,
                    20,
                    [
                        Member(
                            "member-2",
                            0,
                            "test-1",
                            failed ? P.AttemptStatus.Failed : P.AttemptStatus.Skipped,
                            0,
                            failed ? Error(message: "retry launch failed") : null
                        ),
                    ],
                    cutRetry: true
                ),
            ]
        );

        var xml = RenderXml(
            DocWithGroups([group], Result(status: P.ResultStatus.Failed, serialGroupId: "group-1", attempts: []))
        );

        Contains("time=\"1.250\">", xml);
    }

    [Fact]
    public void Renders_a_test_category_error_as_failure_with_code_message_and_body()
    {
        var xml = RenderXml(
            Doc(
                Result(
                    status: P.ResultStatus.Failed,
                    attempts: [Attempt(status: P.AttemptStatus.Failed, error: Error())]
                )
            )
        );

        Contains(
            "<failure message=\"expected &quot;Sign in&quot; to be visible\" type=\"ASSERTION_FAILED\">"
                + "ASSERTION_FAILED: expected &quot;Sign in&quot; to be visible</failure>",
            xml
        );
        AssertRoot(xml, ("failures", "1"), ("errors", "0"));
    }

    [Fact]
    public void Names_the_session_the_failed_step_ran_on_when_it_is_not_the_tests_own()
    {
        var error = Error(code: "LOCATOR_NOT_FOUND", message: "locator matched no nodes");
        string Failure(string? actor) =>
            RenderXml(
                Doc(
                    Result(
                        status: P.ResultStatus.Failed,
                        attempts:
                        [
                            Attempt(
                                status: P.AttemptStatus.Failed,
                                error: error,
                                steps: [Step(status: P.StepStatus.Failed, error: error, actor: actor)]
                            ),
                        ]
                    )
                )
            );

        Contains(">LOCATOR_NOT_FOUND on launch-1: locator matched no nodes</failure>", Failure("launch-1"));
        Contains(">LOCATOR_NOT_FOUND: locator matched no nodes</failure>", Failure(null));
    }

    [Fact]
    public void Renders_infrastructure_and_configuration_errors_as_error()
    {
        var infrastructure = Error(P.ErrorCategory.Infrastructure, "DRIVER_CRASHED", "gone", P.ErrorPhase.Launch);
        var configuration = Error(P.ErrorCategory.Configuration, "MODEL_UNAVAILABLE", "no model");

        var xml = RenderXml(
            Doc(
                Result(
                    status: P.ResultStatus.Failed,
                    attempts: [Attempt(status: P.AttemptStatus.Failed, error: infrastructure)]
                ),
                Result(
                    id: "result-2",
                    testId: "test-2",
                    declarationIndex: 1,
                    titlePath: ["agent", "plans"],
                    status: P.ResultStatus.Failed,
                    attempts: [Attempt(status: P.AttemptStatus.Failed, error: configuration)]
                )
            )
        );

        Contains("<error message=\"gone\" type=\"DRIVER_CRASHED\">DRIVER_CRASHED (launch): gone</error>", xml);
        Contains("<error message=\"no model\" type=\"MODEL_UNAVAILABLE\">MODEL_UNAVAILABLE: no model</error>", xml);
        DoesNotContain("<failure", xml);
        AssertRoot(xml, ("tests", "2"), ("failures", "0"), ("errors", "2"));
    }

    [Fact]
    public void Falls_back_to_the_result_status_when_a_failed_result_carries_no_error()
    {
        var xml = RenderXml(
            Doc(
                Result(status: P.ResultStatus.TimedOut, attempts: [Attempt(status: P.AttemptStatus.TimedOut)]),
                Result(
                    id: "result-2",
                    testId: "test-2",
                    declarationIndex: 1,
                    status: P.ResultStatus.Interrupted,
                    attempts: [Attempt(status: P.AttemptStatus.Interrupted)]
                )
            )
        );

        Contains("<failure message=\"timed-out\" type=\"timed-out\">timed-out</failure>", xml);
        Contains("<skipped message=\"interrupted: the run was stopped\"/>", xml);
    }

    [Fact]
    public void Tells_the_failure_an_interrupted_retry_was_cut_short_after()
    {
        var xml = RenderXml(
            Doc(
                Result(
                    status: P.ResultStatus.Failed,
                    attempts:
                    [
                        Attempt(index: 0, status: P.AttemptStatus.Failed, error: Error()),
                        Attempt(id: "attempt-2", index: 1, status: P.AttemptStatus.Interrupted, error: Interrupt),
                    ]
                )
            )
        );

        Contains("<failure message=\"expected &quot;Sign in&quot; to be visible\" type=\"ASSERTION_FAILED\">", xml);
        AssertRoot(xml, ("failures", "1"), ("errors", "0"), ("skipped", "0"));
    }

    [Fact]
    public void Renders_an_interrupted_result_as_skipped_with_why_never_as_a_failure_or_an_error()
    {
        var xml = RenderXml(
            Doc(
                Result(
                    status: P.ResultStatus.Interrupted,
                    attempts: [Attempt(status: P.AttemptStatus.Interrupted, error: Interrupt)]
                )
            )
        );

        Contains("<skipped message=\"interrupted: run interrupted in phase body\"/>", xml);
        AssertRoot(xml, ("tests", "1"), ("failures", "0"), ("errors", "0"), ("skipped", "1"));
    }

    [Fact]
    public void Renders_skipped_results_with_their_reason_and_no_attempt_time()
    {
        var xml = RenderXml(
            Doc(
                Result(
                    status: P.ResultStatus.Skipped,
                    attempts: [],
                    skip: new P.SkipInfo { Cause = P.SkipCause.Filtered, Reason = "tag filter excluded it" }
                )
            )
        );

        Contains("time=\"0.000\">", xml);
        Contains("<skipped message=\"tag filter excluded it\"/>", xml);
        AssertRoot(xml, ("tests", "1"), ("skipped", "1"));
    }

    [Fact]
    public void Groups_results_into_one_suite_per_file_in_report_order()
    {
        var xml = RenderXml(
            Doc(
                Result(file: "tests/a.e2e.ts"),
                Result(id: "result-2", testId: "test-2", file: "tests/b.e2e.ts"),
                Result(id: "result-3", testId: "test-3", file: "tests/a.e2e.ts", targetId: "webkit")
            )
        );

        var suites = System
            .Text.RegularExpressions.Regex.Matches(xml, "<testsuite name=\"([^\"]*)\" tests=\"(\\d+)\"")
            .Select(match => (match.Groups[1].Value, match.Groups[2].Value))
            .ToList();
        Assert.Equal([("tests/a.e2e.ts", "2"), ("tests/b.e2e.ts", "1")], suites);
        Contains("[webkit]", xml);
    }

    [Fact]
    public void Escapes_markup_in_attributes_and_text_and_strips_control_characters()
    {
        var xml = RenderXml(
            Doc(
                Result(
                    titlePath: ["<b>bold</b> & \"quoted\""],
                    status: P.ResultStatus.Failed,
                    attempts:
                    [
                        Attempt(status: P.AttemptStatus.Failed, error: Error(message: "line one\nline <two>\a & done")),
                    ]
                )
            )
        );

        Contains("name=\"&lt;b&gt;bold&lt;/b&gt; &amp; &quot;quoted&quot; [web]\"", xml);
        Contains("message=\"line one&#10;line &lt;two&gt;� &amp; done\"", xml);
        Contains(">ASSERTION_FAILED: line one\nline &lt;two&gt;� &amp; done</failure>", xml);
        DoesNotContain("\a", xml);
    }

    [Fact]
    public void Keeps_a_carriage_return_in_the_failure_message_and_body_as_a_character_reference()
    {
        var serialized = ErrorSerializer.Serialize(new TestException("ERROR", "line one\r\nline two"));
        var error = Error(code: serialized.Code, message: serialized.Message);

        var xml = RenderXml(
            Doc(
                Result(status: P.ResultStatus.Failed, attempts: [Attempt(status: P.AttemptStatus.Failed, error: error)])
            )
        );

        AssertWellFormed(xml);
        Contains("message=\"line one&#13;&#10;line two\"", xml);
        Contains(">ERROR: line one&#13;\nline two</failure>", xml);
        DoesNotContain("�", xml);
        DoesNotContain("\r", xml);
    }

    [Fact]
    public void Replaces_XML_forbidden_noncharacters_and_lone_surrogates_in_text_and_attributes()
    {
        const string lonePair = "😀";

        var xml = RenderXml(
            Doc(run =>
                run with
                {
                    Results =
                    [
                        Result(
                            titlePath: [$"fffe￾ high\ud83d low\ude00 pair{lonePair}"],
                            status: P.ResultStatus.Failed,
                            attempts:
                            [
                                Attempt(
                                    status: P.AttemptStatus.Failed,
                                    error: Error(message: "ffff￿ end\udc00 start\udbff")
                                ),
                            ]
                        ),
                        Result(
                            id: "result-2",
                            testId: "test-2",
                            declarationIndex: 1,
                            status: P.ResultStatus.Skipped,
                            attempts: [],
                            skip: new P.SkipInfo { Cause = P.SkipCause.Filtered, Reason = "reason￾\ud800" }
                        ),
                    ],
                    Errors = [Error(P.ErrorCategory.Infrastructure, "APP_UNREACHABLE", "run￿\udfff")],
                }
            )
        );

        Assert.DoesNotContain('￾', xml);
        Assert.DoesNotContain('￿', xml);
        Contains($"name=\"fffe� high� low� pair{lonePair} [web]\"", xml);
        Contains("message=\"ffff� end� start�\"", xml);
        Contains(">ASSERTION_FAILED: ffff� end� start�</failure>", xml);
        Contains("<skipped message=\"reason��\"/>", xml);
        Contains("message=\"run��\" type=\"APP_UNREACHABLE\"", xml);
    }

    [Fact]
    public void Rejects_the_well_formedness_check_itself_on_a_forbidden_character()
    {
        Assert.Matches(
            "forbidden",
            Assert.Throws<InvalidOperationException>(() => AssertWellFormed(Declaration + "<a>￾</a>\n")).Message
        );
        Assert.Matches(
            "forbidden",
            Assert.Throws<InvalidOperationException>(() => AssertWellFormed(Declaration + "<a>\ud800</a>\n")).Message
        );
        Assert.Matches(
            "unbalanced",
            Assert.Throws<InvalidOperationException>(() => AssertWellFormed(Declaration + "<a><b></a>\n")).Message
        );
        Assert.Matches(
            "ampersand",
            Assert.Throws<InvalidOperationException>(() => AssertWellFormed(Declaration + "<a x=\"1 & 2\"/>\n")).Message
        );
    }

    [Fact]
    public void Adds_a_run_suite_with_one_error_case_per_run_level_error()
    {
        var xml = RenderXml(
            Doc(run =>
                run with
                {
                    Errors =
                    [
                        Error(
                            P.ErrorCategory.Infrastructure,
                            "APP_UNREACHABLE",
                            "http://127.0.0.1:3000 did not answer",
                            P.ErrorPhase.Launch
                        ),
                    ],
                }
            )
        );

        Contains("<testsuite name=\"run\" tests=\"1\" failures=\"0\" errors=\"1\" skipped=\"0\" time=\"0.000\">", xml);
        Contains("<testcase name=\"APP_UNREACHABLE (launch)\" classname=\"run\" time=\"0.000\">", xml);
        Contains(
            "<error message=\"http://127.0.0.1:3000 did not answer\" type=\"APP_UNREACHABLE\">"
                + "infrastructure error APP_UNREACHABLE (launch): http://127.0.0.1:3000 did not answer</error>",
            xml
        );
        AssertRoot(xml, ("tests", "1"), ("errors", "1"));
    }

    [Fact]
    public void Reads_a_serial_member_from_its_group_attempt()
    {
        var group = Group(
            ["test-1", "test-2"],
            [
                GroupAttempt(
                    "attempt-1",
                    0,
                    P.AttemptStatus.Failed,
                    3000,
                    [
                        Member("member-1", 0, "test-1", P.AttemptStatus.Passed, 1000),
                        Member("member-2", 1, "test-2", P.AttemptStatus.Failed, 2000, Error(message: "cart is empty")),
                    ]
                ),
            ]
        );

        var xml = RenderXml(
            DocWithGroups(
                [group],
                Result(
                    file: "tests/checkout.e2e.ts",
                    titlePath: ["checkout", "adds"],
                    serialGroupId: "group-1",
                    attempts: []
                ),
                Result(
                    id: "result-2",
                    testId: "test-2",
                    declarationIndex: 1,
                    file: "tests/checkout.e2e.ts",
                    titlePath: ["checkout", "pays"],
                    serialGroupId: "group-1",
                    status: P.ResultStatus.Failed,
                    attempts: []
                )
            )
        );

        Contains(
            "<testcase name=\"checkout &gt; adds [web]\" classname=\"tests/checkout.e2e.ts\" time=\"1.000\"/>",
            xml
        );
        Contains(
            "<testcase name=\"checkout &gt; pays [web]\" classname=\"tests/checkout.e2e.ts\" time=\"2.000\">",
            xml
        );
        Contains("<failure message=\"cart is empty\" type=\"ASSERTION_FAILED\">", xml);
    }

    [Theory]
    [InlineData(".e2e/results", ".e2e/results/checkout/001-failure.png")]
    [InlineData(".", "checkout/001-failure.png")]
    public void Links_the_failure_screenshot_in_system_out_below_artifactsDir(string artifactsDir, string expected)
    {
        var xml = RenderXml(FailedWithShot(), new P.JunitReportOptions { ArtifactsDir = artifactsDir });

        Contains($"<system-out>[[ATTACHMENT|{expected}]]</system-out>", xml);
    }

    public static TheoryData<string> NoSystemOutCases =>
        ["no artifactsDir is given", "the failure has no screenshot", "the screenshot has no path"];

    [Theory]
    [MemberData(nameof(NoSystemOutCases))]
    public void Writes_no_system_out_when(string name)
    {
        var (document, options) = name switch
        {
            "no artifactsDir is given" => (FailedWithShot(), new P.JunitReportOptions()),
            "the failure has no screenshot" => (
                FailedWithShot(failure: new P.FailureEvidence()),
                new P.JunitReportOptions { ArtifactsDir = "." }
            ),
            _ => (
                FailedWithShot(artifacts: [ShotArtifact("shot-1", null, "https://example.com/shot.png")]),
                new P.JunitReportOptions { ArtifactsDir = "." }
            ),
        };

        DoesNotContain("<system-out>", RenderXml(document, options));
    }

    [Fact]
    public void Escapes_XML_characters_in_the_attachment_path()
    {
        var xml = RenderXml(
            FailedWithShot(artifacts: [ShotArtifact("shot-1", "shots/foo&<bar>.png")]),
            new P.JunitReportOptions { ArtifactsDir = ".e2e" }
        );

        Contains("<system-out>[[ATTACHMENT|.e2e/shots/foo&amp;&lt;bar&gt;.png]]</system-out>", xml);
    }

    [Fact]
    public void Picks_the_failure_screenshot_by_id_not_the_first_artifact()
    {
        var artifacts = new[] { ShotArtifact("other", "shots/first.png"), ShotArtifact("shot-1", "shots/target.png") };

        var xml = RenderXml(FailedWithShot(artifacts: artifacts), new P.JunitReportOptions { ArtifactsDir = "." });

        Contains("<system-out>[[ATTACHMENT|shots/target.png]]</system-out>", xml);
    }

    [Fact]
    public void Takes_the_screenshot_of_the_told_attempt_when_the_last_retry_was_interrupted()
    {
        var interrupted = Attempt(
            id: "attempt-2",
            index: 1,
            status: P.AttemptStatus.Interrupted,
            error: Error(P.ErrorCategory.Interrupted, "INTERRUPTED", "cut")
        );

        var xml = RenderXml(
            FailedWithShot(extraAttempts: [interrupted]),
            new P.JunitReportOptions { ArtifactsDir = "." }
        );

        Contains("<system-out>[[ATTACHMENT|checkout/001-failure.png]]</system-out>", xml);
    }

    [Fact]
    public void Links_the_failure_screenshot_of_a_flaky_test_after_the_flaky_note()
    {
        var passed = Attempt(id: "attempt-2", index: 1, status: P.AttemptStatus.Passed);

        var xml = RenderXml(
            FailedWithShot(status: P.ResultStatus.Flaky, extraAttempts: [passed]),
            new P.JunitReportOptions { ArtifactsDir = ".e2e" }
        );

        Contains(
            "<system-out>flaky: 1 failed attempt before passing\n[[ATTACHMENT|.e2e/checkout/001-failure.png]]</system-out>",
            xml
        );
    }

    [Fact]
    public void Keeps_the_expected_note_between_the_flaky_note_and_the_screenshot()
    {
        var error = Error(code: "ASSERTION_FAILED", message: "cart is empty");
        var covered = Attempt(
            id: "attempt-2",
            index: 1,
            status: P.AttemptStatus.Passed,
            expectedFailure: new P.ExpectedFailureRecord { Reason = "bug 12", Error = error }
        );

        var xml = RenderXml(
            FailedWithShot(status: P.ResultStatus.Flaky, extraAttempts: [covered]),
            new P.JunitReportOptions { ArtifactsDir = ".e2e" }
        );

        Contains(
            "<system-out>flaky: 1 failed attempt before passing\nfailed as expected: bug 12\nASSERTION_FAILED: cart is empty\n[[ATTACHMENT|.e2e/checkout/001-failure.png]]</system-out>",
            xml
        );
    }

    [Fact]
    public void Links_the_failure_screenshot_of_an_errored_test_after_its_error()
    {
        var crashed = Error(P.ErrorCategory.Infrastructure, "DRIVER_CRASHED", "gone");

        var xml = RenderXml(FailedWithShot(error: crashed), new P.JunitReportOptions { ArtifactsDir = ".e2e" });

        Contains(
            "<error message=\"gone\" type=\"DRIVER_CRASHED\">DRIVER_CRASHED: gone</error>\n      <system-out>[[ATTACHMENT|.e2e/checkout/001-failure.png]]</system-out>",
            xml
        );
    }

    [Fact]
    public void Links_the_failure_screenshot_of_a_timed_out_test()
    {
        var xml = RenderXml(
            FailedWithShot(attemptStatus: P.AttemptStatus.TimedOut, status: P.ResultStatus.TimedOut),
            new P.JunitReportOptions { ArtifactsDir = ".e2e" }
        );

        Contains("<system-out>[[ATTACHMENT|.e2e/checkout/001-failure.png]]</system-out>", xml);
    }

    [Fact]
    public void Links_the_failure_screenshot_of_a_test_fail_pass_after_the_expected_note()
    {
        var error = Error(code: "ASSERTION_FAILED", message: "cart is empty");
        var document = Doc(
            Result(
                titlePath: ["checkout"],
                status: P.ResultStatus.Passed,
                attempts:
                [
                    Attempt(
                        status: P.AttemptStatus.Passed,
                        expectedFailure: new P.ExpectedFailureRecord { Reason = "bug 12", Error = error },
                        failure: new P.FailureEvidence { Screenshot = "shot-1" },
                        artifacts: [ShotArtifact("shot-1", "checkout/001-failure.png")]
                    ),
                ]
            )
        );

        Contains(
            "<system-out>failed as expected: bug 12\nASSERTION_FAILED: cart is empty\n[[ATTACHMENT|.e2e/checkout/001-failure.png]]</system-out>",
            RenderXml(document, new P.JunitReportOptions { ArtifactsDir = ".e2e" })
        );
        Contains(
            "<system-out>failed as expected: bug 12\nASSERTION_FAILED: cart is empty</system-out>",
            RenderXml(document)
        );
    }

    [Fact]
    public void Links_the_failure_screenshot_of_a_failed_serial_member()
    {
        var group = Group(
            ["test-1"],
            [
                GroupAttempt(
                    "attempt-1",
                    0,
                    P.AttemptStatus.Failed,
                    1000,
                    [
                        Member(
                            "member-1",
                            0,
                            "test-1",
                            P.AttemptStatus.Failed,
                            1000,
                            Error(message: "member failed"),
                            new P.FailureEvidence { Screenshot = "member-shot" }
                        ),
                    ],
                    artifacts: [ShotArtifact("member-shot", "checkout/member-failure.png")]
                ),
            ]
        );
        var document = DocWithGroups(
            [group],
            Result(
                titlePath: ["checkout", "member"],
                serialGroupId: "group-1",
                status: P.ResultStatus.Failed,
                attempts: []
            )
        );

        Contains(
            "<system-out>[[ATTACHMENT|.e2e/checkout/member-failure.png]]</system-out>",
            RenderXml(document, new P.JunitReportOptions { ArtifactsDir = ".e2e" })
        );
    }
}
