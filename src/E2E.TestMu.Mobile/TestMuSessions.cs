// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.TestMu.Mobile;

/// <summary>A session the recording covers, as the lease named it (upstream's <c>SessionRef</c>).</summary>
internal sealed record SessionRef(string Build, string SessionName);

/// <summary>A session the list found: its <c>test_id</c>, and when it started, if the list says (upstream's <c>FoundSession</c>).</summary>
/// <param name="Id">The session's <c>test_id</c>.</param>
/// <param name="StartedAt">When the session started; null when the row has no start time or one that does not parse.</param>
internal sealed record FoundSession(string Id, DateTimeOffset? StartedAt);

/// <summary>
/// TestMu AI's mobile automation sessions API over <see cref="HttpClient"/> (upstream's <c>sessions.ts</c>): finds a session by its build
/// and name, with its start time, and reads the URL of its video.
/// </summary>
internal static partial class TestMuSessions
{
    /// <summary>The API's base, as agent-device's <c>TESTMU_API_ENDPOINT</c> sets it.</summary>
    private const string DefaultApiEndpoint = "https://mobile-api.lambdatest.com/mobile-automation/api/v1";

    /// <summary>Sessions the list asks for at once.</summary>
    private const int PageSize = 50;

    /// <summary>Pages the lookup reads before it gives up on a build: the list is newest first, so the session is near the top.</summary>
    private const int MaxPages = 10;

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    private static readonly JsonSerializerOptions QuoteOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The sessions API at <c>TESTMU_API_ENDPOINT</c> from the run's environment, else TestMu AI's own. Throws, without repeating the
    /// value, when the override is not an http(s) URL or carries a username or password, which a failed request would otherwise put in its
    /// error message (upstream <c>testmuApiEndpoint</c>).
    /// </summary>
    public static string ApiEndpoint(IReadOnlyDictionary<string, string?> env)
    {
        var value = env.GetValueOrDefault("TESTMU_API_ENDPOINT")?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return DefaultApiEndpoint;
        }

        if (
            !Uri.TryCreate(value, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
        )
        {
            throw new ConfigurationException("INVALID_CONFIG", "TESTMU_API_ENDPOINT is not an http(s) URL");
        }

        if (url.UserInfo.Length > 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "TESTMU_API_ENDPOINT must not carry a username or password; set LT_USERNAME and LT_ACCESS_KEY instead"
            );
        }

