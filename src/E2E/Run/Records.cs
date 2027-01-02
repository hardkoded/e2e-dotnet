// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>The failure a runtime skip followed, with the evidence its attempt captured (upstream's <c>FailureBeforeSkip</c>, <c>run/records.ts</c>).</summary>
internal sealed record FailureBeforeSkip(
    ReportError Error,
    FailureEvidence? Failure,
    IReadOnlyList<ReportArtifact> Artifacts
);

/// <summary>A video a session recorded, as its owner hands it on: a file still on disk, or a link a hosted service keeps. Upstream's <c>SessionVideo</c> (<c>run/records.ts</c>).</summary>
internal abstract record SessionVideo;

/// <summary>A video file still on disk.</summary>
/// <param name="Path">The absolute path of the file.</param>
/// <param name="StartedAt">When the recording began, when it is known.</param>
internal sealed record SessionVideoFile(string Path, DateTimeOffset? StartedAt = null) : SessionVideo;

/// <summary>A video a hosted service keeps.</summary>
/// <param name="Url">Where the service keeps it.</param>
/// <param name="MediaType">Its media type.</param>
/// <param name="StartedAt">When the recording began.</param>
internal sealed record SessionVideoLink(string Url, string MediaType, DateTimeOffset StartedAt) : SessionVideo;

/// <summary>A screenshot a session captured, as its owner hands it on: the file on disk, its relative path, and the step that produced it. Upstream's <c>SessionScreenshot</c> (<c>run/records.ts</c>).</summary>
/// <param name="Path">The absolute path of the file.</param>
/// <param name="RelativePath">Its path relative to the session's artifact directory.</param>
/// <param name="StepId">The session's own id of the step that produced it, when one did.</param>
internal sealed record SessionScreenshot(string Path, string RelativePath, string? StepId = null);

/// <summary>A recording <c>Screen.StartRecordingAsync</c> made in a session, as its owner hands it on while the file is on disk. Upstream's <c>SessionRecording</c> (<c>run/records.ts</c>).</summary>
/// <param name="Path">The absolute path of the file.</param>
/// <param name="RelativePath">Its path relative to the session's artifact directory.</param>
/// <param name="StepId">The session's own id of the step that produced it, when one did.</param>
/// <param name="StartedAt">When the recording began, when it is known.</param>
internal sealed record SessionRecording(
    string Path,
    string RelativePath,
    string? StepId = null,
    DateTimeOffset? StartedAt = null
);

/// <summary>A recording <c>Screen.StartRecordingAsync</c> made in a session that a hosted service keeps, as its owner hands it on: the link and the step that produced it. Upstream's <c>SessionRecordingLink</c> (<c>run/records.ts</c>).</summary>
/// <param name="Url">Where the service keeps it.</param>
/// <param name="MediaType">Its media type.</param>
/// <param name="StartedAt">When the recording began.</param>
/// <param name="StepId">The session's own id of the step that produced it, when one did.</param>
internal sealed record SessionRecordingLink(
    string Url,
    string MediaType,
    DateTimeOffset StartedAt,
    string? StepId = null
);

/// <summary>A download a session captured, as its owner hands it on: the file on disk, its relative path, and the step that produced it. Upstream's <c>SessionDownload</c> (<c>run/records.ts</c>).</summary>
/// <param name="Path">The absolute path of the file.</param>
/// <param name="RelativePath">Its path relative to the session's artifact directory.</param>
/// <param name="StepId">The session's own id of the step that produced it, when one did.</param>
/// <param name="Redaction">The label the secret scan of the file earned, when it was scanned.</param>
internal sealed record SessionDownload(
    string Path,
    string RelativePath,
    string? StepId = null,
    E2E.Reports.ArtifactRedaction? Redaction = null
);

/// <summary>Reads over a result's records (upstream's <c>run/records.ts</c>).</summary>
internal static class Records
{
    /// <summary>The skip causes a test gives itself: <c>explicit</c> from a skip, <c>fixme</c> from <c>test.fixme</c>. Every other cause is the runner's (upstream's <c>SELF_SKIP_CAUSES</c>).</summary>
    private static readonly string[] SelfSkipCauses = ["explicit", "fixme"];

