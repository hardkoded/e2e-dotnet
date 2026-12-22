// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Electron.Cdp;
using E2E.Electron.Tests.Support;
using CdpConnection = E2E.Electron.Cdp.Connection;

namespace E2E.Electron.Tests.Connection;

/// <summary>Ported from <c>describe('Connection')</c> in upstream's <c>packages/electron/tests/unit/connection.test.ts</c>.</summary>
public sealed class ConnectionTests
{
    [Fact]
    public async Task Matches_each_answer_to_its_command_and_routes_a_sessions_commands_by_its_id()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        var version = connection.Root.SendAsync("Browser.getVersion");
        var title = connection.Session("S1").SendAsync("Runtime.evaluate", new { expression = "document.title" });
        Assert.Equal(2, transport.Sent.Count);
        Assert.True(
            JsonNode.DeepEquals(
                transport.Sent[0],
                JsonNode.Parse("""{"id":1,"method":"Browser.getVersion","params":{}}""")
            )
        );
        Assert.True(
            JsonNode.DeepEquals(
                transport.Sent[1],
                JsonNode.Parse(
                    """{"id":2,"method":"Runtime.evaluate","params":{"expression":"document.title"},"sessionId":"S1"}"""
                )
            )
        );
        transport.Receive("""{"id":2,"result":{"result":{"type":"string","value":"Hi"}}}""");
        transport.Receive("""{"id":1,"result":{"product":"Chrome/1"}}""");
        Assert.Equal("Hi", (await title).GetProperty("result").GetProperty("value").GetString());
        Assert.Equal("Chrome/1", (await version).GetProperty("product").GetString());
    }

    [Fact]
    public async Task Fails_a_command_with_the_protocols_own_message_and_code()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        var resolved = connection.Root.SendAsync("DOM.resolveNode", new { backendNodeId = 7 });
        transport.Receive("""{"id":1,"error":{"code":-32000,"message":"No node with given id found"}}""");
        var error = await Assert.ThrowsAsync<ProtocolError>(() => resolved);
        Assert.Equal("DOM.resolveNode", error.Method);
        Assert.Equal(-32000, error.Code);
        Assert.Equal("DOM.resolveNode: No node with given id found", error.Message);
    }

    [Fact]
    public void Sends_an_event_to_the_listeners_of_its_session_only_until_they_unsubscribe()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        var seen = new List<string>();
        var stop = connection.Session("S1").On("Page.loadEventFired", _ => seen.Add("S1"));
        connection.Session("S2").On("Page.loadEventFired", _ => seen.Add("S2"));
        connection.Root.On("Target.targetDestroyed", p => seen.Add(p.GetProperty("targetId").GetString()!));
        transport.Receive("""{"method":"Page.loadEventFired","params":{"timestamp":1},"sessionId":"S1"}""");
        transport.Receive("""{"method":"Target.targetDestroyed","params":{"targetId":"T"}}""");
        stop.Dispose();
        transport.Receive("""{"method":"Page.loadEventFired","params":{"timestamp":2},"sessionId":"S1"}""");
        Assert.Equal(["S1", "T"], seen);
    }

    [Fact]
    public async Task Fails_the_pending_commands_of_a_session_that_detached_which_the_browser_never_answers()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        var session = connection.Session("S1");
        var pending = session.SendAsync("Accessibility.getFullAXTree");
        var other = connection.Root.SendAsync("Browser.getVersion");
        transport.Receive("""{"method":"Target.detachedFromTarget","params":{"sessionId":"S1"}}""");
        var failure = await Assert.ThrowsAsync<ProtocolError>(() => pending);
        Assert.Contains("Accessibility.getFullAXTree: session detached", failure.Message);
        var later = await Assert.ThrowsAsync<ProtocolError>(() => session.SendAsync("Page.enable"));
        Assert.Matches("session detached", later.Message);
        transport.Receive("""{"id":2,"result":{"product":"Chrome/1"}}""");
        Assert.Equal("Chrome/1", (await other).GetProperty("product").GetString());
    }

    [Fact]
    public async Task Fails_everything_pending_and_everything_sent_after_when_the_transport_closes()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        var pending = connection.Root.SendAsync("Browser.getVersion");
        transport.Drop();
        var failure = await Assert.ThrowsAsync<ProtocolError>(() => pending);
        Assert.Contains("Browser.getVersion: connection closed", failure.Message);
        var later = await Assert.ThrowsAsync<ProtocolError>(() => connection.Root.SendAsync("Browser.getVersion"));
        Assert.Matches("connection closed", later.Message);
    }

    [Fact]
    public void Runs_an_onClose_handler_when_the_connection_closes()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        var ran = false;
        connection.OnClose(() => ran = true);
        connection.Close();
        Assert.True(ran);
    }

    [Fact]
    public void Runs_an_onClose_handler_registered_after_the_connection_closed_now()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        connection.Close();
        var ran = false;
        connection.OnClose(() => ran = true);
        Assert.True(ran);
    }

    [Fact]
    public void Removes_only_the_registration_its_own_remover_removes_when_the_connection_closes()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        var ran = 0;
        var handler = (Action)(() => ran += 1);
        var first = connection.OnClose(handler);
        var second = connection.OnClose(handler);
        first();
        first();
        connection.Close();
        Assert.Equal(1, ran);
    }
}
