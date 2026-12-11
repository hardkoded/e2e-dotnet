// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Bidi.Protocol;
using E2E.Bidi.Tests.Support;

namespace E2E.Bidi.Tests.Connection;

/// <summary>Ported from <c>describe('BidiConnection')</c> in upstream's <c>packages/bidi/tests/unit/connection.test.ts</c>.</summary>
public sealed class BidiConnectionTests
{
    [Fact]
    public async Task Matches_responses_to_commands_by_id_in_any_order()
    {
        var fake = new FakeTransport();
        var connection = new BidiConnection(fake);
        var first = connection.SendAsync("browsingContext.getTree");
        var second = connection.SendAsync("session.status");
        var a = fake.Sent[0]["id"]!.GetValue<long>();
        var b = fake.Sent[1]["id"]!.GetValue<long>();
        fake.Receive($$$"""{"type":"success","id":{{{b}}},"result":{"ready":true,"message":""}}""");
        fake.Receive($$$"""{"type":"success","id":{{{a}}},"result":{"contexts":[]}}""");
        Assert.Equal(0, (await first).GetProperty("contexts").GetArrayLength());
        var status = await second;
        Assert.True(status.GetProperty("ready").GetBoolean());
        Assert.Equal("", status.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Rejects_a_command_the_remote_end_refused_with_its_error_code()
    {
        var fake = new FakeTransport();
        var connection = new BidiConnection(fake);
        var pending = connection.SendAsync("browsingContext.close", new { context = "gone" });
        var id = fake.Sent[0]["id"]!.GetValue<long>();
        fake.Receive(
            $$$"""{"type":"error","id":{{{id}}},"error":"no such frame","message":"Context gone not found"}"""
        );
        var error = await Assert.ThrowsAsync<BidiError>(() => pending);
        Assert.Equal("no such frame", error.Error);
        Assert.Equal("browsingContext.close", error.Method);
    }

    [Fact]
    public async Task Drops_a_line_that_is_JSON_but_no_message_and_keeps_serving()
    {
        var fake = new FakeTransport();
        var connection = new BidiConnection(fake);
        var pending = connection.SendAsync("session.status");
        foreach (var line in new[] { "null", "1", "\"text\"", "true" })
        {
            fake.Receive(line);
        }

        var id = fake.Sent[0]["id"]!.GetValue<long>();
        fake.Receive($$$"""{"type":"success","id":{{{id}}},"result":{"ready":true,"message":""}}""");
        Assert.True((await pending).GetProperty("ready").GetBoolean());
    }

    [Fact]
    public void Delivers_events_to_listeners_until_they_unsubscribe()
    {
        var fake = new FakeTransport();
        var connection = new BidiConnection(fake);
        var seen = new List<string?>();
        var stop = connection.On("browsingContext.load", e => seen.Add(e.GetProperty("context").GetString()));
        fake.Receive(
            """{"type":"event","method":"browsingContext.load","params":{"context":"a","navigation":null,"timestamp":0,"url":"about:blank"}}"""
        );
        stop();
        fake.Receive(
            """{"type":"event","method":"browsingContext.load","params":{"context":"b","navigation":null,"timestamp":0,"url":"about:blank"}}"""
        );
        Assert.Equal(["a"], seen);
    }

    [Fact]
    public async Task Rejects_commands_in_flight_and_later_ones_once_the_transport_closes_with_the_reason()
    {
        var fake = new FakeTransport();
        var connection = new BidiConnection(fake);
        var reasons = new List<string?>();
        connection.OnClose(reasons.Add);
        var pending = connection.SendAsync("session.status");
        fake.Drop("the mapper exited");
        await Assert.ThrowsAsync<BidiClosedError>(() => pending);
        var later = await Assert.ThrowsAsync<BidiClosedError>(() => connection.SendAsync("session.status"));
        Assert.Contains("the mapper exited", later.Message);
        Assert.True(connection.Closed);
        Assert.Equal(["the mapper exited"], reasons);
    }
}
