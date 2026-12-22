// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace E2E.Tests.WebAppLog;

/// <summary>
/// .NET-only: upstream's <c>node:http</c> server for the traced app log. An <see cref="HttpListener"/> cannot drop a connection mid-body,
/// so this one speaks HTTP over a socket, one request a connection.
/// </summary>
internal sealed class RawSite : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<string, RawResponse, Task> _handler;

    public RawSite(Func<string, RawResponse, Task> handler)
    {
        _handler = handler;
        _listener.Start();
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        Url = "http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _ = AcceptAsync();
    }

    /// <summary>The site's origin, without a trailing slash.</summary>
    public string Url { get; }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = ServeAsync(client);
        }
    }

    [SlopwatchSuppress("SW003", "A dropped connection is expected: the browser drops it when a page closes")]
    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var head = new StringBuilder();
                var buffer = new byte[4096];
                while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(buffer, _stop.Token);
                    if (read == 0)
                    {
                        return;
                    }

                    head.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                var target = head.ToString().Split(' ')[1];
                await _handler(target, new RawResponse(stream, _stop.Token));
            }
#pragma warning disable CA1031 // The browser drops connections when a page closes.
            catch (Exception)
#pragma warning restore CA1031
            {
                // The connection is gone.
            }
        }
    }
}

/// <summary>One response of a <see cref="RawSite"/>: the connection closes when the handler returns.</summary>
internal sealed class RawResponse(NetworkStream stream, CancellationToken stopped)
{
    public Task HeadAsync(string status, params string[] headers) =>
        WriteAsync(
            Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {status}\r\n{string.Concat(headers.Select(header => header + "\r\n"))}Connection: close\r\n\r\n"
            )
        );

    public async Task WriteAsync(byte[] bytes)
    {
        await stream.WriteAsync(bytes, stopped);
        await stream.FlushAsync(stopped);
    }

    public Task WriteAsync(string text) => WriteAsync(Encoding.UTF8.GetBytes(text));

    /// <summary>A whole response with its <c>content-length</c>.</summary>
    public async Task SendAsync(string status, string? contentType, byte[] body, params string[] headers)
    {
        await HeadAsync(
            status,
            [
                .. headers,
                .. contentType is null ? Array.Empty<string>() : ["content-type: " + contentType],
                "content-length: " + body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ]
        );
        await WriteAsync(body);
    }

    public Task SendAsync(string status, string? contentType, string body) =>
        SendAsync(status, contentType, Encoding.UTF8.GetBytes(body));

    /// <summary>Keeps the connection open until the site is disposed.</summary>
    public Task StallAsync() => Task.Delay(Timeout.Infinite, stopped);
}
