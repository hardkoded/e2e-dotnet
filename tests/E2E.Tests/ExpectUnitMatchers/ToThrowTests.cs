// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('toThrow')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. Not ported: <c>takes a RegExp of another realm</c> (no realms in .NET),
/// <c>refuses an argument that is no class before the call, so when nothing throws too</c> (a <see cref="Type"/> parameter takes only a type).
/// <c>lets test.skip() inside the function skip the test</c> runs against a skip exception the published attempt recognizes (upstream recognizes
/// it by a brand on the value). <c>a RegExp tests the message, the same way on every call</c> is partial (<c>Partial_</c>): a
/// .NET <see cref="Regex"/> keeps no <c>lastIndex</c>, so there is no global or sticky flag to repeat. <c>refuses a value that is not a function, and an expectation of
/// no known kind</c> is partial too: the expectation of no known kind cannot be passed to a typed overload. <c>points an async function at rejects</c> is partial:
/// there is no unhandled-rejection event to listen to, so it checks the task's failure is observed instead. Not ported: the
/// ArrayBuffer cause rows of <c>an error compares its message and its cause chain, not its class</c> and
/// <c>a cause that is not an error compares by toEqual rules, null is no cause, and a loop ends</c> (an <c>InnerException</c> is always an exception, so bytes cannot be a cause).
/// </summary>
public sealed class ToThrowTests
{
    private static Action Throwing(Exception error) => () => throw error;

    [Fact]
    public void Passes_when_the_function_throws_anything_and_fails_when_it_returns()
    {
        Expect.That(Fixtures.Declined).ToThrow();
        Expect.That(Throwing(new InvalidOperationException("a string"))).ToThrow();
        Expect.That(() => 1).Not.ToThrow();
        Fixtures.FailsWith(
            () => Expect.That(() => 1).ToThrow(),
            "expected the function to throw, but it did not throw"
        );
        Fixtures.FailsWith(
            () => Expect.That(Fixtures.Declined).Not.ToThrow(),
            "expected the function not to throw, but it threw \"PaymentError: card declined\""
        );
    }

    [Fact]
    public void A_string_is_a_substring_of_the_message()
    {
        Expect.That(Fixtures.Declined).ToThrow("declined");
        Expect.That(Fixtures.Declined).Not.ToThrow("expired");
        Expect.That(Throwing(new Exception("plain text"))).ToThrow("plain");
        Fixtures.FailsWith(
            () => Expect.That(Fixtures.Declined).ToThrow("expired"),
            "expected the function to throw an error with a message containing \"expired\", but it threw \"PaymentError: card declined\""
        );
        Fixtures.FailsWith(
            () => Expect.That(() => 1).ToThrow("expired"),
            "expected the function to throw an error with a message containing \"expired\", but it did not throw"
        );
        Fixtures.FailsWith(
            () => Expect.That(Fixtures.Declined).Not.ToThrow("card"),
            "expected the function not to throw an error with a message containing \"card\", but it threw \"PaymentError: card declined\""
        );
    }

    [Fact]
    public void Partial_a_RegExp_tests_the_message()
    {
        Expect.That(Fixtures.Declined).ToThrow(new Regex("declined"));
        Expect.That(Fixtures.Declined).Not.ToThrow(new Regex("^declined"));
        Fixtures.FailsWith(
            () => Expect.That(Fixtures.Declined).ToThrow(new Regex("expired", RegexOptions.IgnoreCase)),
            "expected the function to throw an error with a message matching /expired/, but it threw \"PaymentError: card declined\""
        );
    }

    [Fact]
    public void A_class_is_an_instanceof_check()
    {
        Expect.That(Fixtures.Declined).ToThrow<PaymentError>();
        Expect.That(Fixtures.Declined).ToThrow<Exception>();
        Expect.That(Fixtures.Declined).Not.ToThrow<InvalidOperationException>();
        Fixtures.FailsWith(
            () => Expect.That(Fixtures.Declined).ToThrow<InvalidOperationException>(),
            "expected the function to throw an instance of InvalidOperationException, but it threw \"PaymentError: card declined\""
        );
    }

    [Fact]
    public void An_error_compares_its_message_and_its_cause_chain_not_its_class()
    {
        Expect.That(Fixtures.Declined).ToThrow(new Exception("card declined"));
        Expect.That(Fixtures.Declined).Not.ToThrow(new Exception("card"));
        var withCause = Throwing(new Exception("checkout failed", new Exception("card declined")));
        Expect.That(withCause).ToThrow(new Exception("checkout failed", new Exception("card declined")));
        Expect.That(withCause).Not.ToThrow(new Exception("checkout failed", new Exception("timeout")));
        Expect.That(withCause).Not.ToThrow(new Exception("checkout failed"));
        Fixtures.FailsWith(
            () => Expect.That(Fixtures.Declined).ToThrow(new Exception("card")),
            "expected the function to throw an error with the message \"card\", but it threw \"PaymentError: card declined\""
        );
    }

    [Fact]
    public void A_cause_that_is_not_an_error_compares_by_message_and_a_missing_cause_is_no_cause()
    {
        Expect
            .That(Throwing(new Exception("o", new Exception("401"))))
            .ToThrow(new Exception("o", new Exception("401")));
        Expect.That(Throwing(new Exception("o"))).ToThrow(new Exception("o"));
        Expect.That(Throwing(new Exception("o"))).Not.ToThrow(new Exception("o", new Exception("1")));
    }

