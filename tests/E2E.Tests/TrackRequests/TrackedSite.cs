// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace E2E.Tests.TrackRequests;

/// <summary>Upstream's <c>startTestServer</c> in <c>track-requests.test.ts</c>. It speaks raw HTTP, so it can cut a body short and hold a response.</summary>
internal sealed class TrackedSite : IDisposable
{
    private const string PwaPage = """
        <!doctype html><title>PWA</title><h1>PWA</h1><script>
          window.controlled = navigator.serviceWorker.register('/sw.js')
            .then(() => navigator.serviceWorker.ready)
            .then(() => navigator.serviceWorker.controller ?? new Promise((resolve) => {
              navigator.serviceWorker.addEventListener('controllerchange', resolve, { once: true });
            }))
            .then(() => true);
        </script>
        """;

    private const string PassthroughWorker = """
        self.addEventListener('install', () => self.skipWaiting());
        self.addEventListener('activate', (event) => { event.waitUntil(self.clients.claim()); });
        self.addEventListener('fetch', (event) => {
          event.respondWith(fetch(event.request).then((reply) => {
            const headers = new Headers(reply.headers);
            headers.set('x-via', 'worker');
            return new Response(reply.body, { status: reply.status, headers });
          }));
        });
        """;

    private readonly TcpListener _listener;
    private readonly ConcurrentBag<TcpClient> _clients = [];
    private readonly ConcurrentQueue<TcpClient> _held = new();

    private TrackedSite(TcpListener listener) => _listener = listener;

    public string Port => ((IPEndPoint)_listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);

    public string Origin => "http://127.0.0.1:" + Port;

    public ConcurrentDictionary<string, int> Hits { get; } = new(StringComparer.Ordinal);

    public static (string Decoded, byte[] Compressed) LargeGzipJson { get; } = BuildLargeGzipJson();

