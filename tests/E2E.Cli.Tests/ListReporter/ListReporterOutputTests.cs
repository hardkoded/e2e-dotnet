// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Cli.Report;
using E2E.Cli.Tests.Helpers;
using E2E.Internal;
using E2E.Reports;
using static E2E.Cli.Tests.ReportList.ListReporterKit;
using AttemptStatus = E2E.Internal.AttemptStatus;

namespace E2E.Cli.Tests.ListReporter;

/// <summary>
/// Upstream: packages/e2e/tests/integration/list-reporter.test.ts, describe('list reporter output'). All three <c>it</c> are ported; the
/// first runs through <c>Runner.RunAsync</c>, which feeds the list reporter its events. The port has no <c>summary.md</c> writer (no markdown
/// reporter), so the markdown summary the <c>markdown</c> reporter would write is rendered from the run's report with
/// <see cref="MarkdownReport.RenderMarkdownReport"/>.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class ListReporterOutputTests
{
    // Upstream: list-reporter.test.ts, "tallies a --repeat-each run: the tests that passed every run, and the flaky runs of the one that did not
    // with the code each retry recovered from". The list output comes from the runner's events; the markdown summary is rendered from the report.
    [Fact]
    public async Task Tallies_a_repeat_each_run_the_tests_that_passed_every_run_and_the_flaky_runs_of_the_one_that_did_not_with_the_code_each_retry_recovered_from()
    {
        var project = Directory.CreateTempSubdirectory("e2e-list-repeats-");
        try
        {
            var countFile = Path.Combine(project.FullName, "count.txt");
            InMemoryTest[] tests =
            [
                new("always passes", _ => Task.CompletedTask),
                new("fails every other <b>attempt</b>", _ =>
                {
                    var count = File.Exists(countFile)
                        ? int.Parse(File.ReadAllText(countFile), CultureInfo.InvariantCulture)
                        : 0;
                    File.WriteAllText(
                        countFile,
                        (count + 1).ToString(CultureInfo.InvariantCulture),
                        System.Text.Encoding.UTF8
                    );
                    if (count % 2 != 0)
                    {
                        throw new TestException("ASSERTION_FAILED", "the attempt failed at count " + count);
                    }

                    return Task.CompletedTask;
                }),
            ];
            var output = new Capture();
            var reporter = PlainReporter(output);
            using var listening = E2E.RunEvents.Subscribe(
                new RunEventSubscriber("list", runEvent => reporter.Handle(runEvent.Fact)) { Viewer = true }
            );
            var outcome = await Runner.RunAsync(
                new RunOptions
                {
                    Cwd = project.FullName,
                    RawConfig = """
                    {
                      "targets": [{ "name": "fake", "app": { "url": "http://127.0.0.1:4599" } }],
                      "cache": { "mode": "off" },
                      "retries": 1
                    }
                    """,
                    Tests = new InMemoryTests("tests/repeat.e2e.ts", tests),
                    Env = new Dictionary<string, string?> { ["CI"] = "" },
                    RepeatEach = 3,
                    EngineDefinition = new FakeEngine().Engine,
                }
            );

            var written = string.Join('\n', output.Lines) + "\n";
            Assert.Matches("Repeats {2}1 of 2 tests passed all 3 runs\n", written);
            const string line = "1/3 passed · repeat 1 flaky (ASSERTION_FAILED) · repeat 2 flaky (ASSERTION_FAILED)";
            Assert.Matches(
                "× [| ]fake[| ] tests/repeat\\.e2e\\.ts > fails every other <b>attempt</b> {2}"
                    + System.Text.RegularExpressions.Regex.Escape(line)
                    + "\n",
                written
            );

            var summary = MarkdownReport.RenderMarkdownReport(outcome.Report);
            Assert.Contains("**Repeats:** 1 of 2 tests passed all 3 runs", summary, StringComparison.Ordinal);
            Assert.Contains(
                $"`tests/repeat.e2e.ts` fails every other &lt;b&gt;attempt&lt;/b&gt;: {line}",
                summary,
                StringComparison.Ordinal
            );
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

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
