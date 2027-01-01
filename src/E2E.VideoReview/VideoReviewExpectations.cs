// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Internal;

namespace E2E.Experimental.VideoReview;

/// <summary>
/// The experimental video matcher. It is on an expectation only where this namespace is imported, as upstream's is only once a test imports
/// <c>e2e/experimental/video-review</c>.
/// </summary>
public static class VideoReviewExpectations
{
    /// <summary>
    /// Experimental. Reviews the recorded action once against a reference, using native video with explicit upload consent. Both windows are
    /// encoded side by side with the ffmpeg <c>E2E_FFMPEG_PATH</c> names, uploaded, and judged. Then the upload's deletion is requested: one the
    /// provider does not confirm fails with <c>MODEL_PROVIDER_FAILED</c>, and the file may stay there until it expires. Never retried, and
    /// refused inside <c>ToPassAsync</c> and <c>expect.poll</c>. Negated, it passes on a verified defect. Upstream's <c>toPassVideoReview</c>.
    /// </summary>
    /// <exception cref="TestException"><c>ASSERTION_FAILED</c> when the verdict fails the assertion.</exception>
    /// <exception cref="AgentException"><c>ASSERTION_INCONCLUSIVE</c>, <c>POLICY_DENIED</c>, or a <c>MODEL_*</c> code.</exception>
    public static Task ToPassVideoReviewAsync(
        this ValueExpectation<VideoWindow> expectation,
        VideoAssertionOptions options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expectation);
        var label = "expect(...)." + (expectation.Negated ? "not." : "") + "toPassVideoReview()";
        var stack = new StackTrace(1, fNeedFileInfo: true);
        return ExpectRetry.Track(label, stack, async trackSignal =>
        {
            trackSignal.ThrowIfCancellationRequested();
            PollScopes.RequireOutsideRead(label);
            var attempt = Attempts.CurrentAttempt();
            var hook = attempt is null ? TestTimeout.CurrentSuiteHook() : null;
            var budget = attempt?.Budget ?? hook?.Budget;
            var recordSecondaryError = attempt?.RecordSecondaryError ?? hook?.RecordSecondaryError;
            var scope = PollScopes.CurrentPollScope() ?? (attempt?.Polls is { Over: false } polls ? polls : null);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                trackSignal,
                budget?.Token ?? default
            );
            if (options?.Native is null)
            {
                throw new TestException("INVALID_ARGUMENT", label + " requires native video review.");
            }

            var candidate = expectation.Actual;
            if (candidate?.Videos is null || options.Reference?.Videos is null)
            {
                throw new TestException("INVALID_ARGUMENT", label + " requires candidate and reference recordings.");
            }

            // Held before it starts: a phase that ends meanwhile still waits for the upload to be deleted.
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (scope?.HoldForCleanup(finished.Task) == false)
            {
                throw new OperationCanceledException(trackSignal);
            }

            VideoVerdict result;
            try
            {
                result = await ReviewAsync(linked.Token).ConfigureAwait(false);
            }
            finally
            {
                finished.SetResult();
            }

            if (result.Outcome == "uncertain")
            {
                throw new AgentException(
                    "ASSERTION_INCONCLUSIVE",
                    ExpectHeading.WithMessage(
                        expectation.Message,
                        label + " failed because the video review was uncertain: " + result.Evidence
                    )
                );
            }

            if (result.Outcome == "defect" == !expectation.Negated)
            {
                var failure =
                    result.Outcome == "defect"
                        ? $" found a defect {VideoReview.DefectTime(result)} after start: {result.Evidence}"
                        : $" found no defect: {result.Evidence}";
                throw new TestException(
                    "ASSERTION_FAILED",
                    ExpectHeading.WithMessage(expectation.Message, label + failure)
                );
            }

            return (object?)null;

            async Task<VideoVerdict> ReviewAsync(CancellationToken signal)
            {
                try
                {
                    return await VideoReview.ReviewVideoAsync(candidate, options, signal).ConfigureAwait(false);
                }
                catch (AgentException error) when (trackSignal.IsCancellationRequested && error.Code != "CANCELLED")
                {
                    // Nothing awaits an abandoned matcher, so an upload it could not delete is told beside the attempt.
                    recordSecondaryError?.Invoke(error);
                    throw;
                }
            }
        });
    }

    /// <summary><see cref="ToPassVideoReviewAsync(ValueExpectation{VideoWindow}, VideoAssertionOptions, CancellationToken)"/>, with a failure kept.</summary>
    public static Task ToPassVideoReviewAsync(
        this SoftValueExpectation<VideoWindow> expectation,
        VideoAssertionOptions options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expectation);
        return expectation.KeepAsync(hard => hard.ToPassVideoReviewAsync(options, cancellationToken));
    }
}
