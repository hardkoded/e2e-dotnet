// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Bidi.Tests.Budget;

/// <summary>
/// Ported from <c>describe('Budget')</c> in upstream's <c>packages/bidi/tests/unit/budget.test.ts</c>. Not ported: <c>reads a timeout abort of
/// its call as OPERATION_TIMEOUT, and one with input sent as ACTION_MAY_HAVE_COMMITTED</c>. Upstream's call carries an abort reason that
/// tells a budget that ran out (<c>isTimeoutReason</c>) from a cancel; a <see cref="CancellationToken"/> carries none, and
/// <c>Budget</c> reads every abort as <c>CANCELLED</c>.
/// </summary>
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
    public async Task Sends_nothing_after_its_timeout_fired_even_while_the_clock_still_reads_before_the_deadline()
    {
        // Timers run on a monotonic clock and the deadline on the wall clock, which can lag the timer by a millisecond.
        var budget = new global::E2E.Bidi.Budget(Operation(20), "type", new FakeTimeProvider());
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
    public async Task Reads_any_other_abort_as_CANCELLED()
    {
        using var cancelled = new CancellationTokenSource();
        var waiting = new global::E2E.Bidi.Budget(Operation(5_000, cancelled.Token), "read").RunAsync(() =>
            Task.Delay(1_000)
        );
        await cancelled.CancelAsync();
        Assert.Equal("CANCELLED", await CodeOf(waiting));
    }
}
