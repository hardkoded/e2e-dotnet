// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectValues;

/// <summary>Ports the message changes of upstream's -0 and NaN fix (e2e-inc/e2e#4459) and undefined fix (e2e-inc/e2e#4478).</summary>
public sealed class ValueFormatTests
{
    [Fact]
    public void ToEqual_prints_minus_zero_and_non_finite_numbers_nested_in_arrays()
    {
        var actual = new { box = new object[] { -0.0, double.NaN } };
        var expected = new { box = new object[] { 0, "NaN" } };
        var error = Assert.Throws<TestException>(() => Expect.That(actual).ToEqual(expected));
        Assert.Contains("-0,", error.Message);
        Assert.Contains("[NaN]", error.Message);
    }

    [Fact]
    public void ToEqual_prints_nested_undefined_as_a_string()
    {
        var actual = new Dictionary<string, object>
        {
            ["id"] = Expect.Undefined,
            ["ids"] = new object[] { Expect.Undefined },
        };
        var expected = new Dictionary<string, object?> { ["id"] = null, ["ids"] = new object?[] { null } };
        var error = Assert.Throws<TestException>(() => Expect.That(actual).ToEqual(expected));
        Assert.Contains("[undefined]", error.Message);
    }
}
