// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using E2E.Bidi.Protocol;

namespace E2E.Bidi.Tests.Socket;

/// <summary>Ported from <c>describe('openSocket')</c> in upstream's <c>packages/bidi/tests/unit/socket.test.ts</c>.</summary>
public sealed class OpenSocketTests
{
    [Fact]
    public async Task Rejects_at_once_on_a_signal_aborted_before_it_starts()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Sockets.OpenSocketAsync(new Uri("ws://127.0.0.1:9/session"), cancelled.Token)
        );
    }

    [Fact]
    public async Task Rejects_with_no_unhandled_error_when_aborted_during_the_handshake()
    {
        // A server that takes the TCP connection and never answers the WebSocket handshake, so the client stays connecting.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accepted = new List<TcpClient>();
        var accepting = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    accepted.Add(await listener.AcceptTcpClientAsync());
                }
            }
            catch (Exception error)
                when (error is ObjectDisposedException or SocketException or InvalidOperationException)
            {
                System.Diagnostics.Trace.TraceInformation($"the listener stopped: {error.Message}");
            }
        });
        try
        {
            using var cancelled = new CancellationTokenSource();
            var opening = Sockets.OpenSocketAsync(new Uri($"ws://127.0.0.1:{port}/session"), cancelled.Token);
            await Task.Delay(50);
            await cancelled.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
            await Task.Delay(50);
        }
        finally
        {
            listener.Stop();
            await accepting;
            foreach (var client in accepted)
            {
                client.Dispose();
            }
        }
    }
}
