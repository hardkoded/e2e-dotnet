// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;

namespace E2E.Tests.AgentProtocol;

/// <summary>
/// <c>describe('agent-extract-2')</c> of <c>tests/unit/agent-protocol.test.ts</c>. The envelope an extraction answers with, and the
/// provider schema that wraps the caller's shape in it.
/// </summary>
public sealed class AgentExtract2Tests
{
    private static JsonObject Answer(JsonNode? found, JsonNode? value, JsonNode? missing) =>
        new()
        {
            ["found"] = found,
            ["value"] = value,
            ["missing"] = missing,
        };

    [Fact]
    public void Passes_any_found_value_through_the_caller_schema_is_the_only_authority_over_it()
    {
        JsonNode?[] values = [new JsonObject { ["total"] = 42 }, new JsonArray(1, 2), null, (JsonNode)"done"];
        foreach (var value in values)
        {
            var result = E2E.AgentProtocol.ValidateExtractResponse(Answer(true, value?.DeepClone(), null));

            Assert.True(result.Ok);
            Assert.True(result.Value!.Found);
            Assert.Equal(value?.ToJsonString(), result.Value.Value?.ToJsonString());
        }
    }

    [Fact]
    public void Reads_a_not_found_answer_and_what_was_missing()
    {
        var named = E2E.AgentProtocol.ValidateExtractResponse(Answer(false, null, "no phone number"));
        var blank = E2E.AgentProtocol.ValidateExtractResponse(Answer(false, null, " "));

        Assert.True(named.Ok);
        Assert.False(named.Value!.Found);
        Assert.Equal("no phone number", named.Value.Missing);
        Assert.True(blank.Ok);
        Assert.False(blank.Value!.Found);
        Assert.Null(blank.Value.Missing);
    }

    [Fact]
    public void Rejects_a_bare_value_a_non_boolean_found_and_undeclared_fields()
    {
        var undeclared = Answer(true, 1, null);
        undeclared["note"] = "x";

        Assert.False(E2E.AgentProtocol.ValidateExtractResponse(new JsonObject { ["total"] = 42 }).Ok);
        Assert.False(E2E.AgentProtocol.ValidateExtractResponse(Answer("yes", 1, null)).Ok);
        Assert.False(E2E.AgentProtocol.ValidateExtractResponse(undeclared).Ok);
        Assert.False(E2E.AgentProtocol.ValidateExtractResponse(Answer(false, null, 3)).Ok);
    }

    [Fact]
    public void Partial_Moves_a_recursive_root_into_the_envelope_definitions_so_its_self_refs_do_not_name_the_envelope()
    {
        var shape = JsonSchemaExporter.GetJsonSchemaAsNode(JsonSerializerOptions.Default, typeof(Category));

        var envelope = JsonNode.Parse(E2E.AgentProtocol.ExtractSchema(shape).GetRawText())!;

        var anyOf = envelope["properties"]!["value"]!["anyOf"]!.AsArray();
        Assert.Equal("#/definitions/extractValue", anyOf[0]!["$ref"]!.GetValue<string>());
        Assert.Equal("null", anyOf[1]!["type"]!.GetValue<string>());
        var moved = envelope["definitions"]!["extractValue"]!;
        Assert.Contains("object", moved["type"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(
            "#/definitions/extractValue",
            moved["properties"]!["Children"]!["items"]!["$ref"]!.GetValue<string>()
        );
        Assert.DoesNotContain("\"$ref\":\"#\"", envelope.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Partial_Names_the_moved_root_so_it_clashes_with_no_definition_the_caller_already_has()
    {
        var shape = JsonNode.Parse(
            """
            {"type":"object","properties":{"label":{"$ref":"#/definitions/extractValue"},"children":{"type":"array","items":{"$ref":"#"}}},"definitions":{"extractValue":{"type":"string"}}}
            """
        )!;

        var envelope = JsonNode.Parse(E2E.AgentProtocol.ExtractSchema(shape).GetRawText())!;

        Assert.Equal("string", envelope["definitions"]!["extractValue"]!["type"]!.GetValue<string>());
        var anyOf = envelope["properties"]!["value"]!["anyOf"]!.AsArray();
        Assert.Equal("#/definitions/extractValue2", anyOf[0]!["$ref"]!.GetValue<string>());
        var moved = envelope["definitions"]!["extractValue2"]!;
        Assert.Contains("object", moved["type"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("#/definitions/extractValue", moved["properties"]!["label"]!["$ref"]!.GetValue<string>());
        Assert.Equal(
            "#/definitions/extractValue2",
            moved["properties"]!["children"]!["items"]!["$ref"]!.GetValue<string>()
        );
    }

    private sealed class Category
    {
        public required string Name { get; init; }

        public required List<Category> Children { get; init; }
    }
}
