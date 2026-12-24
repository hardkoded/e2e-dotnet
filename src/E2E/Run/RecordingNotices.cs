// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>Upstream's <c>recordingNotices</c> (<c>run/recording-notices.ts</c>).</summary>
internal static class RecordingNotices
{
    /// <summary>
    /// The notices for a retry mode that records nothing: one line per artifact kind, over the tests that run with no retries. An
    /// exploration runs its goal once, so its line says to pass the flag.
    /// </summary>
    public static IReadOnlyList<string> Of(
        IReadOnlyList<(RecordingMode Trace, RecordingMode Video, int Retries)> pairs,
        bool explore = false
    ) =>
        [
            .. new[]
            {
                RetryOnlyNotice("trace", pairs.Select(pair => (pair.Trace, pair.Retries)), explore),
                RetryOnlyNotice("video", pairs.Select(pair => (pair.Video, pair.Retries)), explore),
            }.OfType<string>(),
        ];

    private static string? RetryOnlyNotice(
        string kind,
        IEnumerable<(RecordingMode Mode, int Retries)> pairs,
        bool explore
    )
    {
        var uncaptured = pairs.Where(pair => RecordingModes.IsRetryMode(pair.Mode) && pair.Retries <= 0).ToList();
        if (uncaptured.Count == 0)
        {
            return null;
        }

        var plural = kind + "s";
        var modes = string.Join(" and ", uncaptured.Select(pair => $"'{RecordingModes.Name(pair.Mode)}'").Distinct());
        var asked = $"{kind}: {modes} records retries only";
        if (explore)
        {
            return $"{asked}, and explore runs its goal once, so no {plural} will be recorded; pass --{kind} on";
        }

        var (tests, them) = uncaptured.Count == 1 ? ("test runs", "it") : ("tests run", "them");
        return $"{asked}, and {uncaptured.Count} {tests} with retries: 0, so no {plural} will be recorded for {them}; set retries, or {kind}: 'on'";
    }
}
