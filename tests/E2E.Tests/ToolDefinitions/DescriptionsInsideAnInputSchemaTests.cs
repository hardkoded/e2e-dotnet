// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using static E2E.Tests.ToolDefinitions.ToolDefinitionsHelpers;
using Masking = global::E2E.ToolDefinitions;

namespace E2E.Tests.ToolDefinitions;

/// <summary>
/// The "descriptions inside an input schema" describe of <c>tool-definitions.test.ts</c>: which text of a tool definition is a description.
/// Not ported, because a .NET schema is JSON and has no object to be passed on: a node that is not a plain object or writes its own JSON,
/// a getter that is never read, a copy that keeps hidden properties, symbols and the prototype, a getter looked up by its object, a list's
/// non-enumerable entries and properties beside them, a proxy, plain data and code from another realm, a prototype that holds an accessor,
/// a schema that holds itself, and a value JSON cannot hold (a bigint).
/// </summary>
public sealed class DescriptionsInsideAnInputSchemaTests
{
    [Theory]
    [InlineData("$comment")]
    [InlineData("description")]
    [InlineData("title")]
    public void Masks_the_keyword(string keyword) =>
        AssertJson(
            $$$"""{"type":"string","{{{keyword}}}":"<secret:sample>"}""",
            SchemaAfter($$$"""{"type":"string","{{{keyword}}}":"{{{Value}}}"}""")
        );

    [Theory]
    [InlineData("additionalItems")]
    [InlineData("additionalProperties")]
    [InlineData("allOf")]
    [InlineData("anyOf")]
    [InlineData("contains")]
    [InlineData("contentSchema")]
    [InlineData("else")]
    [InlineData("if")]
    [InlineData("items")]
    [InlineData("not")]
    [InlineData("oneOf")]
    [InlineData("prefixItems")]
    [InlineData("propertyNames")]
    [InlineData("then")]
    [InlineData("unevaluatedItems")]
    [InlineData("unevaluatedProperties")]
    public void Reads_a_schema_and_a_list_of_schemas_under(string keyword)
    {
        AssertJson($$$"""{"{{{keyword}}}":{{{Masked}}}}""", SchemaAfter($$$"""{"{{{keyword}}}":{{{Unmasked}}}}"""));
        AssertJson(
            $$$"""{"{{{keyword}}}":[{{{Masked}}},{"type":"number"}]}""",
            SchemaAfter($$$"""{"{{{keyword}}}":[{{{Unmasked}}},{"type":"number"}]}""")
        );
    }

    [Theory]
    [InlineData("$defs")]
    [InlineData("definitions")]
    [InlineData("dependencies")]
    [InlineData("dependentSchemas")]
    [InlineData("patternProperties")]
    [InlineData("properties")]
    public void Reads_the_schemas_under_the_names_of_a_map_also_a_name_that_is_a_keyword(string map) =>
        AssertJson(MapOf(map, Masked), SchemaAfter(MapOf(map, Unmasked)));

    private static string MapOf(string map, string schema) =>
        """{"@MAP":{"item":@S,"description":@S,"default":@S,"enum":{"properties":{"inner":@S}}}}"""
            .Replace("@MAP", map, StringComparison.Ordinal)
            .Replace("@S", schema, StringComparison.Ordinal);

    [Theory]
    [InlineData("const")]
    [InlineData("default")]
    [InlineData("enum")]
    [InlineData("examples")]
    [InlineData("required")]
    [InlineData("pattern")]
    [InlineData("x-data")]
    public void Leaves_what_sits_under_as_written(string key)
    {
        var schema =
            $$$"""{"type":"object","{{{key}}}":{"description":"Like {{{Value}}}","title":"{{{Value}}}","list":["{{{Value}}}"]}}""";

        AssertJson(schema, SchemaAfter(schema));
    }

    [Theory]
    [InlineData("null", "null")]
    [InlineData("a list", $$$"""[{"type":"string","description":"Like {{{Value}}}"}]""")]
    [InlineData("a word", "\"text\"")]
    [InlineData("a number", "7")]
    public void Leaves_a_name_map_whose_value_is_a_label_as_written(string label, string value)
    {
        Assert.NotEmpty(label);
        var schema = $$$"""{"properties":{{{value}}}}""";

        AssertJson(schema, SchemaAfter(schema));
    }

    [Fact]
    public void Leaves_the_lists_of_names_under_dependencies_and_dependentRequired_as_written()
    {
        var schema =
            $$$"""{"dependencies":{"item":["{{{Value}}}","other"]},"dependentRequired":{"item":["{{{Value}}}"]}}""";

        AssertJson(schema, SchemaAfter(schema));
    }

    [Fact]
    public void Reads_a_field_the_author_named_toJSON_and_a_toJSON_that_is_not_a_method_like_any_other_key()
    {
        AssertJson(
            $$$"""{"properties":{"toJSON":{{{Masked}}}}}""",
            SchemaAfter($$$"""{"properties":{"toJSON":{{{Unmasked}}}}}""")
        );
        AssertJson(
            """{"type":"string","description":"Like <secret:sample>","toJSON":"a note"}""",
            SchemaAfter($$$"""{"type":"string","description":"Like {{{Value}}}","toJSON":"a note"}""")
        );
    }

    [Fact]
    public void Keeps_data_a_provider_serializes_specially_a_64_bit_integer_written_as_raw_JSON()
    {
        var schema =
            $$$$"""{"type":"object","description":"Like {{{{Value}}}}","properties":{"count":{"type":"integer","maximum":9223372036854775807,"minimum":-1.50}}}""";

        Assert.Equal(
            """{"type":"object","description":"Like <secret:sample>","properties":{"count":{"type":"integer","maximum":9223372036854775807,"minimum":-1.50}}}""",
            SchemaAfter(schema).GetRawText()
        );
    }

    [Fact]
    public void Returns_a_schema_with_nothing_to_mask_as_the_object_it_was_at_every_depth()
    {
        const string inner = """{"type":"string","description":"Public text."}""";
        var schema = Parse(
            $$$"""{"type":"object","description":"Public text.","properties":{"item":{{{inner}}},"list":{"type":"array","items":[{{{inner}}}]}},"anyOf":[{{{inner}}}]}"""
        );

        var sent = Masking.MaskSchemaDescriptions(schema, Redact, "the schema");

        // A JsonElement is the same value when it reads the same part of the same document.
        Assert.Equal(schema, sent);

        var mixed = Parse(
            $$$"""{"type":"object","properties":{"secret":{{{Unmasked}}},"item":{{{inner}}}},"anyOf":[{{{inner}}}]}"""
        );
        var masked = Masking.MaskSchemaDescriptions(mixed, Redact, "the schema");
        Assert.NotEqual(mixed, masked);
        AssertJson(
            $$$"""{"type":"object","properties":{"secret":{{{Masked}}},"item":{{{inner}}}},"anyOf":[{{{inner}}}]}""",
            masked
        );
    }

    [Fact]
    public void Leaves_a_description_that_is_not_text_and_a_schema_that_is_not_an_object()
    {
        var schema = $$$"""{"description":{"text":"{{{Value}}}"}}""";
        AssertJson(schema, SchemaAfter(schema));
        AssertJson("true", SchemaAfter("true"));
        Assert.Equal(JsonValueKind.Undefined, Masking.MaskSchemaDescriptions(default, Redact, "the schema").ValueKind);
    }
}
