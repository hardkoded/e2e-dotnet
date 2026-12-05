// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.ExpectUnitMatchers;

/// <summary>
/// <c>describe('resolves and rejects inside a test')</c> of upstream's <c>expect-unit-matchers.test.ts</c>. The poll scope stands for the phase, as in
/// <c>ExpectPollInAPollScopeTests</c>. <c>ends with the poll read that started it...</c> is not ported: the port's <c>expect.poll</c> takes only
/// <c>ToBeAsync</c> and <c>ToSatisfyAsync</c> and has no poll read signal (hardkoded/e2e-dotnet#2892). The last it is partial (<c>Partial_</c>): a hand-written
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
            "the test body returned before expect(...).resolves.toBe(...) finished; put `await` in front of every expect.poll, resolves, rejects, and toPass matcher",
            error?.Message
        );
        Assert.Contains(
            nameof(ResolvesAndRejectsInsideATestTests),
            string.Join('\n', AbandonedWork.RelocatedStack(error!)!.GetFrames().Select(frame => frame.GetFileName()))
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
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
