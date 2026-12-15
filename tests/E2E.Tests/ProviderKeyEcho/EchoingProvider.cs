// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace E2E.Tests.ProviderKeyEcho;

/// <summary>A loopback provider answering every model call with <c>status</c> and an error message that quotes the bearer token it was sent (upstream's <c>echoingProvider</c>).</summary>
internal sealed class EchoingProvider : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<string> _seen = [];

    public EchoingProvider(int status)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Url = $"http://127.0.0.1:{port}/v1";
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Task.Run(() => ServeAsync(status));
    }

    /// <summary>Where the provider answers, as a base URL.</summary>
    public string Url { get; }

    /// <summary>The bearer token of every call, in order.</summary>
    public IReadOnlyList<string> Seen
    {
        get
        {
            lock (_seen)
            {
                return [.. _seen];
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
        _stop.Dispose();
    }

    private async Task ServeAsync(int status)
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
                when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            using var body = new StreamReader(context.Request.InputStream);
            await body.ReadToEndAsync().ConfigureAwait(false);
            var token = (context.Request.Headers["Authorization"] ?? "").Replace(
                "Bearer ",
                "",
                StringComparison.Ordinal
            );
            lock (_seen)
            {
                _seen.Add(token);
            }

            var payload = Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(
                    new
                    {
                        error = new
                        {
                            message = "Incorrect API key provided: " + token,
                            type = "invalid_request_error",
                            code = "invalid_api_key",
                        },
                    }
                )
            );
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            context.Response.ContentLength64 = payload.Length;
            await context.Response.OutputStream.WriteAsync(payload).ConfigureAwait(false);
            context.Response.Close();
        }
    }
}
