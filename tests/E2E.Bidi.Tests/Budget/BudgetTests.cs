// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Bidi.Tests.Budget;

/// <summary>
/// Ported from <c>describe('Budget')</c> in upstream's <c>packages/bidi/tests/unit/budget.test.ts</c>. Upstream's abort reason
/// (<c>isTimeoutReason</c>) is <see cref="OperationContext.TimeoutSignal"/> here: a <see cref="CancellationToken"/> carries no reason.
/// </summary>
public sealed class BudgetTests
{
    private static OperationContext Operation(
        int timeoutMs,
        CancellationToken signal = default,
        CancellationToken timeoutSignal = default
    ) =>
        OperationContext.Test with
        {
            Signal = signal,
            TimeoutSignal = timeoutSignal,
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
    public async Task Sends_nothing_after_its_timeout_fired_even_while_the_clock_still_reads_before_the_deadline()
    {
        // Timers run on a monotonic clock and the deadline on the wall clock, which can lag the timer by a millisecond.
        using var budget = new global::E2E.Bidi.Budget(Operation(20), "type", new FakeTimeProvider());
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
    public async Task Reads_a_timeout_abort_of_its_call_as_OPERATION_TIMEOUT_and_one_with_input_sent_as_ACTION_MAY_HAVE_COMMITTED()
    {
        using var quiet = new CancellationTokenSource();
        using var waitingBudget = new global::E2E.Bidi.Budget(Operation(5_000, quiet.Token, quiet.Token), "read");
        var waiting = waitingBudget.RunAsync(() => Task.Delay(1_000));
        await quiet.CancelAsync();
        Assert.Equal("OPERATION_TIMEOUT", await CodeOf(waiting));

        using var typing = new CancellationTokenSource();
        using var budget = new global::E2E.Bidi.Budget(Operation(5_000, typing.Token, typing.Token), "type");
        var sent = budget.RunAsync(() => budget.SendAsync(() => Task.Delay(1_000)));
        await typing.CancelAsync();
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", await CodeOf(sent));
        Assert.Matches(new Regex("timed out"), Assert.Throws<EngineException>(() => budget.Check()).Message);
    }

    [Fact]
    public async Task Reads_an_abort_whose_budget_has_not_ended_as_CANCELLED()
    {
        using var cancelled = new CancellationTokenSource();
        using var budgetEnd = new CancellationTokenSource();
        using var waitingBudget = new global::E2E.Bidi.Budget(
            Operation(5_000, cancelled.Token, budgetEnd.Token),
            "read"
        );
        var waiting = waitingBudget.RunAsync(() => Task.Delay(1_000));
        await cancelled.CancelAsync();
        Assert.Equal("CANCELLED", await CodeOf(waiting));
    }

    [Fact]
    public async Task Keeps_the_first_abort_when_the_other_follows()
    {
        // The budget ended first, then the caller cancelled: still a timeout.
        using var budgetEnd = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(budgetEnd.Token);
        using var timedOut = new global::E2E.Bidi.Budget(Operation(5_000, linked.Token, budgetEnd.Token), "read");
        await budgetEnd.CancelAsync();
        await linked.CancelAsync();
        Assert.Equal("OPERATION_TIMEOUT", await CodeOf(timedOut.RunAsync(() => Task.Delay(1_000))));

        // The caller cancelled first, then the budget ended: still a cancel.
        using var caller = new CancellationTokenSource();
        using var budget2 = new CancellationTokenSource();
        using var linked2 = CancellationTokenSource.CreateLinkedTokenSource(caller.Token, budget2.Token);
        using var cancelled = new global::E2E.Bidi.Budget(Operation(5_000, linked2.Token, budget2.Token), "read");
        await caller.CancelAsync();
        await budget2.CancelAsync();
        Assert.Equal("CANCELLED", await CodeOf(cancelled.RunAsync(() => Task.Delay(1_000))));
    }

    [Fact]
    public async Task Reads_any_other_abort_as_CANCELLED()
    {
        using var cancelled = new CancellationTokenSource();
        using var waitingBudget = new global::E2E.Bidi.Budget(Operation(5_000, cancelled.Token), "read");
        var waiting = waitingBudget.RunAsync(() => Task.Delay(1_000));
        await cancelled.CancelAsync();
        Assert.Equal("CANCELLED", await CodeOf(waiting));
    }
}
