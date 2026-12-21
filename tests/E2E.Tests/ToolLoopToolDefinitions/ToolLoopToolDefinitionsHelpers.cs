// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Tests.CoreTests;

namespace E2E.Tests.ToolLoopToolDefinitions;

/// <summary>What a run saw: how <c>act</c> ended, the tools of every request, and the inputs the project tools ran with.</summary>
/// <param name="Error">What <c>agent.act</c> settled with, or null when it returned.</param>
/// <param name="Summary">The summary <c>agent.act</c> returned, or null.</param>
/// <param name="Requests">The tools of every model request, oldest first.</param>
/// <param name="Ran">The inputs the project tools ran with, by tool name.</param>
internal sealed record ToolLoopRun(
    Exception? Error,
    string? Summary,
    IReadOnlyList<IReadOnlyList<ModelTool>> Requests,
    IReadOnlyList<(string Name, JsonObject Input)> Ran
)
{
    /// <summary>The definition of <paramref name="name"/> in a run's first request (upstream's <c>offered</c>).</summary>
    public ModelTool? Offered(string name) => Requests.FirstOrDefault()?.FirstOrDefault(tool => tool.Name == name);

    /// <summary>What a provider would serialize for the definition of <paramref name="name"/> in the first request.</summary>
    public string Sent(string name) => Serialize(Offered(name)!);

    /// <summary>The definition as a provider writes it. The schema's own text goes in as it is, which no depth limit of a parser can refuse.</summary>
    public static string Serialize(ModelTool tool) =>
        $$$"""{"name":{{{JsonSerializer.Serialize(tool.Name, Compact)}}},"description":{{{JsonSerializer.Serialize(tool.Description, Compact)}}},"inputSchema":{{{tool.Parameters.GetRawText()}}}}""";

    private static readonly JsonSerializerOptions Compact = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

/// <summary>The port's counterpart of the <c>act</c> helper of upstream's <c>tool-loop-tool-definitions.test.ts</c>: one <c>agent.act</c> with a scripted model.</summary>
internal static class ToolLoopToolDefinitionsHelpers
{
    /// <summary>Random whole, with no fixed part: no variable of the shell that runs the tests can hold it.</summary>
    public static readonly string Value = Guid.NewGuid().ToString();

    public const string Marker = "<secret:sample>";

    /// <summary>The tool every case offers, with a <c>description</c> given or not (upstream's <c>plain</c>).</summary>
    public static JsonObject Plain() =>
        JsonNode.Parse("""{"type":"object","properties":{"item":{"type":"string"}},"required":["item"]}""")!.AsObject();

    public static AgentTool Tool(
        string description,
        JsonObject schema,
        List<(string, JsonObject)> ran,
        string name,
        Action? onRun = null
    ) => new(description, schema, false, (input, _) =>
        {
            ran.Add((name, input));
            onRun?.Invoke();
            return Task.FromResult("ran");
        });

    /// <summary>One <c>agent.act</c>. The model calls <paramref name="call"/> on its first turn, when given, then ends the step.</summary>
    public static async Task<ToolLoopRun> ActAsync(
        string secret,
        IReadOnlyDictionary<string, (string Description, JsonObject Schema)>? tools = null,
        bool perCall = false,
        (string Tool, object Input)? call = null,
        bool assert = false,
        Func<StepExecutorContext, IReadOnlyList<ToolLoopTool>>? executorTools = null,
        Action<string>? onRun = null
    )
    {
        var requests = new List<IReadOnlyList<ModelTool>>();
        var ran = new List<(string, JsonObject)>();
        var model = new ScriptedModel(request =>
        {
            requests.Add([.. request.Tools]);
            return requests.Count == 1 && call is { } first
                ? ModelResponses.Call(first.Tool, first.Input)
                : ModelResponses.Done("passed", "done");
        });
        var project = (tools ?? new Dictionary<string, (string, JsonObject)>()).ToDictionary(
            pair => pair.Key,
            pair => Tool(pair.Value.Description, pair.Value.Schema, ran, pair.Key, () => onRun?.Invoke(pair.Key)),
            StringComparer.Ordinal
        );
        var executor = executorTools is null
            ? null
            : ToolLoop.CreateToolLoopExecutor(
                new ToolLoopExecutorOptions
                {
                    Name = "own-loop",
                    Version = "1",
                    Model = model,
                    BuildPrompt = _ => Task.FromResult("Inspect a record"),
                    Tools = (context, _) => executorTools(context),
                }
            );
        string? summary = null;
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                if (assert)
                {
                    await ctx.Agent.AssertAsync("The record is shown", new AssertOptions { Explore = true });
                }
                else
                {
                    var result = await ctx.Agent.ActAsync(
                        "Inspect a record",
                        perCall
                            ? new ActOptions
                            {
                                Tools = project.ToDictionary(pair => pair.Key, pair => (AgentTool?)pair.Value),
                            }
                            : null
                    );
                    summary = result.Summary;
                }
            },
            new DocumentWorld().Map("/start", page => page.Button("Peek")),
            model,
            agentTools: perCall || executor is not null ? null : project,
            executor: executor,
            secrets: [Secret.Create("sample", secret)]
        );
        return new ToolLoopRun(attempt.Error, summary, requests, ran);
    }
}
