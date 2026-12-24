// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.ActTools;

/// <summary>Ports <c>describe('acp tools')</c> of e2e-inc/e2e <c>packages/acp/tests/act-tools.test.ts</c>.</summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class AcpToolsTests : IDisposable
{
    private static readonly object Pass = Call("complete_step", new { status = "passed", summary = "added" });

    private readonly string _directory = Directory.CreateTempSubdirectory("e2e-acp-test-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException error)
        {
            // The scripted agent may still hold its log open.
            Console.Error.WriteLine("Could not remove " + _directory + ": " + error.Message);
        }
    }

    [Fact]
    public async Task Sends_the_image_of_a_toModelOutput_content_result_beside_its_text()
    {
        var chart = new AgentTool(
            "Charts",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: false,
            (_, _, _) => Task.FromResult<JsonNode?>(JsonValue.Create("drawn")),
            toModelOutput: (_, _) =>
                new AgentToolModelOutput.Content([
                    new AgentToolOutputPart.Text("the chart"),
                    new AgentToolOutputPart.Media(Convert.ToBase64String([137, 80, 78, 71]), "image/png"),
                ])
        );
        var agent = Scripted(_directory, Turns([Call("chart"), Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var result = await session.Agent.ActAsync(
            "add a todo",
            new ActOptions { Tools = new Dictionary<string, AgentTool?> { ["chart"] = chart } }
        );

        Assert.Equal("added", result.Summary);
        var call = agent.ResultOf("chart")!;
        Assert.Contains("the chart", call, StringComparison.Ordinal);
        Assert.Contains("\"mimeType\":\"image/png\"", call, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Lists_a_tool_schema_with_a_counting_getter_and_a_proxy_without_running_their_code_and_fails_deep_schemas_with_POLICY_DENIED()
    {
        var tool = new AgentTool("Deep", DeepSchema(257), mutates: false, (_, _) => Task.FromResult("done"));
        var agent = Scripted(_directory, Turns([Pass]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["Deep"] = tool } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());
        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains(
            "the input schema of tool \"Deep\" is nested too deep to mask the secret values in its descriptions, so it was not sent: flatten it, or move the nested part into $defs",
            error.Message,
            StringComparison.Ordinal
        );
    }

    private static object Call(string tool, object? args = null) => new { call = tool, args = args ?? new { } };

    /// <summary>A schema nested <paramref name="depth"/> times too deep to mask: each level wraps the inner schema.</summary>
    private static JsonObject DeepSchema(int depth)
    {
        var schema = new JsonObject { ["type"] = "string", ["description"] = "deep" };
        for (var i = 0; i < depth; i++)
        {
            var properties = new JsonObject();
            properties.Add("inner", schema);
            schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        }

        return schema;
    }

    private static object[] Turns(params object[][] turns) => turns;
}
