// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Realm;

/// <summary>
/// .NET-only: upstream has no counterpart, because its timers fire in order. The port's hook timer and the attempt budget's deadline are two
/// independent timers, so <c>RealmManager.RunHookAsync</c> waits a moment for the timer when a call the budget cut ends first (issue #2955).
/// </summary>
public sealed class HookTimeoutGraceTests
{
    [Fact]
    public async Task A_caller_cancel_during_the_wait_for_the_timer_stays_a_cancellation()
    {
        using var timedOut = new CancellationTokenSource();
        var calls = 0;

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            RealmManager.RunHookAsync(
                "beforeAll hook",
                () => Task.FromException(new TestException(ErrorSerializer.Cancelled, "operation cancelled")),
                timedOut.Token,
                onTimeout: null,
                // The timeout has elapsed on the first read, and the caller has cancelled by the second, after the wait.
                timeoutElapsed: () => Interlocked.Increment(ref calls) == 1
            )
        );
    }

    [Fact]
    public async Task A_cut_call_ends_as_the_hook_timeout_once_the_timer_fires_in_the_wait()
    {
        using var timedOut = new CancellationTokenSource();
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            RealmManager.RunHookAsync(
                "beforeAll hook",
                async () =>
                {
                    // The cut call fails first, and the timer fires a moment later.
                    _ = Task.Delay(50).ContinueWith(_ => timedOut.Cancel(), TaskScheduler.Default);
                    await Task.Yield();
                    throw new TestException(ErrorSerializer.Cancelled, "operation cancelled");
                },
                timedOut.Token,
                onTimeout: null,
                timeoutElapsed: () => true
            )
        );

        Assert.Equal("TEST_TIMEOUT", failure.Code);
    }
}
