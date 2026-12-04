// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace E2E;

/// <summary>
/// <c>expect.closeTo</c> of upstream's <c>close-to.ts</c>: a number within <c>digits</c> decimal digits of <c>expected</c>, wherever
/// <c>ToEqual</c> rules compare. Also holds the closeness rule that <see cref="ValueExpectation{T}.ToBeCloseTo(double, int)"/> shares.
/// </summary>
internal sealed class CloseTo : AsymmetricMatcher
{
    private readonly double _expected;
    private readonly int _digits;

    public CloseTo(double expected, int digits = 2)
    {
        if (!ValidDigits(digits))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "expect.closeTo digits must be a non-negative integer, got "
                    + digits.ToString(CultureInfo.InvariantCulture)
            );
        }

        _expected = expected;
        _digits = digits;
    }

    /// <summary>
    /// Jest's rule: the difference must be under half a unit of the last kept digit, so 2 digits around 60 accepts 59.996 and rejects 59.99.
    /// Infinite values are close only when they are the same infinity.
    /// </summary>
    public static bool IsCloseTo(double actual, double expected, int digits) =>
        actual == expected
        || double.IsFinite(actual)
            && double.IsFinite(expected)
            && Math.Abs(actual - expected) < Math.Pow(10, -digits) / 2;

    public static bool ValidDigits(int digits) => digits >= 0;

    public override bool AsymmetricMatch(object? other) =>
        ValueEquality.IsNumber(other)
        && IsCloseTo(Convert.ToDouble(other, CultureInfo.InvariantCulture), _expected, _digits);

    public override string ToString() => "CloseTo";

    internal override string Describe() =>
        $"CloseTo {ValueFormat.Number(_expected)} ({_digits.ToString(CultureInfo.InvariantCulture)} digits)";
}
