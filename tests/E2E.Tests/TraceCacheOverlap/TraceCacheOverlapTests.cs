// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.AgentAct;
using E2E.Tests.Core;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.TraceCacheOverlap;

/// <summary>
/// Upstream's <c>tests/integration/trace-cache-overlap.test.ts</c>: overlapping steps share a timeline, even across clients. Not ported: the two
/// tests that run a test project through <c>runExisting</c> (<c>only saves completed acts when steps overlap</c> and <c>evicts a replay when the only
/// check runs inside the acting client's hook</c>): the port has no helper that runs a project with a fake engine and reads its report.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class TraceCacheOverlapTests
{
    private static (TestExecutor Brain, Func<int> Calls) Brain(Func<StepExecutorContext, Task<StepVerdict>?> intercept)
    {
        var (scripted, calls) = ContextAgentTests.Scripted();
        var brain = new TestExecutor("scripted", (context, token) =>
            intercept(context) ?? scripted.RunStepAsync(context, token)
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
        await using var sessions = await new CheckoutSessions().StartAsync(brain);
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
        await using var next = await sessions.Open();
        var result = await next.Agent.ActAsync("checkout");
        Assert.Equal(failsFirst ? (1, "self-finalized") : (0, "missed"), (retained, result.Cache?.Mode));
    }
}