    /// <summary>
    /// Whether a skip cause is the test's own <c>platforms</c> or <c>targets</c> list keeping it off the target: no run of that target would ever
    /// carry the test out (upstream's <c>isOffTarget</c>).
    /// </summary>
    public static bool IsOffTarget(string? cause) => cause is "platform-unavailable" or "target-unavailable";

    /// <summary>Whether a skip cause is one a test gives itself rather than one the runner gives it (upstream's <c>skippedItself</c>).</summary>
    public static bool SkippedItself(string? cause) => cause is not null && SelfSkipCauses.Contains(cause);

    /// <summary><see cref="SkippedItself(string?)"/> for the cause of a report's skip.</summary>
    public static bool SkippedItself(E2E.Reports.SkipCause? cause) =>
        cause is E2E.Reports.SkipCause.Explicit or E2E.Reports.SkipCause.Fixme;

    /// <summary><see cref="IsOffTarget(string?)"/> for the cause of a report's skip.</summary>
    public static bool IsOffTarget(E2E.Reports.SkipCause? cause) =>
        cause is E2E.Reports.SkipCause.PlatformUnavailable or E2E.Reports.SkipCause.TargetUnavailable;

    /// <summary>
    /// The failure a test's <c>Skip(...)</c> or <c>test.fixme(...)</c> followed: the last attempt that failed before a skipped retry, or an error the skipped attempt
    /// kept beside its skip. A soft failure before the skip fails its own attempt. Engine cleanup diagnostics after the skip are not one.
    /// Upstream's <c>failureBeforeSkip</c>. A serial member's attempts live on its group, which <paramref name="groupOf"/> looks up only for such a member.
    /// </summary>
    public static FailureBeforeSkip? FailureBeforeSkip(
        ReportResult result,
        Func<string, ReportSerialGroup?>? groupOf = null
    )
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Status != ResultStatus.Skipped || !SkippedItself(result.Skip?.Cause))
        {
            return null;
        }

        IEnumerable<(
            ReportError? Error,
            IReadOnlyList<ReportError> SecondaryErrors,
            FailureEvidence? Failure,
            IReadOnlyList<ReportArtifact> Artifacts
        )> runs = result.SerialGroupId is { } groupId
            ? (groupOf?.Invoke(groupId)?.Attempts ?? [])
                .Where(attempt => !attempt.CutRetry)
                .SelectMany(attempt =>
                    attempt
                        .Members.Where(member => member.TestId == result.TestId)
                        .Select(member => (member.Error, member.SecondaryErrors, member.Failure, attempt.Artifacts))
                )
            : result.Attempts.Select(run => (run.Error, run.SecondaryErrors, run.Failure, run.Artifacts));
        foreach (var run in runs.Reverse())
        {
            var error = run.Error ?? run.SecondaryErrors.FirstOrDefault(secondary => secondary.Phase != "cleanup");
            if (error is not null)
            {
                return new FailureBeforeSkip(error, run.Failure, run.Artifacts);
            }
        }

        return null;
    }

    /// <summary>
    /// The results whose page a serial group's attempts keep (upstream's <c>tracedResultIds</c>, a serial member's attempts being its
    /// group's). A test outside a group has its page from its own session.
    /// </summary>
    public static HashSet<string> TracedResultIds(
        IReadOnlyList<ReportResult> results,
        IReadOnlyList<ReportSerialGroup> serialGroups
    )
    {
        var groups = serialGroups.ToDictionary(group => group.Id, StringComparer.Ordinal);
        HashSet<string> traced = new(StringComparer.Ordinal);
        foreach (var result in results)
        {
            if (
                result.SerialGroupId is { } groupId
                && groups.TryGetValue(groupId, out var group)
                && group.Attempts.Any(attempt =>
                    attempt.Trace is { } keep && RecordingModes.Keeps(keep, attempt.Status)
                )
            )
            {
                _ = traced.Add(result.Id);
            }
        }

        return traced;
    }
}
