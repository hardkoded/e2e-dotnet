// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.AgentCallOptions;

/// <summary>Upstream: packages/e2e/tests/unit/agent-call-options.test.ts, describe('resolveTimeout').</summary>
public sealed class ResolveTimeoutTests
{
    private static readonly TimeSpan Fallback = TimeSpan.FromSeconds(30);

    [Fact]
    public void Takes_the_fallback_or_a_positive_integer_up_to_the_longest_timer()
    {
        var longest = TimeSpan.FromMilliseconds(int.MaxValue);

        Assert.Equal(Fallback, global::E2E.Agent.ResolveTimeout(null, Fallback));
        Assert.Equal(longest, global::E2E.Agent.ResolveTimeout(longest, Fallback));
    }

    [Fact]
    public void Refuses_a_timeout_no_timer_can_wait_for()
    {
        var tooLong = Assert.Throws<TestException>(() =>
            global::E2E.Agent.ResolveTimeout(TimeSpan.FromMilliseconds(1L + int.MaxValue), Fallback)
        );
        Assert.Equal("INVALID_ARGUMENT", tooLong.Code);
        Assert.Equal("timeout must be at most 2147483647 milliseconds, got 2147483648", tooLong.Message);

        // A TimeSpan is never fractional or infinite in upstream's sense, but InfiniteTimeSpan is negative and refused as zero is.
        foreach (var timeout in new[] { TimeSpan.Zero, TimeSpan.FromMilliseconds(-1), Timeout.InfiniteTimeSpan })
        {
            var error = Assert.Throws<TestException>(() => global::E2E.Agent.ResolveTimeout(timeout, Fallback));
            Assert.Equal("INVALID_ARGUMENT", error.Code);
        }
    }
}
