// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;

namespace E2E.Tests.RequestResponse;

/// <summary>
/// A loopback server a handler answers (upstream's <c>useServers</c> of <c>tests/helpers/recording-server.ts</c>): it records each path it was
/// asked for and hands the handler the raw response, so a test can hold a stream open.
/// </summary>
internal sealed class RecordingServer : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentQueue<string> _requests = new();
    private readonly Func<HttpListenerRequest, HttpListenerResponse, Task> _handler;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;

    private RecordingServer(string url, Func<HttpListenerRequest, HttpListenerResponse, Task> handler)
    {
        Url = url;
        _handler = handler;
        _listener.Prefixes.Add(url + "/");
        _listener.Start();
        _accepting = Task.Run(AcceptAsync);
    }

    public string Url { get; }

    /// <summary>Every path (with its query) the server was asked for, in order.</summary>
    public IReadOnlyList<string> Requests => [.. _requests];

    [SlopwatchSuppress(
        "SW003",
        "A port another process took between the probe and the listener is retried with a new one"
    )]
    public static RecordingServer Start(Func<HttpListenerRequest, HttpListenerResponse, Task> handler)
    {
        // The free port is probed first, so another process can take it before the listener does: try again.
        for (var attempt = 0; ; attempt++)
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            try
            {
                return new RecordingServer(
                    "http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    handler
                );
            }
            catch (HttpListenerException) when (attempt < 5) { }
        }
    }

    [SlopwatchSuppress(
        "SW003",
        "Best-effort loopback test server cleanup: the listener is aborted and the test checks the client's outcome"
    )]
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Abort();
        try
        {
            await _accepting.ConfigureAwait(false);
        }
        catch (Exception) { }

        _stop.Dispose();
    }

    [SlopwatchSuppress("SW003", "A listener that was aborted ends the accept loop")]
    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                return;
            }

            _requests.Enqueue(context.Request.RawUrl ?? "");
            _ = Task.Run(async () =>
            {
                try
                {
                    await _handler(context.Request, context.Response).ConfigureAwait(false);
                }
                catch (Exception) { }
            });
        }
    }
}
