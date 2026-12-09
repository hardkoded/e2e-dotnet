// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.Core;

namespace E2E.Tests.RunnerLifecycle;

/// <summary>Upstream: packages/e2e/tests/integration/runner-lifecycle.test.ts, describe('runner lifecycle'). Partial: only the max-failures <c>it</c> is ported here, without its <c>onEvent</c> <c>run-stopped</c> check (the in-memory run has no events) and with a thrown <see cref="ConfigurationException"/> for the invalid count, where upstream reports a run error with exit code 2.</summary>
public sealed class RunnerLifecycleTests
{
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
}
