// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>How a <see cref="APIRequest"/> call handles a redirect (upstream's <c>redirect</c> option).</summary>
public enum RequestRedirect
{
    /// <summary>Follow redirects. The default.</summary>
    Follow,

    /// <summary>Return the 3xx response as is, with its <c>location</c> and <c>set-cookie</c> headers.</summary>
    Manual,

    /// <summary>Fail the call with <c>ACTION_FAILED</c> when the server redirects.</summary>
    Error,
}

/// <summary>Why a request call failed (upstream's <c>APIRequestError.kind</c>).</summary>
public enum APIRequestErrorKind
{
    /// <summary>The connection, upload, or integrity check failed.</summary>
    Network,

    /// <summary>The server returned 301, 302, 303, 307, or 308 with <see cref="RequestRedirect.Error"/>.</summary>
    Redirect,

    /// <summary>The call exceeded its own <see cref="APIRequestOptions.Timeout"/>.</summary>
    Timeout,

    /// <summary>
    /// The caller's <see cref="CancellationToken"/> was canceled. When it was canceled through a <see cref="CancellationSignal"/>,
    /// <see cref="Exception.InnerException"/> holds that signal's reason; e2e reports leave it out.
    /// </summary>
    Aborted,
}

/// <summary>
/// A request that failed after validation, including a failed integrity check (upstream's <c>APIRequestError</c>). Its
/// <see cref="E2EException.Code"/> is <c>ACTION_FAILED</c>. Invalid options and expired test or hook budgets keep their own error codes.
/// When the caller's signal aborts the call, <see cref="Exception.InnerException"/> holds the reason a <see cref="CancellationSignal"/>
/// carries, left out of e2e reports and failure messages; logging the exception itself can still show it through its inner exception.
/// </summary>
public sealed class APIRequestError : TestException
{
    /// <summary>Creates a request failure of the given <paramref name="kind"/>.</summary>
    public APIRequestError(APIRequestErrorKind kind, string message)
        : base("ACTION_FAILED", message)
    {
        Kind = kind;
    }

    /// <summary>Creates a request failure of the given <paramref name="kind"/> caused by <paramref name="inner"/>.</summary>
    public APIRequestError(APIRequestErrorKind kind, string message, Exception inner)
        : base("ACTION_FAILED", message, inner)
    {
        Kind = kind;
    }

    /// <summary>What failed: the network, a refused redirect, the call's timeout, or the caller's cancel.</summary>
    public APIRequestErrorKind Kind { get; }
}

/// <summary>How much of <see cref="APIRequestOptions.Referrer"/> goes into the <c>Referer</c> header (upstream's <c>referrerPolicy</c> option).</summary>
public enum RequestReferrerPolicy
{
    /// <summary>Fetch's default, <c>strict-origin-when-cross-origin</c>.</summary>
    Default,

    /// <summary>Send no referrer.</summary>
    NoReferrer,

    /// <summary>Send the full referrer URL unless the target downgrades from HTTPS.</summary>
    NoReferrerWhenDowngrade,

    /// <summary>Send the full referrer URL only for same-origin requests.</summary>
    SameOrigin,

    /// <summary>Send only the referrer's origin.</summary>
    Origin,

    /// <summary>Send the referrer's origin, except on a downgrade from HTTPS.</summary>
    StrictOrigin,

    /// <summary>Send the full URL for same-origin requests, the origin otherwise.</summary>
    OriginWhenCrossOrigin,

    /// <summary>Send the full URL for same-origin requests, the origin cross-origin unless it downgrades from HTTPS.</summary>
    StrictOriginWhenCrossOrigin,

    /// <summary>Send the full referrer URL always, including cross-origin requests and downgrades.</summary>
    UnsafeUrl,
}

/// <summary>Fetch cache behavior for a <see cref="APIRequest"/> call (upstream's <c>cache</c> option).</summary>
public enum RequestCache
{
    /// <summary>Adds no cache header. The default.</summary>
    Default,

    /// <summary>Adds <c>Cache-Control: no-cache</c> and <c>Pragma: no-cache</c>, as Node's Fetch does.</summary>
    NoStore,

    /// <summary>Accepted as Fetch's <c>reload</c>; adds no cache header.</summary>
    Reload,

    /// <summary>Adds <c>Cache-Control: max-age=0</c>, as Node's Fetch does.</summary>
    NoCache,

    /// <summary>Accepted as Fetch's <c>force-cache</c>; adds no cache header.</summary>
    ForceCache,

    /// <summary>Refused with <c>INVALID_ARGUMENT</c>: only <c>same-origin</c> mode can use it, and the fixture takes no <c>mode</c>.</summary>
    OnlyIfCached,
}

/// <summary>Fetch's request priority hint (upstream's <c>priority</c> option). .NET's HTTP client has no wire setting for it, so the value is checked and kept without effect.</summary>
public enum RequestPriority
{
    /// <summary>No priority hint. The default.</summary>
    Auto,

    /// <summary>A high-priority hint.</summary>
    High,

    /// <summary>A low-priority hint.</summary>
    Low,
}

