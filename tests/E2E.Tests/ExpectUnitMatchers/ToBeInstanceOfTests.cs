// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('toBeInstanceOf')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. Not ported: <c>asks a class with its own Symbol.hasInstance about the
/// value only</c>, <c>refuses a function whose Symbol.hasInstance is not callable</c>, and <c>refuses an argument that is not a class</c> (.NET has no
/// <c>Symbol.hasInstance</c>, and a <see cref="Type"/> parameter takes only a type).
/// </summary>
public sealed class ToBeInstanceOfTests
{
    [Fact]
    public void Checks_instanceof_subclasses_included()
    {
        Expect.That(new PaymentError("x")).ToBeInstanceOf<PaymentError>();
        Expect.That(new PaymentError("x")).ToBeInstanceOf<Exception>();
        Expect.That(new Order(1)).Not.ToBeInstanceOf<Exception>();
        Expect.That(1).Not.ToBeInstanceOf<string>();
    }

    [Fact]
    public void Fails_with_the_value_and_the_class_name()
    {
        Fixtures.FailsWith(
            () => Expect.That(new Order(1)).ToBeInstanceOf<Exception>(),
            "expected Order {\"Id\":1} to be an instance of Exception"
        );
        Fixtures.FailsWith(
            () => Expect.That(new Order(1)).Not.ToBeInstanceOf(typeof(Order)),
            "expected Order {\"Id\":1} not to be an instance of Order"
        );
        Fixtures.FailsWith(
            () => Expect.That<object?>(null).ToBeInstanceOf<Order>(),
            "expected null to be an instance of Order"
        );
    }
}
