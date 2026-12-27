// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.RunEvents;

/// <summary>
/// Upstream's <c>describe('run events: run lifecycle hygiene')</c>. Not ported: the two <c>output</c> events tests ("a test’s console output
/// arrives as output events attributed to it, and never on the runner’s streams" and "a serial member’s unfinished line leaves with the member
/// that wrote it, not the one after"), since nothing in the port emits <c>output</c> (#4604), and "a junit-write failure is one stderr line and leaves
/// the outcome, the report, and run-finished alone", since the port has no <c>junit</c> reporter.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class RunEventsRunLifecycleHygieneTests
{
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