/// <summary>
/// One request header value (upstream's <c>RequestHeaderValue</c>, <c>core/types.ts</c>). Values become strings at runtime, as Fetch converts
/// them, including <see langword="null"/> and the default value (<c>default(RequestHeaderValue)</c>), which send <c>null</c> and <c>undefined</c>.
/// A header value is not nullable: <see langword="null"/> does not compile.
/// </summary>
public readonly record struct RequestHeaderValue
{
    private readonly string? _text;
    private readonly bool _isNull;

    /// <summary>Makes a header value from <paramref name="value"/>.</summary>
    public RequestHeaderValue(string value)
    {
        _text = value;
        _isNull = value is null;
    }

    /// <summary>Converts a string header value.</summary>
    public static implicit operator RequestHeaderValue(string value) => new(value);

    /// <summary>Converts a number header value as an invariant integer.</summary>
    public static implicit operator RequestHeaderValue(int value) => new(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Converts a number header value as an invariant integer.</summary>
    public static implicit operator RequestHeaderValue(long value) => new(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Converts a boolean header value as <c>true</c> or <c>false</c>.</summary>
    public static implicit operator RequestHeaderValue(bool value) => new(value ? "true" : "false");

    /// <summary>The text sent: <c>null</c> for a null string, or <c>undefined</c> for the default value.</summary>
    public override string ToString() => _isNull ? "null" : _text ?? "undefined";
}

/// <summary>
/// One query parameter value of <see cref="APIRequestOptions.Params"/>: a string, a finite number, or a boolean (upstream's param value
/// of <c>params</c>, <c>core/types.ts</c>).
/// </summary>
public readonly record struct RequestParamValue
{
    private readonly object? _value;

    private RequestParamValue(object? value) => _value = value;

    /// <summary>Makes a parameter value from <paramref name="value"/>.</summary>
    public RequestParamValue(string value) => _value = value;

    /// <summary>Converts a string parameter value.</summary>
    public static implicit operator RequestParamValue(string value) => new((object)value);

    /// <summary>Converts a number parameter value.</summary>
    public static implicit operator RequestParamValue(int value) => new((object)value);

    /// <summary>Converts a number parameter value.</summary>
    public static implicit operator RequestParamValue(long value) => new((object)value);

    /// <summary>Converts a number parameter value.</summary>
    public static implicit operator RequestParamValue(double value) => new((object)value);

    /// <summary>Converts a number parameter value.</summary>
    public static implicit operator RequestParamValue(float value) => new((object)value);

    /// <summary>Converts a number parameter value.</summary>
    public static implicit operator RequestParamValue(decimal value) => new((object)value);

    /// <summary>Converts a boolean parameter value.</summary>
    public static implicit operator RequestParamValue(bool value) => new((object)value);

    internal string Encode(string name) =>
        _value switch
        {
            string text => text,
            bool flag => flag ? "true" : "false",
            int number => number.ToString(CultureInfo.InvariantCulture),
            long number => number.ToString(CultureInfo.InvariantCulture),
            double number when double.IsFinite(number) => number.ToString(CultureInfo.InvariantCulture),
            float number when float.IsFinite(number) => ((double)number).ToString(CultureInfo.InvariantCulture),
            decimal number => number.ToString(CultureInfo.InvariantCulture),
            _ => throw InvalidParam(name),
        };

    private static TestException InvalidParam(string name) =>
        new("INVALID_ARGUMENT", $"request: param \"{name}\" must be a string, a finite number, or a boolean");
}

/// <summary>What one <see cref="APIRequest"/> call sends beside its URL (upstream's <c>APIRequestOptions</c>, <c>core/types.ts</c>).</summary>
public record APIRequestOptions
{
    /// <summary>
    /// Request headers as entries: a dictionary or a list of pairs. Names are case-insensitive; repeated names are joined in order as Fetch
    /// joins them, with <c>, </c>, or <c>; </c> for <c>cookie</c>. Omit a key to leave it out. Non-string values become strings at runtime,
    /// including <see langword="null"/> and the default value (<c>undefined</c>); a header value is not nullable.
    /// </summary>
    public IEnumerable<KeyValuePair<string, RequestHeaderValue>>? Headers { get; init; }

    /// <summary>
    /// Query parameters, added after the query the URL already has: a dictionary or a list of pairs of names to string, finite number, or
    /// boolean values. Give at most one of <see cref="Params"/> and <see cref="Query"/>.
    /// </summary>
    public IEnumerable<KeyValuePair<string, RequestParamValue>>? Params { get; init; }

    /// <summary>
    /// A query string, added as text after one leading <c>?</c> is dropped, as upstream's string form of <c>params</c>. <c>%20</c> and
    /// <c>+</c> stay; a space, a <c>#</c>, or a non-ASCII character is percent-encoded. Give at most one of <see cref="Params"/> and
    /// <see cref="Query"/>.
    /// </summary>
    public string? Query { get; init; }

    /// <summary>A body sent as JSON, with <c>content-type: application/json</c> unless <see cref="Headers"/> sets a content type. Not with <see cref="Body"/>.</summary>
    public object? Json { get; init; }

    /// <summary>
    /// A body sent as is: a <see cref="StringContent"/> (text), a <see cref="FormUrlEncodedContent"/> (a form), a
    /// <see cref="MultipartFormDataContent"/> (a multipart form), a <see cref="ByteArrayContent"/> (a blob or bytes), or a
    /// <see cref="StreamContent"/> (a streamed upload). Not with <see cref="Json"/>. A text, form, multipart, or byte body is read when the call
    /// is made, so later changes to it change nothing. A streamed body stays live, has no content type of its own, and can be sent once;
    /// .NET needs no <c>duplex</c> option for a stream.
    /// </summary>
    public HttpContent? Body { get; init; }

    /// <summary>How long to wait for the whole call, including any <see cref="Integrity"/> check; defaults to the action timeout. Zero sets no limit of its own, so only the running test's or hook's budget bounds the call.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>How redirects are handled. Defaults to <see cref="RequestRedirect.Follow"/>.</summary>
    public RequestRedirect Redirect { get; init; } = RequestRedirect.Follow;

    /// <summary>An absolute URL, <c>about:client</c>, or an empty string to omit the referrer. <see cref="ReferrerPolicy"/> decides how much of it the <c>Referer</c> header carries.</summary>
    public string? Referrer { get; init; }

    /// <summary>How much of <see cref="Referrer"/> goes into the <c>Referer</c> header. Defaults to <see cref="RequestReferrerPolicy.Default"/>, Fetch's <c>strict-origin-when-cross-origin</c>.</summary>
    public RequestReferrerPolicy ReferrerPolicy { get; init; } = RequestReferrerPolicy.Default;

    /// <summary>Fetch cache behavior. Defaults to <see cref="RequestCache.Default"/>. <see cref="RequestCache.OnlyIfCached"/> is refused with <c>INVALID_ARGUMENT</c>.</summary>
    public RequestCache Cache { get; init; } = RequestCache.Default;

    /// <summary>A digest such as <c>sha256-&lt;base64&gt;</c> that the response body must match; a mismatch fails the call with <c>ACTION_FAILED</c>. An invalid list fails with <c>INVALID_ARGUMENT</c> before the call is sent.</summary>
    public string? Integrity { get; init; }

    /// <summary>Fetch's keepalive flag. Cannot be used with a <see cref="StreamContent"/> body; .NET's HTTP client has no keepalive setting of its own.</summary>
    public bool KeepAlive { get; init; }

    /// <summary>Fetch's request priority hint. Validated and accepted; .NET's HTTP client has no wire setting for it.</summary>
    public RequestPriority Priority { get; init; } = RequestPriority.Auto;
}

/// <summary><see cref="APIRequest.FetchAsync"/> options: the method beside the rest (upstream's <c>APIRequestFetchOptions</c>).</summary>
public sealed record APIRequestFetchOptions : APIRequestOptions
{
    /// <summary>The HTTP method; <c>GET</c> by default. Fetch uppercases <c>DELETE</c>, <c>GET</c>, <c>HEAD</c>, <c>OPTIONS</c>, <c>POST</c>, and <c>PUT</c>, and other methods keep their spelling. <c>CONNECT</c>, <c>TRACE</c>, and <c>TRACK</c> are refused in any case.</summary>
    public string? Method { get; init; }
}

/// <summary>
/// The <c>request</c> fixture: HTTP calls from a test, each one a step in the report bounded by the test's budget (upstream's
/// <c>APIRequest</c>, <c>core/types.ts</c>). A path resolves against the target's app URL; an absolute <c>http</c> or <c>https</c> URL goes
/// where it names. Each call returns a <see cref="Response"/> once the response headers arrive, and the body is read later; with <c>Integrity</c>, it returns once the whole body matched.
/// </summary>
public interface APIRequest
{
    /// <summary>Sends a request with <paramref name="options"/>'s method (<c>GET</c> by default).</summary>
    Task<Response> FetchAsync(
        string url,
        APIRequestFetchOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>GET</c> request.</summary>
    Task<Response> GetAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>POST</c> request.</summary>
    Task<Response> PostAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>PUT</c> request.</summary>
    Task<Response> PutAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>PATCH</c> request.</summary>
    Task<Response> PatchAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>DELETE</c> request.</summary>
    Task<Response> DeleteAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>HEAD</c> request.</summary>
    Task<Response> HeadAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );
}

/// <summary>What one call runs under, read when the call starts (upstream's <c>RequestWiring</c>, <c>run/request.ts</c>).</summary>
internal sealed record RequestWiring(
    StepRecorder Steps,
    AttemptBudget Budget,
    NormalizedBaseUrl? Base,
    TimeSpan ActionTimeout,
    CancellationToken Lifetime
);

/// <summary>Builds the <c>request</c> fixture over one attempt (upstream's <c>createRequest</c>, <c>run/request.ts</c>).</summary>
internal sealed class RequestFixture(RequestWiring wiring) : APIRequest
{
    private const string HeadersShape =
        "request: headers must be a plain object, a Headers, or an iterable of [name, value] entries";

    private const string BodiesMessage =
        "request: body must be a StringContent, FormUrlEncodedContent, MultipartFormDataContent, ByteArrayContent, or StreamContent";

    private static readonly HashSet<string> OverwrittenHeaders = new(StringComparer.Ordinal)
    {
        "content-length",
        "host",
        "sec-fetch-mode",
    };

    private static readonly HashSet<string> UnsendableHeaders = new(StringComparer.Ordinal)
    {
        "expect",
        "keep-alive",
        "transfer-encoding",
        "upgrade",
    };

    private static readonly HashSet<string> ConnectionValues = new(StringComparer.Ordinal) { "close", "keep-alive" };

    private static readonly HashSet<string> UnsendableMethods = new(StringComparer.Ordinal)
    {
        "CONNECT",
        "TRACE",
        "TRACK",
    };

    /// <summary>Fetch normalizes only these six methods. Even <c>patch</c> is case-sensitive.</summary>
    private static readonly HashSet<string> NormalizedMethods = new(StringComparer.Ordinal)
    {
        "DELETE",
        "GET",
        "HEAD",
        "OPTIONS",
        "POST",
        "PUT",
    };

    /// <summary>
    /// The methods .NET's HTTP client writes upper-cased on the wire (its <c>HttpMethod</c> known methods). Fetch normalizes six of them;
    /// a custom spelling of the others is a method this runtime would change.
    /// </summary>
    private static readonly HashSet<string> RuntimeKnownMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET",
        "PUT",
        "POST",
        "DELETE",
        "HEAD",
        "OPTIONS",
        "TRACE",
        "CONNECT",
        "PATCH",
        "QUERY",
    };

    private static readonly Regex IntegrityToken = new(
        @"^sha(256|384|512)-([a-z0-9+/_-]+={0,2})(?:\?[!-~]*)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    private static readonly JsonSerializerOptions RequestJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new LoneSurrogateJsonElementConverter() },
    };

    private const int MaxRedirects = 20;

    private static readonly HttpClient Client = NewClient();

    public Task<Response> FetchAsync(
        string url,
        APIRequestFetchOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.fetch", () => MethodOf(options), url, options, cancellationToken);

    public Task<Response> GetAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.get", () => "GET", url, options, cancellationToken);

    public Task<Response> PostAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.post", () => "POST", url, options, cancellationToken);

    public Task<Response> PutAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.put", () => "PUT", url, options, cancellationToken);

    public Task<Response> PatchAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.patch", () => "PATCH", url, options, cancellationToken);

    public Task<Response> DeleteAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.delete", () => "DELETE", url, options, cancellationToken);

    public Task<Response> HeadAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.head", () => "HEAD", url, options, cancellationToken);

    private static HttpClient NewClient() =>
        new(
            new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.None,
            }
        )
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        };

    /// <summary>
    /// Sends one request inside a <c>resource</c> step and returns its response once the headers arrive, or once the whole body matched when <c>Integrity</c> is set. A refused call still opens the step and fails inside it;
    /// its label is <c>METHOD /path</c> once the method and URL passed, else empty, so nothing a refused URL holds is shown.
    /// </summary>
    private async Task<Response> SendAsync(
        string api,
        Func<string> readMethod,
        string url,
        APIRequestOptions? options,
        CancellationToken cancellationToken
    )
    {
        var prepared = Prepare(api, readMethod, url, options);
        // Keeps the signal's reason while this call settles, even when the caller disposes its signal right after cancelling.
        using var callerReason = CancelReasons.Retain(cancellationToken);
        try
        {
            return await wiring
                .Steps.RunAsync(StepKind.Resource, api, prepared.Label, async () =>
                {
                    if (prepared.Refused is { } refused)
                    {
                        ExceptionDispatchInfo.Capture(refused).Throw();
                    }

                    return await ExchangeAsync(prepared, cancellationToken).ConfigureAwait(false);
                })
                .ConfigureAwait(false);
        }
        catch
        {
            // The step can be refused before exchange starts, for example during teardown.
            prepared.Upload?.Cancel();
            throw;
        }
    }

    private Prepared Prepare(string api, Func<string> readMethod, string url, APIRequestOptions? options)
    {
        var label = "";
        GuardedUpload? upload = null;
        try
        {
            if (options?.Body is StreamContent streamed)
            {
                upload = new GuardedUpload(streamed);
            }

            var method = readMethod();
            var parsed = RequestUrl(url, wiring.Base);
            label = $"{method} {ShownUrl(parsed, wiring.Base)}";
            upload?.Claim();
            return PrepareOptions(api, method, label, parsed, options, upload ?? options?.Body);
        }
        catch (Exception refused)
        {
            upload?.Cancel();
            return new Prepared(label, refused);
        }
    }

    private Prepared PrepareOptions(
        string api,
        string method,
        string label,
        WhatwgUrl url,
        APIRequestOptions? options,
        object? raw
    )
    {
        var headers = BuildHeaders(options?.Headers);
        var json = options?.Json;
        if (json is not null && raw is not null)
        {
            throw new TestException("INVALID_ARGUMENT", "request: pass json or body, not both");
        }

        byte[]? body = null;
        var upload = raw as GuardedUpload;
        string? bodyContentType = null;
        var hasBody = false;
        if (raw is GuardedUpload guarded)
        {
            bodyContentType = headers.Has("content-type") ? null : guarded.ContentType;
            hasBody = true;
        }
        else if (raw is HttpContent content)
        {
            (body, bodyContentType) = ReadBody(content, headers);
            hasBody = true;
        }
        else if (json is not null)
        {
            JsonValueValidation.ValidateJsonValue(json, "request: json");
            body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(json, RequestJsonOptions));
            bodyContentType = headers.Has("content-type") ? null : "application/json";
            hasBody = true;
        }

        if (hasBody && (method == "GET" || method == "HEAD"))
        {
            throw new TestException("INVALID_ARGUMENT", $"request: a {method} request takes no body");
        }

        var integrity = FetchOptions(method, options, headers, url);
        if (upload is not null && options?.KeepAlive == true)
        {
            throw new TestException("INVALID_ARGUMENT", "request: keepalive cannot be used with a streamed body");
        }

        var sent = WithParams(url, options);
        var timeout = ResolveTimeout(options?.Timeout, api);
        sent.RemoveFragment();
        return new Prepared(label, null)
        {
            Method = method,
            Url = sent,
            Body = body,
            BodyContentType = bodyContentType,
            Upload = upload,
            Integrity = integrity,
            Headers = headers,
            Timeout = timeout,
            Redirect = options?.Redirect ?? RequestRedirect.Follow,
        };
    }

    /// <summary>
    /// Checks that Fetch can send the method and options as requested and returns the canonical integrity metadata (upstream's
    /// <c>fetchOptions</c>, <c>run/request.ts</c>). The referrer and cache headers Fetch would add are added to <paramref name="headers"/>.
    /// </summary>
    private static string FetchOptions(string method, APIRequestOptions? options, HeaderMap headers, WhatwgUrl url)
    {
        if (!string.Equals(MethodOnTheWire(method), method, StringComparison.Ordinal))
        {
            throw new TestException("INVALID_ARGUMENT", "request: this runtime cannot send the method as written");
        }

        var policy = options?.ReferrerPolicy ?? RequestReferrerPolicy.Default;
        if (
            policy
            is not (
                RequestReferrerPolicy.Default
                or RequestReferrerPolicy.NoReferrer
                or RequestReferrerPolicy.NoReferrerWhenDowngrade
                or RequestReferrerPolicy.SameOrigin
                or RequestReferrerPolicy.Origin
                or RequestReferrerPolicy.StrictOrigin
                or RequestReferrerPolicy.OriginWhenCrossOrigin
                or RequestReferrerPolicy.StrictOriginWhenCrossOrigin
                or RequestReferrerPolicy.UnsafeUrl
            )
        )
        {
            throw new TestException("INVALID_ARGUMENT", "request: invalid Fetch options");
        }

        var priority = options?.Priority ?? RequestPriority.Auto;
        if (priority is not (RequestPriority.Auto or RequestPriority.High or RequestPriority.Low))
        {
            throw new TestException("INVALID_ARGUMENT", "request: priority must be \"auto\", \"high\", or \"low\"");
        }

        var cache = options?.Cache ?? RequestCache.Default;
        if (cache is RequestCache.OnlyIfCached)
        {
            throw new TestException("INVALID_ARGUMENT", "request: only-if-cached requires same-origin mode");
        }

        if (
            cache
            is not (
                RequestCache.Default
                or RequestCache.NoStore
                or RequestCache.Reload
                or RequestCache.NoCache
                or RequestCache.ForceCache
            )
        )
        {
            throw new TestException("INVALID_ARGUMENT", "request: invalid Fetch options");
        }

        var integrity = IntegrityMetadata(options?.Integrity);
        if (ReferrerOf(options?.Referrer) is { } referrer && ReferrerValue(referrer, policy, url) is { } value)
        {
            headers.Append("Referer", value);
        }

        if (cache is RequestCache.NoStore)
        {
            if (!headers.Has("pragma"))
            {
                headers.Append("Pragma", "no-cache");
            }

            if (!headers.Has("cache-control"))
            {
                headers.Append("Cache-Control", "no-cache");
            }
        }
        else if (cache is RequestCache.NoCache && !headers.Has("cache-control"))
        {
            headers.Append("Cache-Control", "max-age=0");
        }

        return integrity;
    }

    /// <summary>The method .NET's HTTP client sends, checked as upstream's constructed <c>Request</c> checks <c>checked.method !== method</c>.</summary>
    private static string MethodOnTheWire(string method) =>
        RuntimeKnownMethods.Contains(method) ? method.ToUpperInvariant() : method;

    /// <summary>The referrer URL, or null when nothing goes in the header: unset, empty, <c>about:client</c>, or <c>about:blank</c>.</summary>
    private static Uri? ReferrerOf(string? referrer)
    {
        if (referrer is null or "" or "about:client" or "about:blank")
        {
            return null;
        }

        if (!Uri.TryCreate(referrer, UriKind.Absolute, out var uri))
        {
            throw new TestException("INVALID_ARGUMENT", "request: invalid Fetch options");
        }

        return uri;
    }

    /// <summary>The <c>Referer</c> value Fetch's referrer policy gives, or null for none.</summary>
    private static string? ReferrerValue(Uri referrer, RequestReferrerPolicy policy, WhatwgUrl target)
    {
        if (policy is RequestReferrerPolicy.NoReferrer)
        {
            return null;
        }

        var targetUri = Uri.TryCreate(target.Href, UriKind.Absolute, out var parsed) ? parsed : null;
        var httpReferrer = referrer.Scheme is "http" or "https" && targetUri is { Scheme: "http" or "https" };
        if (!httpReferrer)
        {
            return policy is RequestReferrerPolicy.UnsafeUrl ? FullReferrer(referrer) : null;
        }

        var sameOrigin = IsSameOrigin(referrer, targetUri!);
        var downgrade =
            string.Equals(referrer.Scheme, "https", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(targetUri!.Scheme, "https", StringComparison.OrdinalIgnoreCase)
            && !targetUri.IsLoopback;
        return policy switch
        {
            RequestReferrerPolicy.NoReferrerWhenDowngrade => downgrade ? null : FullReferrer(referrer),
            RequestReferrerPolicy.SameOrigin => sameOrigin ? FullReferrer(referrer) : null,
            RequestReferrerPolicy.Origin => OriginOf(referrer),
            RequestReferrerPolicy.StrictOrigin => downgrade ? null : OriginOf(referrer),
            RequestReferrerPolicy.OriginWhenCrossOrigin => sameOrigin ? FullReferrer(referrer) : OriginOf(referrer),
            RequestReferrerPolicy.StrictOriginWhenCrossOrigin or RequestReferrerPolicy.Default => sameOrigin
                ? FullReferrer(referrer)
            : downgrade ? null
            : OriginOf(referrer),
            _ => FullReferrer(referrer),
        };
    }

    /// <summary>The referrer URL without its fragment or credentials, as URL serialization gives it.</summary>
    private static string FullReferrer(Uri referrer) =>
        referrer.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped);

    /// <summary>The origin a referrer header carries: <c>scheme://host[:port]/</c>.</summary>
    private static string OriginOf(Uri uri) =>
        uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped) + "/";

    private static bool IsSameOrigin(Uri left, Uri right) =>
        string.Equals(left.Scheme, right.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(left.IdnHost, right.IdnHost, StringComparison.OrdinalIgnoreCase)
        && left.Port == right.Port;

    /// <summary>Fetch can silently ignore unknown hashes. Send only supported digests in canonical base64 (upstream's <c>integrityMetadata</c>).</summary>
    private static string IntegrityMetadata(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        var hashes = new List<string>();
        foreach (var token in value.Split(['\t', '\n', '\f', '\r', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var match = IntegrityToken.Match(token);
            if (!match.Success)
            {
                continue;
            }

            var bits = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var digest = match.Groups[2].Value.Replace('-', '+').Replace('_', '/');
            byte[] bytes;
            try
            {
                var padded = digest.PadRight(digest.Length + ((4 - (digest.Length % 4)) % 4), '=');
                bytes = Convert.FromBase64String(padded);
            }
            catch (FormatException)
            {
                continue;
            }

            if (bytes.Length * 8 != bits)
            {
                continue;
            }

            var canonical = Convert.ToBase64String(bytes);
            if (digest == canonical || digest == canonical.TrimEnd('='))
            {
                hashes.Add($"sha{bits.ToString(CultureInfo.InvariantCulture)}-{canonical}");
            }
        }

        if (hashes.Count == 0)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "request: integrity requires a base64 sha256, sha384, or sha512 digest"
            );
        }

        return string.Join(' ', hashes);
    }

    /// <summary>Whether <paramref name="body"/> matches the strongest digest algorithm in canonical <paramref name="integrity"/> metadata.</summary>
    internal static bool IntegrityMatches(string integrity, byte[] body)
    {
        var entries = integrity.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var strongest = 256;
        foreach (var entry in entries)
        {
            var dash = entry.IndexOf('-');
            if (
                dash > 3
                && int.TryParse(
                    entry.AsSpan(3, dash - 3),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var bits
                )
                && bits > strongest
            )
            {
                strongest = bits;
            }
        }

        byte[] hash = strongest switch
        {
            512 => SHA512.HashData(body),
            384 => SHA384.HashData(body),
            _ => SHA256.HashData(body),
        };
        var actual = Convert.ToBase64String(hash);
        var prefix = $"sha{strongest.ToString(CultureInfo.InvariantCulture)}-";
        return entries.Any(entry =>
            entry.StartsWith(prefix, StringComparison.Ordinal)
            && string.Equals(entry[prefix.Length..], actual, StringComparison.Ordinal)
        );
    }

    private static HeaderMap BuildHeaders(IEnumerable<KeyValuePair<string, RequestHeaderValue>>? given)
    {
        var headers = new HeaderMap();
        string? connectionName = null;
        string? acceptEncodingName = null;
        if (given is not null)
        {
            try
            {
                foreach (var pair in given)
                {
                    var name = pair.Key;
                    var value = pair.Value.ToString();
                    var lower = name.ToLowerInvariant();
                    if (OverwrittenHeaders.Contains(lower))
                    {
                        throw new TestException(
                            "INVALID_ARGUMENT",
                            $"request: header \"{name}\" is set by fetch itself; leave it out"
                        );
                    }

                    if (UnsendableHeaders.Contains(lower))
                    {
                        throw new TestException(
                            "INVALID_ARGUMENT",
                            $"request: header \"{name}\" cannot be sent with fetch; leave it out"
                        );
                    }

                    if (lower == "connection")
                    {
                        connectionName = name;
                    }

                    if (lower == "accept-encoding")
                    {
                        acceptEncodingName = name;
                    }

                    AppendHeader(headers, name, value);
                }
            }
            catch (E2EException)
            {
                throw;
            }
#pragma warning disable CA1031 // An iterator that throws must not show its message, which may hold a credential.
            catch (Exception)
#pragma warning restore CA1031
            {
                throw new TestException("INVALID_ARGUMENT", HeadersShape);
            }
        }

        if (
            connectionName is not null
            && !ConnectionValues.Contains((headers.Get("connection") ?? "").Trim().ToLowerInvariant())
        )
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"request: header \"{connectionName}\" must be close or keep-alive; fetch manages the connection"
            );
        }

        if (acceptEncodingName is not null && headers.Has("range"))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"request: header \"{acceptEncodingName}\" cannot be combined with \"range\"; fetch appends identity to accept-encoding on range requests"
            );
        }

        return headers;
    }

    private static void AppendHeader(HeaderMap headers, string name, string value)
    {
        if (!IsToken(name) || !IsValidHeaderValue(value))
        {
            throw new TestException("INVALID_ARGUMENT", $"request: header \"{name}\" has an invalid name or value");
        }

        headers.Append(name, value);
    }

    private static (byte[] Bytes, string? ContentType) ReadBody(HttpContent raw, HeaderMap headers)
    {
        if (raw is MultipartFormDataContent multipart)
        {
            // Fetch keeps a content type the call names and leaves the boundary it generated out of it, so no server could read the parts.
            if (headers.Has("content-type"))
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "request: header \"content-type\" cannot be set with a FormData body; fetch writes it with the multipart boundary"
                );
            }

            var bytes = ReadContent(multipart);
            return (bytes, multipart.Headers.ContentType?.ToString() ?? "multipart/form-data");
        }

        if (raw is StringContent text)
        {
            return (ReadContent(text), headers.Has("content-type") ? null : TextContentType(text));
        }

        if (raw is FormUrlEncodedContent form)
        {
            return (ReadContent(form), headers.Has("content-type") ? null : FormContentType(form));
        }

        if (raw is ByteArrayContent bytesContent)
        {
            return (
                ReadContent(bytesContent),
                headers.Has("content-type") ? null : bytesContent.Headers.ContentType?.ToString()
            );
        }

        throw new TestException("INVALID_ARGUMENT", BodiesMessage);
    }

    private static byte[] ReadContent(HttpContent content)
    {
        byte[] bytes;
        try
        {
            bytes = content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        }
        catch (Exception cause) when (cause is not E2EException)
        {
            throw new TestException("INVALID_ARGUMENT", "request: body bytes cannot be read", cause);
        }

        return bytes.Length == 0 ? [] : (byte[])bytes.Clone();
    }

    private static string TextContentType(StringContent content)
    {
        var type = content.Headers.ContentType;
        if (type is null)
        {
            return "text/plain;charset=UTF-8";
        }

        return
            string.Equals(type.MediaType, "text/plain", StringComparison.OrdinalIgnoreCase)
            && (
                string.IsNullOrEmpty(type.CharSet)
                || string.Equals(type.CharSet, "utf-8", StringComparison.OrdinalIgnoreCase)
            )
            ? "text/plain;charset=UTF-8"
            : type.ToString();
    }

    private static string FormContentType(FormUrlEncodedContent content)
    {
        var type = content.Headers.ContentType;
        return
            type is null
            || (
                string.Equals(type.MediaType, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrEmpty(type.CharSet)
            )
            ? "application/x-www-form-urlencoded;charset=UTF-8"
            : type.ToString();
    }

    private WhatwgUrl WithParams(WhatwgUrl url, APIRequestOptions? options)
    {
        if (options?.Params is not null && options.Query is not null)
        {
            throw new TestException("INVALID_ARGUMENT", "request: pass params entries or Query, not both");
        }

        string? query = null;
        if (options?.Params is not null)
        {
            query = EncodedParams(options.Params);
        }
        else if (options?.Query is not null)
        {
            query = options.Query.StartsWith('?') ? options.Query[1..] : options.Query;
        }

        if (query is null)
        {
            return url;
        }

        // URL.search discards tabs and line breaks but encodes spaces. Skip the separator only when nothing survives.
        if (query.All(c => c is '\t' or '\r' or '\n'))
        {
            return url;
        }

        var sent = WhatwgUrl.Parse(url.Href);
        if (sent is null)
        {
            return url;
        }

        var search = url.Search;
        var separator = search.Length == 0 || search.EndsWith('&') ? "" : "&";
        sent.SetSearch((search.Length == 0 ? "?" : search) + separator + query);
        return sent;
    }

    private static string EncodedParams(IEnumerable<KeyValuePair<string, RequestParamValue>> entries)
    {
        var builder = new StringBuilder();
        foreach (var pair in entries)
        {
            var value = pair.Value.Encode(pair.Key);
            if (builder.Length > 0)
            {
                builder.Append('&');
            }

            builder.Append(FormEncode(pair.Key)).Append('=').Append(FormEncode(value));
        }

        return builder.ToString();
    }

    /// <summary>The application/x-www-form-urlencoded serializer of <c>URLSearchParams.toString()</c>.</summary>
    private static string FormEncode(string value)
    {
        var builder = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            if (
                b
                is >= (byte)'a'
                    and <= (byte)'z'
                    or >= (byte)'A'
                    and <= (byte)'Z'
                    or >= (byte)'0'
                    and <= (byte)'9'
                    or (byte)'*'
                    or (byte)'-'
                    or (byte)'.'
                    or (byte)'_'
            )
            {
                builder.Append((char)b);
            }
            else if (b == ' ')
            {
                builder.Append('+');
            }
            else
            {
                builder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private TimeSpan? ResolveTimeout(TimeSpan? timeout, string api)
    {
        if (timeout is { } own)
        {
            Time.CheckStepTimeout(own, api);
            if (own.TotalMilliseconds > Time.MaxTimerMs)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"{api} timeout must be at most {Time.MaxTimerMs.ToString(CultureInfo.InvariantCulture)} milliseconds, got {(long)own.TotalMilliseconds}"
                );
            }

            return own == TimeSpan.Zero ? null : own;
        }

        return wiring.ActionTimeout > TimeSpan.Zero ? wiring.ActionTimeout : null;
    }

    private static WhatwgUrl RequestUrl(string? input, NormalizedBaseUrl? baseUrl)
    {
        if (string.IsNullOrEmpty(input))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "request: url must be a non-empty string, a path or an absolute http(s) URL"
            );
        }

        // Only an input with no scheme is a path; `http://[bad` stays malformed.
        if (baseUrl is null && !HasScheme(input))
        {
            throw new ConfigurationException(
                "APP_URL_REQUIRED",
                "request: a path needs an app URL to resolve against; the target declares no app.url, so pass an absolute URL"
            );
        }

        var url = WhatwgUrl.Parse(input, baseUrl?.Href)
            ?? throw new ConfigurationException("POLICY_DENIED", "request: malformed URL");
        if (url.Username.Length > 0 || url.Password.Length > 0)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "request: a URL must not contain credentials; send them in headers"
            );
        }

        if (url.Protocol is not ("http:" or "https:"))
        {
            throw new ConfigurationException(
                "POLICY_DENIED",
                "request: a URL must be a path or an absolute http(s) URL"
            );
        }

        return url;
    }

    private static string ShownUrl(WhatwgUrl url, NormalizedBaseUrl? baseUrl) =>
        url.Origin == baseUrl?.Origin ? url.Pathname : url.Origin + url.Pathname;

    private static string MethodOf(APIRequestFetchOptions? options)
    {
        var method = options?.Method;
        if (method is null)
        {
            return "GET";
        }

        if (!IsToken(method))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "request.fetch: method must be an HTTP method name, such as \"GET\""
            );
        }

        var upper = method.ToUpperInvariant();
        if (UnsendableMethods.Contains(upper))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"request.fetch: {upper} is not supported; CONNECT, TRACE, and TRACK cannot be sent"
            );
        }

        return NormalizedMethods.Contains(upper) ? upper : method;
    }

    private async Task<Response> ExchangeAsync(Prepared prepared, CancellationToken caller)
    {
        var label = prepared.Label;
        var upload = prepared.Upload;
        var phase = wiring.Budget.Token;
        if (phase.IsCancellationRequested)
        {
            throw BudgetFailure(label);
        }

        if (caller.IsCancellationRequested)
        {
            throw AbortedFailure(label, caller);
        }

        using var timeout =
            prepared.Timeout is { } ownTimeout && ownTimeout > TimeSpan.Zero
                ? new CancellationTokenSource(ownTimeout)
                : null;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            phase,
            caller,
            timeout?.Token ?? CancellationToken.None
        );
        // The body outlives the step: only the caller's signal and the end of the attempt control it after the headers (upstream's `bodySignal` and `lifetime`).
        var bodyScope = CancellationTokenSource.CreateLinkedTokenSource(wiring.Lifetime, caller);
        HttpResponseMessage? response = null;
        var handedOver = false;
        var requests = new List<HttpRequestMessage>();
        try
        {
            using var message = BuildMessage(prepared, prepared.Method, new Uri(prepared.Url.Href), keepBody: true, []);
            var follow = prepared.Redirect == RequestRedirect.Follow;
            // The handler does not follow redirects itself: the fixture follows them so `redirected` comes from the hops that happened (upstream's Fetch `redirected`).
            response = await Client
                .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                .ConfigureAwait(false);
            var redirected = false;
            if (IsRedirectStatus((int)response.StatusCode) && prepared.Redirect == RequestRedirect.Error)
            {
                upload?.Cancel();
                throw new APIRequestError(
                    APIRequestErrorKind.Redirect,
                    prepared.Integrity.Length > 0
                        ? $"{label} refused a redirect"
                        : $"{label} refused a redirect (HTTP {(int)response.StatusCode})"
                );
            }

            var method = prepared.Method;
            var current = new Uri(prepared.Url.Href);
            var keepBody = true;
            var droppedHeaders = new HashSet<string>(StringComparer.Ordinal);
            var redirects = 0;
            while (follow && IsRedirectStatus((int)response.StatusCode))
            {
                if (!TryRedirectLocation(response, out var location))
                {
                    break;
                }

                if (!Uri.TryCreate(current, location, out var next))
                {
                    throw new APIRequestError(
                        APIRequestErrorKind.Network,
                        $"{label} failed: fetch failed: Invalid URL"
                    );
                }

                if (next.Scheme is not ("http" or "https"))
                {
                    throw new APIRequestError(
                        APIRequestErrorKind.Network,
                        $"{label} failed: fetch failed: URL scheme must be a HTTP(S) scheme"
                    );
                }

                var status = (int)response.StatusCode;
                // A streamed upload is not replayed: a 303 follows as a GET without the body, the others fail.
                if (upload is not null && keepBody && status != 303)
                {
                    throw new APIRequestError(
                        APIRequestErrorKind.Network,
                        $"{label} failed: fetch failed: streamed upload cannot follow a redirect"
                    );
                }

                if (redirects >= MaxRedirects)
                {
                    throw new APIRequestError(
                        APIRequestErrorKind.Network,
                        $"{label} failed: fetch failed: redirect count exceeded"
                    );
                }

                var switchToGet =
                    (status is 301 or 302 && method == "POST") || (status == 303 && method is not ("GET" or "HEAD"));
                if (switchToGet)
                {
                    method = "GET";
                    keepBody = false;
                    droppedHeaders.Add("content-type");
                    droppedHeaders.Add("content-encoding");
                    droppedHeaders.Add("content-language");
                    droppedHeaders.Add("content-location");
                }

                if (!IsSameOrigin(current, next))
                {
                    droppedHeaders.Add("authorization");
                    droppedHeaders.Add("cookie");
                    droppedHeaders.Add("proxy-authorization");
                }

                response.Dispose();
                response = null;
                var nextMessage = BuildMessage(prepared, method, next, keepBody, droppedHeaders);
                requests.Add(nextMessage);
                response = await Client
                    .SendAsync(nextMessage, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                    .ConfigureAwait(false);
                redirected = true;
                redirects++;
                current = response.RequestMessage?.RequestUri ?? next;
            }

            var result = BuildResponse(prepared, response, label, redirected, bodyScope, caller);
            handedOver = true;
            if (prepared.Integrity.Length > 0)
            {
                // Fetch resolves a call with an `integrity` option only after its digest matched the whole body, under the call's timeout (undici).
                try
                {
                    await result.Clone().BytesAsync(linked.Token).ConfigureAwait(false);
                }
                catch
                {
                    result.CancelBody();
                    throw;
                }
            }

            return result;
        }
        catch (OperationCanceledException) when (phase.IsCancellationRequested)
        {
            throw BudgetFailure(label);
        }
        catch (OperationCanceledException) when (caller.IsCancellationRequested)
        {
            throw AbortedFailure(label, caller);
        }
        catch (OperationCanceledException) when (timeout?.IsCancellationRequested == true)
        {
            throw TimeoutFailure(label, prepared.Timeout!.Value);
        }
        catch (Exception cause)
            when (cause is HttpRequestException or IOException or SocketException || upload?.Failure is not null)
        {
            if (phase.IsCancellationRequested)
            {
                throw BudgetFailure(label);
            }

            if (caller.IsCancellationRequested)
            {
                throw AbortedFailure(label, caller);
            }

            if (timeout?.IsCancellationRequested == true)
            {
                throw TimeoutFailure(label, prepared.Timeout!.Value);
            }

            if (upload?.Failure is { } fault)
            {
                throw ErrorSerializer.WithCallerCause(
                    new APIRequestError(APIRequestErrorKind.Network, $"{label} failed during a streamed upload", fault),
                    fault
                );
            }

            throw new APIRequestError(
                APIRequestErrorKind.Network,
                $"{label} failed: fetch failed: {NetworkReason(cause)}",
                cause
            );
        }
        finally
        {
            foreach (var request in requests)
            {
                request.Dispose();
            }

            if (!handedOver)
            {
                response?.Dispose();
                bodyScope.Dispose();
            }
        }
    }

    /// <summary>
    /// The response at its headers: the body stays unread, shared by the response and its clones. A call with no body to read (a <c>HEAD</c>
    /// call, 101, 204, 205, and 304) has none, and its connection is released here.
    /// </summary>
    private static Response BuildResponse(
        Prepared prepared,
        HttpResponseMessage response,
        string label,
        bool redirected,
        CancellationTokenSource bodyScope,
        CancellationToken caller
    )
    {
        var status = (int)response.StatusCode;
        var headers = new Headers(ResponseHeaderEntries(response));
        var url = (response.RequestMessage?.RequestUri?.GetLeftPart(UriPartial.Query) ?? prepared.Url.Href);
        BodyTee? tee = null;
        if (prepared.Method != "HEAD" && status is not (101 or 204 or 205 or 304))
        {
            tee = new BodyTee(response, bodyScope.Token, bodyScope, caller);
        }
        else
        {
            response.Dispose();
            bodyScope.Dispose();
        }

        return new Response(
            url,
            status,
            response.ReasonPhrase ?? "",
            redirected,
            headers,
            tee,
            label,
            prepared.Integrity
        );
    }

    /// <summary>The Location header value when the response has one, joined like Fetch's <c>headers.get('location')</c>.</summary>
    private static bool TryRedirectLocation(HttpResponseMessage response, out string location)
    {
        if (response.Headers.TryGetValues("Location", out var values))
        {
            location = string.Join(", ", values);
            return true;
        }

        location = "";
        return false;
    }

    private static HttpRequestMessage BuildMessage(
        Prepared prepared,
        string method,
        Uri url,
        bool keepBody,
        HashSet<string> droppedHeaders
    )
    {
        var message = new HttpRequestMessage(new HttpMethod(method), url);
        string? userContentType = null;
        var hasContentType =
            keepBody
            && !droppedHeaders.Contains("content-type")
            && prepared.Headers.TryGet("content-type", out userContentType);
        if (keepBody && (prepared.Upload is not null || prepared.Body is not null || hasContentType))
        {
            HttpContent content = prepared.Upload is { } upload ? upload : new ByteArrayContent(prepared.Body ?? []);
            var contentType = hasContentType ? userContentType : prepared.BodyContentType;
            if (contentType is not null)
            {
                content.Headers.TryAddWithoutValidation("Content-Type", contentType);
            }

            message.Content = content;
        }

        foreach (var entry in prepared.Headers.Entries)
        {
            if (entry.Lower == "content-type" || droppedHeaders.Contains(entry.Lower))
            {
                continue;
            }

            AddHeader(message, entry);
        }

        return message;
    }

    private static void AddHeader(HttpRequestMessage message, HeaderEntry entry)
    {
        if (entry.Lower == "connection")
        {
            if (string.Equals(entry.Value.Trim(), "close", StringComparison.OrdinalIgnoreCase))
            {
                message.Headers.ConnectionClose = true;
            }
            else
            {
                message.Headers.TryAddWithoutValidation("Connection", "keep-alive");
            }

            return;
        }

        if (message.Headers.TryAddWithoutValidation(entry.Name, entry.Value))
        {
            return;
        }

        if (message.Content is null)
        {
            message.Content = new ByteArrayContent([]);
        }

        if (!message.Content.Headers.TryAddWithoutValidation(entry.Name, entry.Value))
        {
            throw new TestException("INVALID_ARGUMENT", $"request: header \"{entry.Name}\" cannot be sent");
        }
    }

    private static IEnumerable<KeyValuePair<string, IEnumerable<string>>> ResponseHeaderEntries(
        HttpResponseMessage response
    ) => response.Content is { } content ? response.Headers.Concat(content.Headers) : response.Headers;

    private static bool IsRedirectStatus(int status) => status is 301 or 302 or 303 or 307 or 308;

    private Exception BudgetFailure(string label) =>
        wiring.Budget.AbortReason() ?? new TestException(ErrorSerializer.Cancelled, $"{label} cancelled");

    /// <summary>
    /// The failure of a call the caller's token aborted: <see cref="APIRequestErrorKind.Aborted"/>, with the reason a
    /// <see cref="CancellationSignal"/> carries kept as the caller's own cause and left out of reports (upstream's <c>withCallerCause</c>).
    /// </summary>
    private static APIRequestError AbortedFailure(string label, CancellationToken caller)
    {
        var message = $"{label} was aborted by its signal";
        return CancelReasons.For(caller) is { } reason
            ? ErrorSerializer.WithCallerCause(new APIRequestError(APIRequestErrorKind.Aborted, message, reason), reason)
            : new APIRequestError(APIRequestErrorKind.Aborted, message);
    }

    private static APIRequestError TimeoutFailure(string label, TimeSpan timeout) =>
        new(APIRequestErrorKind.Timeout, $"{label} exceeded its timeout of {(long)timeout.TotalMilliseconds}ms");

    private static string NetworkReason(Exception cause)
    {
        var inner = cause;
        while (inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }

        if (inner is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
        {
            return "connect ECONNREFUSED";
        }

        return string.IsNullOrWhiteSpace(cause.Message) ? inner.Message : cause.Message;
    }

    private static bool HasScheme(string input)
    {
        if (input.Length == 0 || !char.IsAsciiLetter(input[0]))
        {
            return false;
        }

        for (var i = 1; i < input.Length; i++)
        {
            var ch = input[i];
            if (ch == ':')
            {
                return true;
            }

            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('+' or '-' or '.'))
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsToken(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (
                !char.IsAsciiLetterOrDigit(ch)
                && ch
                    is not (
                        '!'
                        or '#'
                        or '$'
                        or '%'
                        or '&'
                        or '\''
                        or '*'
                        or '+'
                        or '-'
                        or '.'
                        or '^'
                        or '_'
                        or '`'
                        or '|'
                        or '~'
                    )
            )
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidHeaderValue(string value)
    {
        foreach (var ch in value)
        {
            if (ch == '\t' || (ch >= 0x20 && ch <= 0x7E) || (ch >= 0x80 && ch <= 0xFF))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    /// <summary>
    /// Fetch can reject a response read if the upload fails after headers arrive. Give Fetch a safe error and keep the original for the
    /// caller of the request (upstream's <c>GuardedUpload</c>, <c>run/request.ts</c>). .NET's streamed body is a <see cref="StreamContent"/>:
    /// it can be sent once, and a failed, cancelled, or refused call disposes its stream.
    /// </summary>
    private sealed class GuardedUpload : HttpContent
    {
        private static readonly ConditionalWeakTable<HttpContent, object> Claims = new();
        private static readonly Lock ClaimGate = new();
        private static readonly object ClaimMark = new();

        private readonly StreamContent _inner;
        private readonly Lock _gate = new();
        private readonly bool _owns;
        private bool _done;
        private Exception? _failure;

        public GuardedUpload(StreamContent inner)
        {
            _inner = inner;
            ContentType = inner.Headers.ContentType?.ToString();
            // A body stream can be sent once. Leave an active upload to its owner.
            lock (ClaimGate)
            {
                if (Claims.TryGetValue(inner, out _))
                {
                    return;
                }

                _owns = true;
                Claims.Add(inner, ClaimMark);
            }
        }

        public string? ContentType { get; }

        public Exception? Failure
        {
            get
            {
                lock (_gate)
                {
                    return _failure;
                }
            }
        }

        /// <summary>Check availability once the request has a step label.</summary>
        public void Claim()
        {
            if (!_owns)
            {
                throw new TestException("INVALID_ARGUMENT", "request: a body stream must be unlocked and unread");
            }
        }

        /// <summary>Stop a pending upload when the call is refused, fails, or is aborted; the stream is released.</summary>
        public void Cancel() => Finish(completed: false);

        [SlopwatchSuppress(
            "SW003",
            "A custom stream can throw synchronously during cleanup; the call's own failure is what gets reported"
        )]
        private void Finish(bool completed)
        {
            lock (_gate)
            {
                if (_done)
                {
                    return;
                }

                _done = true;
            }

            try
            {
                // A completed upload leaves the caller's stream as it is, as upstream's cancel() does on completion.
                if (_owns && !completed)
                {
                    _inner.Dispose();
                }
            }
#pragma warning disable CA1031 // A custom stream can throw synchronously during cleanup.
            catch (Exception) { }
#pragma warning restore CA1031
        }

        protected override bool TryComputeLength(out long length)
        {
            // A streamed upload has no length of its own: Fetch sends it chunked.
            length = 0;
            return false;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            await SerializeToStreamAsync(stream, context, CancellationToken.None).ConfigureAwait(false);

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken
        )
        {
            lock (_gate)
            {
                if (_done)
                {
                    return;
                }
            }

            var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = cancellationToken.Register(() =>
            {
                Cancel();
                cancelled.TrySetResult();
            });
            try
            {
                var copy = _inner.CopyToAsync(stream, context, cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                {
                    Observe(copy);
                    throw new OperationCanceledException(cancellationToken);
                }

                if (await Task.WhenAny(copy, cancelled.Task).ConfigureAwait(false) != copy)
                {
                    Observe(copy);
                    throw new OperationCanceledException(cancellationToken);
                }

                await copy.ConfigureAwait(false);
                Finish(completed: true);
            }
            catch (Exception ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                lock (_gate)
                {
                    _failure ??= ex;
                }

                Finish(completed: false);
                throw new Exception("upload stream failed");
            }
        }

        private static void Observe(Task task) =>
            _ = task.ContinueWith(
                static finished => _ = finished.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
    }

    /// <summary>One call, checked before it is sent: its step label, and what goes out or why it cannot.</summary>
    private sealed record Prepared(string Label, Exception? Refused)
    {
        public string Method { get; init; } = "";
        public WhatwgUrl Url { get; init; } = null!;
        public byte[]? Body { get; init; }
        public string? BodyContentType { get; init; }
        public GuardedUpload? Upload { get; init; }
        public string Integrity { get; init; } = "";
        public HeaderMap Headers { get; init; } = new();
        public TimeSpan? Timeout { get; init; }
        public RequestRedirect Redirect { get; init; }
    }

    /// <summary>The request headers as Fetch's <c>Headers</c> holds them: lower-cased names, joined repeated values, in insertion order.</summary>
    private sealed class HeaderMap
    {
        private readonly List<HeaderEntry> _entries = [];

        public IReadOnlyList<HeaderEntry> Entries => _entries;

        public bool Has(string lowerName) => _entries.Exists(entry => entry.Lower == lowerName);

        public string? Get(string lowerName) => _entries.Find(entry => entry.Lower == lowerName)?.Value;

        public bool TryGet(string lowerName, out string? value)
        {
            var found = _entries.Find(entry => entry.Lower == lowerName);
            value = found?.Value;
            return found is not null;
        }

        public void Append(string name, string value)
        {
            var lower = name.ToLowerInvariant();
            var existing = _entries.Find(entry => entry.Lower == lower);
            if (existing is not null)
            {
                existing.Value += (lower == "cookie" ? "; " : ", ") + value;
                return;
            }

            _entries.Add(new HeaderEntry(name, lower, value));
        }
    }

    private sealed class HeaderEntry(string name, string lower, string value)
    {
        public string Name { get; } = name;
        public string Lower { get; } = lower;
        public string Value { get; set; } = value;
    }
}
