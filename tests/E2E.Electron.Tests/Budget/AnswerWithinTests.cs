// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Budget;

/// <summary>Ported from <c>describe('answerWithin')</c> in upstream's <c>packages/electron/tests/unit/budget.test.ts</c>.</summary>
public sealed class AnswerWithinTests
{
    [Fact]
    public async Task Answers_undefined_for_a_failure_or_a_late_answer_and_the_value_otherwise()
    {
        Assert.Equal(7, await Budgets.AnswerWithinAsync(Task.FromResult((int?)7), TimeSpan.FromMilliseconds(50)));
        Assert.Null(
            await Budgets.AnswerWithinAsync(
                Task.FromException<int?>(new InvalidOperationException("gone")),
                TimeSpan.FromMilliseconds(50)
            )
        );
        Assert.Null(
            await Budgets.AnswerWithinAsync(
                Task.Delay(200).ContinueWith(_ => (int?)7, TaskScheduler.Default),
                TimeSpan.FromMilliseconds(10)
            )
        );
    }
}
