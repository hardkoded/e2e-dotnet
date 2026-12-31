// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.ScreenPinning;
using static E2E.Tests.FailOnAppError.FailOnAppErrorKit;

namespace E2E.Tests.FailOnAppError;

/// <summary>
/// Upstream's <c>describe('failOnAppError and the cache')</c> (<c>packages/e2e/tests/integration/fail-on-app-error.test.ts</c>): a recording
/// whose flow the app threw during stays unconfirmed, although an afterEach assertion passes later.
/// </summary>
public sealed class FailOnAppErrorAndTheCacheTests
{
    [Fact]
    public async Task Leaves_a_recording_the_app_threw_after_unconfirmed_although_an_afterEach_assertion_passes_later()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests =
                    [
                        new("acts, then the app throws", async session =>
                        {
                            await session.Screen.NavigateAsync("/quiet");
                            await session.Agent.ActAsync("tap More");
                            await session.Screen.NavigateAsync("/boom");
                        })
                        {
                            Scopes =
                            [
                                new InMemoryScope([], [])
                                {
                                    AfterEach =
                                    [
                                        new TestHook
                                        {
                                            Kind = "afterEach",
                                            Names = ["screen"],
                                            Fn = fixtures =>
                                                Expect
                                                    .That(((Screen)fixtures["screen"]!).GetByRole("button", "More"))
                                                    .ToBeVisibleAsync(),
                                        },
                                    ],
                                },
                            ],
                        },
                    ],
                    EngineDefinition = new ThrowingEngine(
                        scene: [new SemanticNode(new NodeRef("more", ""), Role: "button", Name: "More")],
                        counter: true
                    ).Definition,
                    Config = """
                    {
                      "cache": { "mode": "read-write" },
                      "failOnAppError": true,
                      "actionTimeout": 300,
                      "assertionTimeout": 300
                    }
                    """,
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions
                        {
                            Executor = new TestExecutor("tap-executor", async (context, cancellationToken) =>
                            {
                                var observation = await context.ObserveAsync(cancellationToken: cancellationToken);
                                await context.Actions.TapAsync(
                                    ExecutorKit.TargetFor(observation.Text, "button \"More\""),
                                    cancellationToken
                                );
                                return ExecutorKit.Passed(
                                    "tapped More",
                                    new ReplayCheck
                                    {
                                        Role = "status",
                                        Name = "Count",
                                        Check = "exact",
                                        Expected = "1",
                                    }
                                );
                            }) { Version = "test" },
                        },
                    },
                    BaseUrl = "https://counter.test",
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "acts, then the app throws").Attempts[0];
            Assert.Equal("APP_ERROR", attempt.Error?.Code);
            Assert.Equal(
                E2E.Reports.CacheWrite.Unconfirmed,
                attempt.Steps.First(step => step.Api == "agent.act").Cache?.Write
            );
            Assert.Equal(
                E2E.Reports.StepStatus.Passed,
                attempt.Steps.First(step => step.Api == "expect.toBeVisible").Status
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
