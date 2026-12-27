// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.RunEvents;

/// <summary>
/// Upstream's <c>describe('run events: run lifecycle hygiene')</c>. Not ported: "a junit-write failure is one stderr line and leaves
/// the outcome, the report, and run-finished alone", since the port has no <c>junit</c> reporter. .NET-only shapes: the streams are
/// <see cref="Console.Out"/> and <see cref="Console.Error"/>, and a suite hook stands for upstream's top-level line of a test file.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class RunEventsRunLifecycleHygieneTests
{
    [Fact]
    public async Task A_tests_console_output_arrives_as_output_events_attributed_to_it_and_never_on_the_runners_streams()
    {
        var project = RunProject.CreateProject();
        var group = new InMemoryScope(
            [
                new SuiteHook
                {
                    Kind = "beforeAll",
                    Fn = _ =>
                    {
                        Console.Write("top level\n");
                        return Task.CompletedTask;
                    },
                },
            ],
            []
        );
        var original = Console.Out;
        await using var written = new StringWriter();
        Console.SetOut(written);
        try
        {
            using var capture = new NoticeCapture();

            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("talks", _ =>
                        {
                            Console.WriteLine("hello from the test");
                            Console.Error.WriteLine("careful");
                            Console.Out.Write("token sk_live_generic_4242 leaked");
                            Console.Out.Write(" twice sk_live_generic_4242\n");
                            Console.Out.Write("split sk_live_gen");
                            Console.Out.Write("eric_4242 across writes\n");
                            return Task.CompletedTask;
                        }) { Scopes = [group] }],
                    Config = """{ "secrets": { "stripe-key": "sk_live_generic_4242" } }""",
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                }
            );

            Assert.Equal(E2E.ReportRunStatus.Passed, outcome.Report.Run.Status);
            var events = capture.Events.Select(each => each.Fact).ToList();
            var output = events.OfType<OutputEvent>().ToList();
            var started = events.OfType<TestStartedEvent>().First();
            var inTest = output.Where(said => said.Pair?.TestId == started.TestId).ToList();
            string Joined(OutputStream stream) =>
                string.Concat(inTest.Where(said => said.Stream == stream).Select(said => said.Text));
            Assert.Equal(OutputStream.Stdout, inTest[0].Stream);
            Assert.Equal("hello from the test" + Environment.NewLine, inTest[0].Text);
            Assert.Equal("careful" + Environment.NewLine, Joined(OutputStream.Stderr));
            Assert.Equal(
                "hello from the test"
                    + Environment.NewLine
                    + "token <secret:stripe-key> leaked twice <secret:stripe-key>\nsplit <secret:stripe-key> across writes\n",
                Joined(OutputStream.Stdout)
            );
            Assert.DoesNotContain(output, said =>
                said.Text.Contains("sk_live", StringComparison.Ordinal)
                || said.Text.Contains("eric_4242", StringComparison.Ordinal)
            );
            Assert.All(inTest, said =>
            {
                Assert.Equal(started.Target, said.Target);
                Assert.Equal("default", said.Pair!.Agent);
            });
            Assert.Contains(output, said => said.Pair is null && said.Text == "top level\n");
            Assert.DoesNotContain("hello", written.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(original);
            project.Cleanup();
        }
    }

    [Fact]
    public async Task A_serial_members_unfinished_line_leaves_with_the_member_that_wrote_it_not_the_one_after()
    {
        var project = RunProject.CreateProject();
        var shared = new InMemoryScope([], [], "shared") { Serial = true };
        try
        {
            using var capture = new NoticeCapture();

            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("first", _ =>
                        {
                            Console.Write("progress");
                            return Task.CompletedTask;
                        }) { Scopes = [shared] }, new InMemoryTest("second", _ =>
                        {
                            Console.Write(" done\n");
                            return Task.CompletedTask;
                        }) { Scopes = [shared] }],
                    Config = """{ "secrets": { "stripe-key": "sk_live_generic_4242" } }""",
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                }
            );

            Assert.Equal(E2E.ReportRunStatus.Passed, outcome.Report.Run.Status);
            var events = capture.Events.Select(each => each.Fact).ToList();
            var started = events.OfType<TestStartedEvent>().ToDictionary(each => each.Title, each => each.TestId);
            List<string> OutputOf(string title) =>
                [
                    .. events
                        .OfType<OutputEvent>()
                        .Where(said => said.Pair?.TestId == started[title])
                        .Select(said => said.Text),
                ];
            Assert.Equal(["progress"], OutputOf("first"));
            Assert.Equal([" done\n"], OutputOf("second"));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task A_report_write_failure_fails_the_run_withholds_reportPath_and_precedes_run_finished()
    {
        var project = RunProject.CreateProject();
        try
        {
            Directory.CreateDirectory(Path.Combine(project.Dir, ".e2e", "report.json"));
            using var capture = new NoticeCapture();

            var outcome = await RunProject.RunExistingAsync(project, OpensTheApp());
            var events = capture.Events.Select(each => each.Fact).ToList();

            Assert.NotEqual(0, outcome.ExitCode);
            Assert.Equal(E2E.ReportRunStatus.Error, outcome.Report.Run.Status);
            Assert.Null(outcome.ReportPath);
            var reportError = events.FindIndex(fact => fact is RunErrorEvent);
            Assert.True(reportError > -1);
            Assert.True(reportError < events.FindIndex(fact => fact is RunFinishedEvent));
            var finished = Assert.IsType<RunFinishedEvent>(events[^1]);
            Assert.Equal(outcome.ExitCode, finished.ExitCode);
            Assert.Null(finished.ReportPath);
            Assert.Contains(outcome.Report.Run.Errors, error => error.Phase == ErrorPhase.Report);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task A_cancellation_before_any_test_starts_ends_the_run_as_interrupted_without_collecting()
    {
        var project = RunProject.CreateProject();
        try
        {
            using var capture = new NoticeCapture();

            var outcome = await RunProject.RunExistingAsync(
                project,
                OpensTheApp() with
                {
                    InterruptSignal = new CancellationToken(canceled: true),
                }
            );

            Assert.Equal(130, outcome.ExitCode);
            Assert.Equal(E2E.ReportRunStatus.Interrupted, outcome.Report.Run.Status);
            Assert.Empty(outcome.Report.Run.Results);
            Assert.Equal(
                [typeof(RunStartedEvent), typeof(RunInterruptedEvent), typeof(RunFinishedEvent)],
                capture.Events.Select(each => each.Fact.GetType())
            );
            Assert.Null(outcome.ReportPath);
        }
        finally
        {
            project.Cleanup();
        }
    }

    /// <summary>.NET-only message: outside a session <c>Credentials.User</c> reads the <c>E2E_USER_*</c> variables, so upstream's "only available while the e2e runner is" is the port's "is not configured".</summary>
    [Fact]
    public async Task Clears_the_credential_registry_when_the_run_resolves()
    {
        var project = RunProject.CreateProject();
        try
        {
            await RunProject.RunExistingAsync(
                project,
                OpensTheApp() with
                {
                    Config = """{ "credentials": { "member": { "username": "member", "password": "hunter2" } } }""",
                }
            );

            var error = Assert.Throws<TestException>(() => Credentials.User("member"));
            Assert.Equal("AUTH_CREDENTIAL_UNAVAILABLE", error.Code);
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static RunProjectOptions OpensTheApp() =>
        new()
        {
            Tests = [new InMemoryTest("opens the app", session => session.App.OpenAsync())],
            EngineDefinition = DocumentEngine.Create(CounterPage.World()),
        };
}
