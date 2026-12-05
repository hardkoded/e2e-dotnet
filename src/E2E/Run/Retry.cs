// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using ResultStatus = E2E.Reports.ResultStatus;

namespace E2E;

/// <summary>The status-and-error slice of an attempt the retry policy inspects (upstream's <c>RetryAttempt</c>, <c>run/retry.ts</c>).</summary>
/// <param name="Status">How the attempt ended.</param>
/// <param name="Error">What stopped the attempt, when something did.</param>
internal sealed record RetryAttempt(AttemptStatus Status, SerializedError? Error = null);

/// <summary>
/// The retry policy of a test (upstream's <c>run/retry.ts</c>). A test framework runs the retries of an ordinary test, so only a serial group the
/// runner runs itself (<see cref="Serial.RunSerialUnitAsync"/>) loops through <see cref="RunWithRetriesAsync"/>.
/// </summary>
internal static class Retry
{
    /// <summary>
    /// Upstream's <c>isCutSerialRetry</c>: whether a retry of a serial group was interrupted, or never reached its members, so its member
    /// records are not the verdict.
    /// </summary>
    public static bool IsCutSerialRetry(E2E.Reports.AttemptStatus status, int index, bool reachedMembers) =>
        index > 0 && (status == E2E.Reports.AttemptStatus.Interrupted || !reachedMembers);

    /// <summary><see cref="IsCutSerialRetry(E2E.Reports.AttemptStatus, int, bool)"/> for the report records' status.</summary>
    public static bool IsCutSerialRetry(AttemptStatus status, int index, bool reachedMembers) =>
        index > 0 && (status == AttemptStatus.Interrupted || !reachedMembers);

    /// <summary>
    /// Whether a failed attempt consumes retry budget (upstream's <c>isRetryEligible</c>): a test or infrastructure failure and every timeout
    /// do, an unexpected pass of a <c>test.fail</c> test included. A configuration failure fails the same way on every attempt, and an internal
    /// one is a runner bug a later pass must not hide.
    /// </summary>
    public static bool IsRetryEligible(RetryAttempt attempt) =>
        attempt.Status == AttemptStatus.TimedOut || attempt.Error?.Category is "test" or "infrastructure";

    /// <summary>
    /// Runs up to <paramref name="maxAttempts"/> attempts, stopping on pass, interrupt, a failure that does not consume retry budget, or once
    /// <paramref name="canRetry"/> says another attempt could not end differently (upstream's <c>runWithRetries</c>). <paramref name="runOnce"/>
    /// returns the finished attempt, or null when the attempt could not start (the loop stops and the last observed status stands). An
    /// interrupt during a retry keeps the verdict the failed attempt before it reached.
    /// </summary>
    public static async Task<ResultStatus> RunWithRetriesAsync(
        int maxAttempts,
        CancellationToken interruptSignal,
        Func<int, Task<RetryAttempt?>> runOnce,
        Func<bool>? canRetry = null
    )
    {
        ArgumentNullException.ThrowIfNull(runOnce);
        List<RetryAttempt> attempts = [];
        for (var attemptIndex = 0; attemptIndex < maxAttempts; attemptIndex++)
        {
            if (interruptSignal.IsCancellationRequested)
            {
                break;
            }

            var attempt = await runOnce(attemptIndex).ConfigureAwait(false);
            if (attempt is null)
            {
                break;
            }

            attempts.Add(attempt);

            // A body that skipped itself has decided; a retry would only ask again.
            if (attempt.Status is AttemptStatus.Passed or AttemptStatus.Interrupted or AttemptStatus.Skipped)
            {
                break;
            }

            if (!IsRetryEligible(attempt) || !(canRetry?.Invoke() ?? true))
            {
                break;
            }
        }

        return RetryVerdict(attempts);
    }

    /// <summary>
    /// Upstream's <c>retryVerdict</c>: the verdict a sequence of finished attempts reaches. A pass is <c>flaky</c> after an attempt before it, an interrupt
    /// during a retry keeps the verdict before it, and a skip decides.
    /// </summary>
    public static ResultStatus RetryVerdict(IReadOnlyList<RetryAttempt> attempts)
    {
        var verdict = ResultStatus.Failed;
        for (var index = 0; index < attempts.Count; index++)
        {
            switch (attempts[index].Status)
            {
                case AttemptStatus.Passed:
                    return index > 0 ? ResultStatus.Flaky : ResultStatus.Passed;
                case AttemptStatus.Interrupted:
                    return index > 0 ? verdict : ResultStatus.Interrupted;
                case AttemptStatus.Skipped:
                    return ResultStatus.Skipped;
                case AttemptStatus.TimedOut:
                    verdict = ResultStatus.TimedOut;
                    break;
                default:
                    verdict = ResultStatus.Failed;
                    break;
            }
        }

        return verdict;
    }
}
