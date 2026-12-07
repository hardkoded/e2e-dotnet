// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using static E2E.Tests.ToolDefinitions.ToolDefinitionsHelpers;
using Masking = global::E2E.ToolDefinitions;

namespace E2E.Tests.ToolDefinitions;

/// <summary>The "a schema nested too deep for the walk" describe of <c>tool-definitions.test.ts</c>.</summary>
public sealed class ASchemaNestedTooDeepForTheWalkTests
{
    [Fact]
    public void Fails_with_POLICY_DENIED_naming_the_schema_and_an_error_the_walk_did_not_raise_keeps_its_own()
    {
        const int levels = 50_000;
        var json =
            string.Concat(Enumerable.Repeat("""{"type":"object","properties":{"inner":""", levels))
            + Unmasked
            + new string('}', levels * 2);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = levels * 3 });

        var error = Assert.Throws<AgentException>(() =>
            Masking.MaskSchemaDescriptions(document.RootElement, Redact, "the response schema")
        );

        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.StartsWith("the response schema is nested too deep", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() =>
            Masking.MaskSchemaDescriptions(
                Parse(Unmasked),
                _ => throw new InvalidOperationException("redactor broke"),
                "the response schema"
            )
        );
    }
}
