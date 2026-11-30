// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Cli;

/// <summary>One item of the batch, exactly as PostHog receives it; <c>distinct_id</c> is a property (upstream's <c>PostHogEvent</c>).</summary>
/// <param name="Event">The event's name.</param>
/// <param name="Timestamp">RFC 3339.</param>
/// <param name="Properties">The properties, with <c>distinct_id</c>.</param>
internal sealed record PostHogEvent(string Event, string Timestamp, JsonObject Properties)
{
    /// <summary>The item as the request body carries it.</summary>
    public JsonObject ToJson() =>
        new()
        {
            ["event"] = Event,
            ["timestamp"] = Timestamp,
            ["properties"] = JsonNode.Parse(Properties.ToJsonString()),
        };
}

/// <summary>
/// Transport: one POST of every event a CLI invocation produced to PostHog's batch endpoint (upstream's <c>telemetry/posthog.ts</c>). The
/// key is the project's public, write-only ingestion key, the kind websites embed in their pages; it can add events and nothing else. The
/// request is bounded and quiet: it aborts when the caller's token does, never retries, and swallows every failure.
/// </summary>
internal static class PostHog
{
    /// <summary>The PostHog Cloud EU ingestion host (upstream's <c>POSTHOG_HOST</c>).</summary>
    public const string Host = "https://eu.i.posthog.com";

    /// <summary>The e2e project's ingestion key: public and write-only, like the key posthog-js embeds in a page (upstream's <c>POSTHOG_PROJECT_KEY</c>).</summary>
    public const string ProjectKey = "phc_rT8hpREuSj5bRGPHP6KLKNuf4kfwhP4FEf6ahHHV2ZgH";

    /// <summary>Sends the batch; true when PostHog accepted it (upstream's <c>postBatch</c>).</summary>
    public static async Task<bool> PostBatchAsync(
        IReadOnlyList<PostHogEvent> events,
        HttpClient client,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(client);
        try
        {
            var body = new JsonObject
            {
                ["api_key"] = ProjectKey,
                ["batch"] = new JsonArray([.. events.Select(item => (JsonNode?)item.ToJson())]),
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, Host + "/batch/")
            {
                Content = new StringContent(
                    body.ToJsonString(),
                    Encoding.UTF8,
                    new MediaTypeHeaderValue("application/json")
                ),
            };
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception)
        {
            // Telemetry that is lost is telemetry; telemetry that delays or fails a command is a bug.
            return false;
        }
    }
}
