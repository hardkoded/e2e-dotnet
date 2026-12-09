// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace E2E.Tests.AgentProtocol;

/// <summary>
/// <c>describe('agent-extract-2')</c> of <c>tests/unit/agent-protocol.test.ts</c>. The envelope an extraction answers with, and the
/// provider schema that wraps the caller's shape in it.
/// </summary>
public sealed class AgentExtract2Tests
{
    // The caller's shape is derived as production derives it (Agent.ExtractCoreAsync: the web-default options
    // with nullable/required annotations respected, strict numbers, and null-oblivious properties treated as
    // non-nullable), so the fixtures' schemas are the ones an extraction actually sends.
    private static JsonSerializerOptions SchemaJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
            NumberHandling = JsonNumberHandling.Strict,
            WriteIndented = false,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        options.MakeReadOnly();
        return options;
    }

    private static readonly JsonSchemaExporterOptions SchemaExporterOptions = new()
    {
        TreatNullObliviousAsNonNullable = true,
    };

    private static JsonObject Answer(JsonNode? found, JsonNode? value, JsonNode? missing) =>
        new()
        {
            ["found"] = found,
            ["value"] = value,
            ["missing"] = missing,
        };

    private static JsonObject ShapeOf<T>() =>
        (JsonObject)JsonSchemaExporter.GetJsonSchemaAsNode(SchemaJson(), typeof(T), SchemaExporterOptions);

    private static JsonObject EnvelopeOf(JsonNode shape) =>
        (JsonObject)JsonNode.Parse(E2E.AgentProtocol.ExtractSchema(shape).GetRawText())!;

    private static void AssertJson(string expected, JsonNode? actual) =>
        Assert.Equal(JsonNode.Parse(expected)!.ToJsonString(), actual?.ToJsonString());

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
        // Stand-in for upstream's zod derivation of the recursive root (hand-written, not exported):
        // additionalProperties on the moved schema, self ref at '#'.
        var derived = EnvelopeOf(
            JsonNode.Parse(
                """
                {"type":"object","additionalProperties":false,"properties":{"name":{"type":"string"},"children":{"type":"array","items":{"$ref":"#"}}},"required":["name","children"]}
                """
            )!
        );

        AssertJson(
            """[{"$ref":"#/definitions/extractValue"},{"type":"null"}]""",
            derived["properties"]!["value"]!["anyOf"]
        );
        AssertJson(
            """
            {"type":"object","additionalProperties":false,"properties":{"name":{"type":"string"},"children":{"type":"array","items":{"$ref":"#/definitions/extractValue"}}},"required":["name","children"]}
            """,
            derived["definitions"]!["extractValue"]
        );
        Assert.DoesNotContain("\"$ref\":\"#\"", derived.ToJsonString(), StringComparison.Ordinal);

        var envelope = EnvelopeOf(ShapeOf<Category>());

        var value = envelope["properties"]!["value"]!;
        AssertJson("""[{"$ref":"#/definitions/extractValue"},{"type":"null"}]""", value["anyOf"]);
        AssertJson(
            """
            {"type":"object","properties":{"name":{"type":"string"},"children":{"type":"array","items":{"$ref":"#/definitions/extractValue"}}},"required":["name","children"]}
            """,
            envelope["definitions"]!["extractValue"]
        );
        Assert.DoesNotContain("\"$ref\":\"#\"", envelope.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Names_the_moved_root_so_it_clashes_with_no_definition_the_caller_already_has()
    {
        var shape = JsonNode.Parse(
            """
            {"type":"object","properties":{"label":{"$ref":"#/definitions/extractValue"},"children":{"type":"array","items":{"$ref":"#"}}},"definitions":{"extractValue":{"type":"string"}}}
            """
        )!;

        var envelope = EnvelopeOf(shape);

        AssertJson("""{"type":"string"}""", envelope["definitions"]!["extractValue"]);
        var value = envelope["properties"]!["value"]!;
        AssertJson("""[{"$ref":"#/definitions/extractValue2"},{"type":"null"}]""", value["anyOf"]);
        AssertJson(
            """
            {"type":"object","properties":{"label":{"$ref":"#/definitions/extractValue"},"children":{"type":"array","items":{"$ref":"#/definitions/extractValue2"}}}}
            """,
            envelope["definitions"]!["extractValue2"]
        );
    }

    [Fact]
    public void Partial_Projects_the_caller_schema_as_a_shape_and_hoists_its_definitions_to_the_envelope_root()
    {
        // Stand-in for upstream's zod derivation output for this same caller type (hand-written, not
        // derived by the .NET exporter): Node hoisted as a definition the caller keeps by $ref, with no
        // root ref. ExtractSchema hoists that definition to the envelope root untouched and keeps the
        // caller object inline in value.
        var projected = EnvelopeOf(
            JsonNode.Parse(
                """
                {"type":"object","additionalProperties":false,"properties":{"tree":{"$ref":"#/definitions/__schema0"},"email":{"type":"string"},"size":{"type":"string","enum":["S","M"]},"tags":{"type":"array","items":{"type":"string"}}},"required":["tree","email","size","tags"],"definitions":{"__schema0":{"type":"object","additionalProperties":false,"required":["name","children"],"properties":{"name":{"type":"string"},"children":{"type":"array","items":{"$ref":"#/definitions/__schema0"}}}}}}
                """
            )!
        );

        AssertJson(
            """
            {"type":"object","additionalProperties":false,"required":["found","value","missing"],"properties":{"found":{"type":"boolean","description":"false only when the observation cannot answer the instruction"},"value":{"anyOf":[{"type":"object","additionalProperties":false,"properties":{"tree":{"$ref":"#/definitions/__schema0"},"email":{"type":"string"},"size":{"type":"string","enum":["S","M"]},"tags":{"type":"array","items":{"type":"string"}}},"required":["tree","email","size","tags"]},{"type":"null"}],"description":"the extracted data; null when not found"},"missing":{"type":["string","null"],"description":"when not found, what the observation lacks; null otherwise"}},"definitions":{"__schema0":{"type":"object","additionalProperties":false,"required":["name","children"],"properties":{"name":{"type":"string"},"children":{"type":"array","items":{"$ref":"#/definitions/__schema0"}}}}}}
            """,
            projected
        );
        // The .NET exporter inlines Node and aims its cycle at
        // '#/properties/tree/properties/children' — a root ref — so the whole caller shape is the
        // self-referencing root that moves to definitions.extractValue, its cycle retargeted there. The
        // exporter also emits no additionalProperties on caller objects and no "type":"string" beside the
        // enum, both of which zod's output carries.

        var envelope = EnvelopeOf(ShapeOf<CallerShape>());

        AssertJson(
            """
            {"type":"object","additionalProperties":false,"required":["found","value","missing"],"properties":{"found":{"type":"boolean","description":"false only when the observation cannot answer the instruction"},"value":{"anyOf":[{"$ref":"#/definitions/extractValue"},{"type":"null"}],"description":"the extracted data; null when not found"},"missing":{"type":["string","null"],"description":"when not found, what the observation lacks; null otherwise"}},"definitions":{"extractValue":{"type":"object","properties":{"tree":{"type":"object","properties":{"name":{"type":"string"},"children":{"type":"array","items":{"type":"object","properties":{"name":{"type":"string"},"children":{"$ref":"#/definitions/extractValue/properties/tree/properties/children"}},"required":["name","children"]}}},"required":["name","children"]},"email":{"type":"string"},"size":{"enum":["S","M"]},"tags":{"type":"array","items":{"type":"string"}}},"required":["tree","email","size","tags"]}}}
            """,
            envelope
        );
    }

    private sealed class Category
    {
        public required string Name { get; init; }

        public required List<Category> Children { get; init; }
    }

    private sealed class Node
    {
        public required string Name { get; init; }

        public required List<Node> Children { get; init; }
    }

    [JsonConverter(typeof(JsonStringEnumConverter<Size>))]
    private enum Size
    {
        S,
        M,
    }

    private sealed class CallerShape
    {
        public required Node Tree { get; init; }

        public required string Email { get; init; }

        public required Size Size { get; init; }

        public required List<string> Tags { get; init; }
    }
}
