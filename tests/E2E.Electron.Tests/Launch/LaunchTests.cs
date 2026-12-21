// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;

namespace E2E.Electron.Tests.Launch;

/// <summary>
/// Ported from the tests of upstream's <c>packages/electron/tests/unit/launch.test.ts</c> that sit outside any <c>describe</c>: they call
/// <c>waitForPendingExit</c> on a stand-in for the running app. The port runs them in real time: the budget's timeout reads the system clock.
/// </summary>
public sealed class LaunchTests
{
    private static readonly Task s_blocked = new TaskCompletionSource().Task;

    private static global::E2E.Electron.Budget BudgetOf(int timeoutMs) =>
        new(OperationContext.Test with { Timeout = TimeSpan.FromMilliseconds(timeoutMs) }, "app.open");

    private static Task WaitAsync(
        AppProcess.PendingExit quit,
        Func<Task<object?>> evaluate,
        Task exited,
        global::E2E.Electron.Budget budget
    ) =>
        budget.RunAsync(() =>
            AppProcess.WaitForPendingExitAsync(quit, evaluate, exited, () => true, () => Task.CompletedTask, budget)
        );

    [Fact]
    public async Task Does_not_wait_for_exit_when_a_blocked_main_process_never_said_it_quit()
    {
        var asked = 0;
        var budget = BudgetOf(3_000);
        await WaitAsync(
            new AppProcess.PendingExit(),
            () =>
            {
                asked++;
                return s_blocked.ContinueWith(static _ => (object?)null, TaskScheduler.Default);
            },
            s_blocked,
            budget
        );

        Assert.Equal(1, asked);
    }

    [Theory]
    [InlineData("reported its quit", true)]
    [InlineData("answered once that it was quitting, with no binding to report it on", false)]
    public async Task Waits_until_exit_for_a_main_process_that_said_it_quit_and_is_then_too_busy_to_answer(
        string said,
        bool reported
    )
    {
        Assert.NotEmpty(said);
        var quit = new AppProcess.PendingExit();
        var answers = new Queue<bool>(reported ? [] : [true]);
        var exited = Task.Delay(2_000);
        var clock = Stopwatch.StartNew();
        var wait = WaitAsync(
            quit,
            () =>
                answers.Count > 0
                    ? Task.FromResult<object?>(answers.Dequeue())
                    : s_blocked.ContinueWith(static _ => (object?)null, TaskScheduler.Default),
            exited,
            BudgetOf(5_000)
        );
        await Task.Delay(100);
        if (reported)
        {
            quit.Quitting = true;
        }

        await Task.Delay(1_400);
        Assert.False(wait.IsCompleted);
        await wait;
        Assert.True(clock.ElapsedMilliseconds >= 1_900);
    }

    [Fact]
    public async Task Waits_for_process_exit_when_the_inspector_disconnects_before_the_first_quit_probe()
    {
        var exited = Task.Delay(50);
        var clock = Stopwatch.StartNew();
        await WaitAsync(
            new AppProcess.PendingExit(),
            () => Task.FromException<object?>(new InvalidOperationException("connection closed")),
            exited,
            BudgetOf(3_000)
        );

        Assert.True(clock.ElapsedMilliseconds >= 45);
    }

    [Fact]
    public async Task Keeps_waiting_for_a_confirmed_quit_past_two_seconds_until_exit_veto_or_caller_timeout()
    {
        var quit = new AppProcess.PendingExit();
        var quitting = true;
        var never = new TaskCompletionSource().Task;
        Task<object?> Evaluate() => Task.FromResult<object?>(quitting);

        var timedOut = await Assert.ThrowsAsync<EngineException>(() =>
            WaitAsync(quit, Evaluate, never, BudgetOf(3_000))
        );
        Assert.Equal("OPERATION_TIMEOUT", timedOut.Code);

        quit.Quitting = false;
        var vetoed = WaitAsync(quit, Evaluate, never, BudgetOf(5_000));
        await Task.Delay(200);
        quitting = false;
        await vetoed;

        quitting = true;
        quit.Quitting = false;
        var exit = new TaskCompletionSource();
        var ending = WaitAsync(quit, Evaluate, exit.Task, BudgetOf(5_000));
        await Task.Delay(2_500);
        Assert.False(ending.IsCompleted);
        exit.SetResult();
        await ending;
    }
}
