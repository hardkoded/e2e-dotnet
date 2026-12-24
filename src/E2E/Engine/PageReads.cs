// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Engine;

/// <summary>
/// The web screen's URL wait (upstream's <c>web/src/page-reads.ts</c>): <c>screen.waitForURL</c> polls
/// <see cref="IPageMembers.GetUrlAsync(OperationContext, CancellationToken)"/> on the screen's own tab. The no-open-tab check before
/// the read lives in <see cref="WebEngineAdapter"/>, as upstream's <c>readTab</c> does.
/// </summary>
internal static class PageReads
{
    /// <summary>
    /// Polls the URL of the screen <paramref name="operation"/> names until <paramref name="expected"/> (a URL glob string or a
    /// <see cref="System.Text.RegularExpressions.Regex"/>) matches, as upstream's <c>waitForUrlStep</c> and <c>poll</c>.
    /// </summary>
    public static async Task WaitForUrlAsync(
        IPageMembers engine,
        Screen root,
        object expected,
        TimeSpan? timeout,
        OperationContext operation,
        CancellationToken signal
    )
    {
        var baseUrl = engine.BaseUrl;
        var compiled = UrlGlob.UrlPattern(expected, () =>
            string.IsNullOrWhiteSpace(baseUrl)
                ? throw new TestException("APP_URL_REQUIRED", "this target has no app.url")
                : baseUrl
        );
        var clock = root.Clock;
        var fallback = root.BudgetDeadline is null ? root.ActionTimeout : Time.Unbounded;
        var deadline = Time.StepDeadline(timeout, "screen.waitForURL", fallback, root.BudgetDeadline, clock);
        string? observed = null;
        try
        {
            await Time.PollConditionAsync(
                    new PollConditionOptions
                    {
                        Deadline = deadline,
                        Clock = clock,
                        Token = signal,
                        Negated = false,
                        Evaluate = async () =>
                        {
                            var left = deadline.Remaining(clock.GetUtcNow());
                            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(signal);
                            bounded.CancelAfter(
                                left > Time.Unbounded ? Time.Unbounded
                                : left > Time.PollInterval ? left
                                : Time.PollInterval
                            );
                            try
                            {
                                var read = operation with
                                {
                                    Timeout = Time.Between(
                                        deadline.Remaining(clock.GetUtcNow()),
                                        TimeSpan.FromMilliseconds(1),
                                        Time.Unbounded
                                    ),
                                };
                                var current = await engine.GetUrlAsync(read, bounded.Token).ConfigureAwait(false);
                                observed = "URL " + current;
                                return compiled.Matches(current);
                            }
                            catch (Exception ex)
                                when (bounded.IsCancellationRequested
                                    && !signal.IsCancellationRequested
                                    && ex
                                        is OperationCanceledException
                                            or EngineException
                                            {
                                                Code: EngineErrorCodes.Cancelled or EngineErrorCodes.OperationTimeout
                                            }
                                )
                            {
                                throw new EngineException(
                                    EngineErrorCodes.OperationTimeout,
                                    "screen.waitForURL read timed out",
                                    retryable: false,
                                    ex
                                );
                            }
                        },
                        OnTimeout = cause =>
                            ErrorRedaction.Failure(
                                "ASSERTION_FAILED",
                                "screen.waitForURL failed\nexpected: URL "
                                    + compiled.Label
                                    + "\nobserved: "
                                    + (observed ?? "nothing"),
                                cause,
                                root.Redact
                            ),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (signal.IsCancellationRequested)
        {
            throw new TestException(EngineErrorCodes.Cancelled, "operation cancelled", ex);
        }
    }
}
