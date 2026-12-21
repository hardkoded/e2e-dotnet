// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Tests.AgentAct;
using static E2E.Tests.AiTrace.AiTraceTestSupport;

namespace E2E.Tests.AiTrace;

/// <summary>
/// .NET-only: the port has no runner around an attempt, so the session owns the attempt's trace scope and sets its verdict when it settles,
/// as upstream's <c>withAiTraceScope</c> takes the attempt's settled result.
/// </summary>
public sealed class AiTraceSessionTests : IDisposable
{
    private readonly List<string> _dirs = [];

    public void Dispose()
    {
        foreach (var dir in _dirs)
        {
            Directory.Delete(dir, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Marks_the_attempt_span_with_the_settled_attempt_verdict_when_the_test_fails()
    {
        var output = Path.Combine(Path.GetTempPath(), "e2e-ai-trace-" + Guid.NewGuid().ToString("n"));
        _dirs.Add(output);
        await using (
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    EngineHandle = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                    Model = new ScriptedModel(request =>
                        request.Messages.Any(message => message.Role == "tool")
                            ? ModelResponses.Done("passed", "tapped once; the counter shows 1")
                            : ModelResponses.Tap("button", "Increment")
                    ),
                    BaseUrl = "https://counter.test",
                    TestTitle = "fails after a model call",
                    ResultsDirectory = Path.Combine(output, "results"),
                    ProjectRoot = output,
                    TargetName = "web",
                    AiTrace = true,
                    CacheEnabled = false,
                }
            )
        )
        {
            await session.Screen.NavigateAsync("/");
            await session.Agent.ActAsync("increment the counter once and verify it shows 1");
            session.Complete(new TestException("ASSERTION_FAILED", "bad key line one\nline two"));
        }

        var file = Path.Combine(output, "ai-trace-" + Environment.ProcessId + ".json");
        var document = JsonNode.Parse(File.ReadAllText(file))!;
        var spans = document["resourceSpans"]!
            .AsArray()
            .SelectMany(resource => resource!["scopeSpans"]!.AsArray())
            .SelectMany(scope => scope!["spans"]!.AsArray())
            .Select(span => span!.AsObject())
            .ToList();

        var attempt = Assert.Single(spans, span => span["parentSpanId"] is null);
        Assert.Equal("fails after a model call", Name(attempt));
        var status = Status(attempt);
        Assert.Equal(2, (int)status["code"]!);
        Assert.Equal("bad key line one", (string?)status["message"]);
        Assert.Equal("ASSERTION_FAILED", AttributesOf(attempt)["error.type"]);
    }
}
