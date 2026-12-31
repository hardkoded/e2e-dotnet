// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine.Cdp;

namespace E2E.Electron.Tests.CdpConnection;

/// <summary>.NET-only: no upstream it. Upstream's <c>Connection</c> sends a lone surrogate through <c>JSON.stringify</c>.</summary>
public sealed class LoneSurrogateParameterTests
{
    [Fact]
    public async Task Sends_an_evaluate_argument_that_holds_a_lone_surrogate()
    {
        var transport = new RawTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);

        await connection.Root.SendAsync("Runtime.callFunctionOn", new { value = JsonElement.Parse("""["a\ud800"]""") });

        Assert.Contains("""{"value":["a\ud800"]}""", transport.Sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sends_a_string_argument_that_holds_a_lone_surrogate()
    {
        var transport = new RawTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);

        await connection.Root.SendAsync("Runtime.callFunctionOn", new { value = new[] { "a\ud800" } });

        Assert.Contains("""{"value":["a\ud800"]}""", transport.Sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sends_a_parsed_node_argument_that_holds_a_lone_surrogate()
    {
        var transport = new RawTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);

        await connection.Root.SendAsync(
            "Runtime.callFunctionOn",
            new { value = JsonNode.Parse("""{"\ud800":"a\ud800"}""") }
        );

        Assert.Contains("""{"value":{"\ud800":"a\ud800"}}""", transport.Sent, StringComparison.Ordinal);
    }

    // Keeps the text as sent: a JsonNode cannot write it back.
    private sealed class RawTransport : ITransport
    {
        private Action<string> _onMessage = _ => { };

        public string Sent { get; private set; } = "";

        public void Send(string message)
        {
            Sent = message;
            _onMessage("""{"id":1,"result":{}}""");
        }

        public void OnMessage(Action<string> handler) => _onMessage = handler;

        public void OnClose(Action handler) { }

        public void Close() { }
    }
}
