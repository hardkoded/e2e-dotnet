// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Engine;

namespace E2E.Tests.EngineGuards;

/// <summary>
/// <c>describe('raceAbort')</c> of upstream <c>engine-guards.test.ts</c>: <c>raceAbort</c> never dispatches cancelled work and
/// never leaks the rejection of work it abandoned.
/// </summary>
public sealed class RaceAbortTests
{
    [Fact]
    public async Task Refuses_an_already_aborted_signal_before_dispatching_the_work()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var ran = false;

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            Timing.RaceAbortAsync(
                () =>
                {
                    ran = true;
                    return Task.FromResult("ran");
                },
                cancel.Token,
                "call"
            )
        );

        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal("call cancelled", error.Message);
        Assert.False(error.Retryable);
        Assert.False(ran);
    }

    // Partial of upstream's "keeps an abort with a timeout reason an OPERATION_TIMEOUT, and a bare abort a cancellation": a .NET token has no abort
    // reason, so the timeout is the call's TimeoutSignal. Not ported: the timeout reason from another copy of the contract and the standard
    // AbortSignal.timeout() (a DOMException), which have no .NET counterpart.
    [Fact]
    public async Task Partial_Keeps_an_abort_with_a_timeout_signal_an_OPERATION_TIMEOUT_and_a_bare_abort_a_cancellation()
    {
        static Task<string> Pending() => new TaskCompletionSource<string>().Task;

        using var abort = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource();
        var raced = Timing.RaceAbortAsync(Pending, abort.Token, "call", timeout.Token);
        await timeout.CancelAsync();
        await abort.CancelAsync();

        var timedOut = await Assert.ThrowsAsync<EngineException>(() => raced);
        Assert.Equal("OPERATION_TIMEOUT", timedOut.Code);
        Assert.Equal("call timed out", timedOut.Message);
        Assert.False(timedOut.Retryable);
        var dispatched = await Assert.ThrowsAsync<EngineException>(() =>
            Timing.RaceAbortAsync(Pending, abort.Token, "call", timeout.Token)
        );
        Assert.Equal("OPERATION_TIMEOUT", dispatched.Code);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var bare = await Assert.ThrowsAsync<EngineException>(() =>
            Timing.RaceAbortAsync(Pending, cancelled.Token, "call")
        );
        Assert.Equal("CANCELLED", bare.Code);
        Assert.Equal("call cancelled", bare.Message);
    }

    [Fact]
    public async Task Abandons_pending_work_at_abort_and_absorbs_its_late_rejection()
    {
        var unobserved = new List<Exception>();
        void Record(object? sender, UnobservedTaskExceptionEventArgs args)
        {
            lock (unobserved)
            {
                unobserved.AddRange(args.Exception.InnerExceptions.Where(failure => failure.Message == "late"));
            }
        }

        TaskScheduler.UnobservedTaskException += Record;
        try
        {
            Assert.Equal("CANCELLED", await AbandonThenFailLate());
            Collect();
            lock (unobserved)
            {
                Assert.Empty(unobserved);
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Record;
        }
    }

    // Keeps the abandoned task out of the test's own state machine: once this returns, only a string is left, so nothing but
    // Timing can still reach the faulted task and the collection below finalizes it if its failure was never observed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<string> AbandonThenFailLate()
    {
        using var cancel = new CancellationTokenSource();
        var abandoned = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var raced = Timing.RaceAbortAsync(() => abandoned.Task, cancel.Token, "call");
        await cancel.CancelAsync();
        var code = (await Assert.ThrowsAsync<EngineException>(() => raced)).Code;
        abandoned.SetException(new InvalidOperationException("late"));
        await Task.Yield();
        return code;
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
