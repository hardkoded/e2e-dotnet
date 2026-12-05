// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('expect.closeTo')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. Partial (<c>Partial_</c>) for the last it: <see cref="Expect.CloseTo"/> takes a
/// <see cref="double"/>, so a sample that is not a number cannot be passed, and only the digits are refused.
/// </summary>
public sealed class ExpectCloseToTests
{
    [Fact]
    public void Stands_in_for_a_number_inside_the_structural_matchers()
    {
        Expect.That(new { total = 0.1 + 0.2 }).ToEqual(new { total = Expect.CloseTo(0.3) });
        Expect.That(new { total = 0.1 + 0.2 }).ToStrictEqual(new { total = Expect.CloseTo(0.3, 10) });
        Expect.That(new[] { 0.1 + 0.2 }).ToContainEqual(Expect.CloseTo(0.3));
        Expect.That(new { total = 0.31 }).ToMatchObject(new { total = Expect.CloseTo(0.3, 1) });
        Expect.That(new { total = 0.31 }).Not.ToEqual(new { total = Expect.CloseTo(0.3) });
        Expect.That(new { total = "0.3" }).Not.ToEqual(new { total = Expect.CloseTo(0.3) });
        Expect.That(double.PositiveInfinity).ToEqual(Expect.CloseTo(double.PositiveInfinity));
        Expect.That(double.NegativeInfinity).Not.ToEqual(Expect.CloseTo(double.PositiveInfinity));
    }

    [Fact]
    public void Uses_the_rule_of_toBeCloseTo_half_a_unit_of_the_last_digit()
    {
        Expect.That(59.996).ToEqual(Expect.CloseTo(60));
        Expect.That(59.99).Not.ToEqual(Expect.CloseTo(60));
        Expect.That(59.99).ToEqual(Expect.CloseTo(60, 1));
    }

    [Fact]
    public void Reads_as_the_number_and_digits_in_a_failure()
    {
        Fixtures.FailsWith(
            () => Expect.That(new { total = 0.31 }).ToEqual(new { total = Expect.CloseTo(0.3) }),
            "expected {\"total\":0.31} to equal {\"total\":CloseTo 0.3 (2 digits)}"
        );
    }

    [Fact]
    public void Partial_refuses_digits_that_are_not_a_count()
    {
        var error = Assert.Throws<TestException>(() => Expect.CloseTo(1, -1));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Equal("expect.closeTo digits must be a non-negative integer, got -1", error.Message);
    }
}
