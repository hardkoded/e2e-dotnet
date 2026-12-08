// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using Masking = global::E2E.ToolDefinitions;

namespace E2E.Tests.ToolDefinitions;

/// <summary>The constants and helpers of upstream's <c>tool-definitions.test.ts</c>.</summary>
internal static class ToolDefinitionsHelpers
{
    public const string Value = "fixture-registered-value-91c4";

    public static readonly Func<string, string> Redact = text =>
        text.Replace(Value, "<secret:sample>", StringComparison.Ordinal);

    /// <summary>Upstream's <c>text</c>.</summary>
    public static readonly string Unmasked = $$$"""{"type":"string","description":"Like {{{Value}}}"}""";

    /// <summary>Upstream's <c>masked</c>.</summary>
    public const string Masked = """{"type":"string","description":"Like <secret:sample>"}""";

    public static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    /// <summary>The input schema of one function tool after masking (upstream's <c>schemaAfter</c>).</summary>
    public static JsonElement SchemaAfter(string inputSchema) =>
        Masking
            .MaskToolDescriptions(
                [
                    new ModelTool
                    {
                        Name = "inspect",
                        Description = "",
                        Parameters = Parse(inputSchema),
                    },
                ],
                Redact
            )[0]
            .Parameters;

    public static void AssertJson(string expected, JsonElement actual) =>
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual.GetRawText())),
            $"expected {expected}, got {actual.GetRawText()}"
        );
}
