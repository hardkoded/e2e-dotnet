// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text;
using E2E.Engine;
using Microsoft.Playwright;
using static E2E.Tests.ClosingPopup.ClosingPopupPage;
using Intersection = E2E.Engine.ViewportIntersection;

namespace E2E.Tests.ViewportIntersection;

/// <summary>
/// Upstream's <c>describe('viewport intersection in a cross-origin frame, in Firefox')</c>
/// (<c>packages/web/tests/integration/viewport-intersection.test.ts</c>). Without Playwright's Firefox the test returns at once, as
/// upstream's <c>describe.skipIf</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ViewportIntersectionInACrossOriginFrameInFirefoxTests
{
    private static readonly OperationContext Operation = OperationContext.Test with
    {
        Timeout = TimeSpan.FromSeconds(10),
    };

    [Fact]
    public async Task Counts_what_the_page_around_the_frame_leaves_of_the_viewport()
    {
        if (!await InstalledAsync(BrowserName.Firefox))
        {
            return;
        }

        // Upstream's server listens on 127.0.0.1 and answers whatever host it is asked for. An HttpListener answers `localhost` only on the
        // address it resolved that name to, which is not the one every browser connects to.
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var port = ((IPEndPoint)server.LocalEndpoint).Port;
        var serving = ServeAsync(server, port);
        using var stop = new Stopper(server, serving);
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions { Headless = true, BrowserName = BrowserName.Firefox }
        ).StartAsync(new EngineStartOptions(), CancellationToken.None);
        await session.OpenAsync($"http://127.0.0.1:{port}/", CancellationToken.None);

        async Task<Intersection> MeasureAsync(string frame)
        {
            // Upstream's vi.waitFor: the frame of another origin may still be loading.
            var deadline = DateTime.UtcNow.AddSeconds(10);
            IReadOnlyList<SemanticNode> found;
            while (true)
            {
                found = await session.LocateAsync(
                    WebLocators.FrameNode(frame, WebLocators.SelectorNode("button")),
                    TimeSpan.FromSeconds(10),
                    Operation,
                    CancellationToken.None
                );
                if (found.Count > 0 || DateTime.UtcNow >= deadline)
                {
                    break;
                }

                await Task.Delay(50);
            }

            var node = Assert.Single(found);
            return await session.ViewportIntersectionAsync(node, Operation, CancellationToken.None);
        }

        Assert.Equal(new Intersection(true, 1), await MeasureAsync("#shown"));
        Assert.Equal(new Intersection(false, 0), await MeasureAsync("#clipped"));
        Assert.Equal(new Intersection(false, 0), await MeasureAsync("#below"));
    }

    private static async Task ServeAsync(TcpListener server, int port)
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await server.AcceptTcpClientAsync();
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = AnswerAsync(client, port);
        }
    }

    private static async Task AnswerAsync(TcpClient client, int port)
    {
        using (client)
        {
            var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            var request = await reader.ReadLineAsync();
            if (request is null)
            {
                return;
            }

            while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }

            var other = $"http://localhost:{port}/framed";
            string Frame(string id) =>
                $"<iframe id=\"{id}\" src=\"{other}\" style=\"width: 200px; height: 100px; border: 0\"></iframe>";
            var body =
                request.Split(' ')[1] == "/framed"
                    ? "<body style=\"margin: 0\"><button style=\"position: absolute; left: 0; top: 60px; width: 50px; height: 20px\">Pay</button>"
                    : $"<body style=\"margin: 0\">{Frame("shown")}<div style=\"height: 40px; overflow: hidden\">{Frame("clipped")}</div><div style=\"height: 3000px\"></div>{Frame("below")}";
            var response =
                $"HTTP/1.1 200 OK\r\ncontent-type: text/html; charset=utf-8\r\ncontent-length: {Encoding.UTF8.GetByteCount(body)}\r\nconnection: close\r\n\r\n{body}";
            await stream.WriteAsync(Encoding.UTF8.GetBytes(response));
        }
    }

    private sealed class Stopper(TcpListener server, Task serving) : IDisposable
    {
        public void Dispose()
        {
            server.Stop();
            serving.GetAwaiter().GetResult();
        }
    }
}
