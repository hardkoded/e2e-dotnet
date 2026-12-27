// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.AgentAct;
using E2E.Tests.Core;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.TraceCacheOverlap;

/// <summary>
/// Upstream's <c>describe.each(['serial', 'overlapping'])('%s failures after a checkout replay')</c> (<c>trace-cache-overlap.test.ts</c>): this class runs
/// the <c>serial</c> order and <see cref="OverlappingFailuresAfterACheckoutReplayTests"/> the <c>overlapping</c> one.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class SerialFailuresAfterACheckoutReplayTests : FailuresAfterACheckoutReplay
{
    [Theory]
    [MemberData(nameof(Cases))]
    public Task Settles_first_then_second_check_between(string first, string? second, bool checkBetween, bool kept) =>
        Settles("serial", first, second, checkBetween, kept);
}

/// <summary>The <c>overlapping</c> order of <c>describe.each(['serial', 'overlapping'])('%s failures after a checkout replay')</c>.</summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class OverlappingFailuresAfterACheckoutReplayTests : FailuresAfterACheckoutReplay
{
    [Theory]
    [MemberData(nameof(Cases))]
    public Task Settles_first_then_second_check_between(string first, string? second, bool checkBetween, bool kept) =>
        Settles("overlapping", first, second, checkBetween, kept);
}

/// <summary>What the two orders of <c>%s failures after a checkout replay</c> share.</summary>
public abstract class FailuresAfterACheckoutReplay
{
    public static TheoryData<string, string?, bool, bool> Cases =>
        new()
        {
            { "offline", "sale", false, false },
            { "sale", "offline", false, false },
            { "offline", "sale", true, true },
            { "sale", "offline", true, false },
            { "offline", null, false, true },
        };

    private protected static async Task Settles(
        string order,
        string first,
        string? second,
        bool checkBetween,
        bool kept
    )
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (scripted, calls) = ContextAgentTests.Scripted();
        var checkedScripted = OverlapExecutors.WithVerify(scripted, context =>
            context.Step.Instruction == "checkout" ? [OverlapExecutors.PaidCheck()] : null
        );
        var brain = new TestExecutor("scripted", async (context, token) =>
        {
            var instruction = context.Step.Instruction;
            if (instruction == "checkout")
            {
                return await checkedScripted.RunStepAsync(context, token);
            }

            if (order == "overlapping" && instruction == first)
            {
                entered.TrySetResult();
                await release.Task;
            }

            if (instruction == "offline")
            {
                throw new AgentException("MODEL_PROVIDER_FAILED", "offline");
            }

            return Failed("missing sale");
        });
        await using var sessions = await new CheckoutSessions().StartAsync(
            brain,
            order == "overlapping" ? first : null
        );
        await sessions.Seed();
        {
            await using var session = await sessions.Open();
            Task Fail(string instruction) =>
                AssertFails(session, instruction, instruction == "offline" ? "MODEL_PROVIDER_FAILED" : "ACTION_FAILED");
            var pending = order == "overlapping" ? Fail(first) : null;
            if (pending is not null)
            {
                await entered.Task;
            }

            Assert.Equal("self-finalized", (await session.Agent.ActAsync("checkout")).Cache?.Mode);
            release.TrySetResult();
            await (pending ?? Fail(first));
            if (checkBetween)
            {
                await session.Screen.GetByRole("status", "Paid").WaitForAsync();
            }

            if (second is not null)
            {
                await Fail(second);
            }
        }

        var retained = sessions.Entries;
        await using var next = await sessions.BaselineAsync();
        var result = await next.Agent.ActAsync("checkout");
        Assert.Equal(kept ? (1, "self-finalized", 1) : (0, "missed", 2), (retained, result.Cache?.Mode, calls()));
    }

    private static async Task AssertFails(Context session, string instruction, string code) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync(instruction))).Code);
}
