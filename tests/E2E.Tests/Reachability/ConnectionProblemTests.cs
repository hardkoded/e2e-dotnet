// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using E2E.Engine;
using E2E.Tests.Helpers;

namespace E2E.Tests.Reachability;

/// <summary>Upstream's <c>describe('connectionProblem')</c> of <c>packages/web/tests/unit/reachability.test.ts</c>.</summary>
public sealed class ConnectionProblemTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Connects_to_a_server_that_answers_without_sending_it_a_byte()
    {
        using var server = Listen();
        var connected = server.AcceptSocketAsync();
        Assert.Null(await ProbeAsync($"http://127.0.0.1:{Port(server)}/orders?id=1"));
        using var socket = await connected.WaitAsync(Bound);
        using var timeout = new CancellationTokenSource(Bound);
        Assert.Equal(0, await socket.ReceiveAsync(new byte[1], timeout.Token));
    }

    [Fact]
    public async Task Tells_a_server_that_is_down_from_one_whose_certificate_is_not_trusted()
    {
        int port;
        using (var closed = Listen())
        {
            port = Port(closed);
        }

        using var secure = SelfSignedServer.Start();
        using var dropping = Listen();
        var dropped = Task.Run(async () => (await dropping.AcceptSocketAsync()).Dispose());

        var problems = await Task.WhenAll(
            new[]
            {
                $"http://127.0.0.1:{port}",
                $"http://app.localhost:{port}",
                $"https://127.0.0.1:{port}",
                $"https://127.0.0.1:{Port(dropping)}",
                $"https://127.0.0.1:{secure.Port}",
            }.Select(ProbeAsync)
        );

        Assert.Equal(
            [
                new ConnectionProblem("ECONNREFUSED", true),
                new ConnectionProblem("ECONNREFUSED", true),
                new ConnectionProblem("ECONNREFUSED", true),
                new ConnectionProblem("ECONNRESET", true),
                new ConnectionProblem("DEPTH_ZERO_SELF_SIGNED_CERT", false),
            ],
            problems.Select(problem => problem!)
        );
        await dropped.WaitAsync(Bound);
    }

    [Fact]
    [SlopwatchSuppress("SW003", "A reset closes the connection as an end of stream does, so either one passes")]
    public async Task Drops_a_handshake_that_never_ends_once_the_call_is_aborted()
    {
        using var server = Listen();
        var connected = server.AcceptSocketAsync();
        using var controller = new CancellationTokenSource();
        var probing = global::E2E.Engine.Reachability.ConnectionProblemAsync(
            $"https://127.0.0.1:{Port(server)}",
            controller.Token
        );
        using var socket = await connected.WaitAsync(Bound);
        await controller.CancelAsync();
        Assert.Null(await probing.WaitAsync(Bound));
        using var timeout = new CancellationTokenSource(Bound);
        var buffer = new byte[4096];
        try
        {
            while (await socket.ReceiveAsync(buffer, timeout.Token) > 0)
            {
                // The handshake's first bytes, before the close.
            }
        }
        catch (SocketException)
        {
            // A reset closes the connection too.
        }
    }

    private static Task<ConnectionProblem?> ProbeAsync(string url) =>
        global::E2E.Engine.Reachability.ConnectionProblemAsync(url, CancellationToken.None).WaitAsync(Bound);

    private static TcpListener Listen()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    private static int Port(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;
}
