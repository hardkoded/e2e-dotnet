// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('resolves and rejects inside a test')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. The poll scope stands for the phase, as in
/// <c>ExpectPollInAPollScopeTests</c>. <c>ends with the poll read that started it...</c> ends the poll with <c>ToBeAsync</c> in place of <c>toBeUndefined</c>:
/// a C# read cannot return <c>undefined</c>; it is partial for that reason. The last it is partial (<c>Partial_</c>): a hand-written
/// schema stands for Zod, and the soft failures are a <see cref="SoftFailures"/> of their own, as in <c>ExpectSoftToMatchSchemaTests</c>.
/// </summary>
public sealed class ResolvesAndRejectsInsideATestTests
{
    [Fact]
    public async Task Fails_the_phase_that_returned_without_awaiting_at_the_line_of_the_call_and_cancels_it()
    {
        var scope = new PollScope("the test body");
        var never = new TaskCompletionSource<int>().Task;
        var pending = PollScopes.RunInPollScope(scope, () => Expect.That(never).Resolves.ToBeAsync(1));
        var error = scope.Close();
        Assert.Equal("STEP_NOT_AWAITED", error?.Code);
        Assert.Equal(
            "the test body returned before expect(...).resolves.toBe(...) finished; put `await` in front of every expect.poll, resolves, rejects, toPass, and toPassVideoReview matcher",
            error?.Message
        );
        Assert.Contains(
            nameof(ResolvesAndRejectsInsideATestTests),
            string.Join('\n', AbandonedWork.RelocatedStack(error!)!.GetFrames().Select(frame => frame.GetFileName()))
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task Ends_with_the_poll_read_that_started_it_so_a_caught_poll_timeout_leaves_nothing_unawaited()
    {
        var scope = new PollScope("the test body");
        var never = new TaskCompletionSource<int>().Task;
        var polled = PollScopes.RunInPollScope(scope, () => Expect
                .Poll(
                    async () =>
                    {
                        await Expect.That(never).Resolves.ToBeAsync(1);
                        return 0;
                    },
                    new PollOptions { Timeout = TimeSpan.FromMilliseconds(30) }
                )
                .ToBeAsync(0));
        Assert.Equal("ASSERTION_FAILED", (await Fixtures.RejectionOf(polled)).Code);
        var passed = PollScopes.RunInPollScope(scope, () =>
            Expect
                .That(() => Expect.That(never).Rejects.ToThrowAsync())
                .ToPassAsync(new PassOptions { Timeout = TimeSpan.FromMilliseconds(30) })
        );
        Assert.Equal("ASSERTION_FAILED", (await Fixtures.RejectionOf(passed)).Code);
        await Task.Delay(5);
        Assert.Null(scope.Close());
    }

    [Fact]
    public async Task Partial_expect_soft_keeps_a_promised_failure_and_resolves()
    {
        var soft = new SoftFailures();
        SoftValueExpectation<object?> Of(object? value) => new(new ValueExpectation<object?>(value, false, null), soft);
        await Of(Task.FromResult(1)).Resolves.ToBeAsync(2);
        await Of(Task.FromResult(1)).Resolves.Not.ToBeAsync(1);
        await Of(Task.FromResult(1)).Rejects.ToThrowAsync();
        await Of(Task.FromResult(1)).Resolves.ToBeAsync(1);
        var error = soft.Close();
        Assert.Equal(
            [
                "3 soft assertions failed",
                "1. expected 1 to be 2",
                "2. expected 1 not to be 1",
                "3. expected the task to reject, but it resolved with 1",
            ],
            error!.Message.Split('\n').Take(4)
        );
    }
}
