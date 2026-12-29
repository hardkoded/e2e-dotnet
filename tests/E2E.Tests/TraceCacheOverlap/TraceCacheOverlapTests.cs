// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.AgentAct;
using E2E.Tests.ContextCreate;
using E2E.Tests.Core;
using E2E.Tests.ScreenPinning;
using E2E.Tests.TraceCacheReplay;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.TraceCacheOverlap;

/// <summary>Upstream's <c>tests/integration/trace-cache-overlap.test.ts</c>: overlapping steps share a timeline, even across clients.</summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class TraceCacheOverlapTests
{
    private static RunProjectOptions Options(IReadOnlyList<InMemoryTest> tests, ExecutorCalls calls) =>
        new()
        {
            Tests = tests,
            EngineDefinition = new FakeScreensEngine(
                new FakeEngineBehavior { Navigation = true, Counter = true }
            ).Engine,
            Config =
                """{ "cache": { "mode": "read-write" }, "actionTimeout": 300, "assertionTimeout": 300, "cleanupTimeout": 2000 }""",
            Agents = new Dictionary<string, AgentOptions>
            {
                ["default"] = new AgentOptions
                {
                    Executor = OverlapExecutors.WithVerify(IncrementExecutor.Create(calls), _ =>
                        [OverlapExecutors.CounterCheck()]
                    ),
                },
            },
        };

    private static string CacheDirectory(FixtureProject project) => Path.Combine(project.Dir, ".e2e", "cache");

    [Theory]
    [InlineData("same client")]
    [InlineData("other client")]
    [InlineData("nested hook")]
    public async Task Saves_both_verified_acts_when_steps_overlap(string where)
    {
        var project = RunProject.CreateProject();
        try
        {
            var calls = new ExecutorCalls();
            var nested = where == "nested hook";
            IReadOnlyList<InMemoryTest> tests = [new InMemoryTest("overlap", async session =>
                {
                    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await session.App.OpenAsync();
                    var reviewer = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "reviewer" });
                    await reviewer.Screen.NavigateAsync("/");
                    Task Check() =>
                        Expect
                            .That(
                                (where == "other client" ? session.Screen : reviewer.Screen).GetByRole(
                                    "status",
                                    "Count"
                                )
                            )
                            .ToHaveTextAsync(where == "other client" ? "1" : "0");
                    var pending = reviewer.Agent.ActAsync(
                        "increment",
                        new ActOptions
                        {
                            OnBeforeAction = async _ =>
                            {
                                entered.TrySetResult();
                                await release.Task;
                                if (nested)
                                {
                                    await Check();
                                }
                            },
                        }
                    );
                    await entered.Task;
                    await session.Agent.ActAsync("increment");
                    if (!nested)
                    {
                        await Check();
                    }

                    release.TrySetResult();
                    await pending;
                })];

            foreach (var replay in new[] { false, true })
            {
                var outcome = await RunProject.RunExistingAsync(project, Options(tests, calls));
                var attempt = RunProject.ResultByTitle(outcome, "overlap").Attempts[0];
                Assert.True(
                    attempt.Status == E2E.Reports.AttemptStatus.Passed,
                    attempt.Error?.Code + ": " + attempt.Error?.Message
                );
                var acts = attempt.Steps.Where(step => step.Api == "agent.act").ToList();
                List<(string? Actor, E2E.Reports.CacheMode? Mode, E2E.Reports.CacheWrite? Write)> expected =
                [
                    (
                        "reviewer",
                        replay ? E2E.Reports.CacheMode.SelfFinalized : E2E.Reports.CacheMode.Missed,
                        replay ? E2E.Reports.CacheWrite.Kept : E2E.Reports.CacheWrite.Saved
                    ),
                    (
                        null,
                        replay ? E2E.Reports.CacheMode.SelfFinalized : E2E.Reports.CacheMode.Missed,
                        replay ? E2E.Reports.CacheWrite.Kept : E2E.Reports.CacheWrite.Saved
                    ),
                ];
                Assert.Equal(expected, acts.Select(step => (step.Actor, step.Cache?.Mode, step.Cache?.Write)).ToList());
                Assert.Equal(2, TraceCacheFlows.ReadEntries(CacheDirectory(project)).Count);
            }

            Assert.Equal(2, calls.Count);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Keeps_a_verified_replay_when_the_only_assertion_runs_inside_the_acting_clients_hook()
    {
        var project = RunProject.CreateProject();
        try
        {
            var calls = new ExecutorCalls();
            IReadOnlyList<InMemoryTest> tests = [new InMemoryTest("hook", async session =>
                {
                    await session.App.OpenAsync();
                    var reviewer = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "reviewer" });
                    await reviewer.Screen.NavigateAsync("/");
                    var replayed = false;
                    await reviewer.Agent.ActAsync(
                        "increment",
                        new ActOptions
                        {
                            OnBeforeAction = async source =>
                            {
                                replayed = source.Source == ActionSource.Replay;
                                await Expect.That(session.Screen.GetByRole("status", "Count")).ToHaveTextAsync("0");
                            },
                        }
                    );
                    if (!replayed)
                    {
                        await Expect.That(reviewer.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
                    }
                })];

            for (var replay = 0; replay < 2; replay++)
            {
                var outcome = await RunProject.RunExistingAsync(project, Options(tests, calls));
                var attempt = RunProject.ResultByTitle(outcome, "hook").Attempts[0];
                Assert.True(
                    attempt.Status == E2E.Reports.AttemptStatus.Passed,
                    attempt.Error?.Code + ": " + attempt.Error?.Message
                );
                var act = Assert.Single(attempt.Steps, step => step.Api == "agent.act");
                Assert.Equal(
                    replay == 1 ? E2E.Reports.CacheWrite.Kept : E2E.Reports.CacheWrite.Saved,
                    act.Cache?.Write
                );
                Assert.Single(TraceCacheFlows.ReadEntries(CacheDirectory(project)));
            }

            Assert.Equal(1, calls.Count);
        }
        finally
        {
            project.Cleanup();
        }
    }

    // .NET-only: after e2e-inc/e2e#3477 a passing attempt confirms its completed acts even when a check started while they ran.
    [Fact]
    public async Task Saves_a_primary_act_that_finishes_while_a_check_runs()
    {
        var project = RunProject.CreateProject();
        try
        {
            var calls = new ExecutorCalls();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            IReadOnlyList<InMemoryTest> tests = [new InMemoryTest("primary overlap", async session =>
                {
                    await session.App.OpenAsync();
                    var pending = session.Agent.ActAsync(
                        "increment",
                        new ActOptions
                        {
                            OnBeforeAction = async _ =>
                            {
                                entered.TrySetResult();
                                await release.Task;
                            },
                        }
                    );
                    await entered.Task;
                    // The check starts while the act is still running; the act finishes before the check passes.
                    var check = Expect.That(session.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
                    release.TrySetResult();
                    await pending;
                    await check;
                })];

            var outcome = await RunProject.RunExistingAsync(project, Options(tests, calls));
            var attempt = RunProject.ResultByTitle(outcome, "primary overlap").Attempts[0];
            Assert.True(
                attempt.Status == E2E.Reports.AttemptStatus.Passed,
                attempt.Error?.Code + ": " + attempt.Error?.Message
            );
            Assert.Equal(
                E2E.Reports.CacheWrite.Saved,
                Assert.Single(attempt.Steps, step => step.Api == "agent.act").Cache?.Write
            );
            Assert.Single(TraceCacheFlows.ReadEntries(CacheDirectory(project)));
            Assert.Equal(1, calls.Count);
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static (TestExecutor Brain, Func<int> Calls) Brain(Func<StepExecutorContext, Task<StepVerdict>?> intercept)
    {
        var (scripted, calls) = ContextAgentTests.Scripted();
        var checkedBrain = OverlapExecutors.WithVerify(scripted, context =>
            context.Step.Instruction == "checkout" ? [OverlapExecutors.PaidCheck()] : null
        );
        var brain = new TestExecutor("scripted", (context, token) =>
            intercept(context) ?? checkedBrain.RunStepAsync(context, token)
        );
        return (brain, calls);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task A_caught_launch_failure_drops_only_finished_unchecked_acts(bool seeded, bool failsFirst)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (brain, calls) = Brain(context =>
            context.Step.Instruction != "find sale"
                ? null
                : Task.Run(async () =>
                {
                    if (!failsFirst)
                    {
                        entered.TrySetResult();
                        await release.Task;
                    }

                    return Failed("missing sale");
                })
        );
        await using var sessions = await new CheckoutSessions().StartAsync(brain, failsFirst ? null : "find sale");
        if (seeded)
        {
            await sessions.Seed();
        }

        {
            await using var session = await sessions.Open();
            async Task Fail() =>
                Assert.Equal(
                    "ACTION_FAILED",
                    (await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("find sale"))).Code
                );
            Task Checkout() =>
                session.Agent.ActAsync(
                    "checkout",
                    new ActOptions
                    {
                        OnBeforeAction = async _ =>
                        {
                            if (!failsFirst)
                            {
                                return;
                            }

                            entered.TrySetResult();
                            await release.Task;
                        },
                    }
                );
            var pending = failsFirst ? Checkout() : Fail();
            await entered.Task;
            if (failsFirst)
            {
                await session.Screen.GetByRole("button", "Add to cart").WaitForAsync();
                await Fail();
            }
            else
            {
                await Checkout();
            }

            release.TrySetResult();
            await pending;
            await session.Screen.GetByRole("status", "Paid").WaitForAsync();
        }

        Assert.Equal(1, calls());
        var retained = sessions.Entries;
        await using var next = await sessions.BaselineAsync();
        var result = await next.Agent.ActAsync("checkout");
        Assert.Equal(failsFirst ? (1, "self-finalized") : (0, "missed"), (retained, result.Cache?.Mode));
    }
}
