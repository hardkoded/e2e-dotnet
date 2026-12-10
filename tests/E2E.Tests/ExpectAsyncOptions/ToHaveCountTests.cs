// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.ExpectAsyncOptions.Banner;

namespace E2E.Tests.ExpectAsyncOptions;

/// <summary>
/// <c>describe('toHaveCount')</c> of upstream's <c>expect-async-options.test.ts</c>, ported in part (<c>Partial_</c>): a count is
/// an <c>int</c>, so <c>undefined</c> and a string count cannot be passed; a negative count is refused, negated too.
/// </summary>
public sealed class ToHaveCountTests
{
    [Fact]
    public void Partial_Refuses_a_count_that_is_not_a_non_negative_integer_negated_too()
    {
        var refused = Assert.Throws<TestException>(new Action(() => _ = At("banner").Not.ToHaveCountAsync(-1)));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal("expect.not.toHaveCount count must be a non-negative integer", refused.Message);

        var positive = Assert.Throws<TestException>(new Action(() => _ = At("banner").ToHaveCountAsync(-1)));
        Assert.Equal("INVALID_ARGUMENT", positive.Code);
        Assert.Equal("expect.toHaveCount count must be a non-negative integer", positive.Message);
    }
}
