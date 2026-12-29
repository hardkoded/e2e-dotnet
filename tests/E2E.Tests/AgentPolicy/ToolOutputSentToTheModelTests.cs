// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Tests.CoreTests;

namespace E2E.Tests.AgentPolicy;

/// <summary>The <c>describe('tool output sent to the model')</c> of upstream's <c>agent-policy.test.ts</c>.</summary>
public sealed class ToolOutputSentToTheModelTests
{
    private const string Token = "synthetic-model-token-314159";

    private static readonly JsonObject EmptySchema = new() { ["type"] = "object", ["properties"] = new JsonObject() };

    /// <summary>Upstream reads the secret from the config; here it is a param of the act.</summary>
    [Fact]
    public async Task Redacts_strings_structured_fields_and_keys_tool_errors_and_engine_errors()
    {
        var world = new DocumentWorld().Map("/", page =>
            page.Button("Go", () => throw new InvalidOperationException($"engine rejected {Token}"))
        );
        var turn = 0;
        var model = new ScriptedModel(request =>
        {
            Assert.DoesNotContain(
                Token,
                JsonSerializer.Serialize(request, JsonSerializerOptions.Web),
                StringComparison.Ordinal
            );
            if (turn++ > 0)
            {
                return ModelResponses.Done("passed", "checked");
            }

            return new ModelResponse
            {
                ToolCalls =
                [
                    Call("lookup", new { }),
                    Call("structured", new { }),
                    Call("bounded", new { }),
                    Call("dictionary", new { }),
                    Call("serialized", new { }),
                    Call("customOutput", new { }),
                    Call("boom", new { }),
                    Call("customBoom", new { }),
                    Call("tap", new { role = "button", name = "Go" }),
                ],
            };
        });
        var tools = new Dictionary<string, AgentTool>
        {
            ["lookup"] = new AgentTool("lookup", EmptySchema, false, (_, _) => Task.FromResult($"row {Token}")),
            ["structured"] = new AgentTool("structured", EmptySchema, false, (_, _, _) =>
                Task.FromResult<JsonNode?>(new JsonObject { [Token] = new JsonArray(Token) })
            ),
            ["dictionary"] = new AgentTool("dictionary", EmptySchema, false, (_, _, _) =>
                Task.FromResult<JsonNode?>(new JsonObject { ["value"] = Token })
            ),
            ["serialized"] = new AgentTool("serialized", EmptySchema, false, (_, _, _) =>
                Task.FromResult(JsonSerializer.SerializeToNode(new Uri($"https://example.test/?key={Token}")))
            ),
            ["customOutput"] = new AgentTool(
                "custom output",
                EmptySchema,
                false,
                (_, _, _) =>
                    Task.FromResult(JsonSerializer.SerializeToNode(new Uri($"https://example.test/?key={Token}"))),
                toModelOutput: (_, output) =>
                    new AgentToolModelOutput.Text(
                        "custom "
                            + System.Web.HttpUtility.ParseQueryString(new Uri(output!.GetValue<string>()).Query)["key"]
                    )
            ),
            ["bounded"] = new AgentTool("bounded", EmptySchema, false, (_, _) =>
                Task.FromResult(new string('x', 16120) + Token + new string('x', 300))
            ),
            ["boom"] = new AgentTool("boom", EmptySchema, false, (_, _) =>
                throw new InvalidOperationException($"tool rejected {Token}")
            ),
            ["customBoom"] = new AgentTool(
                "custom boom",
                EmptySchema,
                false,
                (_, _, _) => throw new InvalidOperationException($"rendered tool rejected {Token}"),
                toModelOutput: (_, output) => new AgentToolModelOutput.Text("custom " + output!.GetValue<string>())
            ),
        };

        var result = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync(
                    "try the tools",
                    new ActOptions
                    {
                        Params = new Dictionary<string, object?> { ["key"] = Secret.Create("key", Token) },
                    }
                );
            },
            world,
            model,
            agentTools: tools
        );

        Assert.Null(result.Error);
        Assert.Equal(2, model.CallCount);
        var outputs = model
            .Requests[1]
            .Messages.Where(message => message.Role == "tool")
            .Select(message => message.Content ?? "")
            .ToList();
        Assert.Contains("""{"<secret:key>":["<secret:key>"]}""", outputs);
        Assert.Contains("""{"value":"<secret:key>"}""", outputs);
        var bounded = outputs[2];
        Assert.Matches("^x+", bounded);
        Assert.Contains("<secret:", bounded, StringComparison.Ordinal);
        Assert.Contains("[tool output truncated:", bounded, StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetByteCount(bounded) <= 16384);
        var results = string.Join('\n', outputs);
        Assert.Contains("row <secret:key>", results, StringComparison.Ordinal);
        Assert.Contains("tool rejected <secret:key>", results, StringComparison.Ordinal);
        Assert.Contains("rendered tool rejected <secret:key>", results, StringComparison.Ordinal);
        Assert.Contains("https://example.test/?key=<secret:key>", results, StringComparison.Ordinal);
        Assert.Contains("custom <secret:key>", results, StringComparison.Ordinal);
        Assert.Contains("engine rejected <secret:key>", results, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, results, StringComparison.Ordinal);
        Assert.DoesNotContain(Token[..8], results, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cuts_an_object_result_over_16_KiB_to_its_JSON_text_and_leaves_a_tool_with_toModelOutput_its_object()
    {
        JsonNode Rows() =>
            new JsonObject
            {
                ["rows"] = new JsonArray(
                    Enumerable
                        .Range(0, 2_000)
                        .Select(id => (JsonNode)new JsonObject { ["id"] = id, ["name"] = $"row {id}" })
                        .ToArray()
                ),
            };
        var world = new DocumentWorld().Map("/", page => page.Button("Go", () => { }));
        var turn = 0;
        var model = new ScriptedModel(_ =>
            turn++ == 0
                ? new ModelResponse { ToolCalls = [Call("large", new { }), Call("rendered", new { })] }
                : ModelResponses.Done("passed", "checked")
        );
        var tools = new Dictionary<string, AgentTool>
        {
            ["large"] = new AgentTool("large", EmptySchema, false, (_, _, _) => Task.FromResult<JsonNode?>(Rows())),
            ["rendered"] = new AgentTool(
                "rendered",
                EmptySchema,
                false,
                (_, _, _) => Task.FromResult<JsonNode?>(Rows()),
                toModelOutput: (_, output) => new AgentToolModelOutput.Text($"{output!["rows"]!.AsArray().Count} rows")
            ),
        };

        var result = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync("read the rows");
            },
            world,
            model,
            agentTools: tools
        );

        Assert.Null(result.Error);
        var outputs = model
            .Requests[1]
            .Messages.Where(message => message.Role == "tool")
            .Select(message => message.Content ?? "")
            .ToList();
        Assert.Matches(@"^\{""rows"":\[\{""id"":0,""name"":""row 0""\}", outputs[0]);
        Assert.Contains("[tool output truncated:", outputs[0], StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetByteCount(outputs[0]) <= 16384);
        Assert.Equal("2000 rows", outputs[1]);
    }

    private static ModelToolCall Call(string name, object arguments) =>
        new()
        {
            Id = "call_" + name,
            Name = name,
            Arguments = JsonSerializer.SerializeToElement(arguments),
        };
}