        return value.TrimEnd('/');
    }

    /// <summary>
    /// The newest session named <c>SessionName</c> in <c>Build</c> that the credentials' user started, reading the list a page at a time.
    /// Every request is bounded by a timeout and the token, and errors name the build and the session, never the credentials or a URL
    /// (upstream <c>findSession</c>).
    /// </summary>
    public static async Task<FoundSession> FindSessionAsync(
        HttpClient http,
        string endpoint,
        (string Username, string AccessKey) credentials,
        SessionRef session,
        CancellationToken cancellationToken
    )
    {
        var auth = BasicAuth(credentials);
        var what = $"TestMu AI session lookup for build {Quote(session.Build)}";
        for (var page = 0; page < MaxPages; page++)
        {
            // The build filter spans the whole organization; a build name another user's run shares would find their session.
            var url = new Uri(
                $"{endpoint}/sessions?build={Encode(session.Build)}&username={Encode(credentials.Username)}&limit={PageSize.ToString(CultureInfo.InvariantCulture)}&offset={(page * PageSize).ToString(CultureInfo.InvariantCulture)}"
            );
            var body = await GetJsonAsync(http, url, auth, what, cancellationToken).ConfigureAwait(false);

            // An empty page comes back as `data: null`.
            var rows = body["data"] ?? new JsonArray();
            if (rows is not JsonArray list)
            {
                throw new InvalidOperationException($"{what} failed: no session list in the response");
            }

            foreach (var row in list)
            {
                if (
                    row is JsonObject found
                    && Text(found["name"]) == session.SessionName
                    && Text(found["test_id"]) is { Length: > 0 } id
                )
                {
                    return new FoundSession(id, UtcTimestamp(found["start_timestamp"]));
                }
            }

            if (list.Count < PageSize)
            {
                break;
            }
        }

        throw new InvalidOperationException(
            $"TestMu AI has no session named {Quote(session.SessionName)} in build {Quote(session.Build)}"
        );
    }

    /// <summary>The <c>video_url</c> of session <paramref name="id"/>'s details, bounded and named as <see cref="FindSessionAsync"/> is (upstream <c>sessionVideoUrl</c>).</summary>
    public static async Task<string> SessionVideoUrlAsync(
        HttpClient http,
        string endpoint,
        (string Username, string AccessKey) credentials,
        string id,
        SessionRef session,
        CancellationToken cancellationToken
    )
    {
        var what = $"TestMu AI session {id} ({Quote(session.SessionName)}, build {Quote(session.Build)})";
        var body = await GetJsonAsync(
                http,
                new Uri($"{endpoint}/sessions/{Uri.EscapeDataString(id)}"),
                BasicAuth(credentials),
                $"{what} details",
                cancellationToken
            )
            .ConfigureAwait(false);
        var videoUrl = Text((body["data"] as JsonObject)?["video_url"]);
        return videoUrl is not null && IsHttpUrl(videoUrl)
            ? videoUrl
            : throw new InvalidOperationException($"{what} reports no video URL");
    }

    /// <summary>
    /// A <c>start_timestamp</c> as a UTC time. The API formats the database time as RFC 3339 with its zone; a time without one is read as
    /// UTC, the zone the API's database driver reads it in (upstream <c>utcTimestamp</c>).
    /// </summary>
    private static DateTimeOffset? UtcTimestamp(JsonNode? value)
    {
        if (Text(value)?.Trim() is not { } text)
        {
            return null;
        }

        var match = Timestamp().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var zone = match.Groups[3].Success ? match.Groups[3].Value : "Z";
        return DateTimeOffset.TryParse(
            $"{match.Groups[1].Value}T{match.Groups[2].Value}{zone}",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal,
            out var time
        )
            ? time
            : null;
    }

    private static string BasicAuth((string Username, string AccessKey) credentials) =>
        "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.Username}:{credentials.AccessKey}"));

    /// <summary>A query value as <c>URLSearchParams</c> writes it: a space is <c>+</c>.</summary>
    private static string Encode(string value) =>
        Uri.EscapeDataString(value).Replace("%20", "+", StringComparison.Ordinal);

    /// <summary>
    /// One authenticated GET answered with a JSON object; anything else throws, as <paramref name="what"/>, with the HTTP status and the
    /// API's message. A caller's cancel is an <see cref="OperationCanceledException"/>, and a request that outlives the timeout a
    /// <see cref="TimeoutException"/>.
    /// </summary>
    private static async Task<JsonObject> GetJsonAsync(
        HttpClient http,
        Uri url,
        string auth,
        string what,
        CancellationToken cancellationToken
    )
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bound.CancelAfter(RequestTimeout);
        HttpStatusCode status;
        string text;
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Get, url);
            message.Headers.TryAddWithoutValidation("Authorization", auth);
            message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await http.SendAsync(message, bound.Token).ConfigureAwait(false);
            status = response.StatusCode;
            text = await response.Content.ReadAsStringAsync(bound.Token).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is OperationCanceledException or HttpRequestException or IOException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException($"{what} cancelled", cause, cancellationToken);
            }

            if (bound.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"{what} got no answer within {RequestTimeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s"
                );
            }

            throw new InvalidOperationException($"{what} failed: {cause.GetType().Name}");
        }

        JsonObject? body;
        try
        {
            body = JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            body = null;
        }

        var code = ((int)status).ToString(CultureInfo.InvariantCulture);
        if (body is null)
        {
            throw new InvalidOperationException($"{what} failed: HTTP {code}, not JSON");
        }

        if (status is < HttpStatusCode.OK or >= HttpStatusCode.MultipleChoices)
        {
            var message = Text(body["message"]);
            var detail = message is { Length: > 0 } ? $" ({Truncate(Redact(message, auth), 200)})" : "";
            throw new InvalidOperationException($"{what} failed: HTTP {code}{detail}");
        }

        return body;
    }

    /// <summary><paramref name="message"/> without the Basic credentials of <paramref name="auth"/> or the user and key they carry.</summary>
    private static string Redact(string message, string auth)
    {
        var token = auth["Basic ".Length..];
        var pair = Encoding.UTF8.GetString(Convert.FromBase64String(token)).Split(':', 2);
        return new[] { token, pair[0], pair.Length > 1 ? pair[1] : "" }
            .Where(secret => secret.Length > 0)
            .Aggregate(message, (text, secret) => text.Replace(secret, "<redacted>", StringComparison.Ordinal));
    }

    /// <summary>The first <paramref name="length"/> characters, never splitting a surrogate pair.</summary>
    private static string Truncate(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        return char.IsHighSurrogate(text[length - 1]) ? text[..(length - 1)] : text[..length];
    }

    /// <summary>The text as JSON writes it, quotes included, as upstream names a build or session.</summary>
    private static string Quote(string text) => JsonSerializer.Serialize(text, QuoteOptions);

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);

    [GeneratedRegex(
        @"^(\d{4}-\d{2}-\d{2})[T ](\d{2}:\d{2}:\d{2}(?:\.\d+)?)(Z|[+-]\d{2}:\d{2})?\z",
        RegexOptions.None,
        1000
    )]
    private static partial Regex Timestamp();
}
