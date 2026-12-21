// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.AiTrace;

namespace E2E.Tests.AgentAiTrace;

// Upstream's second describe, "--ai-trace on child-process workers", has no port: the port has no workers and no runner. Each
// test process writes its own file instead (ai-trace-<process id>.json), so there is nothing to collect across workers. Tracked in #4225.
// The model is the port's ScriptedModel, so the model id is "scripted" and the provider is "Scripted", where upstream's
// fake model is "scripted-loop" from "fake-loop". The port has no run outcome, so the path is the one the trace file has next to the results directory.
/// <summary>Upstream's <c>--ai-trace on the in-process transport</c> describe.</summary>
public sealed class AiTraceOnTheInProcessTransportTests : IAsyncLifetime
{
    private readonly string _output = Path.Combine(Path.GetTempPath(), "e2e-ai-trace-" + Guid.NewGuid().ToString("n"));
    private string? _path;
    private Exception? _error;

    public async Task InitializeAsync()
    {
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                Model = new ScriptedModel(request =>
                    request.Messages.Any(message => message.Role == "tool")
                        ? ModelResponses.Done("passed", "tapped once; the counter shows 1")
                        : ModelResponses.Tap("button", "Increment")
                ),
                BaseUrl = "https://counter.test",
                TestTitle = "default agent increments the counter",
                ResultsDirectory = Path.Combine(_output, "results"),
                ProjectRoot = _output,
                TargetName = "web",
                AiTrace = true,
                CacheEnabled = false,
            }
        );
        try
        {
            await session.Screen.NavigateAsync("/");
            await session.Agent.ActAsync("increment the counter once and verify it shows 1");
            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("1");
            session.Complete();
        }
        catch (Exception ex)
        {
            _error = ex;
        }

        _path = Path.Combine(_output, "ai-trace-" + Environment.ProcessId + ".json");
    }

    public Task DisposeAsync()
    {
        if (Directory.Exists(_output))
        {
            Directory.Delete(_output, recursive: true);
        }

        return Task.CompletedTask;
    }

    [Fact]
    public void Passes_and_writes_the_trace_next_to_the_results_directory()
    {
        Assert.Null(_error);
        Assert.True(File.Exists(_path));
    }

    [Fact]
    public void Records_one_trace_for_the_attempt_the_act_step_and_under_it_the_generation_with_a_chat_span_per_model_turn_and_the_tools_it_ran()
    {
        var document = Read();
        var spans = document["resourceSpans"]!
            .AsArray()
            .SelectMany(resource => resource!["scopeSpans"]!.AsArray())
            .SelectMany(scope => scope!["spans"]!.AsArray())
            .Select(span => span!.AsObject())
            .ToList();
        Assert.Single(spans.Select(span => (string?)span["traceId"]).Distinct());
        var roots = spans.Where(span => span["parentSpanId"] is null).ToList();
        Assert.Equal(["default agent increments the counter"], roots.Select(root => (string?)root["name"]));
        var attempt = roots[0];
        List<JsonObject> ChildrenOf(JsonObject parent) =>
            [.. spans.Where(span => (string?)span["parentSpanId"] == (string?)parent["spanId"])];
        List<JsonObject> Within(JsonObject parent, string prefix)
        {
            var found = new List<JsonObject>();
            foreach (var child in ChildrenOf(parent))
            {
                if (((string?)child["name"])!.StartsWith(prefix, StringComparison.Ordinal))
                {
                    found.Add(child);
                }

                found.AddRange(Within(child, prefix));
            }

            return found;
        }

        var step = Assert.Single(ChildrenOf(attempt));
        Assert.Equal("agent.act \"increment the counter once and verify it shows 1\"", (string?)step["name"]);
        var attributes = AiTraceTestSupport.AttributesOf(step);
        Assert.Equal("default", attributes["gen_ai.agent.name"]);
        Assert.Equal("default agent increments the counter", attributes["e2e.test.title"]);
        Assert.Equal("web", attributes["e2e.target"]);
        Assert.Equal(0L, attributes["e2e.test.attempt"]);
        Assert.Equal("agent.act", attributes["e2e.step.api"]);
        Assert.Equal(
            ["invoke_agent"],
            ChildrenOf(step).Select(child => AiTraceTestSupport.AttributesOf(child)["gen_ai.operation.name"])
        );
        Assert.Equal(["step 1", "step 2"], Within(step, "step ").Select(span => (string?)span["name"]));
        var turns = Within(step, "chat ");
        Assert.Equal(["chat scripted", "chat scripted"], turns.Select(span => (string?)span["name"]));
        Assert.All(turns, turn =>
        {
            var turnAttributes = AiTraceTestSupport.AttributesOf(turn);
            Assert.Equal("chat", turnAttributes["gen_ai.operation.name"]);
            Assert.Equal("Scripted", turnAttributes["gen_ai.provider.name"]);
            Assert.Equal("scripted", turnAttributes["gen_ai.request.model"]);
        });
        var output = AiTraceTestSupport.JsonAttribute(turns[0], "gen_ai.output.messages")!;
        Assert.Equal("assistant", (string?)output[0]!["role"]);
        Assert.Equal("tool_call", (string?)output[0]!["parts"]![0]!["type"]);
        var input = AiTraceTestSupport.JsonAttribute(turns[1], "gen_ai.input.messages")!.AsArray();
        Assert.Contains(input, message =>
            (string?)message!["role"] == "tool" && (string?)message["parts"]![0]!["type"] == "tool_call_response"
        );
        Assert.Contains(
            "execute_tool ",
            string.Join(",", Within(step, "execute_tool ").Select(span => (string?)span["name"]))
        );
    }

    private JsonNode Read() => JsonNode.Parse(File.ReadAllText(_path!))!;
}
