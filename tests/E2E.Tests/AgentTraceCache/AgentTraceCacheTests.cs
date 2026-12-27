// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentTraceCache;

/// <summary>Top-level tests of upstream's <c>agent-trace-cache.test.ts</c> (outside any <c>describe</c>).</summary>
public sealed class AgentTraceCacheTests
{
    [Fact]
    public async Task Does_not_save_a_partial_trace_when_the_engine_lost_the_first_tap_acknowledgement()
    {
        var project = RunProject.CreateProject();
        try
        {
            var taps = 0;
            var world = new DocumentWorld().Map("/", page =>
            {
                var count = 0;
                var counter = page.Status("Counter");
                counter.Text = "0";
                page.Button("Increment", () =>
                {
                    taps++;
                    counter.Text = (++count).ToString(CultureInfo.InvariantCulture);
                    if (taps == 1)
                    {
                        throw new EngineException("ENGINE_FAILURE", "Lost acknowledgement", retryable: false);
                    }
                });
            });
            var executor = new TestExecutor("recover-counter", async (context, token) =>
            {
                var observation = await context.ObserveAsync(cancellationToken: token);
                await Assert.ThrowsAnyAsync<E2EException>(() =>
                    context.Actions.TapAsync(ExecutorKit.TargetFor(observation.Text, "button \"Increment\""), token)
                );
                observation = await context.ObserveAsync(cancellationToken: token);
                await context.Actions.TapAsync(ExecutorKit.TargetFor(observation.Text, "button \"Increment\""), token);
                return ExecutorKit.Passed(
                    "Counter reached two",
                    new ReplayCheck
                    {
                        Role = "status",
                        Name = "Counter",
                        Check = "exact",
                        Expected = "2",
                    }
                );
            }) { Version = "test" };
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest(TwoTapCounter.Title, async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Agent.ActAsync(TwoTapCounter.Instruction);
                            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
                        })],
                    EngineDefinition = DocumentEngine.Create(world),
                    Config = """{ "actionTimeout": 300, "assertionTimeout": 300, "cache": { "mode": "read-write" } }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor },
                    },
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            var act = Assert.Single(RunProject.ResultByTitle(outcome, TwoTapCounter.Title).Attempts[^1].Steps, step =>
                step.Api == "agent.act"
            );
            Assert.Contains("could not confirm an action", act.Cache?.Detail, StringComparison.Ordinal);
            var cacheDir = Path.Combine(project.Dir, ".e2e", "cache");
            Assert.Empty(
                Directory.Exists(cacheDir)
                    ? Directory.EnumerateFiles(cacheDir, "*.json", SearchOption.AllDirectories)
                    : Array.Empty<string>()
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
