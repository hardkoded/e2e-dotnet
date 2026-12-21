// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace E2E.Tests.RequestFetchOptions;

/// <summary>
/// Upstream's <c>startServer</c> of <c>tests/helpers/recording-server.ts</c>: a loopback HTTP/1.1 server that records every request
/// (method, target, headers, and body, chunked included) and answers through a handler.
/// </summary>
internal sealed class RequestRecordingServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;
    private readonly Func<Received, Response> _respond;
    private readonly List<Received> _requests = [];
    private readonly Lock _gate = new();
    private readonly ConcurrentDictionary<TcpClient, byte> _clients = new();

    public RequestRecordingServer(Func<Received, Response>? respond = null)
    {
        _respond = respond ?? (_ => Response.Ok());
        _listener.Start();
        Url = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
        _accepting = Task.Run(AcceptAsync);
    }

    public string Url { get; }

    public IReadOnlyList<Received> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    [SlopwatchSuppress("SW003", "Best-effort loopback test server cleanup: the listener stopping ends the accept loop")]
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        foreach (var client in _clients.Keys)
        {
            client.Dispose();
        }

        try
        {
            await _accepting.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The listener stopping ends the accept loop.
        }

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

            _clients[client] = 0;
            _ = Task.Run(() => ServeAsync(client), CancellationToken.None);
        }
    }

    [SlopwatchSuppress(
        "SW003",
        "The loopback test server's client can close or cancel a request; the handler checks the client's outcome"
    )]
    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                var reader = new BufferedReader(stream);
                var request = await ReadRequestAsync(reader).ConfigureAwait(false);
                if (request is null)
                {
                    return;
                }

                lock (_gate)
                {
                    _requests.Add(request);
                }

                var response = _respond(request);
                await WriteResponseAsync(stream, request.Method, response).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // The client closed the connection or cancelled the request.
        }
        finally
        {
            _clients.TryRemove(client, out _);
        }
    }

    private static async Task<Received?> ReadRequestAsync(BufferedReader reader)
    {
        var requestLine = await reader.ReadLineAsync().ConfigureAwait(false);
        if (string.IsNullOrEmpty(requestLine))
        {
            return null;
        }

        var parts = requestLine.Split(' ');
        if (parts.Length < 2)
        {
            return null;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length: > 0 } line)
        {
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var name = line[..colon].Trim().ToLowerInvariant();
            var value = line[(colon + 1)..].Trim();
            headers[name] = headers.TryGetValue(name, out var existing) ? existing + ", " + value : value;
        }

        byte[] body;
        if (
            headers.TryGetValue("transfer-encoding", out var encoding)
            && encoding.Contains("chunked", StringComparison.OrdinalIgnoreCase)
        )
        {
            body = await ReadChunkedAsync(reader).ConfigureAwait(false);
        }
        else if (headers.TryGetValue("content-length", out var lengthText))
        {
            var length = int.Parse(lengthText, CultureInfo.InvariantCulture);
            body = await reader.ReadExactlyAsync(length).ConfigureAwait(false);
        }
        else
        {
            body = [];
        }

        return new Received(parts[0], parts[1], headers, body);
    }

    private static async Task<byte[]> ReadChunkedAsync(BufferedReader reader)
    {
        using var body = new MemoryStream();
        while (true)
        {
            var sizeLine = await reader.ReadLineAsync().ConfigureAwait(false);
            if (sizeLine is null)
            {
                break;
            }

            var end = sizeLine.IndexOf(';');
            var sizeText = end >= 0 ? sizeLine[..end] : sizeLine;
            var size = int.Parse(sizeText.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (size == 0)
            {
                // The last chunk's trailer ends with an empty line.
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length: > 0 }) { }

                break;
            }

            body.Write(await reader.ReadExactlyAsync(size).ConfigureAwait(false));
            await reader.ReadLineAsync().ConfigureAwait(false);
        }

        return body.ToArray();
    }

    private static async Task WriteResponseAsync(NetworkStream stream, string method, Response response)
    {
        var builder = new StringBuilder();
        builder
            .Append("HTTP/1.1 ")
            .Append(response.Status.ToString(CultureInfo.InvariantCulture))
            .Append(' ')
            .Append(response.Reason)
            .Append("\r\n");
        foreach (var (name, value) in response.Headers)
        {
            builder.Append(name).Append(": ").Append(value).Append("\r\n");
        }

        var body = method == "HEAD" ? [] : response.Body;
        builder.Append("Content-Length: ").Append(body.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        builder.Append("Connection: close\r\n\r\n");
        var head = Encoding.ASCII.GetBytes(builder.ToString());
        await stream.WriteAsync(head).ConfigureAwait(false);
        if (body.Length > 0)
        {
            await stream.WriteAsync(body).ConfigureAwait(false);
        }

        await stream.FlushAsync().ConfigureAwait(false);
    }

    /// <summary>One request a recording server received.</summary>
    public sealed record Received(
        string Method,
        string Target,
        IReadOnlyDictionary<string, string> Headers,
        byte[] Body
    )
    {
        public string BodyText => Encoding.UTF8.GetString(Body);

        public string? Header(string name) =>
            Headers.TryGetValue(name.ToLowerInvariant(), out var value) ? value : null;
    }

    /// <summary>What the handler answers with.</summary>
    public sealed record Response(
        int Status,
        string Reason,
        IReadOnlyList<(string Name, string Value)> Headers,
        byte[] Body
    )
    {
        public static Response Ok(string body = "ok") => new(200, "OK", [], Encoding.UTF8.GetBytes(body));
    }

    private sealed class BufferedReader(NetworkStream stream)
    {
        private readonly Queue<byte> _buffer = new();

        public async Task<string?> ReadLineAsync()
        {
            var line = new List<byte>();
            while (true)
            {
                var next = await ReadByteAsync().ConfigureAwait(false);
                if (next is null)
                {
                    return null;
                }

                if (next == '\n')
                {
                    if (line.Count > 0 && line[^1] == '\r')
                    {
                        line.RemoveAt(line.Count - 1);
                    }

                    return Encoding.ASCII.GetString([.. line]);
                }

                line.Add(next.Value);
            }
        }

        public async Task<byte[]> ReadExactlyAsync(int count)
        {
            var bytes = new byte[count];
            for (var i = 0; i < count; i++)
            {
                var next = await ReadByteAsync().ConfigureAwait(false);
                if (next is null)
                {
                    return bytes[..i];
                }

                bytes[i] = next.Value;
            }

            return bytes;
        }

        private async Task<byte?> ReadByteAsync()
        {
            if (_buffer.Count > 0)
            {
                return _buffer.Dequeue();
            }

            var chunk = new byte[4096];
            var read = await stream.ReadAsync(chunk).ConfigureAwait(false);
            if (read == 0)
            {
                return null;
            }

            for (var i = 1; i < read; i++)
            {
                _buffer.Enqueue(chunk[i]);
            }

            return chunk[0];
        }
    }
}
