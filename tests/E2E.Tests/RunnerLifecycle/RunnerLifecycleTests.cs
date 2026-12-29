// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.Core;

namespace E2E.Tests.RunnerLifecycle;

/// <summary>Upstream: packages/e2e/tests/integration/runner-lifecycle.test.ts, describe('runner lifecycle'). Partial: the max-failures and repeat-each <c>it</c>s are ported here, and the serial-retry one ("counts a serial member executed when its body ran in an earlier group attempt"). The max-failures one leaves out its <c>onEvent</c> <c>run-stopped</c> check (the in-memory run has no events); both throw a <see cref="ConfigurationException"/> for an invalid count, where upstream reports a run error with exit code 2. The repeat-each one leaves out <c>--last-failed</c>, which the in-memory run does not port.</summary>
public sealed class RunnerLifecycleTests
{
    [Fact]
    public async Task Partial_Runs_every_selected_test_n_times_under_repeat_each_each_run_its_own_result()
    {
        var project = RunProject.CreateProject();
        try
        {
            var marker = Path.Combine(project.Dir, "ran-once");
            var tests = new InMemoryTest[]
            {
                new("steady", _ => Task.CompletedTask),
                new("breaks the second time", async session =>
                {
                    await session.App.OpenAsync();
                    if (File.Exists(marker))
                    {
                        throw new InvalidOperationException("second run breaks");
                    }

                    File.WriteAllText(marker, "");
                }),
            };
            var options = new RunProjectOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                Config = """{ "retries": 0 }""",
                RepeatEach = 3,
                Tests = tests,
            };
            var outcome = await RunProject.RunExistingAsync(project, options);
            Assert.Equal(1, outcome.ExitCode);
            var results = outcome
                .Report.Run.Results.OrderBy(result => result.DeclarationIndex)
                .ThenBy(result => result.Repeat)
                .ToList();
            Assert.Equal(
                [
                    ("steady", 0, E2E.Reports.ResultStatus.Passed),
                    ("steady", 1, E2E.Reports.ResultStatus.Passed),
                    ("steady", 2, E2E.Reports.ResultStatus.Passed),
                    ("breaks the second time", 0, E2E.Reports.ResultStatus.Passed),
                    ("breaks the second time", 1, E2E.Reports.ResultStatus.Failed),
                    ("breaks the second time", 2, E2E.Reports.ResultStatus.Failed),
                ],
                results.Select(result => (result.TitlePath[^1], result.Repeat, result.Status)).ToList()
            );
            Assert.Equal(6, results.Select(result => result.Id).Distinct().Count());
            Assert.Equal(AttemptReport.ResultId(RunProject.SuiteFile, "steady", "web"), results[0].Id);
            Assert.Equal(AttemptReport.ResultId(RunProject.SuiteFile, "steady", "web", repeat: 1), results[1].Id);
            var paths = results[4]
                .Attempts[0]
                .Artifacts.Where(artifact => artifact.Path is not null)
                .Select(artifact => artifact.Path!)
                .ToList();
            Assert.NotEmpty(paths);
            Assert.All(paths, path => Assert.EndsWith(results[4].Id[..16], path.Split('/')[0]));

            var invalid = await Assert.ThrowsAsync<ConfigurationException>(() =>
                RunProject.RunExistingAsync(project, options with { RepeatEach = 0 })
            );
            Assert.Equal("INVALID_CONFIG", invalid.Code);
            Assert.Equal("repeatEach must be a positive safe integer, got 0", invalid.Message);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Partial_Stops_at_max_failures_the_rest_is_skipped_with_the_reason_and_the_exit_code_is_the_failures_own()
    {
        Task Fails(E2ESession _, string message) => throw new InvalidOperationException(message);
        var tests = new InMemoryTest[]
        {
            new("first fails", session => Fails(session, "one")),
            new("second fails", session => Fails(session, "two")),
            new("never runs", _ => Task.CompletedTask),
            new("never runs either", session => Fails(session, "three")),
        };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = """{ "retries": 0 }""",
                    MaxFailures = 2,
                    Tests = tests,
                }
            );
            Assert.Equal(1, outcome.ExitCode);
            Assert.Equal(ReportRunStatus.Failed, outcome.Report.Run.Status);
            Assert.Equal(
                [
                    ("first fails", E2E.Reports.ResultStatus.Failed, (SkipCause?)null),
                    ("second fails", E2E.Reports.ResultStatus.Failed, null),
                    ("never runs", E2E.Reports.ResultStatus.Skipped, SkipCause.FailureLimit),
                    ("never runs either", E2E.Reports.ResultStatus.Skipped, SkipCause.FailureLimit),
                ],
                outcome
                    .Report.Run.Results.Select(result => (result.TitlePath[^1], result.Status, result.Skip?.Cause))
                    .ToList()
            );
            Assert.Equal(
                "run stopped after 2 failures (--max-failures 2)",
                RunProject.ResultByTitle(outcome, "never runs").Skip?.Reason
            );

