// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Script;

namespace E2E.Bidi;

/// <summary>
/// A move through a tab's history, and the wait for the entry it went to. The browser can answer the command while the document being left
/// still says <c>complete</c>, so that document is marked first: the traversal happened once a document without the mark shows, or a
/// <c>popstate</c> in the marked one says it moved to an entry of its own, which can have the same URL. Port of upstream's
/// <c>packages/bidi/src/history.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class History
{
    /// <summary>The sandbox a history traversal marks the document it leaves in, where the page does not see the mark. Upstream's <c>TRAVERSAL_SANDBOX</c>.</summary>
    private const string TraversalSandbox = "e2e-traversal";

    /// <summary>Marks the document a traversal leaves: another document has no mark, and a traversal inside this one replaces it. Upstream's <c>MARK_DOCUMENT</c>.</summary>
    private const string MarkDocument =
        "(mark) => { globalThis.e2eTraversal = mark; addEventListener('popstate', () => { globalThis.e2eTraversal = 'popped'; }, { once: true }); }";

    /// <summary><c>here</c> while the marked document shows the entry it was marked on, else the readiness of the document that shows. Upstream's <c>TRAVERSAL_STATE</c>.</summary>
    private const string TraversalState = "(mark) => (globalThis.e2eTraversal === mark ? 'here' : document.readyState)";

    /// <summary>
    /// Moves the tab <paramref name="delta"/> entries through its history and waits until it shows the entry it went to, loaded. Every read is
    /// bounded by the budget, so a reply that never comes holds the tab no longer than the operation. <paramref name="driver"/> is asked for
    /// each command, so a browser that went away says so. Upstream's <c>traverseHistory</c>.
    /// </summary>
    public static async Task TraverseHistoryAsync(Func<BiDiDriver> driver, Tab tab, int delta, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(budget);
        var mark = Guid.NewGuid().ToString();
        var signal = budget.Call.Signal;
        await Time.WithTimeout(InSandboxAsync(driver, tab, MarkDocument, mark, signal), Remaining(budget), () =>
                new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "the tab did not answer before its history was traversed",
                    false
                )
            )
            .ConfigureAwait(false);
        try
        {
            await budget
                .SendAsync(() =>
                    driver()
                        .BrowsingContext.TraverseHistoryAsync(
                            new TraverseHistoryCommandParameters(tab.Context, delta),
                            null,
                            signal
                        )
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
            when (cause is not OperationCanceledException
                && (
                    cause is WebDriverBiDiErrorResponseException { ErrorCode: ErrorCode.NoSuchHistoryEntry }
                    || cause.Message.Contains("no such history entry", StringComparison.OrdinalIgnoreCase)
                )
            )
        {
            throw BidiErrors.NotActionable($"the tab has no page to go {(delta < 0 ? "back" : "forward")} to");
        }

        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = budget.Waits,
                    Clock = budget.Clock,
                    Token = signal,
                    Negated = false,
                    Evaluate = async () =>
                        await Budgets
                            .AnswerWithinAsync(
                                InSandboxAsync(driver, tab, TraversalState, mark, signal),
                                Remaining(budget)
                            )
                            .ConfigureAwait(false) == "complete",
                    OnTimeout = _ => new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        $"the tab did not show its {(delta < 0 ? "previous" : "next")} page in time",
                        false
                    ),
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>What is left of the budget's waits, at least a millisecond.</summary>
    private static TimeSpan Remaining(Budget budget)
    {
        var left = budget.Waits.Remaining(budget.Clock.GetUtcNow());
        return left < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : left;
    }

    /// <summary>Runs a function in the traversal sandbox of the tab's document and answers the string it returns; null for any other answer. Upstream's <c>inSandbox</c>.</summary>
    private static async Task<string?> InSandboxAsync(
        Func<BiDiDriver> driver,
        Tab tab,
        string functionDeclaration,
        string mark,
        CancellationToken cancellationToken
    )
    {
        var parameters = new CallFunctionCommandParameters(
            functionDeclaration,
            new ContextTarget(tab.Context) { Sandbox = TraversalSandbox },
            false
        )
        {
            ResultOwnership = ResultOwnership.None,
        };
        parameters.Arguments.Add(LocalValue.String(mark));
        var answer = await driver().Script.CallFunctionAsync(parameters, null, cancellationToken).ConfigureAwait(false);
        return answer is EvaluateResultSuccess { Result: StringRemoteValue { Value: { } text } } ? text : null;
    }
}
