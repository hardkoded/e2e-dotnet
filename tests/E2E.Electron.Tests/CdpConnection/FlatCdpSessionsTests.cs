// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;
using E2E.Engine.Cdp;

namespace E2E.Electron.Tests.CdpConnection;

/// <summary>Ported from <c>describe('flat CDP sessions')</c> in upstream's <c>packages/dom/tests/unit/cdp-connection.test.ts</c>.</summary>
public sealed class FlatCdpSessionsTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Matches_each_answer_to_its_command_and_sends_a_sessions_commands_with_its_id()
    {
        var transport = new FakeTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);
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
    public async Task Routes_events_by_session_unsubscribes_listeners_and_rejects_pending_work_on_detach()
    {
        var transport = new FakeTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);
        var a = connection.Session("a");
        var b = connection.Session("b");
        var first = a.SendAsync("Page.enable");
        var second = b.SendAsync("Page.enable");
        const string Method = "Runtime.consoleAPICalled";
        var @event = a.OnceAsync(Method, p => p.GetProperty("type").GetString() == "debug");
        var listened = 0;
        var off = a.On(Method, _ => listened++);
        transport.Receive("""{"sessionId":"b","method":"Runtime.consoleAPICalled","params":{"type":"debug"}}""");
        transport.Receive("""{"sessionId":"a","method":"Runtime.consoleAPICalled","params":{"type":"log"}}""");
        off.Dispose();
        transport.Receive(
            """{"sessionId":"a","method":"Runtime.consoleAPICalled","params":{"type":"debug","timestamp":42}}"""
        );
        Assert.Equal(1, listened);
        Assert.Equal(42, (await @event.WaitAsync(Bound)).GetProperty("timestamp").GetInt32());
        var pending = a.OnceAsync("Page.loadEventFired");
        transport.Receive("""{"method":"Target.detachedFromTarget","params":{"sessionId":"a"}}""");
        Assert.Contains("session detached", (await Fails(first)).Message);
        Assert.Contains("session detached", (await Fails(pending)).Message);
        await Fails(a.SendAsync("Page.enable"));
        transport.Receive("""{"id":2,"result":{}}""");
        await second.WaitAsync(Bound);
        var closed = 0;
        connection.OnClose(() => closed++);
        var root = connection.Root.SendAsync("Browser.getVersion");
        connection.Close();
        connection.Close();
        Assert.Contains("connection closed", (await Fails(root)).Message);
        Assert.Equal(1, closed);
        Assert.True(connection.IsClosed);
    }

    [Fact]
    public async Task Keeps_delivering_events_and_replies_after_a_listener_throws()
    {
        var transport = new FakeTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);
        var tab = connection.Session("a");
        tab.On("Page.loadEventFired", _ => throw new InvalidOperationException("listener failed"));
        var loaded = tab.OnceAsync("Page.loadEventFired");
        var enabled = tab.SendAsync("Page.enable");
        transport.Receive("""{"sessionId":"a","method":"Page.loadEventFired","params":{"timestamp":42}}""");
        transport.Receive("""{"id":1,"result":{}}""");
        Assert.Equal(42, (await loaded.WaitAsync(Bound)).GetProperty("timestamp").GetInt32());
        await enabled.WaitAsync(Bound);
        connection.Close();
    }

    [Fact]
    public async Task Preserves_protocol_error_codes()
    {
        var transport = new FakeTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);
        var version = connection.Root.SendAsync("Browser.getVersion");
        transport.Receive("""{"id":1,"error":{"code":-32000,"message":"target gone"}}""");
        var error = await Fails(version);
        Assert.Equal("Browser.getVersion", error.Method);
        Assert.Equal(-32000, error.Code);
        connection.Close();
    }

    private static Task<ProtocolError> Fails(Task task) =>
        Assert.ThrowsAsync<ProtocolError>(() => task.WaitAsync(Bound));
}
