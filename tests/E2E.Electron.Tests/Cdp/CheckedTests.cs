// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.Support;
using E2E.Engine.Cdp;

namespace E2E.Electron.Tests.Cdp;

/// <summary>.NET-only: no upstream it. Upstream's <c>checkedInAxTree</c> reads the checked property of a node's first ax tree entry.</summary>
public sealed class CheckedTests
{
    [Fact]
    public async Task Returns_true_when_the_checked_property_value_is_true()
    {
        var result = await CheckedInAxTreeWith(
            """{"nodes":[{"properties":[{"name":"checked","value":{"value":true}}]}]}"""
        );
        Assert.True(result);
    }

    [Fact]
    public async Task Returns_true_when_the_checked_property_value_is_the_string_true()
    {
        var result = await CheckedInAxTreeWith(
            """{"nodes":[{"properties":[{"name":"checked","value":{"value":"true"}}]}]}"""
        );
        Assert.True(result);
    }

    [Fact]
    public async Task Returns_false_when_the_checked_property_value_is_false()
    {
        var result = await CheckedInAxTreeWith(
            """{"nodes":[{"properties":[{"name":"checked","value":{"value":false}}]}]}"""
        );
        Assert.False(result);
    }

    [Fact]
    public async Task Returns_false_when_the_checked_property_value_is_mixed()
    {
        var result = await CheckedInAxTreeWith(
            """{"nodes":[{"properties":[{"name":"checked","value":{"value":"mixed"}}]}]}"""
        );
        Assert.False(result);
    }

    [Fact]
    public async Task Returns_null_when_no_property_is_named_checked()
    {
        var result = await CheckedInAxTreeWith(
            """{"nodes":[{"properties":[{"name":"role","value":{"value":"button"}}]}]}"""
        );
        Assert.Null(result);
    }

    [Fact]
    public async Task Returns_null_when_nodes_is_empty()
    {
        var result = await CheckedInAxTreeWith("""{"nodes":[]}""");
        Assert.Null(result);
    }

    [Fact]
    public async Task Returns_null_when_the_result_has_no_nodes()
    {
        var result = await CheckedInAxTreeWith("""{}""");
        Assert.Null(result);
    }

    private static async Task<bool?> CheckedInAxTreeWith(string resultJson)
    {
        var transport = new FakeTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);
        var session = connection.Session("s");
        var node = JsonSerializer.SerializeToElement(new { backendNodeId = 7 });
        var task = Checked.CheckedInAxTree(session, node);
        var sent = transport.Sent[^1];
        Assert.Equal("Accessibility.getPartialAXTree", sent["method"]!.GetValue<string>());
        var parameters = sent["params"]!.AsObject();
        Assert.False(parameters["fetchRelatives"]!.GetValue<bool>());
        Assert.Equal(7, parameters["backendNodeId"]!.GetValue<long>());
        var id = sent["id"]!.GetValue<long>();
        transport.Receive($$"""{"id":{{id}},"result":{{resultJson}}}""");
        return await task;
    }
}
