// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace E2E.Tests.WaitAtMost;

/// <summary>Upstream's <c>describe('waitAtMost')</c> (<c>packages/core/tests/unit/wait-at-most.test.ts</c>).</summary>
public sealed class WaitAtMostTests
{
    [Fact]
    public async Task Stops_waiting_on_a_promise_that_never_settles_once_the_time_is_up()
    {
        var started = Stopwatch.StartNew();
        await Internal.Time.WaitAtMost(new TaskCompletionSource().Task, TimeSpan.FromMilliseconds(50));
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Ends_with_the_promise_when_it_settles_first_and_throws_its_rejection()
    {
        await Internal.Time.WaitAtMost(Task.FromResult("done"), TimeSpan.FromSeconds(1));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Internal.Time.WaitAtMost(
                Task.FromException(new InvalidOperationException("store down")),
                TimeSpan.FromSeconds(1)
            )
        );
        Assert.Contains("store down", error.Message);
    }
}
