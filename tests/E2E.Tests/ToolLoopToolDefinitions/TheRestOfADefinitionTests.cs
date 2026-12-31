// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using static E2E.Tests.ToolLoopToolDefinitions.ToolLoopToolDefinitionsHelpers;

namespace E2E.Tests.ToolLoopToolDefinitions;

/// <summary>
/// The "the rest of a definition" describe of <c>tool-loop-tool-definitions.test.ts</c>: what masking never touches. Not ported: the
/// input example, the provider option, and the provider-defined tool of the first two tests (a <see cref="ModelTool"/> has none), the Zod
/// schemas the AI SDK writes (the schema is the JSON the project gave), and the two tests of a getter (a .NET schema is JSON and has none).
/// </summary>
public sealed class TheRestOfADefinitionTests
{
    private static JsonObject Obj(string json) => JsonNode.Parse(json)!.AsObject();

    [Fact]
    public async Task Goes_out_as_written_100_levels_down_a_nested_schema_and_the_step_runs()
    {
        var schema = Obj(
            """{"type":"string","description":"Like @V"}""".Replace("@V", Value, StringComparison.Ordinal)
        );
        for (var level = 0; level < 100; level++)
        {
            schema = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["inner"] = schema },
            };
        }

        var run = await ActAsync(Value, new Dictionary<string, (string, JsonObject)> { ["inspect"] = ("", schema) });

        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
        Assert.Contains($"\"description\":\"Like {Value}\"", run.Sent("inspect"), StringComparison.Ordinal);
        Assert.DoesNotContain(Marker, run.Sent("inspect"), StringComparison.Ordinal);
    }

    public static TheoryData<string> Definitions => new() { "a field name", "an allowed value", "a default value" };

    [Theory]
    [MemberData(nameof(Definitions))]
    public async Task Goes_out_as_written_and_the_tool_runs_when_the_value_is(string where)
    {
        var schema = where switch
        {
            "a field name" => Obj(
                """{"type":"object","properties":{"item":{"type":"string"},"@V":{"type":"string"}},"required":["item"]}""".Replace(
                    "@V",
                    Value,
                    StringComparison.Ordinal
                )
            ),
            "an allowed value" => Obj(
                """{"type":"object","properties":{"item":{"type":"string"},"size":{"enum":["@V","other"]}},"required":["item"]}""".Replace(
                    "@V",
                    Value,
                    StringComparison.Ordinal
                )
            ),
            _ => Obj(
                """{"type":"object","properties":{"item":{"type":"string","default":"@V"}}}""".Replace(
                    "@V",
                    Value,
                    StringComparison.Ordinal
                )
            ),
        };

        var run = await ActAsync(
            Value,
            new Dictionary<string, (string, JsonObject)> { ["inspect"] = ("", schema) },
            call: ("inspect", new { item = "public item" })
        );

        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
        Assert.Contains(Value, run.Sent("inspect"), StringComparison.Ordinal);
        Assert.DoesNotContain(Marker, run.Sent("inspect"), StringComparison.Ordinal);
        Assert.Single(run.Ran);
    }

    [Theory]
    [InlineData(
        "a UUID field and the value 000000",
        "000000",
        """{"type":"object","properties":{"item":{"type":"string"},"id":{"type":"string","format":"uuid"}},"required":["item"]}"""
    )]
    [InlineData(
        "an integer field and the value 719925",
        "719925",
        """{"type":"object","properties":{"item":{"type":"string"},"count":{"type":"integer","minimum":0}},"required":["item"]}"""
    )]
    [InlineData(
        "the type name string",
        "string",
        """{"type":"object","properties":{"item":{"type":"string","default":"record"}}}"""
    )]
    [InlineData(
        "a field named description and the value description",
        "description",
        """{"type":"object","properties":{"item":{"type":"string"},"description":{"type":"string"}},"required":["item"]}"""
    )]
    public async Task Partial_Keeps_the_schema_the_SDK_wrote_for_a_Zod_tool_beside(
        string beside,
        string secret,
        string schema
    )
    {
        Assert.NotEmpty(beside);

        var run = await ActAsync(
            secret,
            new Dictionary<string, (string, JsonObject)> { ["inspect"] = ("", Obj(schema)) },
            call: ("inspect", new { item = "public item" })
        );

        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(schema), JsonNode.Parse(run.Offered("inspect")!.Parameters.GetRawText()))
        );
        Assert.Single(run.Ran);
    }

    [Fact]
    public async Task Keeps_a_recursive_schema_its_generated_definition_and_its_reference()
    {
        var schema = Obj(
            """{"type":"object","properties":{"tree":{"$ref":"#/definitions/__schema0"}},"required":["tree"],"definitions":{"__schema0":{"type":"object","properties":{"label":{"type":"string"},"children":{"type":"array","items":{"$ref":"#/definitions/__schema0"}}},"required":["label","children"]}}}"""
        );

        var run = await ActAsync(
            "schema",
            new Dictionary<string, (string, JsonObject)> { ["inspect"] = ("", schema) },
            call: ("inspect", new { tree = new { label = "root", children = Array.Empty<object>() } })
        );

        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
        var sent = run.Offered("inspect")!.Parameters;
        Assert.Equal(
            "#/definitions/__schema0",
            sent.GetProperty("properties").GetProperty("tree").GetProperty("$ref").GetString()
        );
        Assert.Equal(
            "object",
            sent.GetProperty("definitions").GetProperty("__schema0").GetProperty("type").GetString()
        );
        var ran = Assert.Single(run.Ran);
        Assert.Equal("inspect", ran.Name);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"tree":{"label":"root","children":[]}}"""), ran.Input));
    }

    [Theory]
    [InlineData("observe")]
    [InlineData("status")]
    [InlineData("passed")]
    [InlineData("type_secret")]
    public async Task Keeps_the_names_and_schemas_of_the_whole_grammar_when_the_value_is(string word)
    {
        var reference = await ActAsync(Value);
        var run = await ActAsync(word);
        static IEnumerable<(string, string)> Contract(ToolLoopRun sent) =>
            sent.Requests[0]
                .Select(tool =>
                    (tool.Name, StripDescriptions(JsonNode.Parse(tool.Parameters.GetRawText())!).ToJsonString())
                );

        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
        Assert.Equal(Contract(reference), Contract(run));
        Assert.Contains("observe", run.Requests[0].Select(tool => tool.Name));
        Assert.Contains("complete_step", run.Requests[0].Select(tool => tool.Name));
    }

    [Fact]
    public async Task Keeps_the_grammar_an_executor_offers_beside_its_own_tools()
    {
        var run = await ActAsync("observe", executorTools: context => [
                .. AgentTools.CreateGrammarTools(context, new GrammarToolsOptions { Kind = ExecutorStepKind.Act }),
                new ToolLoopTool(
                    new ModelTool
                    {
                        Name = "inspect",
                        Description = "",
                        Parameters = JsonDocument.Parse(Plain().ToJsonString()).RootElement,
                    },
                    (_, _) => Task.FromResult(new ToolLoopResult("ran"))
                ),
            ]);

        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
        var names = run.Requests[0].Select(tool => tool.Name).ToList();
        Assert.Contains("observe", names);
        Assert.Contains("inspect", names);
        Assert.Contains("complete_step", names);
    }

    /// <summary>A schema without its describing keywords, at any depth (upstream's <c>stripDescriptions</c>).</summary>
    private static JsonNode StripDescriptions(JsonNode node) =>
        node switch
        {
            JsonArray array => new JsonArray([.. array.Select(item => item is null ? null : StripDescriptions(item))]),
            JsonObject obj => new JsonObject(
                obj.Where(pair => pair.Key != "description")
                    .Select(pair =>
                        KeyValuePair.Create(pair.Key, pair.Value is null ? null : StripDescriptions(pair.Value))
                    )
            ),
            _ => node.DeepClone(),
        };
}
