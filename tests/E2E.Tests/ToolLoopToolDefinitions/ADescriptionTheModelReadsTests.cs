// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.ToolLoopToolDefinitions.ToolLoopToolDefinitionsHelpers;

namespace E2E.Tests.ToolLoopToolDefinitions;

/// <summary>
/// The "a description the model reads" describe of <c>tool-loop-tool-definitions.test.ts</c>: what a model request says about its tools
/// when a registered secret value sits in a definition. The port ends a step with <c>done</c>, not <c>complete_step</c>. Not ported: "is masked
/// in a description the tool gives as a function of the call" and "is masked in a schema made in another realm", since a .NET description is
/// a string and a schema is JSON.
/// </summary>
public sealed class ADescriptionTheModelReadsTests
{
    private static JsonObject Schema(string properties) =>
        JsonNode
            .Parse(
                """{"type":"object","properties":{"item":{"type":"string"}@PROPS},"required":["item"]}"""
                    .Replace("@PROPS", properties, StringComparison.Ordinal)
                    .Replace("@LIKE", $"Like {Value}", StringComparison.Ordinal)
            )!
            .AsObject();

    private static readonly string[] Where =
    [
        "the tool description",
        "a field description",
        "the description of a nested field named description",
        "the description of a list item",
        "the description of a record value",
        "the description inside one member of a union",
        "the description of a tool passed to one call",
    ];

    public static TheoryData<string> Cases => new(Where);

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Is_masked_in_and_the_tool_still_runs(string where)
    {
        var (description, schema) = where switch
        {
            "the tool description" => ($"Inspect {Value}", Plain()),
            "a field description" => ("", Schema(""","note":{"type":"string","description":"@LIKE"}""")),
            "the description of a nested field named description" => (
                "",
                Schema(
                    ""","outer":{"type":"object","properties":{"description":{"type":"string","description":"@LIKE"}}}"""
                )
            ),
            "the description of a list item" => (
                "",
                Schema(""","list":{"type":"array","items":{"type":"string","description":"@LIKE"}}""")
            ),
            "the description of a record value" => (
                "",
                Schema(""","map":{"type":"object","additionalProperties":{"type":"string","description":"@LIKE"}}""")
            ),
            "the description inside one member of a union" => (
                "",
                Schema(
                    ""","choice":{"anyOf":[{"type":"object","properties":{"kind":{"const":"a"},"item":{"type":"string","description":"@LIKE"}}},{"type":"object","properties":{"kind":{"const":"b"}}}]}"""
                )
            ),
            _ => ($"Inspect {Value}", Plain()),
        };

        var run = await ActAsync(
            Value,
            new Dictionary<string, (string, JsonObject)> { ["inspect"] = (description, schema) },
            perCall: where == "the description of a tool passed to one call",
            call: ("inspect", new { item = "public item" })
        );

        var sent = run.Sent("inspect");
        Assert.DoesNotContain(Value, sent, StringComparison.Ordinal);
        Assert.Contains(Marker, sent, StringComparison.Ordinal);
        Assert.Equal(
            "string",
            run.Offered("inspect")!
                .Parameters.GetProperty("properties")
                .GetProperty("item")
                .GetProperty("type")
                .GetString()
        );
        Assert.Equal("item", run.Offered("inspect")!.Parameters.GetProperty("required")[0].GetString());
        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
        Assert.Equal("item", Assert.Single(run.Ran).Input.First().Key);
    }

    [Fact]
    public async Task Is_masked_100_levels_down_a_nested_schema_and_the_step_runs()
    {
        var schema = JsonNode
            .Parse("""{"type":"string","description":"Like @V"}""".Replace("@V", Value, StringComparison.Ordinal))!
            .AsObject();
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
        Assert.Contains($"\"description\":\"Like {Marker}\"", run.Sent("inspect"), StringComparison.Ordinal);
        Assert.DoesNotContain(Value, run.Sent("inspect"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_the_step_with_POLICY_DENIED_naming_the_tool_and_sends_no_request_when_the_schema_is_nested_too_deep_to_mask()
    {
        var schema = JsonNode
            .Parse("""{"type":"string","description":"Like @V"}""".Replace("@V", Value, StringComparison.Ordinal))!
            .AsObject();
        for (var level = 0; level < 50_000; level++)
        {
            schema = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["inner"] = schema },
            };
        }

        var run = await ActAsync(Value, new Dictionary<string, (string, JsonObject)> { ["inspect"] = ("", schema) });

        var error = Assert.IsType<AgentException>(run.Error);
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains(
            "the input schema of tool \"inspect\" is nested too deep",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Empty(run.Requests);
    }

    [Fact]
    public async Task Is_masked_in_the_grammars_own_descriptions_when_a_value_is_one_of_their_words_and_the_step_runs()
    {
        var run = await ActAsync("screen");

        var described = run.Requests[0].Select(tool => tool.Description).ToList();
        Assert.Contains(described, text => text.Contains(Marker, StringComparison.Ordinal));
        Assert.DoesNotContain(described, text => text.Contains("screen", StringComparison.OrdinalIgnoreCase));
        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
    }

    [Fact]
    public async Task Is_masked_for_a_tool_an_executor_built_on_createToolLoopExecutor_offers_itself()
    {
        var run = await ActAsync(Value, executorTools: _ => [
                new ToolLoopTool(
                    new ModelTool
                    {
                        Name = "inspect",
                        Description = $"Inspect {Value}",
                        Parameters = System.Text.Json.JsonDocument.Parse(Plain().ToJsonString()).RootElement,
                    },
                    (_, _) => Task.FromResult(new ToolLoopResult("ran"))
                ),
            ]);

        Assert.Equal($"Inspect {Marker}", run.Offered("inspect")!.Description);
        Assert.Null(run.Error);
        Assert.Equal("done", run.Summary);
    }

    [Fact]
    public async Task Is_masked_on_an_exploring_assertion()
    {
        var run = await ActAsync(
            Value,
            new Dictionary<string, (string, JsonObject)> { ["inspect"] = ($"Inspect {Value}", Plain()) },
            assert: true
        );

        Assert.Equal($"Inspect {Marker}", run.Offered("inspect")!.Description);
    }

    [Fact]
    public async Task Is_masked_from_the_first_request_after_its_value_is_registered()
    {
        // Made for this run, so no variable of the shell that runs the test can already hold it.
        var key = $"sk-mid-step-{Guid.NewGuid()}";
        var run = await ActAsync(
            Value,
            executorTools: _ =>
                [
                    new ToolLoopTool(
                        new ModelTool
                        {
                            Name = "inspect",
                            Description = $"Use {key}",
                            Parameters = System.Text.Json.JsonDocument.Parse(Plain().ToJsonString()).RootElement,
                        },
                        (_, _) =>
                        {
                            Secrecy.RegisterProviderKey("TOOL_DEFINITIONS_TEST_KEY", key);
                            return Task.FromResult(new ToolLoopResult("ran"));
                        }
                    ),
                ],
            call: ("inspect", new { item = "x" })
        );

        // Not a registered value yet when the step's first request went out; registered by the tool that request called.
        var descriptions = run
            .Requests.Select(tools => tools.First(tool => tool.Name == "inspect").Description)
            .ToList();
        Assert.Equal($"Use {key}", descriptions[0]);
        Assert.Matches("^Use <secret:[^>]+>$", descriptions[1]);
    }
}
