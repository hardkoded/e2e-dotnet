// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace E2E.Mobile.Tests;

/// <summary>
/// A tiny HTTP daemon for the .NET-only tests of <see cref="DeviceClientConfig"/>: answers <c>GET /health</c> and
/// <c>POST /rpc</c>, records every request, and closes each connection.
/// </summary>
internal sealed class FakeHttpDaemon : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<JsonObject, string> _rpc;
    private readonly Task _accepting;
    private readonly List<(string Path, string? Authorization, JsonObject? Body)> _requests = [];

    public FakeHttpDaemon(Func<JsonObject, string>? rpc = null)
    {
        _rpc = rpc ?? (_ => """{"ok":true,"data":{}}""");
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accepting = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    public string BaseUrl => $"http://127.0.0.1:{Port}/";

    public (string Path, string? Authorization, JsonObject? Body)[] Requests()
    {
        lock (_requests)
        {
            return [.. _requests];
        }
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
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }

            _ = Task.Run(() => AnswerAsync(client));
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                using var stream = client.GetStream();
                var header = new StringBuilder();
                var next = new byte[1];
                while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(next, _stop.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return;
                    }

                    header.Append((char)next[0]);
                }

                var lines = header.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                var first = lines[0].Split(' ');
                var path = first.Length > 1 ? first[1] : "/";
                string? authorization = null;
                var contentLength = 0;
                foreach (var line in lines.Skip(1))
                {
                    var colon = line.IndexOf(':', StringComparison.Ordinal);
                    if (colon < 0)
                    {
                        continue;
                    }

                    var name = line[..colon].Trim();
                    var value = line[(colon + 1)..].Trim();
                    if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                    {
                        authorization = value;
                    }
                    else if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                    {
                        contentLength = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                    }
                }

                JsonObject? body = null;
                if (contentLength > 0)
                {
                    var bytes = new byte[contentLength];
                    await stream.ReadExactlyAsync(bytes, _stop.Token).ConfigureAwait(false);
                    body = JsonNode.Parse(Encoding.UTF8.GetString(bytes))!.AsObject();
                }

                lock (_requests)
                {
                    _requests.Add((path, authorization, body is null ? null : (JsonObject)body.DeepClone()));
                }

                string response;
                if (path.StartsWith("/health", StringComparison.Ordinal))
                {
                    response = """{"ok":true,"rpcProtocolVersion":3,"capabilities":[]}""";
                }
                else
                {
                    var id = body?["id"]?.ToJsonString() ?? "1";
                    var result = _rpc(body?["params"]?.AsObject() ?? new JsonObject());
                    response = $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"result\":{result}}}";
                }

                var payload = Encoding.UTF8.GetBytes(response);
                var headers =
                    $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.UTF8.GetBytes(headers), _stop.Token).ConfigureAwait(false);
                await stream.WriteAsync(payload, _stop.Token).ConfigureAwait(false);
                await stream.FlushAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception cause)
                when (cause is IOException or OperationCanceledException or System.Text.Json.JsonException)
            {
                System.Diagnostics.Debug.WriteLine($"Fake HTTP daemon ignored: {cause.Message}");
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        try
        {
            _accepting.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException cause)
        {
            System.Diagnostics.Debug.WriteLine($"Fake HTTP daemon accept loop ended: {cause.Message}");
        }

        _stop.Dispose();
    }
}
