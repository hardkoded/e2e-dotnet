// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Electron.Tests.Budget;

/// <summary>Ported from <c>describe('Budget')</c> in upstream's <c>packages/electron/tests/unit/budget.test.ts</c>.</summary>
public sealed class BudgetTests
{
    private static OperationContext Operation(int timeoutMs, CancellationToken signal = default) =>
        OperationContext.Test with
        {
            Signal = signal,
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            RunId = "run",
            AttemptId = "attempt",
        };

    private static async Task<string?> CodeOf(Task work)
    {
        try
        {
            await work;
            return null;
        }
        catch (EngineException error)
        {
            return error.Code;
        }
    }

    [Fact]
    public async Task Reports_a_timeout_before_any_input_as_one_the_harness_may_retry_around()
    {
        Assert.Equal(
            "OPERATION_TIMEOUT",
            await CodeOf(Budgets.WithBudgetAsync(Operation(20), "tap", _ => Task.Delay(200)))
        );
    }

    [Fact]
    public async Task Reports_a_timeout_after_an_input_was_sent_as_one_that_may_have_reached_the_app()
    {
        var work = Budgets.WithBudgetAsync(Operation(20), "tap", async budget =>
        {
            await budget.SendAsync(() => Task.CompletedTask);
            await Task.Delay(200);
        });
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", await CodeOf(work));
    }

    [Fact]
    public void Sends_nothing_once_its_time_ran_out_or_the_caller_cancelled()
    {
        var spent = new global::E2E.Electron.Budget(Operation(0), "type");
        var sent = false;
        var timedOut = Assert.Throws<EngineException>(() =>
        {
            _ = spent.SendAsync(() =>
            {
                sent = true;
                return Task.CompletedTask;
            });
        });
        Assert.Matches(new Regex("timed out after 0ms"), timedOut.Message);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var cancelledError = Assert.Throws<EngineException>(() =>
        {
            _ = new global::E2E.Electron.Budget(Operation(1000, cancelled.Token), "type").SendAsync(() =>
            {
                sent = true;
                return Task.CompletedTask;
            });
        });
        Assert.Matches(new Regex("cancelled"), cancelledError.Message);
        Assert.False(sent);
    }

    [Fact]
    public async Task Sends_nothing_after_its_timeout_fired_even_while_the_clock_still_reads_before_the_deadline()
    {
        // Timers run on a monotonic clock and the deadline on the wall clock, which can lag the timer by a millisecond.
        var budget = new global::E2E.Electron.Budget(Operation(20), "type", new FakeTimeProvider());
        Assert.Equal("OPERATION_TIMEOUT", await CodeOf(budget.RunAsync(() => Task.Delay(200))));
        var sent = false;
        var error = Assert.Throws<EngineException>(() =>
        {
            _ = budget.SendAsync(() =>
            {
                sent = true;
                return Task.CompletedTask;
            });
        });
        Assert.Matches(new Regex("timed out after 20ms"), error.Message);
        Assert.False(sent);
    }

    [Fact]
    public async Task Reports_the_calls_own_timeout_abort_as_a_timeout_never_a_cancellation_and_keeps_input_that_went_out_uncertain()
    {
        // How core ends a call whose budget ran out: its signal cancels with the timeout signal already cancelled.
        var sources = new List<CancellationTokenSource>();
        OperationContext TimingOut()
        {
            var timeout = new CancellationTokenSource();
            var signal = new CancellationTokenSource();
            sources.AddRange([timeout, signal]);
            _ = Task.Delay(20)
                .ContinueWith(
                    _ =>
                    {
                        timeout.Cancel();
                        signal.Cancel();
                    },
                    TaskScheduler.Default
                );
            return Operation(5000, signal.Token) with { TimeoutSignal = timeout.Token };
        }

        try
        {
            Assert.Equal(
                "OPERATION_TIMEOUT",
                await CodeOf(Budgets.WithBudgetAsync(TimingOut(), "tap", _ => Task.Delay(200)))
            );
            // A wait inside the work that the same signal ended, too.
            Assert.Equal(
                "OPERATION_TIMEOUT",
                await CodeOf(Budgets.WithBudgetAsync(TimingOut(), "tap", budget => Task.Delay(200, budget.Call.Signal)))
            );
            var committed = Budgets.WithBudgetAsync(TimingOut(), "tap", async budget =>
            {
                await budget.SendAsync(() => Task.CompletedTask);
                await Task.Delay(200, budget.Call.Signal);
            });
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", await CodeOf(committed));
            using var cancelled = new CancellationTokenSource();
            cancelled.CancelAfter(20);
            Assert.Equal(
                "CANCELLED",
                await CodeOf(Budgets.WithBudgetAsync(Operation(5000, cancelled.Token), "tap", _ => Task.Delay(200)))
            );
            using var spentTimeout = new CancellationTokenSource();
            using var spent = new CancellationTokenSource();
            spentTimeout.Cancel();
            spent.Cancel();
            using var budget = new global::E2E.Electron.Budget(
                Operation(5000, spent.Token) with
                {
                    TimeoutSignal = spentTimeout.Token,
                },
                "type"
            );
            Assert.Equal("OPERATION_TIMEOUT", Assert.Throws<EngineException>(budget.Check).Code);
        }
        finally
        {
            foreach (var source in sources)
            {
                source.Dispose();
            }
        }
    }

    [Fact]
    public void Ends_its_waits_a_little_before_its_own_end_so_a_wait_says_what_it_waited_for()
    {
        var budget = new global::E2E.Electron.Budget(Operation(5000), "tap");
        var now = budget.Clock.GetUtcNow();
        Assert.True((budget.Deadline.Remaining(now) - budget.Waits.Remaining(now)).TotalMilliseconds >= 249);
        var shortBudget = new global::E2E.Electron.Budget(Operation(100), "tap");
        var shortNow = shortBudget.Clock.GetUtcNow();
        Assert.True(
            (shortBudget.Deadline.Remaining(shortNow) - shortBudget.Waits.Remaining(shortNow)).TotalMilliseconds <= 11
        );
    }

    [Fact]
    public async Task Translates_a_vanished_node_by_whether_input_went_out()
    {
        static Task Gone() => Task.FromException(new InvalidOperationException("No node with given id found"));
        Assert.Equal("NODE_STALE", await CodeOf(Budgets.WithBudgetAsync(Operation(1000), "fill", _ => Gone())));
        Assert.Equal(
            "ACTION_MAY_HAVE_COMMITTED",
            await CodeOf(Budgets.WithBudgetAsync(Operation(1000), "fill", budget => budget.SendAsync(Gone)))
        );
    }
}
