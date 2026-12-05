// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Reports;
using static E2E.Cli.Tests.ReportList.ListReporterKit;
using AttemptStatus = E2E.Internal.AttemptStatus;

namespace E2E.Cli.Tests.ReportList;

/// <summary>Upstream: packages/e2e/tests/unit/report-list.test.ts, describe('serial groups'). All its <c>it</c> are ported.</summary>
public sealed class SerialGroupsTests
{
    private static readonly ReportError MemberError = new("ASSERTION_FAILED", "plan step failed");

    private static StepRecord ModelStep(string provider, string model, int calls, int inputTokens, int outputTokens) =>
        AgentStepRecord(
            "step",
            model: new StepModelInfo
            {
                Provider = provider,
                Model = model,
                Calls = calls,
                InputTokens = inputTokens,
                OutputTokens = outputTokens,
            }
        );

    [Fact]
    public void Reads_each_members_duration_usage_and_error_from_the_group_which_arrives_first()
    {
        var output = new Capture();
        var reporter = PlainReporter(output);
        reporter.Handle(Plan(("tests/case.e2e.ts", 2)));
        reporter.Handle(
            SerialGroup(
                "g1",
                [
                    new GroupAttempt(
                        [
                            SerialMember("m1", durationMs: 300, steps: [ModelStep("typesafe-ai", "jev", 1, 600, 400)]),
                            SerialMember("m2", AttemptStatus.Failed, 200, error: MemberError),
                        ],
                        MemberError
                    ),
                    new GroupAttempt(
                        [
                            SerialMember("m1", durationMs: 100),
                            SerialMember("m2", AttemptStatus.Failed, 50, error: MemberError),
                        ],
                        MemberError
                    ),
                ],
                ResultStatus.Failed
            )
        );
        Assert.Empty(output.Lines);
        reporter.Handle(
            Finished(Result(ResultStatus.Passed, id: "m1", title: ["wizard", "step 1"], serialGroupId: "g1"))
        );
        Assert.Equal(["   ✓ |chromium| tests/case.e2e.ts > wizard > step 1 400ms ai 1.0k tokens"], output.Lines);
        reporter.Handle(
            Finished(
                Result(
                    ResultStatus.Failed,
                    id: "m2",
                    title: ["wizard", "step 2"],
                    declarationIndex: 1,
                    serialGroupId: "g1"
                )
            )
        );
        Assert.Equal(
            [
                "   ✓ |chromium| tests/case.e2e.ts > wizard > step 1 400ms ai 1.0k tokens",
                "   × |chromium| tests/case.e2e.ts > wizard > step 2 250ms",
                "     → plan step failed",
                " ❯ |chromium| tests/case.e2e.ts (2 tests | 1 failed) 650ms ai 1.0k tokens",
            ],
            output.Lines
        );
        reporter.Handle(RunFinished(status: ReportRunStatus.Failed, exitCode: 1));
        Assert.Contains("ASSERTION_FAILED: plan step failed", output.Lines);
        // Usage is counted once, through the member lines, not again from the group.
        Assert.Contains(
            "1.0k tokens · 1 model calls · typesafe-ai/jev",
            output.Lines.Find(line => line.TrimStart().StartsWith("AI", StringComparison.Ordinal))
        );
    }

    [Fact]
    public void Tallies_the_models_serial_members_reported_on_the_AI_row_beside_an_ordinary_results()
    {
        var output = new Capture();
        var reporter = PlainReporter(output);
        reporter.Handle(RunStarted(model: "openai/gpt-5.6-luna-fast"));
        reporter.Handle(Plan(("tests/case.e2e.ts", 3)));
        reporter.Handle(
            SerialGroup(
                "g1",
                [
                    new GroupAttempt([
                        SerialMember("m1", steps: [ModelStep("typesafe-ai", "jev", 2, 500, 100)]),
                        SerialMember("m2", steps: [ModelStep("openai", "gpt-5.6-luna-fast", 1, 500, 100)]),
                    ]),
                ]
            )
        );
        reporter.Handle(
            Finished(Result(ResultStatus.Passed, id: "m1", title: ["wizard", "step 1"], serialGroupId: "g1"))
        );
        reporter.Handle(
            Finished(
                Result(
                    ResultStatus.Passed,
                    id: "m2",
                    title: ["wizard", "step 2"],
                    declarationIndex: 1,
                    serialGroupId: "g1"
                )
            )
        );
        reporter.Handle(
            Finished(
                Result(
                    ResultStatus.Passed,
                    id: "t3",
                    title: ["suite", "case"],
                    declarationIndex: 2,
                    attempts: [Attempt([ModelStep("typesafe-ai", "jev", 1, 500, 100)])]
                )
            )
        );
        reporter.Handle(RunFinished(reportPath: "r.json"));
        Assert.Equal(
            "         AI  1.8k tokens · 4 model calls · typesafe-ai/jev (3 calls) · openai/gpt-5.6-luna-fast (1 call)",
            output.Lines.Find(line => line.TrimStart().StartsWith("AI", StringComparison.Ordinal))
        );
    }

