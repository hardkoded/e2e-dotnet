// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineGuards;

/// <summary>
/// <c>describe('CallBudget')</c> of upstream <c>engine-guards.test.ts</c>: a failure after input went out is one that may have
/// committed, and a call that ended never runs its work.
/// </summary>
public sealed class CallBudgetTests
{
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

    private static Task SleepAsync(int milliseconds, CancellationToken signal = default) =>
        E2E.Internal.Time.Sleep(TimeSpan.FromMilliseconds(milliseconds), TimeProvider.System, signal);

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
    public async Task Times_out_a_call_that_outlives_its_budget_and_says_so_before_any_input()
    {
        using var budget = new CallBudget(Call(TimeSpan.FromMilliseconds(20)), "tap");

        var error = await Assert.ThrowsAsync<EngineException>(() => budget.RunAsync(() => SleepAsync(200)));

        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
        Assert.Equal("tap timed out after 20ms", error.Message);
        Assert.False(budget.Live());
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.Throws<EngineException>(budget.Check).Code);
        Assert.Equal(
            EngineErrorCodes.OperationTimeout,
            Assert
                .Throws<EngineException>(() =>
                {
                    _ = budget.SendAsync(() => Task.FromResult(true));
                })
                .Code
        );
    }

    [Fact]
    public async Task Reports_a_timeout_or_a_cancellation_after_input_went_out_as_ACTION_MAY_HAVE_COMMITTED()
    {
        using var timedOut = new CallBudget(Call(TimeSpan.FromMilliseconds(20)), "tap");
        Assert.Equal(
            EngineErrorCodes.ActionMayHaveCommitted,
            await CodeOfAsync(timedOut.RunAsync(() => timedOut.SendAsync(() => new TaskCompletionSource().Task)))
        );

        using var controller = new CancellationTokenSource();
        using var cancelled = new CallBudget(Call(TimeSpan.FromSeconds(5), controller.Token), "tap");
        // An input that never answers: a timed one could finish on a busy machine before the timeout or the cancel lands.
        var sent = cancelled.RunAsync(() => cancelled.SendAsync(() => new TaskCompletionSource().Task));
        await controller.CancelAsync();
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, await CodeOfAsync(sent));
    }

    [Fact]
    public async Task Tells_the_calls_own_timeout_from_a_cancellation_of_its_signal()
    {
        using var timingOut = new CancellationTokenSource();
        using var budget = new CallBudget(Call(TimeSpan.FromSeconds(5), timingOut.Token, timingOut.Token), "tap");
        var running = budget.RunAsync(() => SleepAsync(200));
        await timingOut.CancelAsync();
        var timeout = await Assert.ThrowsAsync<EngineException>(() => running);
        Assert.Equal(EngineErrorCodes.OperationTimeout, timeout.Code);
        Assert.Equal("tap timed out after 5000ms", timeout.Message);

        using var cancelling = new CancellationTokenSource();
        using var cancelled = new CallBudget(Call(TimeSpan.FromSeconds(5), cancelling.Token), "tap");
        var waiting = cancelled.RunAsync(() => SleepAsync(200));
        await cancelling.CancelAsync();
        Assert.Equal(EngineErrorCodes.Cancelled, (await Assert.ThrowsAsync<EngineException>(() => waiting)).Code);
    }

    [Fact]
    public async Task Withdraws_an_input_that_reached_nothing_so_a_later_timeout_is_not_one_that_may_have_committed()
    {
        using var budget = new CallBudget(Call(TimeSpan.FromMilliseconds(20)), "tap");

        var failed = budget.RunAsync(async () =>
        {
            await budget.SendAsync(() => Task.FromResult("refused"));
            budget.Withdraw();
            Assert.False(budget.Sent);
            await SleepAsync(200);
        });

        Assert.Equal(EngineErrorCodes.OperationTimeout, await CodeOfAsync(failed));
    }

    [Fact]
    public async Task Hands_its_failures_to_the_engines_translation_with_whether_input_went_out()
    {
        var seen = new List<(string, bool)>();
        Exception Translate(Exception cause, string label, bool committed)
        {
            seen.Add((label, committed));
            return new EngineException(EngineErrorCodes.NodeStale, $"{label}: {cause.Message}", retryable: true);
        }

        using var budget = new CallBudget(Call(TimeSpan.FromSeconds(1)), "tap", Translate);

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            budget.RunAsync(() =>
                budget.SendAsync(() => Task.FromException<bool>(new InvalidOperationException("No node found")))
            )
        );

        Assert.Equal(EngineErrorCodes.NodeStale, error.Code);
        Assert.Equal([("tap", true)], seen);
    }

    [Fact]
    public async Task Never_runs_work_once_its_deadline_passed()
    {
        var ran = false;
        Task<string> Work()
        {
            ran = true;
            return Task.FromResult("ran");
        }

        using var empty = new CallBudget(Call(TimeSpan.Zero), "tap");
        Assert.Equal(
            EngineErrorCodes.OperationTimeout,
            (await Assert.ThrowsAsync<EngineException>(() => empty.RunAsync(Work))).Code
        );

        using var spent = new CallBudget(Call(TimeSpan.FromMilliseconds(5)), "tap");
        await Task.Delay(20);
        Assert.Equal(
            EngineErrorCodes.OperationTimeout,
            (await Assert.ThrowsAsync<EngineException>(() => spent.RunAsync(Work))).Code
        );
        Assert.False(ran);
    }

    [Fact]
    public async Task Keeps_its_own_timeout_one_when_the_works_wait_on_the_calls_signal_rejects_first_with_CANCELLED()
    {
        using var timingOut = new CancellationTokenSource();
        var sleeping = SleepAsync(200, timingOut.Token);
        using var budget = new CallBudget(Call(TimeSpan.FromSeconds(5), timingOut.Token, timingOut.Token), "tap");
        var running = budget.RunAsync(() => sleeping);

        await timingOut.CancelAsync();

        var error = await Assert.ThrowsAsync<EngineException>(() => running);
        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
        Assert.Equal("tap timed out after 5000ms", error.Message);
        Assert.False(budget.Live());
    }

    [Fact]
    public async Task Keeps_a_classified_failure_as_it_is_and_makes_an_unclassified_one_ENGINE_FAILURE()
    {
        var refused = new EngineException(EngineErrorCodes.NotActionable, "covered", retryable: false);
        using var classified = new CallBudget(Call(TimeSpan.FromSeconds(1)), "tap");
        Assert.Same(
            refused,
            await Assert.ThrowsAsync<EngineException>(() =>
                classified.RunAsync(() => Task.FromException<bool>(refused))
            )
        );

        using var unclassified = new CallBudget(Call(TimeSpan.FromSeconds(1)), "tap");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            unclassified.RunAsync(() =>
                Task.FromException<bool>(new InvalidOperationException("socket hang up\nat ..."))
            )
        );
        Assert.Equal(EngineErrorCodes.EngineFailure, failure.Code);
        Assert.Equal("tap failed: socket hang up", failure.Message);
    }
}
