// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;

namespace E2E.Tests.SilentBrowser;

/// <summary>A TCP relay in front of a DevTools endpoint that can stop answering, as a stuck browser does.</summary>
internal sealed class CdpRelay : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopped = new();
    private volatile TaskCompletionSource? _silence;

    public CdpRelay(string endpoint)
    {
        var target = new Uri(endpoint);
        _listener.Start();
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        Endpoint = new UriBuilder(target) { Port = port }
            .Uri
            .AbsoluteUri;
        _ = AcceptAsync(target.Host, target.Port);
    }

    public string Endpoint { get; }

    /// <summary>Holds back every answer from now on.</summary>
    public void Silence() => _silence = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Delivers the held answers and relays again.</summary>
    public void Resume()
    {
        var silence = _silence;
        _silence = null;
        silence?.TrySetResult();
    }

    public void Dispose()
    {
        _stopped.Cancel();
        _listener.Stop();
        _stopped.Dispose();
    }

    [SlopwatchSuppress("SW003", "Disposing the relay ends the accept loop; that is the normal end of a test")]
    private async Task AcceptAsync(string host, int port)
    {
        var token = _stopped.Token;
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync(token);
                _ = RelayAsync(client, host, port, token);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The test is over.
        }
    }

    [SlopwatchSuppress("SW003", "A closed connection on either side is how a relayed DevTools session ends")]
    private async Task RelayAsync(TcpClient client, string host, int port, CancellationToken token)
    {
        using var downstream = client;
        using var upstream = new TcpClient();
        try
        {
            await upstream.ConnectAsync(host, port, token);
            await Task.WhenAny(
                CopyAsync(downstream.GetStream(), upstream.GetStream(), answers: false, token),
                CopyAsync(upstream.GetStream(), downstream.GetStream(), answers: true, token)
            );
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or IOException)
        {
            // Either side went away.
        }
    }

    private async Task CopyAsync(NetworkStream from, NetworkStream to, bool answers, CancellationToken token)
    {
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = await from.ReadAsync(buffer, token)) > 0)
        {
            if (answers && _silence is { } silence)
            {
                await silence.Task.WaitAsync(token);
            }

            await to.WriteAsync(buffer.AsMemory(0, read), token);
        }
    }
}
