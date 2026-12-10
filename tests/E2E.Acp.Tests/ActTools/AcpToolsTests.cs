// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.ActTools;

/// <summary>Ports <c>describe('acp tools')</c> of tester-army/e2e <c>packages/acp/tests/act-tools.test.ts</c>.</summary>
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

    private static object Call(string tool, object? args = null) => new { call = tool, args = args ?? new { } };

    private static object[] Turns(params object[][] turns) => turns;
}
