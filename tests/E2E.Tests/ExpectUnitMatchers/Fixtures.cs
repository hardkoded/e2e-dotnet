// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>The helpers and fixtures at the top of upstream's <c>expect-unit-matchers.test.ts</c>: <c>thrownBy</c>, <c>failsWith</c>, <c>rejectsWith</c>, <c>Order</c>, <c>PaymentError</c>, <c>declined</c>.</summary>
internal static class Fixtures
{
    public static TestException ThrownBy(Action run) => Assert.Throws<TestException>(run);

    public static void FailsWith(Action run, string message)
    {
        var error = ThrownBy(run);
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Equal(message, error.Message);
    }

    public static async Task<TestException> RejectionOf(Task promise) =>
        await Assert.ThrowsAsync<TestException>(() => promise);

    public static async Task RejectsWith(Task promise, string message)
    {
        var error = await RejectionOf(promise);
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Equal(message, error.Message);
    }

    public static void Declined() => throw new PaymentError("card declined");
}

internal sealed record Order(int Id);

internal sealed class PaymentError(string message) : Exception(message);
