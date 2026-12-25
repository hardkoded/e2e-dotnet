// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.EngineGuards;

/// <summary>
/// <c>describe('ending during a wait')</c>, nested in <c>describe('CallBudget')</c> of upstream <c>engine-guards.test.ts</c>: a call that ends
/// while a wait inside it is in a later read reports what the wait last saw, and leaves that out when the wait saw nothing it can end with.
/// </summary>
public sealed class EndingDuringAWaitTests
{
    private static readonly TimeSpan BudgetTimeout = TimeSpan.FromMilliseconds(200);

    private static OperationContext Call(
        TimeSpan timeout,
        CancellationToken signal = default,
        CancellationToken timeoutSignal = default
    ) =>
        new(OperationOrigin.Test)
        {
            Timeout = timeout,
            Signal = signal,
            TimeoutSignal = timeoutSignal,
        };

    private static Task<bool> Held() =>
        new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously).Task;

    private static Task WaitAsync(CallBudget budget, Func<Task<bool>> laterRead, EngineException blocked)
    {
        var reads = 0;
        return E2E.Internal.Time.PollConditionAsync(
            new PollConditionOptions
            {
                Deadline = budget.Waits,
                Clock = TimeProvider.System,
                Token = budget.Call.Signal,
                Negated = false,
                Evaluate = async () => ++reads == 1 ? false : await laterRead().ConfigureAwait(false),
                OnTimeout = _ => blocked,
            }
        );
    }

    private static async Task<string> CodeOfAsync(Task pending)
    {
        try
        {
            await pending;
            return "resolved";
        }
        catch (EngineException error)
        {
            return error.Code;
        }
    }

    [Fact]
    public async Task Fails_with_what_the_wait_last_saw_when_a_later_read_outlasts_the_call()
    {
        var blocked = new EngineException(EngineErrorCodes.NotActionable, "it is covered", retryable: false);
        using var budget = new CallBudget(Call(BudgetTimeout), "tap");
        var byTimer = budget.RunAsync(() => WaitAsync(budget, Held, blocked));
        Assert.Same(blocked, await Assert.ThrowsAsync<EngineException>(() => byTimer));
        Assert.Equal(
            EngineErrorCodes.OperationTimeout,
            Assert
                .Throws<EngineException>(() =>
                {
                    _ = budget.SendAsync(() => Task.FromResult(true));
                })
                .Code
        );

        var laterRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timingOut = new CancellationTokenSource();
        using var aborted = new CallBudget(Call(TimeSpan.FromSeconds(5), timingOut.Token, timingOut.Token), "tap");
        var bySignal = aborted.RunAsync(() =>
            WaitAsync(
                aborted,
                () =>
                {
                    laterRead.TrySetResult();
                    return Held();
                },
                blocked
            )
        );
        await laterRead.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await timingOut.CancelAsync();
        Assert.Same(blocked, await Assert.ThrowsAsync<EngineException>(() => bySignal));
    }

    [Theory]
    [InlineData("after input went out", EngineErrorCodes.ActionMayHaveCommitted)]
    [InlineData("after the wait succeeded", EngineErrorCodes.OperationTimeout)]
    [InlineData("in the first read of a wait around it", EngineErrorCodes.OperationTimeout)]
    public async Task Leaves_out_what_the_wait_saw_after_input_went_out_after_the_wait_succeeded_or_in_the_first_read_of_a_wait_around_it(
        string state,
        string code
    )
    {
        _ = state;
        var blocked = new EngineException(EngineErrorCodes.NotActionable, "it is covered", retryable: false);
        using var budget = new CallBudget(Call(BudgetTimeout), "tap");
        Task Work() =>
            state switch
            {
                "after input went out" => SendThenWaitAsync(budget, blocked),
                "after the wait succeeded" => WaitThenHoldAsync(budget, blocked),
                _ => E2E.Internal.Time.PollConditionAsync(
                    new PollConditionOptions
                    {
                        Deadline = budget.Waits,
                        Clock = TimeProvider.System,
                        Token = budget.Call.Signal,
                        Negated = false,
                        Evaluate = async () =>
                        {
                            await WaitAsync(budget, Held, blocked).ConfigureAwait(false);
                            return true;
                        },
                        OnTimeout = _ => blocked,
                    }
                ),
            };
        var failed = CodeOfAsync(budget.RunAsync(Work));
        Assert.Equal(code, await failed.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private static async Task SendThenWaitAsync(CallBudget budget, EngineException blocked)
    {
        await budget.SendAsync(() => Task.FromResult(true)).ConfigureAwait(false);
        await WaitAsync(budget, Held, blocked).ConfigureAwait(false);
    }

    private static async Task WaitThenHoldAsync(CallBudget budget, EngineException blocked)
    {
        await WaitAsync(budget, () => Task.FromResult(true), blocked).ConfigureAwait(false);
        await Held().ConfigureAwait(false);
    }
}
