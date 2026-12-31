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
    public static TheoryData<string> Cases =>
        new("the tool description", "the description of a tool passed to one call");

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Is_masked_in_and_the_tool_still_runs(string where)
    {
        var run = await ActAsync(
            Value,
            new Dictionary<string, (string, JsonObject)> { ["inspect"] = ($"Inspect {Value}", Plain()) },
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
