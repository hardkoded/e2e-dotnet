// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Tests.JsonValue;

/// <summary>.NET-only: no upstream it. A parsed <c>JsonNode</c> argument is written with this converter.</summary>
public sealed class LoneSurrogateJsonNodeConverterTests
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = LoneSurrogateJavaScriptEncoder.Escaping,
        Converters = { new LoneSurrogateJsonElementConverter(), new LoneSurrogateJsonNodeConverter() },
    };

    [Theory]
    [InlineData("""{"a":"x\ud800","b":[1,null,"\udc00",{"c":true}]}""")]
    [InlineData("""["x\ud800",{"\ud800":1}]""")]
    [InlineData("""{"\ud800":1,"a":"x\ud800"}""")]
    [InlineData("""{"a":{"\ud800":"\udc00"}}""")]
    [InlineData("\"x\\ud800\"")]
    [InlineData("""{"a":"x","b":1.50}""")]
    public void Writes_a_parsed_node_as_the_JSON_it_holds(string json)
    {
        var written = JsonSerializer.Serialize(new { value = JsonNode.Parse(json) }, Options);

        Assert.Equal($$"""{"value":{{json}}}""", written);
    }

    [Fact]
    public void Keeps_the_changes_made_to_a_parsed_node()
    {
        var node = JsonNode.Parse("""{"a":"x\ud800","b":[1]}""")!.AsObject();
        node["b"]!.AsArray().Add("y\udc00");
        node["c\ud800"] = "z";

        var written = JsonSerializer.Serialize(node, Options);

        Assert.Equal("""{"a":"x\ud800","b":[1,"y\udc00"],"c\ud800":"z"}""", written);
    }

    [Theory]
    [InlineData("""{"\ud800":"x"}""")]
    [InlineData("""[{"a":{"\ud800":[1]}}]""")]
    public void Validates_a_parsed_node_whose_property_name_holds_a_lone_surrogate(string json)
    {
        var node = JsonNode.Parse(json);

        JsonValueValidation.ValidateJsonValue(node, "argument");

        Assert.Equal(json, JsonSerializer.Serialize(node, Options));
    }

    [Fact]
    public void Writes_a_deeply_nested_node_that_holds_a_lone_surrogate()
    {
        var json = new string('[', 200) + """{"\ud800":1}""" + new string(']', 200);
        var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 512 });

        var written = JsonSerializer.Serialize(node, new JsonSerializerOptions(Options) { MaxDepth = 512 });

        Assert.Equal(json, written);
    }

    [Theory]
    [InlineData("""{"a":"x\ud800",}""")]
    [InlineData("""{"\ud800":1 /* one */}""")]
    public void Refuses_a_leniently_parsed_node_rather_than_writing_invalid_JSON(string json)
    {
        var lenient = new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        };
        var node = JsonNode.Parse(json, documentOptions: lenient);

        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Serialize(node, Options));
    }
}