            // The SDK path is bounded like the flag: a count below one is a configuration error, not a run that stops at once.
            var invalid = await Assert.ThrowsAsync<ConfigurationException>(() =>
                RunProject.RunExistingAsync(
                    project,
                    new RunProjectOptions
                    {
                        EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                        MaxFailures = 0,
                        Tests = tests,
                    }
                )
            );
            Assert.Equal("INVALID_CONFIG", invalid.Code);
            Assert.Equal("maxFailures must be a positive safe integer, got 0", invalid.Message);
        }
        finally
        {
            project.Cleanup();
        }
    }

    // Upstream: runner-lifecycle.test.ts, describe('runner lifecycle'), "counts a serial member executed when its body ran in an earlier group
    // attempt": a serial group with one retry, whose first member breaks on the retry and whose second breaks first, so the retry's second member
    // skips and names the test that failed before it.
    [Fact]
    public async Task Counts_a_serial_member_executed_when_its_body_ran_in_an_earlier_group_attempt()
    {
        var project = RunProject.CreateProject();
        try
        {
            var scope = new InMemoryScope([], [], "wizard") { Serial = true };
            var step1Runs = 0;
            InMemoryTest[] tests = [new("step 1 breaks on the retry", _ =>
                {
                    step1Runs++;
                    return step1Runs == 2
                        ? throw new TestException("ASSERTION_FAILED", "step 1 broke")
                        : Task.CompletedTask;
                }) { Scopes = [scope] }, new("step 2 breaks first", _ => step1Runs == 1 ? throw new TestException("ASSERTION_FAILED", "step 2 broke") : Task.CompletedTask) { Scopes = [scope] }];
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = """{ "cache": { "mode": "off" }, "retries": 1 }""",
                    Tests = tests,
                }
            );

            var group = Assert.Single(outcome.Report.Run.SerialGroups);
            Assert.Equal(2, group.Attempts.Count);
            Assert.Equal(
                [AttemptStatus.Passed, AttemptStatus.Failed],
                group.Attempts[0].Members.Select(member => member.Status)
            );
            Assert.Equal(
                [AttemptStatus.Failed, AttemptStatus.Skipped],
                group.Attempts[1].Members.Select(member => member.Status)
            );
            var step2 = RunProject.ResultByTitle(outcome, "step 2 breaks first");
            Assert.Equal(E2E.Reports.ResultStatus.Skipped, step2.Status);
            Assert.Equal(SkipCause.SerialPredecessorFailed, step2.Skip!.Cause);
            Assert.Equal("\"step 1 breaks on the retry\" failed in this group attempt", step2.Skip!.Reason);
            Assert.Equal(2, outcome.Report.Run.Summary.Selected);
            Assert.Equal(2, outcome.Report.Run.Summary.Executed);
            Assert.Equal(1, outcome.Report.Run.Summary.Failed);
            Assert.Equal(1, outcome.Report.Run.Summary.Skipped);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
