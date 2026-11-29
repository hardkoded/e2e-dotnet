// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Revyl;

/// <summary>What <see cref="RevylWebClient.StartSessionAsync"/> asks Revyl for (upstream <c>SessionRequest</c>).</summary>
internal sealed record RevylSessionRequest(
    string SessionId,
    string AppId,
    string BuildId,
    WebViewport? Viewport,
    int IdleTimeoutSeconds
);

/// <summary>One HTTP failure from Revyl, with the path's ids masked (upstream <c>RevylHttpError</c>).</summary>
internal sealed class RevylHttpException(HttpStatusCode status, string path, string detail)
    : Exception($"Revyl {path} answered {(int)status}: {detail}")
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// Revyl's HTTP API for hosted web sessions: registering the start URL as a build, starting and stopping a session, and minting
/// the single-use CDP URL a client attaches to the session's browser with (upstream <c>RevylWebClient</c>). Every call carries the
/// run's API key and is bounded by its caller's token.
/// </summary>
internal sealed partial class RevylWebClient
{
    public const string DefaultApiUrl = "https://backend.revyl.ai";

    private const int ReadAttempts = 3;

    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan ControlTimeout = TimeSpan.FromSeconds(60);

    private static readonly HashSet<string> TerminalStatuses =
    [
        "failed",
        "completed",
        "cancelled",
        "timeout",
        "stopping",
    ];