    [Fact]
    public void Falls_back_to_the_attempt_error_for_a_member_the_group_never_reached()
    {
        var output = new Capture();
        var reporter = PlainReporter(output);
        reporter.Handle(Plan(("tests/case.e2e.ts", 1)));
        var launchError = new ReportError("LAUNCH_FAILED", "no browser");
        reporter.Handle(
            SerialGroup(
                "g2",
                [new GroupAttempt([SerialMember("m1", AttemptStatus.Skipped, 0)], launchError)],
                ResultStatus.Failed
            )
        );
        reporter.Handle(
            Finished(Result(ResultStatus.Failed, id: "m1", title: ["wizard", "step 1"], serialGroupId: "g2"))
        );
        Assert.Contains("     → no browser", output.Lines);
    }

    [Fact]
    public void Names_the_group_recording_under_a_failed_member_since_members_carry_no_attempts()
    {
        var output = new Capture();
        var reporter = PlainReporter(output);
        reporter.Handle(RunStarted());
        reporter.Handle(Plan(("tests/case.e2e.ts", 2)));
        reporter.Handle(
            SerialGroup(
                "g3",
                [
                    new GroupAttempt(
                        [SerialMember("m1"), SerialMember("m2", AttemptStatus.Failed, error: MemberError)],
                        MemberError
                    ),
                ],
                ResultStatus.Failed,
                [
                    new ReportArtifact(
                        "group-attempt-0:artifact:0",
                        "video",
                        "chromium/wizard/attempt-0/video/video.webm"
                    ),
                ]
            )
        );
        reporter.Handle(
            Finished(Result(ResultStatus.Passed, id: "m1", title: ["wizard", "step 1"], serialGroupId: "g3"))
        );
        reporter.Handle(
            Finished(
                Result(
                    ResultStatus.Failed,
                    id: "m2",
                    title: ["wizard", "step 2"],
                    declarationIndex: 1,
                    serialGroupId: "g3"
                )
            )
        );
        reporter.Handle(RunFinished(status: ReportRunStatus.Failed, exitCode: 1));
        Assert.Contains(" ❯ video .e2e/artifacts/chromium/wizard/attempt-0/video/video.webm", output.Lines);
    }

    [Fact]
    public void Tolerates_a_group_that_arrives_after_its_members_printing_what_it_has()
    {
        var output = new Capture();
        var reporter = PlainReporter(output);
        reporter.Handle(Plan(("tests/case.e2e.ts", 1)));
        reporter.Handle(
            Finished(Result(ResultStatus.Passed, id: "m1", title: ["wizard", "step 1"], serialGroupId: "late"))
        );
        reporter.Handle(SerialGroup("late", [new GroupAttempt([SerialMember("m1")])]));
        reporter.Handle(RunFinished(reportPath: "r.json"));
        Assert.Equal(" ✓ |chromium| tests/case.e2e.ts (1 test)", output.Lines[1]);
        Assert.Contains("Tests  1 passed (1)", string.Join('\n', output.Lines));
    }

    private static StepProgressEvent LocatorStart(string testId, string api, string label, string agent = "default") =>
        new(
            testId,
            agent,
            0,
            "chromium",
            StepProgressWire.Public(
                new StepProgress
                {
                    Phase = StepProgressPhase.Start,
                    Kind = StepKind.Locator,
                    Api = api,
                    Label = label,
                }
            )
        );

