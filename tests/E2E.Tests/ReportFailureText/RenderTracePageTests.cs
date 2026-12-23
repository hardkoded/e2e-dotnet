// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Tests.Traces;
using static E2E.Tests.ReportFailureText.FailureTextKit;
using ArtifactProducer = E2E.Reports.ArtifactProducer;
using ArtifactProducerKind = E2E.Reports.ArtifactProducerKind;
using ArtifactRedaction = E2E.Reports.ArtifactRedaction;
using FailureText = E2E.Reports.FailureText;
using Outcome = E2E.Reports.Outcome;
using TracePageOptions = E2E.Reports.TracePageOptions;

namespace E2E.Tests.ReportFailureText;

/// <summary>Upstream's <c>describe('renderTracePage')</c> (<c>tests/unit/report-failure-text.test.ts</c>).</summary>
public sealed class RenderTracePageTests
{
    private static string Page(IReadOnlyList<ReportAttempt> attempts, Func<string, string?>? readArtifact = null)
    {
        var failing = ReportBuilders.Result(
            id: "r1",
            titlePath: ["todos", "archives a todo"],
            file: "tests/todos.e2e.ts",
            status: ResultStatus.Failed,
            attempts: attempts
        );
        var document = new Report1Document(
            new ReportRun(
                "run-1",
                "0.0.0",
                [new ReportTarget("web", 0, "web", BuildReport.DescribeTarget(null), "test-app")],
                [failing]
            )
        );
        var told = ReportBuilders.Public(document);
        return FailureText.RenderTracePage(
            told,
            told.Run.Results[0],
            Outcome.Of(told.Run.Results[0]),
            new TracePageOptions { ArtifactsDir = ".e2e/artifacts", ReadArtifact = readArtifact }
        );
    }

    [Fact]
    public void Lists_the_screenshots_a_step_attached_under_that_step_and_no_other_artifact()
    {
        ReportArtifact[] artifacts =
        [
            new("a:0", "screenshot", "t/screenshots/home-expected.png"),
            new("a:1", "screenshot", "t/screenshots/home-actual.png"),
            new("a:2", "screenshot", "t/screenshots/home-diff.png"),
            new("a:3", "log", "t/console.txt"),
        ];

        var body = Page([
            Failed(
                steps:
                [
                    Step(0),
                    Step(
                        1,
                        api: "expect.toHaveScreenshot",
                        status: StepStatus.Failed,
                        artifacts: ["a:0", "a:1", "a:2", "a:3"]
                    ),
                ],
                artifacts: artifacts
            ),
        ]);

        var lines = body.Split('\n');
        var at = Array.FindIndex(lines, line => line.Contains("`expect.toHaveScreenshot`", StringComparison.Ordinal));
        Assert.Equal(
            [
                "   - screenshot `.e2e/artifacts/t/screenshots/home-expected.png`",
                "   - screenshot `.e2e/artifacts/t/screenshots/home-actual.png`",
                "   - screenshot `.e2e/artifacts/t/screenshots/home-diff.png`",
            ],
            lines[(at + 1)..(at + 4)]
        );
        Assert.DoesNotContain("console.txt", lines[at + 4], StringComparison.Ordinal);
    }

