// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Vercel.AI.OpenAI;

namespace E2E.Experimental.VideoReview;

/// <summary>A recorded action on one recording (upstream's <c>VideoWindow</c>).</summary>
public sealed record VideoWindow
{
    /// <summary>Names the window of <paramref name="videos"/> that starts at <paramref name="start"/>.</summary>
    /// <param name="videos">The list <c>screen.StopRecordingAsync()</c> returned, unchanged, with one local WebM.</param>
    /// <param name="start">Start of the aligned action on this recording's own clock, in whole milliseconds.</param>
    public VideoWindow(IReadOnlyList<RecordedVideo> videos, TimeSpan start)
    {
        Videos = videos;
        Start = start;
    }

    /// <summary>The list <c>screen.StopRecordingAsync()</c> returned, unchanged, with one local WebM.</summary>
    public IReadOnlyList<RecordedVideo> Videos { get; init; }

    /// <summary>Start of the aligned action on this recording's own clock, in whole milliseconds.</summary>
    public TimeSpan Start { get; init; }
}

/// <summary>What <c>ToPassVideoReviewAsync</c> compares and who judges it (upstream's <c>VideoAssertionOptions</c>).</summary>
public sealed record VideoAssertionOptions
{
    /// <summary>The recording that shows the expected behavior, from the same process.</summary>
    public required VideoWindow Reference { get; init; }

    /// <summary>Common action length, from 200 to 10000 milliseconds in steps of 40.</summary>
    public required TimeSpan Duration { get; init; }

    /// <summary>The model that reads the video, and the consent to send it.</summary>
    public required NativeReview Native { get; init; }
}

/// <summary>A review by a model that reads video itself (upstream's <c>native</c>).</summary>
public sealed record NativeReview
{
    /// <summary>The OpenAI provider, for the upload, the review and the deletion.</summary>
    public required OpenAIProvider Provider { get; init; }

    /// <summary>A model that reads video, such as <c>gpt-6.3-astra</c>.</summary>
    public required string Model { get; init; }

    /// <summary>What the candidate must do, judged against the reference.</summary>
    public required string Prompt { get; init; }

    /// <summary>Send both recordings, unmasked, to this provider in one silent, side-by-side MP4. Must be <see langword="true"/>.</summary>
    public required bool AllowUnredactedUpload { get; init; }
}
