// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.AgentAct;
using E2E.Tests.AiTrace;

namespace E2E.Tests.AgentAiTrace;

/// <summary>The tests of upstream's <c>agent-ai-trace.test.ts</c> outside any <c>describe</c>.</summary>
public sealed class AgentAiTraceTests : IDisposable
{
    private readonly FixtureProject _project = RunProject.CreateProject();

    public void Dispose() => _project.Cleanup();

    [Fact]
    public async Task Marks_a_setup_attempt_SESSION_CONTRACT_when_its_agent_succeeds_but_the_session_is_missing()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "signed in"));
        var outcome = await RunWithAiTraceAsync([new("sign in", async session =>
                {
                    await session.Screen.NavigateAsync("/");
                    await session.Agent.ActAsync("sign in");
                }) { Saves = ["user"] }, new("account", _ => Task.CompletedTask) { Session = "user" }], model);

        Assert.Equal("SESSION_CONTRACT", RunProject.ResultByTitle(outcome, "sign in").Attempts[0].Error?.Code);
        var spans = ReadSpans();
        var attempt = Assert.Single(spans, span => span["parentSpanId"] is null);
        Assert.Equal(2, (int)attempt["status"]!["code"]!);
        Assert.Equal("SESSION_CONTRACT", AiTraceTestSupport.AttributesOf(attempt)["error.type"]);
        var act = Assert.Single(spans, span =>
            (string?)span["parentSpanId"] == (string?)attempt["spanId"]
            && ((string)span["name"]!).StartsWith("agent.act", StringComparison.Ordinal)
        );
        Assert.Equal("{}", act["status"]!.ToJsonString());
    }

    [Fact]
    public async Task Partial_keeps_the_report_and_releases_the_integration_when_trace_serialization_fails()
    {
        // Partial: the port has no AI SDK, so no global integration list to compare after the run.
        var failures = 0;
        AiTraceRecorder.BeforeSerialize.Value = () =>
        {
            if (Interlocked.Increment(ref failures) == 1)
            {
                throw new InvalidOperationException("synthetic-private-span");
            }
        };
        try
        {
            var outcome = await RunWithAiTraceAsync([new("ok", _ => Task.CompletedTask)], null);

            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "ok").Status);
            var output = Path.Combine(_project.Dir, ".e2e");
            Assert.Null(Internal.AiTrace.WrittenPath(output));
            Assert.False(File.Exists(Internal.AiTrace.PathFor(output)));
            Assert.Equal(["REPORT_WRITE_FAILED"], outcome.Report.Run.Errors.Select(error => error.Code));
            var report = await File.ReadAllTextAsync(Path.Combine(output, "report.json"));
            Assert.Contains("REPORT_WRITE_FAILED", report, StringComparison.Ordinal);
            Assert.DoesNotContain("synthetic-private-span", report, StringComparison.Ordinal);
        }
        finally
        {
            AiTraceRecorder.BeforeSerialize.Value = null;
        }
    }

    private Task<RunOutcome> RunWithAiTraceAsync(IReadOnlyList<InMemoryTest> tests, ScriptedModel? model) =>
        RunProject.RunExistingAsync(
            _project,
            new RunProjectOptions
            {
                Tests = tests,
                EngineDefinition = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                Agents = model is null
                    ? null
                    : new Dictionary<string, AgentOptions> { ["default"] = new() { Model = model } },
                Env = new Dictionary<string, string?> { ["CI"] = "", ["E2E_AI_TRACE"] = "1" },
            }
        );

    private List<JsonObject> ReadSpans()
    {
        var path = Internal.AiTrace.WrittenPath(Path.Combine(_project.Dir, ".e2e"));
        Assert.NotNull(path);
        var document = JsonNode.Parse(File.ReadAllText(path))!;
        return
        [
            .. document["resourceSpans"]!
                .AsArray()
                .SelectMany(resource => resource!["scopeSpans"]!.AsArray())
                .SelectMany(scope => scope!["spans"]!.AsArray())
                .Select(span => span!.AsObject()),
        ];
    }
}