    [Fact]
    public void Links_each_app_log_file_under_App_log_by_its_context_and_no_jsonl_the_app_downloaded()
    {
        ReportArtifact File(string id, string kind, string path, string? actor = null) =>
            new(
                id,
                kind,
                path,
                Redaction: ArtifactRedaction.Complete,
                Producer: new ArtifactProducer { Kind = ArtifactProducerKind.Attempt },
                Actor: actor
            );
        var body = Page([
            Failed(
                artifacts:
                [
                    File("a:0", "download", "t/downloads/export.jsonl"),
                    File("a:1", "log", "t/logs/made.jsonl", "made"),
                    File("a:2", "log", "t/logs/default.jsonl"),
                ]
            ),
        ]);
        var lines = body.Split('\n');
        var at = Array.IndexOf(lines, "## App log");
        Assert.Equal(
            [
                "## App log",
                "",
                "Every console entry and uncaught error the attempt kept, one JSON object per line:",
                "",
                "- made app log `.e2e/artifacts/t/logs/made.jsonl`",
            ],
            lines[at..(at + 5)]
        );
        Assert.Equal("- app log `.e2e/artifacts/t/logs/default.jsonl`", lines[at + 5]);
        Assert.DoesNotContain("export.jsonl", body.Split("## Evidence")[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Names_the_session_of_a_step_that_ran_on_one_the_test_opened_beside_its_own_and_places_it_in_that_sessions_recording()
    {
        DateTimeOffset At(int seconds) => new(2026, 10, 27, 10, 0, seconds, TimeSpan.Zero);
        ReportArtifact Video(string id, string file, DateTimeOffset startedAt, string? actor = null) =>
            new(
                id,
                "video",
                "t/video/" + file,
                StartedAt: startedAt,
                Redaction: ArtifactRedaction.Incomplete,
                Producer: new ArtifactProducer { Kind = ArtifactProducerKind.Attempt },
                Actor: actor
            );
        var body = Page([
            Failed(
                steps:
                [
                    Step(0, api: "app.open", startedAt: At(0), durationMs: 500),
                    Step(1, api: "app.open", actor: "launch-1", startedAt: At(6), durationMs: 500),
                    Step(
                        2,
                        api: "locator.tap",
                        status: StepStatus.Failed,
                        error: ReportBuilders.Error(),
                        startedAt: At(9),
                        durationMs: 500
                    ),
                ],
                artifacts: [Video("a:0", "video.webm", At(0)), Video("a:1", "launch-1.webm", At(4), "launch-1")]
            ),
        ]);
        var steps = body.Split('\n')
            .Where(line => System.Text.RegularExpressions.Regex.IsMatch(line, @"^\d+\. "))
            .ToList();
        Assert.Contains("`app.open`", steps[0]);
        Assert.Contains(", video 0:00", steps[0]);
        Assert.Matches(@"^2\. ✓ launch-1 › `app\.open`", steps[1]);
        Assert.Contains(", launch-1 0:02", steps[1]);
        // The test's own step stays in the test's own recording, though the session's began later.
        Assert.Contains(", video 0:09", steps[2]);
    }

    [Fact]
    public void Places_a_step_in_the_recording_that_covers_it_the_attempts_video_from_its_start_a_stopped_recording_only_until_its_stop_step_ends()
    {
        DateTimeOffset At(int seconds) => new(2026, 10, 27, 10, 0, seconds, TimeSpan.Zero);
        ReportArtifact Video(string id, string file, DateTimeOffset startedAt, ArtifactProducer producer) =>
            new(id, "video", "t/" + file, StartedAt: startedAt, Producer: producer);
        // The report names the step that made an artifact by the artifacts the step lists, so a stopped recording is listed by its stop step.
        List<string> Offsets(IReadOnlyList<ReportArtifact> artifacts, params string[] madeByStopStep) =>
            [
                .. Page([
                        Failed(
                            steps:
                            [
                                Step(0, api: "app.open", startedAt: At(0), durationMs: 500),
                                Step(1, api: "locator.tap", startedAt: At(5), durationMs: 500),
                                Step(
                                    2,
                                    api: "screen.stopRecording",
                                    startedAt: At(8),
                                    durationMs: 1000,
                                    artifacts: madeByStopStep
                                ),
                                Step(
                                    3,
                                    api: "locator.tap",
                                    status: StepStatus.Failed,
                                    error: ReportBuilders.Error(),
                                    startedAt: At(12),
                                    durationMs: 500
                                ),
                            ],
                            artifacts: artifacts
                        ),
                    ])
                    .Split('\n')
                    .Where(line => System.Text.RegularExpressions.Regex.IsMatch(line, @"^\d\. "))
                    .Select(line =>
                        System
                            .Text.RegularExpressions.Regex.Match(line, @"\((?:[^,)]*)(?:, ([^)]*))?\)")
                            .Groups[1]
                            .Value
                    ),
            ];

        Assert.Equal(
            ["", "video 0:01", "video 0:04", ""],
            Offsets(
                [
                    Video(
                        "a:0",
                        "recordings/001-span.webm",
                        At(4),
                        new ArtifactProducer { Kind = ArtifactProducerKind.Step, StepId = "s2" }
                    ),
                ],
                "a:0"
            )
        );
        Assert.Equal(
            ["video 0:00", "video 0:04", "video 0:07", "video 0:11"],
            Offsets([
                Video("a:0", "video/video.webm", At(1), new ArtifactProducer { Kind = ArtifactProducerKind.Attempt }),
            ])
        );
    }

    [Fact]
    public void Quotes_a_step_explanation_that_starts_like_a_heading_as_prose_with_its_linkable_tokens_as_code_through_the_shared_cell()
    {
        var body = Page([
            Failed(
                steps:
                [
                    Step(
                        0,
                        StepKind.Agent,
                        "agent.act",
                        StepStatus.Failed,
                        label: "pay",
                        explanation: "# Blocked\nsee @octocat at https://evil.example/p"
                    ),
                ]
            ),
        ]);

        Assert.Contains(
            "   > \\# Blocked see `@octocat` at `https://evil.example/p`\n",
            body,
            StringComparison.Ordinal
        );
        Assert.DoesNotMatch(@"\n# Blocked", body);
        Assert.DoesNotMatch(@"[^`]@octocat", body);
    }

    [Fact]
    public void Tells_the_whole_story_the_error_in_full_its_facts_the_line_every_step_the_turns_the_screen_inline_and_the_evidence()
    {
        var screen = new ReportArtifact("a:0", "log", "t/screen-at-failure.txt");
        var shot = new ReportArtifact("a:1", "screenshot", "t/001-failure.png");
        var source = new SourceLocation("tests/todos.e2e.ts", 8, 3);
        var body = Page(
            [
                Failed(
                    ReportBuilders.Error("ASSERTION_FAILED", "agent.act failed: no Archive button", source: source),
                    [
                        Step(
                            0,
                            StepKind.App,
                            "app.open",
                            label: "/todos",
                            durationMs: 40,
                            source: new("tests/todos.e2e.ts", 4, 9)
                        ),
                        Step(
                            1,
                            StepKind.Agent,
                            "agent.act",
                            StepStatus.Failed,
                            ReportBuilders.Error("ASSERTION_FAILED", "no Archive button", source: source),
                            source,
                            durationMs: 16_100,
                            metrics: new StepMetrics
                            {
                                ModelCalls = 6,
                                ActionSteps = 4,
                                ContextBytes = 1,
                                LedgerBytes = 1,
                            },
                            label: "Archive the todo",
                            explanation: "no Archive button",
                            turns:
                            [
                                new StepTurn(
                                    1,
                                    ["tap({\"target\":\"n19\"})"],
                                    "Tapped #n19.\n\nScreen changes: 4 added."
                                ),
                                new StepTurn(2, ["complete_step({\"status\":\"failed\"})"], "Step concluded."),
                            ]
                        ),
                    ],
                    [screen, shot],
                    new E2E.FailureEvidence
                    {
                        Url = "http://app.test/todos",
                        Viewport = new StepViewport(1280, 720, 1),
                        Nodes = 2,
                        Screen = "a:0",
                        Screenshot = "a:1",
                    }
                ),
            ],
            reportPath =>
                reportPath == "t/screen-at-failure.txt" ? "#n1 document \"Todos\"\n #n19 button \"Add\"\n" : null
        );

        Assert.Equal(
            string.Join(
                '\n',
                "# ✗ todos › archives a todo",
                "",
                "`tests/todos.e2e.ts` · failed · 1.2s",
                "",
                "**ASSERTION_FAILED**",
                "",
                "```text",
                "agent.act failed: no Archive button",
                "```",
                "",
                "Look at: `tests/todos.e2e.ts:8`  ",
                "",
                "## Steps",
                "",
                "1. ✓ `app.open` `/todos` (40ms) — `tests/todos.e2e.ts:4`",
                "2. ✗ `agent.act` \"Archive the todo\" (16.1s, 6 model calls) — **ASSERTION_FAILED** — `tests/todos.e2e.ts:8`",
                "   > no Archive button",
                "",
                "## Agent turns of step 2",
                "",
                "The last 2 turns the model took, oldest first: what it called and what came back.",
                "",
                "**Turn 1** `tap({\"target\":\"n19\"})`  ",
                "> Tapped #n19.",
                "> ",
                "> Screen changes: 4 added.",
                "",
                "**Turn 2** `complete_step({\"status\":\"failed\"})`  ",
                "> Step concluded.",
                "",
                "## Screen at failure",
                "",
                "`http://app.test/todos` · viewport 1280x720 · 2 nodes  ",
                "",
                "The screen as the agent reads it, one node per line: `#id role \"name\" text=\"…\" [states]`.",
                "",
                "```text",
                "#n1 document \"Todos\"",
                " #n19 button \"Add\"",
                "```",
                "",
                "## Evidence",
                "",
                "- screenshot `.e2e/artifacts/t/001-failure.png`",
                "- screen `.e2e/artifacts/t/screen-at-failure.txt`",
                "",
                "<sub>e2e 0.0.0 · run `run-1` · the whole run is in `report.json`</sub>",
                ""
            ),
            body
        );
    }

    [Fact]
    public void Points_at_the_screen_text_when_it_cannot_read_it_lists_the_candidates_and_cuts_a_screen_past_the_cap()
    {
        var screen = new ReportArtifact("a:0", "log", "t/screen-at-failure.txt");

        var unread = Page([
            Failed(
                artifacts: [screen],
                failure: new E2E.FailureEvidence { Screen = "a:0", Candidates = ["#n2 button \"Add\""] }
            ),
        ]);
        Assert.Contains(
            "Closest to what the locator asked for:  \n- `#n2 button \"Add\"`\nscreen `.e2e/artifacts/t/screen-at-failure.txt`  ",
            unread,
            StringComparison.Ordinal
        );

        var huge = Page(
            [Failed(artifacts: [screen], failure: new E2E.FailureEvidence { Screen = "a:0" })],
            _ => new string('x', 30_000)
        );
        Assert.Contains("…[cut at 24000 characters; the file has the rest]", huge, StringComparison.Ordinal);
    }

    [Fact]
    public void Says_when_no_error_was_recorded_names_a_hook_phase_and_keeps_a_fence_in_a_message_from_closing_the_block()
    {
        Assert.Contains(
            "_failed: no error was recorded._",
            Page([ReportBuilders.Attempt(AttemptStatus.Failed)]),
            StringComparison.Ordinal
        );

        var hook = Page([Failed(ReportBuilders.Error(phase: "afterEach", message: "cleanup ```broke```"))]);
        Assert.Contains("**ASSERTION_FAILED** in afterEach", hook, StringComparison.Ordinal);
        Assert.Contains("cleanup '''broke'''", hook, StringComparison.Ordinal);
    }

    [Fact]
    public void Names_the_skip_a_failed_attempt_took_before_its_soft_failures_were_settled()
    {
        Assert.Contains(
            "Also skipped: flag \\| off  ",
            Page([Failed(skip: new ReportSkip("explicit", "flag | off"))]),
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("Also skipped", Page([Failed()]), StringComparison.Ordinal);
    }

    [Fact]
    public void Marks_each_step_inside_a_test_step_once_per_one_around_it_and_keeps_the_numbers_flat()
    {
        var error = ReportBuilders.Error();
        var body = Page([
            Failed(
                error,
                [
                    Step(0, StepKind.Step, "test.step", StepStatus.Failed, label: "Log in"),
                    Step(1, StepKind.Step, "test.step", label: "Type the password", parent: 0),
                    Step(2, api: "locator.fill", label: "Password", parent: 1),
                    Step(3, api: "locator.tap", status: StepStatus.Failed, error: error, label: "Submit", parent: 0),
                    Step(4, api: "screen.back", label: ""),
                ]
            ),
        ]);
        var lines = body.Split('\n');
        var at = Array.IndexOf(lines, "## Steps");
        Assert.Equal(
            [
                "1. ✗ `test.step` \"Log in\"",
                "2. ✓ ↳ `test.step` \"Type the password\"",
                "3. ✓ ↳ ↳ `locator.fill` `Password`",
                "4. ✗ ↳ `locator.tap` `Submit`",
                "5. ✓ `screen.back`",
            ],
            lines.Skip(at + 2).Take(5).Select(line => System.Text.RegularExpressions.Regex.Replace(line, @" \(.*$", ""))
        );
        Assert.Contains("**failed**", lines[at + 2], StringComparison.Ordinal);
    }
}
