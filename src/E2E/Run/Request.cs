// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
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
    /// <see cref="MultipartFormDataContent"/> (a multipart form), or a <see cref="ByteArrayContent"/> (a blob or bytes). Not with <see cref="Json"/>.
    /// The content is read when the call is made, so later changes to it change nothing; a stream is not supported.
    /// </summary>
    public HttpContent? Body { get; init; }

    /// <summary>How long to wait for the whole call; defaults to the action timeout. Zero sets no limit of its own, so only the running test's or hook's budget bounds the call.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>How redirects are handled. Defaults to <see cref="RequestRedirect.Follow"/>.</summary>
    public RequestRedirect Redirect { get; init; } = RequestRedirect.Follow;
}

/// <summary><see cref="APIRequest.FetchAsync"/> options: the method beside the rest (upstream's <c>APIRequestFetchOptions</c>).</summary>
public sealed record APIRequestFetchOptions : APIRequestOptions
{
    /// <summary>The HTTP method; <c>GET</c> by default. Any HTTP method name but <c>CONNECT</c>, <c>TRACE</c>, and <c>TRACK</c>; sent upper-cased.</summary>
    public string? Method { get; init; }
}

/// <summary>
/// The <c>request</c> fixture: HTTP calls from a test, each one a step in the report bounded by the test's budget (upstream's
/// <c>APIRequest</c>, <c>core/types.ts</c>). A path resolves against the target's app URL; an absolute <c>http</c> or <c>https</c> URL goes
/// where it names. Each call returns once the whole response body is read.
/// </summary>
public interface APIRequest
{
    /// <summary>Sends a request with <paramref name="options"/>'s method (<c>GET</c> by default).</summary>
    Task<WebResponse> FetchAsync(
        string url,
        APIRequestFetchOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>GET</c> request.</summary>
    Task<WebResponse> GetAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>POST</c> request.</summary>
    Task<WebResponse> PostAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>PUT</c> request.</summary>
    Task<WebResponse> PutAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>PATCH</c> request.</summary>
    Task<WebResponse> PatchAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>DELETE</c> request.</summary>
    Task<WebResponse> DeleteAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a <c>HEAD</c> request.</summary>
    Task<WebResponse> HeadAsync(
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
    TimeSpan ActionTimeout
);

/// <summary>Builds the <c>request</c> fixture over one attempt (upstream's <c>createRequest</c>, <c>run/request.ts</c>).</summary>
internal sealed class RequestFixture(RequestWiring wiring) : APIRequest
{
    private const string HeadersShape =
        "request: headers must be a plain object, a Headers, or an iterable of [name, value] entries";

    private const string BodiesMessage =
        "request: body must be a StringContent, FormUrlEncodedContent, MultipartFormDataContent, or ByteArrayContent; a stream is not supported";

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

    private static readonly JsonSerializerOptions RequestJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly HttpClient FollowClient = NewClient(allowRedirects: true);
    private static readonly HttpClient ManualClient = NewClient(allowRedirects: false);

    public Task<WebResponse> FetchAsync(
        string url,
        APIRequestFetchOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.fetch", () => MethodOf(options), url, options, cancellationToken);

    public Task<WebResponse> GetAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.get", () => "GET", url, options, cancellationToken);

    public Task<WebResponse> PostAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.post", () => "POST", url, options, cancellationToken);

    public Task<WebResponse> PutAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.put", () => "PUT", url, options, cancellationToken);

    public Task<WebResponse> PatchAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.patch", () => "PATCH", url, options, cancellationToken);

    public Task<WebResponse> DeleteAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.delete", () => "DELETE", url, options, cancellationToken);

    public Task<WebResponse> HeadAsync(
        string url,
        APIRequestOptions? options = null,
        CancellationToken cancellationToken = default
    ) => SendAsync("request.head", () => "HEAD", url, options, cancellationToken);

    private static HttpClient NewClient(bool allowRedirects) =>
        new(
            new SocketsHttpHandler
            {
                AllowAutoRedirect = allowRedirects,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.None,
            }
        )
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        };

    /// <summary>
    /// Sends one request inside a <c>resource</c> step and returns its buffered response. A refused call still opens the step and fails inside it;
    /// its label is <c>METHOD /path</c> once the method and URL passed, else empty, so nothing a refused URL holds is shown.
    /// </summary>
    private Task<WebResponse> SendAsync(
        string api,
        Func<string> readMethod,
        string url,
        APIRequestOptions? options,
        CancellationToken cancellationToken
    )
    {
        var prepared = Prepare(api, readMethod, url, options);
        return wiring.Steps.RunAsync(StepKind.Resource, api, prepared.Label, async () =>
        {
            if (prepared.Refused is { } refused)
            {
                ExceptionDispatchInfo.Capture(refused).Throw();
            }

            return await ExchangeAsync(prepared, cancellationToken).ConfigureAwait(false);
        });
    }

    private Prepared Prepare(string api, Func<string> readMethod, string url, APIRequestOptions? options)
    {
        string method;
        WhatwgUrl parsed;
        try
        {
            method = readMethod();
            parsed = RequestUrl(url, wiring.Base);
        }
        catch (Exception refused)
        {
            return new Prepared("", refused);
        }

        var label = $"{method} {ShownUrl(parsed, wiring.Base)}";
        try
        {
            return PrepareOptions(api, method, label, parsed, options);
        }
        catch (Exception refused)
        {
            return new Prepared(label, refused);
        }
    }

    private Prepared PrepareOptions(string api, string method, string label, WhatwgUrl url, APIRequestOptions? options)
    {
        var headers = BuildHeaders(options?.Headers);
        var json = options?.Json;
        var raw = options?.Body;
        if (json is not null && raw is not null)
        {
            throw new TestException("INVALID_ARGUMENT", "request: pass json or body, not both");
        }

        byte[]? body = null;
        string? bodyContentType = null;
        var hasBody = false;
        if (raw is not null)
        {
            (body, bodyContentType) = ReadBody(raw, headers);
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

        var sent = WithParams(url, options);
        var timeout = ResolveTimeout(options?.Timeout, api);
        sent.RemoveFragment();
        return new Prepared(label, null)
        {
            Method = method,
            Url = sent,
            Body = body,
            BodyContentType = bodyContentType,
            Headers = headers,
            Timeout = timeout,
            Redirect = options?.Redirect ?? RequestRedirect.Follow,
        };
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

        return upper;
    }

    private async Task<WebResponse> ExchangeAsync(Prepared prepared, CancellationToken caller)
    {
        var label = prepared.Label;
        var phase = wiring.Budget.Token;
        if (phase.IsCancellationRequested)
        {
            throw BudgetFailure(label);
        }

        if (caller.IsCancellationRequested)
        {
            throw new TestException("ACTION_FAILED", $"{label} was aborted by its signal");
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
        try
        {
            using var message = BuildMessage(prepared);
            var client = prepared.Redirect == RequestRedirect.Follow ? FollowClient : ManualClient;
            using var response = await client
                .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                .ConfigureAwait(false);
            if (prepared.Redirect == RequestRedirect.Error && IsRedirectStatus((int)response.StatusCode))
            {
                throw new TestException(
                    "ACTION_FAILED",
                    $"{label} failed: fetch failed: redirect mode is set to error"
                );
            }

            var bytes = response.Content is null
                ? []
                : await response.Content.ReadAsByteArrayAsync(linked.Token).ConfigureAwait(false);
            var headers = ResponseHeadersOf(response);
            var url = response.RequestMessage?.RequestUri?.GetLeftPart(UriPartial.Query) ?? prepared.Url.Href;
            return new WebResponse(url, (int)response.StatusCode, response.ReasonPhrase ?? "", headers, bytes, label);
        }
        catch (OperationCanceledException) when (phase.IsCancellationRequested)
        {
            throw BudgetFailure(label);
        }
        catch (OperationCanceledException) when (caller.IsCancellationRequested)
        {
            throw new TestException("ACTION_FAILED", $"{label} was aborted by its signal");
        }
        catch (OperationCanceledException) when (timeout?.IsCancellationRequested == true)
        {
            throw TimeoutFailure(label, prepared.Timeout!.Value);
        }
        catch (Exception cause) when (cause is HttpRequestException or IOException or SocketException)
        {
            if (phase.IsCancellationRequested)
            {
                throw BudgetFailure(label);
            }

            if (caller.IsCancellationRequested)
            {
                throw new TestException("ACTION_FAILED", $"{label} was aborted by its signal");
            }

            if (timeout?.IsCancellationRequested == true)
            {
                throw TimeoutFailure(label, prepared.Timeout!.Value);
            }

            throw new TestException("ACTION_FAILED", $"{label} failed: fetch failed: {NetworkReason(cause)}", cause);
        }
    }

    private static HttpRequestMessage BuildMessage(Prepared prepared)
    {
        var message = new HttpRequestMessage(new HttpMethod(prepared.Method), new Uri(prepared.Url.Href));
        var hasContentType = prepared.Headers.TryGet("content-type", out var userContentType);
        if (prepared.Body is not null || hasContentType)
        {
            var content = new ByteArrayContent(prepared.Body ?? []);
            var contentType = hasContentType ? userContentType : prepared.BodyContentType;
            if (contentType is not null)
            {
                content.Headers.TryAddWithoutValidation("Content-Type", contentType);
            }

            message.Content = content;
        }

        foreach (var entry in prepared.Headers.Entries)
        {
            if (entry.Lower == "content-type")
            {
                continue;
            }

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

                continue;
            }

            if (
                !message.Headers.TryAddWithoutValidation(entry.Name, entry.Value)
                && (
                    message.Content is null || !message.Content.Headers.TryAddWithoutValidation(entry.Name, entry.Value)
                )
            )
            {
                throw new TestException("INVALID_ARGUMENT", $"request: header \"{entry.Name}\" cannot be sent");
            }
        }

        return message;
    }

    private static IReadOnlyDictionary<string, string> ResponseHeadersOf(HttpResponseMessage response)
    {
        var values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers)
        {
            foreach (var pair in headers)
            {
                var name = pair.Key.ToLowerInvariant();
                if (!values.TryGetValue(name, out var list))
                {
                    list = [];
                    values[name] = list;
                }

                list.AddRange(pair.Value);
            }
        }

        Add(response.Headers);
        if (response.Content is { } content)
        {
            Add(content.Headers);
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in values)
        {
            result[pair.Key] = pair.Key == "set-cookie" ? string.Join("\n", pair.Value) : string.Join(", ", pair.Value);
        }

        return result;
    }

    private static bool IsRedirectStatus(int status) => status is 301 or 302 or 303 or 307 or 308;

    private Exception BudgetFailure(string label) =>
        wiring.Budget.AbortReason() ?? new TestException(ErrorSerializer.Cancelled, $"{label} cancelled");

    private static TestException TimeoutFailure(string label, TimeSpan timeout) =>
        new("ACTION_FAILED", $"{label} exceeded its timeout of {(long)timeout.TotalMilliseconds}ms");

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

    /// <summary>One call, checked before it is sent: its step label, and what goes out or why it cannot.</summary>
    private sealed record Prepared(string Label, Exception? Refused)
    {
        public string Method { get; init; } = "";
        public WhatwgUrl Url { get; init; } = null!;
        public byte[]? Body { get; init; }
        public string? BodyContentType { get; init; }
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