    public static TrackedSite Start()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var site = new TrackedSite(listener);
        _ = Task.Run(site.ListenAsync);
        return site;
    }

    /// <summary>Answers the oldest held request with <c>{"released":released}</c>.</summary>
    public async Task ReleaseOldestAsync(string released)
    {
        if (_held.TryDequeue(out var client))
        {
            try
            {
                await EndAsync(client, "200 OK", ["content-type: application/json"], $$"""{"released":{{released}}}""");
            }
            catch (Exception failure) when (failure is IOException or ObjectDisposedException)
            {
                // The page gave up on the request: nothing reads the answer.
                client.Dispose();
            }
        }
    }

    public async Task ReleaseHeldAsync()
    {
        while (!_held.IsEmpty)
        {
            await ReleaseOldestAsync("true");
        }
    }

    public void Dispose()
    {
        _listener.Stop();
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }

    private static (string Decoded, byte[] Compressed) BuildLargeGzipJson()
    {
        var state = 0x12345678u;
        var raw = new byte[120 * 1024];
        for (var i = 0; i < raw.Length; i++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            raw[i] = (byte)state;
        }

        var decoded = JsonSerializer.Serialize(new { blob = Convert.ToBase64String(raw) });
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(decoded));
        }

        return (decoded, compressed.ToArray());
    }

    private async Task ListenAsync()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync();
            }
            catch (Exception)
            {
                return;
            }

            _clients.Add(client);
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            var (method, target, body) = await ReadRequestAsync(client.GetStream());
            var parts = target.Split('?', 2);
            var path = parts[0];
            var query = parts.Length > 1 ? parts[1] : "";
            var hits = Hits.AddOrUpdate(path, 1, (_, count) => count + 1);
            const string Json = "content-type: application/json";
            const string Text = "content-type: text/plain";
            const string Html = "content-type: text/html";
            switch (path)
            {
                case "/api/held":
                    _held.Enqueue(client);
                    return;
                case "/api/orders":
                    var sequence = Parameter(query, "seq");
                    await EndAsync(
                        client,
                        method == "POST" ? "201 Created" : "200 OK",
                        [Json],
                        JsonSerializer.Serialize(
                            new
                            {
                                method,
                                seq = sequence,
                                received = body,
                            }
                        )
                    );
                    return;
                case "/api/empty":
                    await EndAsync(client, "200 OK", [Text], "");
                    return;
                case "/api/no-content":
                    await WriteAsync(client, "HTTP/1.1 204 No Content\r\nconnection: close\r\n\r\n", []);
                    return;
                case "/api/redirect":
                    await EndAsync(client, "302 Found", ["location: /api/orders", Text], "moved");
                    return;
                case "/api/cut":
                    var head = "HTTP/1.1 200 OK\r\n" + Json + "\r\ncontent-length: 1000\r\n\r\n{\"partial\":";
                    await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(head));
                    await client.GetStream().FlushAsync();
                    await Task.Delay(40);
                    client.Close();
                    return;
                case "/api/inline-named-attachment":
                    await EndAsync(
                        client,
                        "200 OK",
                        [Text, "content-disposition: inline; filename=\"attachment.txt\""],
                        "inline-body"
                    );
                    return;
                case "/api/gzip-large":
                    await EndAsync(client, "200 OK", [Json, "content-encoding: gzip"], LargeGzipJson.Compressed);
                    return;
                case "/api/half-meg":
                    var bytes = new byte[512 * 1024];
                    Array.Fill(bytes, (byte)0x78);
                    await EndAsync(client, "200 OK", ["content-type: application/octet-stream"], bytes);
                    return;
                case "/api/echo":
                    await EndAsync(client, "200 OK", [Text], "network:" + hits.ToString(CultureInfo.InvariantCulture));
                    return;
                case "/logo.png":
                    await EndAsync(client, "200 OK", ["content-type: image/png"], new byte[] { 137, 80, 78, 71 });
                    return;
                case "/api/missing":
                    await EndAsync(client, "404 Not Found", [], "");
                    return;
                case "/pwa":
                    await EndAsync(client, "200 OK", [Html], PwaPage);
                    return;
                case "/sw.js":
                    await EndAsync(client, "200 OK", ["content-type: text/javascript"], PassthroughWorker);
                    return;
                case "/frame":
                    var api = Uri.UnescapeDataString(Parameter(query, "api") ?? "");
                    await EndAsync(
                        client,
                        "200 OK",
                        [Html],
                        $"<!doctype html><script>window.done = fetch('{api}?seq=frame', {{ mode: 'no-cors' }})</script>"
                    );
                    return;
                case "/api/prefetched":
                    await EndAsync(client, "200 OK", [Json, "cache-control: max-age=60"], "{\"sku\":\"B\"}");
                    return;
                case "/csp":
                    await EndAsync(
                        client,
                        "200 OK",
                        [Html, "content-security-policy: img-src 'self'"],
                        "<!doctype html><title>CSP</title><img src=\"http://localhost:9/pixel.png\">"
                    );
                    return;
                case "/other":
                    await EndAsync(client, "200 OK", [Html], "<!doctype html><title>Other</title><h1>Other</h1>");
                    return;
                default:
                    await EndAsync(client, "200 OK", [Html], "<!doctype html><title>Home</title><h1>Home</h1>");
                    return;
            }
        }
        catch (Exception)
        {
            client.Dispose();
        }
    }

    private static string? Parameter(string query, string name) =>
        query
            .Split('&')
            .Select(pair => pair.Split('=', 2))
            .Where(pair => pair.Length == 2 && pair[0] == name)
            .Select(pair => pair[1])
            .FirstOrDefault();

    private static async Task<(string Method, string Target, string Body)> ReadRequestAsync(NetworkStream stream)
    {
        var received = new List<byte>();
        var buffer = new byte[4096];
        int end;
        while ((end = Encoding.Latin1.GetString([.. received]).IndexOf("\r\n\r\n", StringComparison.Ordinal)) < 0)
        {
            var read = await stream.ReadAsync(buffer);
            if (read == 0)
            {
                throw new IOException("connection closed before the request ended");
            }

            received.AddRange(buffer.AsSpan(0, read));
        }

        var lines = Encoding.Latin1.GetString([.. received.Take(end)]).Split("\r\n");
        var start = lines[0].Split(' ');
        var declared = lines.FirstOrDefault(line =>
            line.StartsWith("content-length:", StringComparison.OrdinalIgnoreCase)
        );
        var length = declared is null ? 0 : int.Parse(declared.Split(':')[1], CultureInfo.InvariantCulture);
        var content = received.Skip(end + 4).ToList();
        while (content.Count < length)
        {
            var read = await stream.ReadAsync(buffer);
            if (read == 0)
            {
                break;
            }

            content.AddRange(buffer.AsSpan(0, read));
        }

        return (start[0], start[1], Encoding.UTF8.GetString([.. content]));
    }

    private static Task EndAsync(TcpClient client, string status, string[] headers, string body) =>
        EndAsync(client, status, headers, Encoding.UTF8.GetBytes(body));

    private static Task EndAsync(TcpClient client, string status, string[] headers, byte[] body) =>
        WriteAsync(
            client,
            "HTTP/1.1 "
                + status
                + "\r\n"
                + string.Concat(headers.Select(header => header + "\r\n"))
                + "content-length: "
                + body.Length.ToString(CultureInfo.InvariantCulture)
                + "\r\nconnection: close\r\n\r\n",
            body
        );

    private static async Task WriteAsync(TcpClient client, string head, byte[] body)
    {
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        await stream.WriteAsync(body);
        await stream.FlushAsync();
        client.Close();
    }
}