    [Fact]
    public void Keeps_a_serial_members_steps_from_earlier_group_attempts_when_it_starts_again()
    {
        var output = new Capture { Raw = _ => { } };
        var reporter = PlainReporter(output, live: true);
        reporter.Handle(Plan(("tests/case.e2e.ts", 1)));
        void End(StepStatus status) =>
            reporter.Handle(
                Step(
                    "m1",
                    new StepProgress
                    {
                        Phase = StepProgressPhase.End,
                        Kind = StepKind.Agent,
                        Api = "agent.act",
                        Label = "fill the form",
                        Status = status,
                        DurationMs = 4_200,
                        ModelCalls = 3,
                    }
                )
            );
        reporter.Handle(TestStarted("m1", "step 1", "chromium", "tests/case.e2e.ts", serialId: "wizard"));
        End(StepStatus.Failed);
        reporter.Handle(TestStarted("m1", "step 1", "chromium", "tests/case.e2e.ts", serialId: "wizard"));
        End(StepStatus.Passed);
        reporter.Handle(
            SerialGroup(
                "g1",
                [
                    new GroupAttempt([SerialMember("m1", AttemptStatus.Failed, 200)], MemberError),
                    new GroupAttempt([SerialMember("m1", durationMs: 100)]),
                ]
            )
        );
        reporter.Handle(
            Finished(Result(ResultStatus.Flaky, id: "m1", title: ["wizard", "step 1"], serialGroupId: "g1"))
        );
        Assert.Equal(
            [
                " ✓ |chromium| tests/case.e2e.ts (1 test | 1 flaky) 300ms",
                "   ✓ wizard > step 1 (flaky) 300ms",
                "     × agent.act \"fill the form\" 4.20s · 3 model calls failed",
                "     ✓ agent.act \"fill the form\" 4.20s · 3 model calls",
            ],
            output.Lines
        );
    }

    [Fact]
    public void Shows_one_serial_member_at_a_time_in_the_live_window_and_follows_each_members_steps()
    {
        var output = new LiveCapture();
        var reporter = PlainReporter(output, live: true);
        reporter.Handle(RunStarted());
        reporter.Handle(Plan(("tests/case.e2e.ts", 2)));
        reporter.Handle(TestStarted("m1", "step 1", "chromium", "tests/case.e2e.ts", serialId: "wizard"));
        reporter.Handle(LocatorStart("m1", "app.open", "/wizard"));
        Assert.Contains("step 1", StripAnsi(output.Chunks[^1]), StringComparison.Ordinal);
        reporter.Handle(TestStarted("m2", "step 2", "chromium", "tests/case.e2e.ts", serialId: "wizard"));
        reporter.Handle(LocatorStart("m2", "locator.fill", "Plan"));
        var window = StripAnsi(output.Chunks[^1]);
        Assert.Contains("step 2", window, StringComparison.Ordinal);
        Assert.Contains("locator.fill \"Plan\"", window, StringComparison.Ordinal);
        Assert.DoesNotContain("step 1", window, StringComparison.Ordinal);
        Assert.DoesNotContain("app.open", window, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("repeat", "default", 1)]
    [InlineData("agent", "second", 0)]
    public void Keeps_a_serial_member_in_the_live_window_while_another_of_its_group_starts(
        string what,
        string agent,
        int repeat
    )
    {
        Assert.NotEmpty(what);
        var output = new LiveCapture();
        var reporter = PlainReporter(output, live: true);
        reporter.Handle(RunStarted());
        reporter.Handle(Plan(("tests/case.e2e.ts", 2)));
        reporter.Handle(TestStarted("m1", "step 1", "chromium", "tests/case.e2e.ts", serialId: "wizard"));
        reporter.Handle(
            new TestStartedEvent("m1", agent, repeat, "step 1 again", "tests/case.e2e.ts", "wizard", "chromium")
        );
        var window = StripAnsi(output.Chunks[^1]);
        Assert.Contains("step 1 again", window, StringComparison.Ordinal);
        Assert.Contains(
            "step 1",
            window.Replace("step 1 again", string.Empty, StringComparison.Ordinal),
            StringComparison.Ordinal
        );
    }
}
