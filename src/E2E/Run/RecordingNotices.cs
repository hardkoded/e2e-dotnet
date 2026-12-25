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
    /// exploration runs its goal once, so its line says to pass the flag. A test framework's run (.NET-only) takes no <c>retries</c> from
    /// the config, so its line says to retry with the framework.
    /// </summary>
    public static IReadOnlyList<string> Of(
        IReadOnlyList<(RecordingMode Trace, RecordingMode Video, int Retries)> pairs,
        bool explore = false,
        bool framework = false
    ) =>
        [
            .. new[]
            {
                RetryOnlyNotice("trace", pairs.Select(pair => (pair.Trace, pair.Retries)), explore, framework),
                RetryOnlyNotice("video", pairs.Select(pair => (pair.Video, pair.Retries)), explore, framework),
            }.OfType<string>(),
        ];

    private static string? RetryOnlyNotice(
        string kind,
        IEnumerable<(RecordingMode Mode, int Retries)> pairs,
        bool explore,
        bool framework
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
        var remedy = framework ? "retry with your test framework" : "set retries";
        return $"{asked}, and {uncaptured.Count} {tests} with retries: 0, so no {plural} will be recorded for {them}; {remedy}, or {kind}: 'on'";
    }
}
