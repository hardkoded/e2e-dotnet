// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Acp.Tests.McpToolServer;

public sealed class McpToolServerTests
{
    [Fact]
    public async Task Lists_a_tool_whose_schema_is_nested_deeper_than_64_levels()
    {
        const int Depth = 200;
        var schema = Nested(Depth);
        using var server = E2E.Acp.McpToolServer.Start([
            new ServedTool(
                "deep",
                () => "A deep tool.",
                () => schema,
                true,
                false,
                (_, _) => Task.FromResult(new ToolResult("ok"))
            ),
        ]);
        using var http = new HttpClient();
        using var content = new StringContent(
            """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""",
            Encoding.UTF8,
            "application/json"
        );
        using var response = await http.PostAsync(server.Url, content);
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 600 });
        var listed = document.RootElement.GetProperty("result").GetProperty("tools")[0].GetProperty("inputSchema");
        var levels = 0;
        while (listed.TryGetProperty("next", out var next))
        {
            listed = next;
            levels++;
        }

        Assert.Equal(Depth, levels);
    }

    private static JsonElement Nested(int depth)
    {
        var text = new StringBuilder("{\"type\":\"object\"");
        for (var i = 0; i < depth; i++)
        {
            text.Append(",\"next\":{\"type\":\"object\"");
        }

        text.Append('}', depth + 1);
        using var document = JsonDocument.Parse(text.ToString(), new JsonDocumentOptions { MaxDepth = 600 });
        return document.RootElement.Clone();
    }
}