    // Revyl's edge refuses requests without a client user agent.
    private static readonly string UserAgent =
        $"e2e-revyl/{typeof(RevylWebClient).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"}";

    private readonly HttpClient _http;

    private readonly string _apiUrl;

    private readonly string _apiKey;

    public RevylWebClient(HttpClient http, RevylCredentials credentials)
    {
        _http = http;
        _apiUrl = (credentials.ApiUrl ?? DefaultApiUrl).TrimEnd('/');
        _apiKey = credentials.ApiKey;
    }

    /// <summary>Registers <paramref name="url"/> as a build of the Revyl web app; Revyl answers the same build for a URL it already holds.</summary>
    public async Task<string> RegisterUrlBuildAsync(string appId, string url, CancellationToken cancellationToken)
    {
        var build = await ReadAsync(
                () =>
                    JsonAsync(
                        HttpMethod.Post,
                        $"/api/v1/apps/{Uri.EscapeDataString(appId)}/builds/external",
                        new JsonObject { ["url"] = url },
                        cancellationToken
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
        return Text(build, "id")
            ?? throw new InvalidOperationException("Revyl did not return a build id for the start URL");
    }

    /// <summary>
    /// Starts the session <see cref="RevylSessionRequest.SessionId"/> names and waits until its browser runs, resolving to its
    /// workflow run id. The caller picks the id, so it can stop the session after a start that failed at any point.
    /// </summary>
    public async Task<string> StartSessionAsync(RevylSessionRequest request, CancellationToken cancellationToken)
    {
        var body = new JsonObject
        {
            ["platform"] = "web",
            ["app_id"] = request.AppId,
            ["build_id"] = request.BuildId,
            ["session_id"] = request.SessionId,
            ["idle_timeout_seconds"] = request.IdleTimeoutSeconds,
        };
        if (request.Viewport is { } viewport)
        {
            body["web"] = new JsonObject
            {
                ["viewport"] = new JsonObject { ["width"] = viewport.Width, ["height"] = viewport.Height },
            };
        }

        var started = await JsonAsync(HttpMethod.Post, "/api/v1/execution/start_device", body, cancellationToken)
            .ConfigureAwait(false);
        if (Text(started, "workflow_run_id") is null || Text(started, "session_id") != request.SessionId)
        {
            throw new InvalidOperationException(
                $"Revyl refused the web session: {Text(started, "error") ?? "no session in the response"}"
            );
        }

        return await WaitUntilRunningAsync(request.SessionId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Mints a single-use <c>wss://</c> URL to the session's browser, valid for about a minute.</summary>
    public async Task<string> CdpUrlAsync(string workflowRunId, CancellationToken cancellationToken)
    {
        var minted = await ReadAsync(
                () =>
                    JsonAsync(
                        HttpMethod.Post,
                        $"/api/v1/execution/device-proxy/{Uri.EscapeDataString(workflowRunId)}/cdp",
                        null,
                        cancellationToken
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
        return Text(minted, "url") is { Length: > 0 } url
            ? url
            : throw new InvalidOperationException("Revyl did not return a CDP URL for the session");
    }

    /// <summary>When the session's browser started running, as Revyl reports it: the start of its recording, to within a tenth of a second.</summary>
    public async Task<DateTimeOffset> StartedAtAsync(string sessionId, CancellationToken cancellationToken)
    {
        var detail = await ReadSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
        return
            Text(detail, "started_at") is { } startedAt
            && DateTimeOffset.TryParse(startedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Revyl reports no start time for session {sessionId}");
    }

    /// <summary>
    /// Writes an ended session's recording to <paramref name="file"/>. Revyl publishes it once the session stops, so this waits
    /// while it is pending; a session Revyl kept no recording of fails.
    /// </summary>
    public async Task DownloadRecordingAsync(string sessionId, string file, CancellationToken cancellationToken)
    {
        while (true)
        {
            var timeline = await ReadAsync(
                    () =>
                        JsonAsync(
                            HttpMethod.Get,
                            $"/api/v1/reports-v3/reports/by-session/{Uri.EscapeDataString(sessionId)}/video-timeline",
                            null,
                            cancellationToken
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            var status = Text(timeline, "recording_status");
            if (status == "ready" && Text(timeline, "video_url") is { } videoUrl)
            {
                // A presigned storage URL, which refuses the API key: no authorization goes with it.
                using var response = await _http
                    .GetAsync(videoUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(
                        $"downloading session {sessionId}'s recording answered {(int)response.StatusCode}"
                    );
                }

                // Written under a unique name and moved, so a broken download leaves no truncated recording.
                var partial = $"{file}.{Guid.NewGuid():N}.tmp";
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(DownloadTimeout);
                    await using (
                        var source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false)
                    )
                    await using (var target = File.Create(partial))
                    {
                        await source.CopyToAsync(target, timeout.Token).ConfigureAwait(false);
                    }

                    File.Move(partial, file, overwrite: true);
                }
                finally
                {
                    File.Delete(partial);
                }

                return;
            }

            if (status != "pending")
            {
                throw new InvalidOperationException(
                    $"Revyl kept no recording of session {sessionId} ({status ?? "undefined"})"
                );
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stops a session, again after a gateway error or a dropped connection since a stop is idempotent, and resolves to whether
    /// Revyl still had it open. A session Revyl never made (404) or already ended (409) counts as stopped.
    /// </summary>
    public async Task<bool> StopSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        try
        {
            await ReadAsync(
                    () =>
                        JsonAsync(
                            HttpMethod.Post,
                            $"/api/v1/execution/device/sessions/{Uri.EscapeDataString(sessionId)}/stop",
                            null,
                            cancellationToken
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return true;
        }
        catch (RevylHttpException error) when (error.Status is HttpStatusCode.NotFound or HttpStatusCode.Conflict)
        {
            return false;
        }
    }

    /// <summary>A JSON object's string field, or null for any other value.</summary>
    private static string? Text(JsonNode? node, string name) =>
        node is JsonObject { } fields && fields[name] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;

    /// <summary>The <c>detail</c> of a FastAPI error, or the start of the body.</summary>
    private static string ErrorDetail(string body)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            // An edge error page, not JSON.
            parsed = null;
        }

        if (parsed is JsonObject fields && fields.TryGetPropertyValue("detail", out var detail))
        {
            return detail is JsonValue value && value.TryGetValue<string>(out var text)
                ? text
                : Truncate(detail?.ToJsonString() ?? "null");
        }

        return StartsWithMarkup().IsMatch(body) ? "an HTML error page from Revyl's edge" : Truncate(body).Trim();
    }

    private static string Truncate(string text) => text.Length > 300 ? text[..300] : text;

    [GeneratedRegex(@"\A\s*<", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StartsWithMarkup();

    [GeneratedRegex("[0-9a-f-]{36}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Uuid();

    private Task<JsonNode?> ReadSessionAsync(string sessionId, CancellationToken cancellationToken) =>
        ReadAsync(
            () =>
                JsonAsync(
                    HttpMethod.Get,
                    $"/api/v1/execution/device-sessions/{Uri.EscapeDataString(sessionId)}",
                    null,
                    cancellationToken
                ),
            cancellationToken
        );

    private async Task<string> WaitUntilRunningAsync(string sessionId, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        while (true)
        {
            var detail = await ReadSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
            var status = Text(detail, "status");
            if (status is not null && TerminalStatuses.Contains(status))
            {
                throw new InvalidOperationException(
                    $"Revyl web session {sessionId} ended before it was ready: {Text(detail, "error_message") ?? status}"
                );
            }

            if (
                status == "running"
                && Text(detail, "workflow_run_id") is { } workflowRunId
                && Text(detail, "viewer_kind") == "whep"
            )
            {
                return workflowRunId;
            }

            await Task.Delay(
                    DateTimeOffset.UtcNow - started < TimeSpan.FromSeconds(60)
                        ? TimeSpan.FromMilliseconds(500)
                        : TimeSpan.FromSeconds(2),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
    }

    /// <summary>Runs a call again after a rate limit, a gateway error, or a dropped connection, none of which reached the session.</summary>
    private static async Task<T> ReadAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await read().ConfigureAwait(false);
            }
            catch (Exception error)
                when (error
                        is RevylHttpException
                            {
                                Status: HttpStatusCode.TooManyRequests
                                    or >= (HttpStatusCode)502
                                    and <= (HttpStatusCode)504
                            }
                            or HttpRequestException
                    && !cancellationToken.IsCancellationRequested
                    && attempt < ReadAttempts
                )
            {
                // Transient: wait and ask again.
                await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<JsonNode?> JsonAsync(
        HttpMethod method,
        string path,
        JsonObject? body,
        CancellationToken cancellationToken
    )
    {
        using var message = new HttpRequestMessage(method, $"{_apiUrl}{path}");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        message.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        if (body is not null)
        {
            message.Content = new StringContent(body.ToJsonString(), Encoding.UTF8);

            // Upstream sends a bare `application/json`, with no charset parameter.
            message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ControlTimeout);
        using var response = await _http.SendAsync(message, timeout.Token).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new RevylHttpException(response.StatusCode, Uuid().Replace(path, ":id"), ErrorDetail(text));
        }

        return text.Length == 0 ? null : JsonNode.Parse(text);
    }
}
