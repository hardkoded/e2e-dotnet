// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('resolves')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. Not ported: <c>does not read then once its phase has ended</c> and
/// <c>reads the then of a thenable once</c> (.NET has no thenable and no getter of <c>then</c>; a <see cref="Task"/> is the only promise), <c>toThrow takes a
/// resolved error of another realm</c> (no realms), and the assertion that a failure points <c>at the line of the call</c> in <c>fails on a rejection...</c>
/// (the test reads no serialized source line). <c>takes a thenable, and refuses anything else as a rejected promise</c> is partial (<c>Partial_</c>): only the refusal.
/// <c>resolves toMatchSchema to the schema output</c> is partial: a hand-written <see cref="StandardSchemaV1{TOutput}"/> stands in for Zod.
/// </summary>
public sealed class ResolvesTests
{
    [Fact]
    public async Task Runs_a_value_matcher_on_what_the_promise_resolves_with()
    {
        await Expect.That(Task.FromResult(1)).Resolves.ToBeAsync(1);
        await Expect.That(Task.FromResult(new { a = new[] { 1 } })).Resolves.ToEqualAsync(new { a = new[] { 1 } });
        await Expect.That(Task.FromResult(new Order(1))).Resolves.ToBeInstanceOfAsync<Order>();
        await Expect
            .That(Task.FromResult("paid"))
            .Resolves.ToMatchAsync(new System.Text.RegularExpressions.Regex("^pa"));
        await Expect.That(Task.FromResult(new[] { new { sku = "a" } })).Resolves.ToContainEqualAsync(new { sku = "a" });
        await Fixtures.RejectsWith(Expect.That(Task.FromResult(1)).Resolves.ToBeAsync(2), "expected 1 to be 2");
    }

    [Fact]
    public async Task Negates_the_matcher_before_or_after_resolves_never_the_settling()
    {
        await Expect.That(Task.FromResult(1)).Resolves.Not.ToBeAsync(2);
        await Expect.That(Task.FromResult(1)).Not.Resolves.ToBeAsync(2);
        await Fixtures.RejectsWith(Expect.That(Task.FromResult(1)).Resolves.Not.ToBeAsync(1), "expected 1 not to be 1");
        await Fixtures.RejectsWith(Expect.That(Task.FromResult(1)).Not.Resolves.ToBeAsync(1), "expected 1 not to be 1");
        await Expect.That(Task.FromResult(1)).Resolves.Not.Not.ToBeAsync(1);
        await Fixtures.RejectsWith(
            Expect.That(Task.FromException<int>(new Exception("boom"))).Resolves.Not.ToBeAsync(1),
            "expected the task to resolve, but it rejected with \"Exception: boom\""
        );
    }

    [Fact]
    public async Task Fails_on_a_rejection_with_the_caller_message_and_no_cause()
    {
        var error = await Fixtures.RejectionOf(
            Expect.That(Task.FromException<int>(new Exception("boom")), "the order").Resolves.ToBeAsync(1)
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Equal(
            "the order: expected the task to resolve, but it rejected with \"Exception: boom\"",
            error.Message
        );
        Assert.Null(error.InnerException);
    }

    /// <summary>
    /// Partial: upstream settles the promise, awaits 0 to 7 microtask ticks, then cuts the phase. A microtask tick has no .NET counterpart, and on the
    /// thread pool a call that passed the cancellation guard just before the cut can still run after it, so that order cannot be asserted without a
    /// race. This one cuts the phase at each point it can name: before the task settles, and after the matcher finished (nothing to cancel).
    /// </summary>
    [Fact]
    public async Task Partial_does_not_run_the_matcher_when_its_phase_is_cut_just_after_the_promise_settled()
    {
        // Cut first, settled right after: the guard stops the matcher.
        var scope = new PollScope("the test body");
        var settle = new TaskCompletionSource<Action>();
        var called = false;
        var pending = PollScopes.RunInPollScope(scope, () => Expect.That(settle.Task).Resolves.ToThrowAsync());
        scope.Close();
        settle.SetResult(() => called = true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.False(called);

        // Settled and finished before the cut: the matcher ran, and the cut finds nothing running.
        var finished = new PollScope("the test body");
        await PollScopes.RunInPollScope(finished, () =>
            Expect.That(Task.FromResult<Action>(() => throw new Exception("x"))).Resolves.ToThrowAsync()
        );
        Assert.Null(finished.Close());
    }

    [Fact]
    public async Task Ends_with_the_phase_budget_and_does_not_run_the_matcher_on_a_promise_that_settles_after()
    {
        var scope = new PollScope("the test body");
        var pending = new TaskCompletionSource<Action>();
        var called = false;
        var task = PollScopes.RunInPollScope(scope, () => Expect.That(pending.Task).Resolves.ToThrowAsync());
        scope.Close();
        pending.SetResult(() => called = true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.False(called);
    }

    [Fact]
    public async Task ToThrow_takes_an_error_the_promise_resolved_with_as_in_Jest_and_calls_a_function()
    {
        await Expect.That(Task.FromResult(new PaymentError("card declined"))).Resolves.ToThrowAsync("declined");
        await Expect.That(Task.FromResult<Action>(Fixtures.Declined)).Resolves.ToThrowAsync<PaymentError>();
        await Fixtures.RejectsWith(
            Expect.That(Task.FromResult<Func<int>>(() => 1)).Resolves.ToThrowAsync(),
            "expected the function to throw, but it did not throw"
        );
    }

    [Fact]
    public async Task ToThrow_reads_any_other_resolved_value_as_nothing_thrown_as_in_Jest()
    {
        await Expect.That(Task.FromResult(5)).Resolves.Not.ToThrowAsync();
        await Fixtures.RejectsWith(
            Expect.That(Task.FromResult(5)).Resolves.ToThrowAsync(),
            "expected the task to resolve with an error, but it resolved with 5"
        );
        await Fixtures.RejectsWith(
            Expect.That(Task.FromResult(new Exception("x"))).Resolves.ToThrowAsync("y"),
            "expected the task to resolve with an error with a message containing \"y\", but it resolved with \"Exception: x\""
        );
        await Fixtures.RejectsWith(
            Expect.That(Task.FromResult(new Exception("x"))).Resolves.Not.ToThrowAsync(),
            "expected the task not to resolve with an error, but it resolved with \"Exception: x\""
        );
    }

    [Fact]
    public async Task Partial_resolves_toMatchSchema_to_the_schema_output()
    {
        StandardSchemaV1<int> coerce = value =>
            int.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture), out var number)
                ? StandardSchemaV1Result<int>.Success(number)
                : StandardSchemaV1Result<int>.Failure([new StandardSchemaV1Issue("expected a number")]);
        Assert.Equal(7, await Expect.That(Task.FromResult("7")).Resolves.ToMatchSchemaAsync(coerce));
    }

    [Fact]
    public async Task Partial_refuses_anything_that_is_not_a_task_as_a_rejected_task()
    {
        var error = await Fixtures.RejectionOf(Expect.That(1).Resolves.ToBeAsync(1));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Equal("expect(...).resolves requires a task, got 1", error.Message);
    }
}
