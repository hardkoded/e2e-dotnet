// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('rejects')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. Not ported: <c>hands the matcher a rejection that is itself a promise</c>
/// (a .NET task rejects with an exception, never with another task).
/// </summary>
public sealed class RejectsTests
{
    private static Task Rejected() => Task.FromException(new PaymentError("card declined"));

    [Fact]
    public async Task Runs_a_value_matcher_on_the_rejection()
    {
        await Expect.That(Rejected()).Rejects.ToBeInstanceOfAsync<PaymentError>();
        await Expect.That(Rejected()).Rejects.ToHavePropertyAsync("Message", "card declined");
        var reason = new Exception("no");
        await Expect.That(Task.FromException(reason)).Rejects.ToBeAsync(reason);
        await Expect.That(Task.FromException(reason)).Rejects.Not.ToBeAsync(new Exception("no"));
        await Expect.That(Task.FromException(reason)).Not.Rejects.ToBeAsync(new Exception("no"));
        await Fixtures.RejectsWith(
            Expect.That(Task.FromException(reason)).Rejects.ToBeAsync(new Exception("yes")),
            "expected \"Exception: no\" to be \"Exception: yes\""
        );
    }

    [Fact]
    public async Task ToThrow_checks_the_rejection_without_calling_it()
    {
        await Expect.That(Rejected()).Rejects.ToThrowAsync();
        await Expect.That(Rejected()).Rejects.ToThrowAsync("declined");
        await Expect.That(Rejected()).Rejects.ToThrowAsync(new System.Text.RegularExpressions.Regex("^card"));
        await Expect.That(Rejected()).Rejects.ToThrowAsync<PaymentError>();
        await Expect.That(Rejected()).Rejects.ToThrowAsync(new Exception("card declined"));
        await Expect.That(Rejected()).Rejects.Not.ToThrowAsync<InvalidOperationException>();
        await Fixtures.RejectsWith(
            Expect.That(Rejected()).Rejects.ToThrowAsync("expired"),
            "expected the task to reject with an error with a message containing \"expired\", but it rejected with \"PaymentError: card declined\""
        );
        await Fixtures.RejectsWith(
            Expect.That(Rejected()).Rejects.Not.ToThrowAsync(),
            "expected the task not to reject, but it rejected with \"PaymentError: card declined\""
        );
    }

    [Fact]
    public async Task Fails_on_a_promise_that_resolves_negated_too()
    {
        await Fixtures.RejectsWith(
            Expect.That(Task.FromResult(1)).Rejects.ToThrowAsync(),
            "expected the task to reject, but it resolved with 1"
        );
        await Fixtures.RejectsWith(
            Expect.That(Task.FromResult(1), "the charge").Rejects.Not.ToBeAsync(2),
            "the charge: expected the task to reject, but it resolved with 1"
        );
    }
}
