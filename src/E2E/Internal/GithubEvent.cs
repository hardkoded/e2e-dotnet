// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Internal;

/// <summary>
/// The pull request a GitHub Actions run is for, read from its event payload (upstream's <c>internal/github-event.ts</c>). Only a
/// <c>pull_request</c> or <c>pull_request_target</c> payload is about a pull request's change. An <c>issue_comment</c> on one is about the
/// comment, and its run checks out the default branch, so it names none.
/// </summary>
internal static class GithubEvent
{
    /// <summary>An event payload larger than this is not read. GitHub's payloads are a few hundred kilobytes; this is a safety bound.</summary>
    private const long MaxEventBytes = 8 * 1024 * 1024;

    /// <summary>The GitHub events whose payload carries the pull request the run is for.</summary>
    private static readonly HashSet<string> PullRequestEvents = new(StringComparer.Ordinal)
    {
        "pull_request",
        "pull_request_target",
    };

    /// <summary>
    /// The payload's <c>pull_request</c> object, or null outside a pull request run (upstream's <c>githubPullRequestPayload</c>). Never
    /// throws: a payload that is missing, too large, or not the shape GitHub writes names none. A cancel of <paramref name="cancellationToken"/> surfaces.
    /// </summary>
    public static async Task<JsonObject?> PullRequestPayloadAsync(
        Func<string, string?> env,
        CancellationToken cancellationToken = default
    )
    {
        var eventPath = env("GITHUB_EVENT_PATH");
        if (!PullRequestEvents.Contains(env("GITHUB_EVENT_NAME") ?? "") || string.IsNullOrEmpty(eventPath))
        {
            return null;
        }

        JsonNode? payload;
        try
        {
            if (new FileInfo(eventPath).Length > MaxEventBytes)
            {
                return null;
            }

            var text = await File.ReadAllTextAsync(eventPath, cancellationToken).ConfigureAwait(false);
            payload = JsonNode.Parse(text);
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or JsonException
                        or ArgumentException
                        or NotSupportedException
            )
        {
            return null;
        }

        return payload is JsonObject root ? root["pull_request"] as JsonObject : null;
    }
}