    [Fact]
    public void A_failure_on_the_cause_alone_shows_both_causes()
    {
        var refused = Throwing(new Exception("fetch failed", new Exception("connect ECONNREFUSED")));
        Fixtures.FailsWith(
            () => Expect.That(refused).ToThrow(new Exception("fetch failed")),
            "expected the function to throw an error with the message \"fetch failed\", but it threw \"Exception: fetch failed\""
        );
        Fixtures.FailsWith(
            () => Expect.That(refused).ToThrow(new Exception("fetch failed", new Exception("timeout"))),
            "expected the function to throw an error with the message \"fetch failed\" and the cause \"Exception: timeout\", but it threw \"Exception: fetch failed\""
        );
    }

    private sealed class FeatureUnavailable(string reason) : Exception(reason);

    [Fact]
    public async Task Lets_test_skip_inside_the_function_skip_the_test()
    {
        var skip = new FeatureUnavailable("feature unavailable");
        using var published = Attempts.PublishAttempt(
            new PublishedAttempt { AttemptId = "a", IsRuntimeSkip = thrown => ReferenceEquals(thrown, skip) }
        );
        Action skipping = () => throw skip;
        Assert.Same(skip, Assert.Throws<FeatureUnavailable>(() => Expect.That(skipping).ToThrow()));
        Assert.Same(skip, Assert.Throws<FeatureUnavailable>(() => Expect.That(skipping).Not.ToThrow()));
        Assert.Same(
            skip,
            await Assert.ThrowsAsync<FeatureUnavailable>(() =>
                Expect.That(Task.FromException(skip)).Rejects.ToThrowAsync()
            )
        );
        Assert.Same(
            skip,
            await Assert.ThrowsAsync<FeatureUnavailable>(() =>
                Expect.That(Task.FromException<int>(skip)).Resolves.ToBeAsync(1)
            )
        );
    }

    [Fact]
    public async Task An_asymmetric_matcher_is_asked_about_the_thrown_value_collection_entries_included()
    {
        var invalid = new InvalidFormException(
            new HashSet<string> { "email" },
            new Dictionary<string, string> { ["email"] = "required" }
        );
        Action submit = () => throw invalid;
        Expect.That(submit).ToThrow(Expect.ObjectContaining(new { fields = new HashSet<string> { "email" } }));
        Expect.That(submit).Not.ToThrow(Expect.ObjectContaining(new { fields = new HashSet<string> { "name" } }));
        await Expect
            .That(Task.FromException(invalid))
            .Rejects.Not.ToThrowAsync(
                Expect.ObjectContaining(new { codes = new Dictionary<string, string> { ["email"] = "invalid" } })
            );

        var coded = Throwing(new CodedException("no", "E_DECLINED"));
        Expect.That(coded).ToThrow(Expect.ObjectContaining(new { code = "E_DECLINED" }));
        Fixtures.FailsWith(
            () => Expect.That(coded).ToThrow(Expect.ObjectContaining(new { code = "E_OTHER" })),
            "expected the function to throw a value matching ObjectContaining {\"code\":\"E_OTHER\"}, but it threw \"CodedException: no\""
        );
        var withBuffer = Throwing(new BufferException(new byte[] { 1, 2 }));
        Expect
            .That(withBuffer)
            .ToThrow(Expect.ObjectContaining(new { bytes = (ReadOnlyMemory<byte>)new byte[] { 1, 2 } }));
        Expect
            .That(withBuffer)
            .Not.ToThrow(Expect.ObjectContaining(new { bytes = (ReadOnlyMemory<byte>)new byte[] { 1, 3 } }));
        Expect.That(coded).ToThrow(Expect.Any(typeof(Exception)));
        Fixtures.FailsWith(
            () => Expect.That(coded).ToThrow(Expect.Any(typeof(InvalidOperationException))),
            "expected the function to throw a value matching Any<InvalidOperationException>, but it threw \"CodedException: no\""
        );
    }

    private sealed class InvalidFormException(HashSet<string> fields, Dictionary<string, string> codes)
        : Exception("invalid form")
    {
        public HashSet<string> Fields { get; } = fields;

        public Dictionary<string, string> Codes { get; } = codes;
    }

    private sealed class BufferException(ReadOnlyMemory<byte> bytes) : Exception("thrown bytes")
    {
        public ReadOnlyMemory<byte> Bytes { get; } = bytes;
    }

    private sealed class CodedException(string message, string code) : Exception(message)
    {
        public string Code { get; } = code;
    }

    [Fact]
    public void Calls_the_function_once()
    {
        var calls = 0;
        Expect
            .That<Action>(() =>
            {
                calls++;
                throw new Exception("x");
            })
            .ToThrow("x");
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Partial_points_an_async_function_at_rejects_and_observes_its_failure_negated_too()
    {
        Func<Task> failing = async () =>
        {
            await Task.Yield();
            Fixtures.Declined();
        };
        Fixtures.FailsWith(
            () => Expect.That(failing).ToThrow(),
            "expected the function to throw, but it returned a task; for an async function use `await Expect.That(task).Rejects.ToThrowAsync()`"
        );
        Expect.That(failing).Not.ToThrow();
        await Task.Delay(20);
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    [Fact]
    public void Refuses_a_value_that_is_not_a_function()
    {
        Fixtures.FailsWith(() => Expect.That(1).ToThrow(), "toThrow requires a function, got 1");
        Fixtures.FailsWith(
            () => Expect.That(new Exception("x")).Not.ToThrow(),
            "toThrow requires a function, got \"Exception: x\""
        );
    }

    [Fact]
    public void Carries_the_caller_message()
    {
        Fixtures.FailsWith(
            () => Expect.That(() => 1, "the parser").ToThrow(),
            "the parser: expected the function to throw, but it did not throw"
        );
    }
}
