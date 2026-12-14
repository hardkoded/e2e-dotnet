// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Bidi;

/// <summary>
/// One call's budget, as core's <see cref="CallBudget"/> keeps it, with this engine's failure translation and the input window a page
/// library call reads. Port of upstream's <c>Budget</c> in <c>packages/bidi/src/budget.ts</c>.
/// </summary>
internal sealed class Budget(OperationContext call, string label, TimeProvider? clock = null)
    : CallBudget(call, label, BidiErrors.Translate, clock)
{
    /// <summary>
    /// Sends one input as <see cref="CallBudget.SendAsync{T}(Func{Task{T}})"/> does. A page call inside may wait for the page library's
    /// install first: the window lets it see the operation end meanwhile, and holds the input as not sent until the call goes out.
    /// </summary>
    public override Task<T> SendAsync<T>(Func<Task<T>> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var earlier = Sent;
        var starting = true;
        var window = new SendWindow(this, () => !starting || earlier ? static () => { } : Withdraw());
        try
        {
            return base.SendAsync(() => InputWindows.WithInputWindow(window, input));
        }
        finally
        {
            starting = false;
        }
    }

    private sealed class SendWindow(Budget budget, Func<Action> hold) : IInputWindow
    {
        public void Check() => budget.Check();

        public Action Hold() => hold();
    }
}

/// <summary>
/// The free functions of <c>budget.ts</c> (<c>withBudget</c>, <c>answerOr</c>, <c>answerWithin</c>). .NET-only holder name: C# has no free
/// functions.
/// </summary>
internal static class Budgets
{
    /// <summary>Runs <paramref name="work"/> on a budget of the operation's own. Upstream's <c>withBudget</c>.</summary>
    public static async Task<T> WithBudgetAsync<T>(
        OperationContext operation,
        string label,
        Func<Budget, Task<T>> work,
        TimeProvider? clock = null
    )
    {
        ArgumentNullException.ThrowIfNull(work);
        using var budget = new Budget(operation, label, clock);
        return await budget.RunAsync(() => work(budget)).ConfigureAwait(false);
    }

    /// <summary>A task's answer, or <paramref name="late"/> when it takes longer than <paramref name="timeout"/>. Its failure is the caller's to read. Upstream's <c>answerOr</c>.</summary>
    public static async Task<T> AnswerOrAsync<T>(Task<T> pending, TimeSpan timeout, T late)
    {
        ArgumentNullException.ThrowIfNull(pending);
        var unanswered = new TimeoutException("no answer in time");
        try
        {
            return await Time.WithTimeout(pending, AtLeastOneMillisecond(timeout), () => unanswered)
                .ConfigureAwait(false);
        }
        catch (TimeoutException cause) when (ReferenceEquals(cause, unanswered))
        {
            return late;
        }
    }

    /// <summary>
    /// A task's answer, or null when it fails or takes longer than <paramref name="timeout"/>: for a question the caller can do without. A
    /// cancel is not a failure to answer, and surfaces. Upstream's <c>answerWithin</c>.
    /// </summary>
    public static async Task<T?> AnswerWithinAsync<T>(Task<T> pending, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(pending);
        try
        {
            return await Time.WithTimeout(pending, AtLeastOneMillisecond(timeout), static () =>
                    new TimeoutException("no answer in time")
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure: a question the caller can do without.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return default;
        }
    }

    private static TimeSpan AtLeastOneMillisecond(TimeSpan timeout) =>
        timeout < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : timeout;
}
