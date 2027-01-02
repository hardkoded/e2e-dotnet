// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.Core;

namespace E2E.Tests.SinceLastRun;

/// <summary>
/// Upstream's <c>describe('--since-last-run')</c> (<c>tests/integration/since-last-run.test.ts</c>). Partial: the port's in-memory run has
/// neither <c>--since-last-run</c> nor <c>failOnSkippedFailure</c>, so the one ported <c>it</c> checks the decision both read,
/// upstream's <c>failedSkipIds</c>, in place of the exit code and of what the second run executes.
/// </summary>
public sealed class SinceLastRunTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Partial_Settles_a_serial_skip_after_a_failed_retry_launch_only_without_a_prior_member_failure(
        bool failed
    )
    {
        var project = RunProject.CreateProject();
        try
        {
            var scope = new InMemoryScope([], [], "flow") { Serial = true };
            var engine = new CoreFakeEngine
            {
                OnOpenAt = index =>
                    index == 1 ? throw new EngineException("ENGINE_FAILURE", "lost on retry") : Task.CompletedTask,
                OnNavigateAt = (_, index) =>
                {
                    if (index == 0)
                    {
                        throw new InvalidOperationException("first navigation failed");
                    }
                },
            };
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = engine.Engine,
                    Config = """{ "retries": 2 }""",
                    Tests = [new("optional", async session =>
                        {
                            if (failed)
                            {
                                await session.App.OpenAsync();
                            }

                            throw new SkipException("not applicable");
                        }) { Scopes = [scope] }, new("checkout", session => session.App.OpenAsync()) { Scopes = [scope] }],
                }
            );

            var group = outcome.Report.Run.SerialGroups[0];
            Assert.Equal(
                [E2E.Reports.AttemptStatus.Failed, E2E.Reports.AttemptStatus.Failed, E2E.Reports.AttemptStatus.Passed],
                group.Attempts.Select(attempt => attempt.Status)
            );
            Assert.True(group.Attempts[1].CutRetry);
            Assert.Equal(E2E.Reports.ErrorPhase.Launch, group.Attempts[1].Error?.Phase);
            Assert.Equal("lost on retry", group.Attempts[1].Error?.Message);
            Assert.Equal(
                [E2E.Reports.ResultStatus.Skipped, E2E.Reports.ResultStatus.Flaky],
                outcome.Report.Run.Results.Select(result => result.Status)
            );
            Assert.Equal(
                failed ? 1 : 0,
                SinceLastRunRecord.FailedSkipIds(outcome.Model!.Run.Results, outcome.Model.Run.SerialGroups).Count
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
