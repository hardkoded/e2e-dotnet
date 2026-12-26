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

    // .NET-only: the port holds a write back for its flush interval, so it can fail after the session's report was written.
    [Fact]
    public async Task Reports_a_held_back_trace_write_that_fails_when_the_run_ends()
    {
        var project = RunProject.CreateProject();
        _dirs.Add(project.Dir);
        var output = Path.Combine(project.Dir, ".e2e");
        var trace = Internal.AiTrace.PathFor(output);
        async Task Act(E2ESession session)
        {
            await session.Screen.NavigateAsync("/");
            await session.Agent.ActAsync("sign in");
        }

        var outcome = await RunProject.RunExistingAsync(
            project,
            new RunProjectOptions
            {
                Tests = [new("writes", Act), new("blocks", async session =>
                    {
                        File.Delete(trace);
                        Directory.CreateDirectory(trace);
                        await Act(session);
                    })],
                EngineDefinition = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new() { Model = new ScriptedModel(_ => ModelResponses.Done("passed", "done")) },
                },
                Env = new Dictionary<string, string?> { ["CI"] = "", ["E2E_AI_TRACE"] = "1" },
            }
        );

        Assert.Equal(["REPORT_WRITE_FAILED"], outcome.Report.Run.Errors.Select(error => error.Code));
        var report = await File.ReadAllTextAsync(Path.Combine(output, "report.json"));
        Assert.Contains("REPORT_WRITE_FAILED", report, StringComparison.Ordinal);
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
                    Definition = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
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
