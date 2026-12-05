// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary><c>describe('the new matchers under expect.poll')</c> of upstream's <c>expect-unit-matchers.test.ts</c>.</summary>
public sealed class TheNewMatchersUnderExpectPollTests
{
    [Fact]
    public async Task Re_reads_until_a_strict_or_instance_matcher_holds()
    {
        var reads = 0;
        object Read() => ++reads < 3 ? new { id = 1, note = Expect.Undefined } : new { id = 1 };
        await Expect
            .Poll(Read, new PollOptions { Intervals = [TimeSpan.FromMilliseconds(1)] })
            .ToStrictEqualAsync(new { id = 1 });
        Assert.Equal(3, reads);
        await Expect
            .Poll(() => new[] { new { sku = "a" } }, new PollOptions { Intervals = [TimeSpan.FromMilliseconds(1)] })
            .ToContainEqualAsync(new { sku = "a" });
        await Expect
            .Poll(() => new Order(1), new PollOptions { Intervals = [TimeSpan.FromMilliseconds(1)] })
            .ToBeInstanceOfAsync<Order>();
    }
}
