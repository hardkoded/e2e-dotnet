// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('toStrictEqual')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. Not ported: <c>tells an array hole from undefined, where
/// toEqual does not</c> (a .NET array has no holes), and the one-line print of <c>prints on one line, with an asymmetric matcher as its description</c> is
/// ported as a JSON print (see <see cref="Fixtures"/>), because .NET has no <c>util.inspect</c> to print with.
/// </summary>
public sealed class ToStrictEqualTests
{
    [Fact]
    public void Passes_on_the_same_structure_and_class()
    {
        Expect
            .That(new { a = new object[] { 1, new { b = 2 } } })
            .ToStrictEqual(new { a = new object[] { 1, new { b = 2 } } });
        Expect.That(new Order(1)).ToStrictEqual(new Order(1));
        Expect.That(new { id = 1 }).ToStrictEqual(new { id = Expect.Any(typeof(int)) });
        Expect.That(new { id = 1 }).Not.ToStrictEqual(new { id = 2 });
    }

    [Fact]
    public void Tells_an_undefined_property_from_a_missing_one_where_toEqual_does_not()
    {
        var withUndefined = new { a = 1, b = Expect.Undefined };
        var without = new { a = 1 };
        Expect.That(withUndefined).ToEqual(without);
        Fixtures.FailsWith(
            () => Expect.That(withUndefined).ToStrictEqual(without),
            "expected {\"a\":1,\"b\":undefined} to strictly equal {\"a\":1}"
        );
        Expect.That(withUndefined).Not.ToStrictEqual(without);
    }

    [Fact]
    public void Prints_on_one_line_with_an_asymmetric_matcher_as_its_description()
    {
        Fixtures.FailsWith(
            () => Expect.That(new[] { 1, 2, 3, 4, 5, 6, 7, 8 }).ToStrictEqual(new[] { 1 }),
            "expected [1,2,3,4,5,6,7,8] to strictly equal [1]"
        );
        Fixtures.FailsWith(
            () =>
                Expect
                    .That(new { id = "a", lines = new[] { 1.0 } })
                    .ToStrictEqual(new { id = Expect.Any(typeof(int)), lines = new[] { Expect.CloseTo(1) } }),
            "expected {\"id\":\"a\",\"lines\":[1]} to strictly equal {\"id\":Any<Int32>,\"lines\":[CloseTo 1 (2 digits)]}"
        );
    }

    [Fact]
    public void Compares_class_types_where_toEqual_does_not()
    {
        Expect.That(new Order(1)).ToEqual(new { Id = 1 });
        Fixtures.FailsWith(
            () => Expect.That(new Order(1)).ToStrictEqual(new { Id = 1 }),
            "expected Order {\"Id\":1} to strictly equal {\"Id\":1}"
        );
        Fixtures.FailsWith(
            () => Expect.That(new { Id = 1 }).Not.ToStrictEqual(new { Id = 1 }),
            "expected {\"Id\":1} not to strictly equal {\"Id\":1}"
        );
    }
}
