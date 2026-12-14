// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// One operation's budget, as core's <see cref="CallBudget"/> keeps it, with this engine's failure translation. Port of upstream's
/// <c>Budget</c> in <c>budget.ts</c>.
/// </summary>
public sealed class Budget(OperationContext operation, string label, TimeProvider? clock = null)
    : CallBudget(operation, label, ElectronErrors.Translate, clock)
{
    /// <summary>
    /// Sends one input as <see cref="CallBudget.SendAsync{T}(Func{Task{T}})"/> does, but when <paramref name="refused"/> says its answer is a
    /// refusal that reached nothing, leaves the budget as it was before, so a later timeout in a retry is not reported as one that
    /// may have committed. Upstream's <c>sendUnlessRefused</c>.
    /// </summary>
    public async Task<T> SendUnlessRefusedAsync<T>(Func<Task<T>> input, Func<T, bool> refused)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(refused);
        var before = Sent;
        var answer = await SendAsync(input).ConfigureAwait(false);
        if (refused(answer) && !before)
        {
            Withdraw();
        }

        return answer;
    }
}

/// <summary>
/// The free functions of <c>budget.ts</c> (<c>withBudget</c>, <c>answerWithin</c>). .NET-only holder name: C# has no free functions.
/// </summary>
public static class Budgets
{
    /// <summary>Runs <paramref name="work"/> on a budget of the operation's own. Upstream's <c>withBudget</c>.</summary>
    public static async Task<T> WithBudgetAsync<T>(
        OperationContext operation,
        string label,
        Func<Budget, Task<T>> work,
        TimeProvider? clock = null
    )
    {
        using var budget = new Budget(operation, label, clock);
        return await budget.RunAsync(() => work(budget)).ConfigureAwait(false);
    }

    /// <inheritdoc cref="WithBudgetAsync{T}(OperationContext, string, Func{Budget, Task{T}}, TimeProvider?)"/>
    public static async Task WithBudgetAsync(
        OperationContext operation,
        string label,
        Func<Budget, Task> work,
        TimeProvider? clock = null
    )
    {
        using var budget = new Budget(operation, label, clock);
        await budget.RunAsync(() => work(budget)).ConfigureAwait(false);
    }

    /// <summary>
    /// A task's answer, or <c>default</c> when it fails or takes longer than <paramref name="timeout"/>: for a question the caller can do
    /// without. Upstream's <c>answerWithin</c>.
    /// </summary>
    /// <param name="pending">The question.</param>
    /// <param name="timeout">How long it gets, at least 1 ms.</param>
    /// <param name="clock">.NET-only: the clock the timeout reads, so a test can drive it. Default: the system's.</param>
    public static async Task<T?> AnswerWithinAsync<T>(Task<T> pending, TimeSpan timeout, TimeProvider? clock = null)
    {
        try
        {
            using var timer = new CancellationTokenSource();
            var expired = Task.Delay(
                timeout > TimeSpan.FromMilliseconds(1) ? timeout : TimeSpan.FromMilliseconds(1),
                clock ?? TimeProvider.System,
                timer.Token
            );
            try
            {
                if (await Task.WhenAny(pending, expired).ConfigureAwait(false) == expired)
                {
                    // The question stays unanswered: its late failure is absorbed.
                    _ = pending.ContinueWith(
                        static task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
                    return default;
                }
            }
            finally
            {
                await timer.CancelAsync().ConfigureAwait(false);
            }

            return await pending.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's answerWithin answers undefined for any failure.
        catch (Exception)
#pragma warning restore CA1031
        {
            return default;
        }
    }
}
