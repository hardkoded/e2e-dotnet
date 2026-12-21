// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Tests.RequestFixture;

/// <summary>
/// The small JSON API of upstream's <c>request-fixture.test.ts</c> (<c>startApi</c>): a raw HTTP/1.1 server on loopback, so the tests see
/// the request line, the raw header lines and dropped connections exactly as they were sent.
/// </summary>
internal sealed class RequestApiServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;
    private readonly ConcurrentQueue<string> _closed = new();
    private readonly ConcurrentQueue<string> _paths = new();
    private int _redirectLoopHits;

    private RequestApiServer(TcpListener listener)
    {
        _listener = listener;
        Url =
            "http://127.0.0.1:"
            + ((IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _accepting = Task.Run(AcceptAsync);
    }

    public string Url { get; }

    /// <summary>The <c>who</c> names of the hanging calls whose connection the client dropped.</summary>
    public IReadOnlyList<string> Closed => [.. _closed.Order(StringComparer.Ordinal)];

    /// <summary>Every path the server was asked for.</summary>
    public IReadOnlyList<string> Paths => [.. _paths];

    public static RequestApiServer Start()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return new RequestApiServer(listener);
    }

    [SlopwatchSuppress(
        "SW003",
        "Best-effort loopback test server cleanup: the listener is stopped and the test checks the client's outcome"
    )]
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        try
        {
            await _accepting.ConfigureAwait(false);
        }
        catch (SocketException) { }
        catch (ObjectDisposedException) { }
        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return;
            }

            _ = Task.Run(() => ServeAsync(client), CancellationToken.None);
        }
    }

    private sealed class Request(string method, string target, List<(string Name, string Value)> headers, byte[] body)
    {
        public string Method { get; } = method;
        public string Target { get; } = target;
        public List<(string Name, string Value)> Headers { get; } = headers;
        public byte[] Body { get; } = body;

        public string? Header(string name)
        {
            var values = Headers
                .Where(pair => string.Equals(pair.Name, name, StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.Value)
                .ToList();
            return values.Count == 0
                ? null
                : string.Join(name.Equals("cookie", StringComparison.OrdinalIgnoreCase) ? "; " : ", ", values);
        }
    }

    private sealed class Responder
    {
        public string? Who { get; init; }
        public bool Slow { get; init; }
        public bool Stall { get; init; }
        public bool Hang { get; init; }
        public int Status { get; init; } = 200;
        public string Reason { get; init; } = "OK";
        public List<(string Name, string Value)> Headers { get; } = [];
        public byte[] Body { get; init; } = [];
    }

    [SlopwatchSuppress(
        "SW003",
        "The loopback test server drops a client that cancelled or disconnected; the test checks the client's outcome"
    )]
    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            Request? request;
            try
            {
                request = await ReadRequestAsync(stream).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return;
            }

            if (request is null)
            {
                return;
            }

            var url = new Uri("http://localhost" + request.Target);
            _paths.Enqueue(url.AbsolutePath);
            var response =
                url.AbsolutePath == "/api/closed"
                    ? new Responder { Body = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(Closed)) }
                    : ResponderFor(request, url);
            if (response.Hang)
            {
                await WaitForCloseAsync(stream, response.Who).ConfigureAwait(false);
                return;
            }

            try
            {
                if (response.Stall)
                {
                    await WriteAsync(
                            stream,
                            "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n"
                        )
                        .ConfigureAwait(false);
                    await WriteAsync(stream, "7\r\npartial\r\n").ConfigureAwait(false);
                    await stream.FlushAsync().ConfigureAwait(false);
                    await WaitForCloseAsync(stream, response.Who).ConfigureAwait(false);
                    return;
                }

                await WriteResponseAsync(stream, request.Method, response).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The client cancelled or dropped the connection before the answer arrived.
            }
        }
    }

    [SlopwatchSuppress(
        "SW003",
        "The loopback test server waits for the client to drop the connection; the test asserts that drop"
    )]
    private async Task WaitForCloseAsync(NetworkStream stream, string? who)
    {
        var buffer = new byte[256];
        try
        {
            while (true)
            {
                var read = await stream.ReadAsync(buffer, _stop.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }
            }
        }
        catch (Exception) { }

        if (who is not null)
        {
            _closed.Enqueue(who);
        }
    }

    private Responder ResponderFor(Request request, Uri url)
    {
        switch (url.AbsolutePath)
        {
            case "/api/orders" when request.Method == "POST":
                return new Responder
                {
                    Status = 201,
                    Reason = "Created",
                    Headers = { ("content-type", "application/json") },
                    Body = Encoding.UTF8.GetBytes(
                        JsonSerializer.Serialize(
                            new Dictionary<string, object?>
                            {
                                ["received"] = JsonNode.Parse(request.Body),
                                ["contentType"] = request.Header("content-type"),
                                ["query"] = url.Query,
                                ["auth"] = request.Header("authorization"),
                            }
                        )
                    ),
                };
            case "/api/cookies":
                return new Responder
                {
                    Headers = { ("set-cookie", "a=1"), ("set-cookie", "b=2") },
                    Body = Encoding.UTF8.GetBytes("ok"),
                };
            case "/api/echo":
                return new Responder
                {
                    Headers = { ("x-method", request.Method), ("content-type", "application/json") },
                    Body = Encoding.UTF8.GetBytes(
                        JsonSerializer.Serialize(
                            new Dictionary<string, object?>
                            {
                                ["method"] = request.Method,
                                ["cookie"] = request.Header("cookie"),
                                ["connection"] = request.Header("connection"),
                                ["contentType"] = request.Header("content-type"),
                                ["range"] = request.Header("range"),
                                ["acceptEncoding"] = request.Header("accept-encoding"),
                            }
                        )
                    ),
                };
            case "/api/raw":
                return new Responder
                {
                    Headers = { ("content-type", "application/json") },
                    Body = Encoding.UTF8.GetBytes(
                        JsonSerializer.Serialize(
                            new Dictionary<string, object?>
                            {
                                ["url"] = request.Target,
                                ["rawHeaders"] = request
                                    .Headers.SelectMany(pair => new[] { pair.Name, pair.Value })
                                    .ToArray(),
                                ["contentType"] = request.Header("content-type"),
                                ["body"] = Convert.ToBase64String(request.Body),
                            }
                        )
                    ),
                };
            case "/api/redirect-post":
                return new Responder
                {
                    Status = 307,
                    Reason = "Temporary Redirect",
                    Headers = { ("location", "/api/raw") },
                };
            case "/api/redirect":
                return new Responder
                {
                    Status = 302,
                    Reason = "Found",
                    Headers =
                    {
                        ("location", "/api/ok"),
                        ("set-cookie", "sid=1; Path=/"),
                        ("set-cookie", "csrf=2; Path=/"),
                    },
                    Body = Encoding.UTF8.GetBytes("redirecting"),
                };
            case "/api/redirect-loop":
                return Interlocked.Increment(ref _redirectLoopHits) == 1
                    ? new Responder
                    {
                        Status = 302,
                        Reason = "Found",
                        Headers = { ("location", "/api/redirect-loop-b") },
                    }
                    : new Responder { Body = Encoding.UTF8.GetBytes("ok") };
            case "/api/redirect-loop-b":
                return new Responder
                {
                    Status = 302,
                    Reason = "Found",
                    Headers = { ("location", "/api/redirect-loop") },
                };
            case "/api/redirect-infinite":
                return new Responder
                {
                    Status = 302,
                    Reason = "Found",
                    Headers = { ("location", "/api/redirect-infinite") },
                };
            case "/api/redirect-external":
                return new Responder
                {
                    Status = 302,
                    Reason = "Found",
                    Headers = { ("location", QueryValue(url, "to")) },
                };
            case "/api/redirect-301":
                return new Responder
                {
                    Status = 301,
                    Reason = "Moved Permanently",
                    Headers = { ("location", "/api/echo") },
                };
            case "/api/redirect-302":
                return new Responder
                {
                    Status = 302,
                    Reason = "Found",
                    Headers = { ("location", "/api/echo") },
                };
            case "/api/redirect-303":
                return new Responder
                {
                    Status = 303,
                    Reason = "See Other",
                    Headers = { ("location", "/api/echo") },
                };
            case "/api/redirect-308":
                return new Responder
                {
                    Status = 308,
                    Reason = "Permanent Redirect",
                    Headers = { ("location", "/api/raw") },
                };
            case "/api/redirect-303-raw":
                return new Responder
                {
                    Status = 303,
                    Reason = "See Other",
                    Headers = { ("location", "/api/raw") },
                };
            case "/api/slow":
                return new Responder { Slow = true };
            case "/api/stall-body":
                return new Responder
                {
                    Stall = true,
                    Who = url.Query.Contains("who=") ? QueryValue(url, "who") : "stall",
                };
            case "/api/hang":
                return new Responder
                {
                    Hang = true,
                    Who = url.Query.Contains("who=") ? QueryValue(url, "who") : "hang",
                };
            case "/api/ok":
                return new Responder { Body = Encoding.UTF8.GetBytes("ok") };
            case "/api/proto":
                return new Responder { Headers = { ("__proto__", "kept") }, Body = Encoding.UTF8.GetBytes("ok") };
            default:
                return new Responder
                {
                    Status = 404,
                    Reason = "Not Found",
                    Body = Encoding.UTF8.GetBytes(request.Method == "HEAD" ? "" : request.Method),
                };
        }
    }

    private static string QueryValue(Uri url, string name) =>
        System.Web.HttpUtility.ParseQueryString(url.Query)[name] ?? "";

    [SlopwatchSuppress(
        "SW004",
        "The slow endpoint intentionally delays so the request timeout and cancellation tests can observe it"
    )]
    private static async Task WriteResponseAsync(NetworkStream stream, string method, Responder response)
    {
        if (response.Slow)
        {
            await Task.Delay(600).ConfigureAwait(false);
            response = new Responder { Body = Encoding.UTF8.GetBytes("slow") };
        }

        var builder = new StringBuilder();
        builder.Append("HTTP/1.1 ").Append(response.Status).Append(' ').Append(response.Reason).Append("\r\n");
        foreach (var (name, value) in response.Headers)
        {
            builder.Append(name).Append(": ").Append(value).Append("\r\n");
        }

        var body = method == "HEAD" ? [] : response.Body;
        builder.Append("Content-Length: ").Append(body.Length).Append("\r\n");
        builder.Append("Connection: close\r\n\r\n");
        await WriteAsync(stream, builder.ToString()).ConfigureAwait(false);
        if (body.Length > 0)
        {
            await stream.WriteAsync(body).ConfigureAwait(false);
        }

        await stream.FlushAsync().ConfigureAwait(false);
    }

    private static async Task WriteAsync(NetworkStream stream, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await stream.WriteAsync(bytes).ConfigureAwait(false);
    }

    private static async Task<Request?> ReadRequestAsync(NetworkStream stream)
    {
        var head = new MemoryStream();
        var buffer = new byte[1];
        while (true)
        {
            var read = await stream.ReadAsync(buffer).ConfigureAwait(false);
            if (read == 0)
            {
                return null;
            }

            head.WriteByte(buffer[0]);
            if (head.Length >= 4)
            {
                var bytes = head.GetBuffer();
                if (
                    bytes[head.Length - 4] == '\r'
                    && bytes[head.Length - 3] == '\n'
                    && bytes[head.Length - 2] == '\r'
                    && bytes[head.Length - 1] == '\n'
                )
                {
                    break;
                }
            }
        }

        var lines = Encoding.ASCII.GetString(head.ToArray()).Split("\r\n");
        var requestLine = lines[0].Split(' ');
        var headers = new List<(string Name, string Value)>();
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0)
            {
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }

            headers.Add((line[..colon], line[(colon + 1)..].Trim()));
        }

        var length = 0;
        var contentTypeLength = headers.Find(pair =>
            string.Equals(pair.Name, "Content-Length", StringComparison.OrdinalIgnoreCase)
        );
        if (contentTypeLength.Value is { } given)
        {
            length = int.Parse(given, System.Globalization.CultureInfo.InvariantCulture);
        }

        var body = new byte[length];
        var offset = 0;
        while (offset < length)
        {
            var read = await stream.ReadAsync(body.AsMemory(offset, length - offset)).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            offset += read;
        }

        return new Request(requestLine[0], requestLine[1], headers, offset == length ? body : body[..offset]);
    }
}
