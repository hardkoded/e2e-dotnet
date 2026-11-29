// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Reports;

/// <summary>
/// The part of upstream's <c>report/junit.ts</c> that the CTRF reporter shares with it (<c>errorBody</c>, <c>skippedMessage</c>, and
/// <c>attachmentBase</c>). The JUnit XML renderer itself is not ported.
/// </summary>
internal static class JunitReport
{
    /// <summary>Upstream's <c>errorBody</c>: <c>CODE (phase): message</c>, with the session the failed step ran on when it is not the test's own.</summary>
    public static string ErrorBody(ReportError error, string? actor = null)
    {
        var phase = error.Phase is null ? "" : " (" + FailureText.PhaseText(error.Phase.Value) + ")";
        return error.Code + phase + (actor is null ? "" : " on " + actor) + ": " + error.Message;
    }

    /// <summary>Upstream's <c>skippedMessage</c>: why a result was skipped, its reason, after the test filter's name when one left it out.</summary>
    public static string SkippedMessage(ReportResult result)
    {
        var reason = result.Skip?.Reason ?? "skipped";
        return result.Skip?.Filter is null ? reason : "left out by filter " + result.Skip.Filter + ": " + reason;
    }

    /// <summary>
    /// Upstream's <c>attachmentBase</c>: where <see cref="FinishedRun.ArtifactsRoot"/> sits relative to the directory GitLab resolves attachment paths
    /// against, <c>$CI_PROJECT_DIR</c> when set, else the project root. Null when the artifacts are outside it, since GitLab cannot serve those.
    /// </summary>
    public static string? AttachmentBase(FinishedRun run)
    {
        var variable = Environment.GetEnvironmentVariable("CI_PROJECT_DIR");
        var baseDirectory = string.IsNullOrWhiteSpace(variable) ? run.ProjectRoot : variable;
        if (
            string.Equals(
                Paths.RealPathOfExisting(baseDirectory),
                Paths.RealPathOfExisting(run.ArtifactsRoot),
                StringComparison.Ordinal
            )
        )
        {
            return ".";
        }

        var relative = Paths.RelativeToProjectRoot(baseDirectory, run.ArtifactsRoot);
        return relative is null ? null : WriteReport.ToPosixPath(relative);
    }
}
