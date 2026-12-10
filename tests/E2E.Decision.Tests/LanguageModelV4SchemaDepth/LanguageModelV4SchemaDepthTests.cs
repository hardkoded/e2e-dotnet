// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using E2E.Decision.Sdk;

namespace E2E.Decision.Tests.LanguageModelV4SchemaDepth;

public sealed class LanguageModelV4SchemaDepthTests
{
    [Fact]
    public void A_function_tool_schema_nested_deeper_than_64_levels_rebuilds_and_writes()
    {
        var tool = new LanguageModelV4FunctionTool("deep", Nested(200)) { InputExamples = [Nested(100)] };
        var text = LanguageModelV4Json.Text(tool.ToJson());
        Assert.Contains("\"deep\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_provider_tool_args_nested_deeper_than_64_levels_rebuild_and_write()
    {
        var tool = new LanguageModelV4ProviderTool("p.deep", "deep", Nested(200));
        Assert.NotEmpty(LanguageModelV4Json.Text(tool.ToJson()));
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
