// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.TraceCacheReplay;

// Upstream's trace-cache-replay.test.ts, describe 'trace cache: --repeat-each records on the first repeat and replays on the second'.
public sealed class TraceCacheRepeatEachRecordsOnTheFirstRepeatAndReplaysOnTheSecondTests
{
    [Fact]
    public async Task Serves_the_second_repeat_from_the_entry_the_first_one_confirmed()
    {
        var project = RunProject.CreateProject();
        try
        {
            var calls = 0;
            var model = new ScriptedModel(request =>
            {
                var text = string.Join('\n', request.Messages.Select(message => message.Content));
                if (text.Contains("Decide whether the instruction is true", StringComparison.Ordinal))
                {
                    return text.Contains("Prorated", StringComparison.Ordinal)
                        ? ModelResponses.Done("passed", "The invoice is prorated.")
                        : ModelResponses.Done("failed", "No prorated amount.", "ASSERTION_FAILED");
                }

                calls++;
                if (!text.Contains("Tapped", StringComparison.Ordinal))
                {
                    return ModelResponses.Tap("button", "Upgrade to Pro");
                }

                return request.System.Contains("Return verify", StringComparison.Ordinal)
                    ? ModelResponses.Call(
                        VerdictTool.Name,
                        new
                        {
                            status = "passed",
                            summary = "Upgraded to Pro.",
                            verify = new object[]
                            {
                                new
                                {
                                    role = "status",
                                    name = "Pro",
                                    check = "visible",
                                },
                            },
                        }
                    )
                    : ModelResponses.Done("passed", "Upgraded to Pro.");
            });
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = DocumentEngine.Create(BillingWorld.Create()),
                    Config = """{ "cache": { "mode": "read-write", "dir": "cache" } }""",
                    Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Model = model } },
                    RepeatEach = 2,
                    Tests = [new InMemoryTest("billing > upgrades", session => ConfigTests.UpgradeAsync(session))],
                }
            );
            Assert.Equal(0, outcome.ExitCode);
            Assert.Equal(2, calls);
            var results = outcome.Report.Run.Results.OrderBy(result => result.Repeat).ToList();
            Assert.Equal([0, 1], results.Select(result => result.Repeat));
            Assert.All(results, result => Assert.Equal(E2E.Reports.ResultStatus.Passed, result.Status));
            var first = results[0].Attempts[0].Steps.Single(step => step.Api == "agent.act");
            Assert.Equal(E2E.Reports.CacheMode.Missed, first.Cache?.Mode);
            Assert.Equal(E2E.Reports.CacheMissReason.NoEntry, first.Cache?.Reason);
            Assert.Equal(0, first.Cache?.ReplayedActions);
            Assert.True(first.Metrics?.ModelCalls > 0);
            var second = results[1].Attempts[0].Steps.Single(step => step.Api == "agent.act");
            Assert.Equal(E2E.Reports.CacheMode.SelfFinalized, second.Cache?.Mode);
            Assert.Equal(1, second.Cache?.ReplayedActions);
            Assert.Equal(1, second.Cache?.TotalActions);
            Assert.Equal(0, second.Metrics?.ModelCalls);
            Assert.Single(Directory.GetFiles(Path.Combine(project.Dir, "cache")));
        }
        finally
        {
            project.Cleanup();
        }
    }
}
