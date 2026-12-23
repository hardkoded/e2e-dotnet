// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E;

namespace E2E.BrowserStack;

/// <summary>A loopback WebDriver proxy: it listens on a random loopback port and forwards every request to the endpoint named by
/// <c>BROWSERSTACK_WEBDRIVER_ENDPOINT</c>, rewriting <c>POST /session</c> bodies to inject the BrowserStack Local capabilities.</summary>
public sealed class LocalProxy : IAsyncDisposable
{
    private readonly HttpListener _listener;
    private readonly Uri _upstream;
    private readonly string? _localIdentifier;

    private LocalProxy(HttpListener listener, Uri upstream, string? localIdentifier, string url)
    {
        _listener = listener;
        _upstream = upstream;
        _localIdentifier = localIdentifier;
        Url = url;
    }

    /// <summary>The proxy's url: <c>http://127.0.0.1:&lt;port&gt;/</c>.</summary>
    public string Url { get; }

    /// <summary>Starts the proxy on a random loopback port.</summary>
    public static Task<LocalProxy> StartAsync(IReadOnlyDictionary<string, string?> env, string? localIdentifier)
    {
        var upstream = ResolveUpstreamEndpoint(env);
        var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        var port = ((IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        var listener = new HttpListener();
        listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
        listener.Start();
        var proxy = new LocalProxy(listener, upstream, localIdentifier, "http://127.0.0.1:" + port + "/");
        _ = Task.Run(() => proxy.AcceptLoopAsync()).ConfigureAwait(false);
        return Task.FromResult(proxy);
    }

    private async Task AcceptLoopAsync()
    {
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = _listener.GetContext();
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (HttpListenerException)
            {
                return;
            }

            _ = Task.Run(() => HandleContextAsync(context)).ConfigureAwait(false);
        }
    }

    [SlopwatchSuppress("SW003", "A client that hangs up stops the forward; the next request is unaffected")]
    private async Task HandleContextAsync(HttpListenerContext context)
    {
        var request = context.Request;
        try
        {
            string target;
            if (request.RawUrl is { } raw)
            {
                target = raw;
            }
            else if (request.Url is { } url)
            {
                target = url.PathAndQuery;
            }
            else
            {
                target = "/";
            }

            if (target.Contains("://"))
            {
                var absolute = new Uri(target);
                if (!IsWithinUpstream(absolute))
                {
                    await WriteBadRequestAsync(context.Response).ConfigureAwait(false);
                    return;
                }

                target = absolute.AbsolutePath + absolute.Query;
            }

            var method = request.HttpMethod ?? "GET";
            var body = await ReadBodyAsync(request).ConfigureAwait(false);

            if (method == "POST" && target == "/session")
            {
                body = InjectLocalCapabilities(body, _localIdentifier);
            }

            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            using var httpRequest = new HttpRequestMessage(
                new HttpMethod(method),
                new Uri(_upstream, target.TrimStart('/'))
            );
            foreach (var key in request.Headers.Keys)
            {
                var name = (string)key;
                if (IsHopHeader(name))
                {
                    continue;
                }

                var values = request.Headers.GetValues(name);
                if (values is not null)
                {
                    foreach (var value in values)
                    {
                        httpRequest.Headers.TryAddWithoutValidation(name, value);
                    }
                }
            }

            if (body is not null && method != "GET" && method != "HEAD")
            {
                httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            using var response = await http.SendAsync(httpRequest).ConfigureAwait(false);
            await WriteResponseAsync(context.Response, response).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The client is gone.
        }
    }

    private static bool IsHopHeader(string name)
    {
        return name.Equals("host", StringComparison.OrdinalIgnoreCase)
            || name.Equals("connection", StringComparison.OrdinalIgnoreCase)
            || name.Equals("content-length", StringComparison.OrdinalIgnoreCase)
            || name.Equals("transfer-encoding", StringComparison.OrdinalIgnoreCase)
            || name.Equals("keep-alive", StringComparison.OrdinalIgnoreCase)
            || name.Equals("upgrade", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsWithinUpstream(Uri absolute)
    {
        var origin = new Uri(_upstream.GetLeftPart(UriPartial.Authority));
        return absolute.Host == origin.Host
            && absolute.Port == origin.Port
            && absolute.AbsolutePath.StartsWith(_upstream.AbsolutePath, StringComparison.Ordinal);
    }

    private static async Task WriteBadRequestAsync(HttpListenerResponse response)
    {
        var payload = Encoding.UTF8.GetBytes(
            "{\"value\":{\"error\":\"unknown error\",\"message\":\"request target is outside the BrowserStack endpoint\"}}"
        );
        response.StatusCode = 502;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = payload.Length;
        await response.OutputStream.WriteAsync(payload).ConfigureAwait(false);
        response.Close();
    }

    private static async Task<string?> ReadBodyAsync(HttpListenerRequest request)
    {
        if (!request.HasEntityBody)
        {
            return null;
        }

        using var memory = new MemoryStream();
        await request.InputStream.CopyToAsync(memory).ConfigureAwait(false);
        if (memory.Length == 0)
        {
            return null;
        }

        return Encoding.UTF8.GetString(memory.ToArray());
    }

    private static string? InjectLocalCapabilities(string? body, string? localIdentifier)
    {
        if (body is null)
        {
            return body;
        }

        JsonNode? rootNode;
        try
        {
            rootNode = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return body;
        }

        if (rootNode is not JsonObject root)
        {
            return body;
        }

        if (root["capabilities"] is not JsonObject capabilities)
        {
            return body;
        }

        if (capabilities["alwaysMatch"] is not JsonObject alwaysMatch)
        {
            return body;
        }

        JsonObject? options = alwaysMatch["bstack:options"] as JsonObject;
        if (options is null)
        {
            options = new JsonObject();
        }

        options["local"] = true;
        if (localIdentifier is not null)
        {
            options["localIdentifier"] = localIdentifier;
        }

        alwaysMatch["bstack:options"] = options;
        capabilities["alwaysMatch"] = alwaysMatch;
        root["capabilities"] = capabilities;
        return root.ToJsonString();
    }

    private static async Task WriteResponseAsync(HttpListenerResponse response, HttpResponseMessage message)
    {
        response.StatusCode = (int)message.StatusCode;
        if (message.Headers.TryGetValues("content-type", out var contentTypes))
        {
            response.ContentType = contentTypes.FirstOrDefault();
        }

        var payload = await message.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        response.ContentLength64 = payload.Length;
        await response.OutputStream.WriteAsync(payload).ConfigureAwait(false);
        response.Close();
    }

    private static Uri ResolveUpstreamEndpoint(IReadOnlyDictionary<string, string?> env)
    {
        var raw = env.GetValueOrDefault("BROWSERSTACK_WEBDRIVER_ENDPOINT")?.Trim();
        var value = raw is null || raw == "" ? "https://hub-cloud.browserstack.com/wd/hub/" : raw;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || (url.Scheme != "http" && url.Scheme != "https"))
        {
            throw new ConfigurationException("INVALID_CONFIG", "BROWSERSTACK_WEBDRIVER_ENDPOINT is not an http(s) URL");
        }

        if (url.Scheme == "http" && !IsLoopbackHost(url.Host))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"BROWSERSTACK_WEBDRIVER_ENDPOINT refuses cleartext http to {url.Host}; use https, a loopback address, or set AGENT_DEVICE_ALLOW_INSECURE_TRANSPORT=1"
            );
        }

        if (!url.AbsolutePath.EndsWith('/'))
        {
            url = new Uri(url.AbsoluteUri.TrimEnd('/') + "/");
        }

        return url;
    }

    private static bool IsLoopbackHost(string hostname)
    {
        var normalized = hostname.Trim().ToLowerInvariant();
        if (normalized == "localhost")
        {
            return true;
        }

        return IPAddress.TryParse(normalized, out var address) && address.Equals(IPAddress.Loopback);
    }

    /// <inheritdoc />
    [SlopwatchSuppress("SW003", "The listener is already stopped when disposal runs again")]
    public ValueTask DisposeAsync()
    {
        try
        {
            _listener.Stop();
        }
        catch (HttpListenerException) { }

        return ValueTask.CompletedTask;
    }
}
