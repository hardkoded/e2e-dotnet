// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.Traces;

namespace E2E.Tests.ModelUsage;

/// <summary>
/// Upstream's <c>tests/integration/model-usage.test.ts</c>, <c>describe('reported model usage')</c>. All tests are partial: the
/// port has no <c>runExisting</c> harness or report schema validator, the cost comes from <c>ModelCallUsage.EstimatedCostUsd</c>
/// (upstream reads the AI Gateway metadata), and a <c>ModelCallUsage</c> token count is an <c>int</c>, so the first test sums at the
/// run level over steps whose tokens are set directly, and the second sends only <c>-1</c>, not <c>0.5</c> or <c>NaN</c>.
/// </summary>
public sealed class ReportedModelUsageTests
{
    private static async Task<E2ESession> JudgeAsync(ModelCallUsage usage, params string[] statements)
    {
        var model = new ScriptedModel(_ => new ModelResponse
        {
            ToolCalls = ModelResponses.Done("passed", "ready").ToolCalls,
            Usage = usage,
        });
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                Model = model,
                BaseUrl = "https://billing.test",
                TestTitle = "usage > case",
                AssertionTimeout = TimeSpan.FromSeconds(2),
                TestTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(5),
            }
        );
        try
        {
            await session.Context.Screen.NavigateAsync("/");
            foreach (var statement in statements)
            {
                await session.Context.Agent.AssertAsync(statement);
            }

            session.Complete(null);
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    [Fact]
    public async Task Partial_Keeps_run_totals_representable_when_separate_steps_overflow_their_sum()
    {
        await using var session = await JudgeAsync(
            new ModelCallUsage
            {
                InputTokens = 1,
                OutputTokens = 0,
                EstimatedCostUsd = double.MaxValue,
            },
            "ready",
            "still ready"
        );

        var steps = session.StepRecords.Where(step => step.Api == "agent.assert").ToList();
        Assert.Equal([double.MaxValue, double.MaxValue], steps.Select(step => step.Model?.EstimatedCostUsd).ToArray());
        foreach (var step in steps)
        {
            step.Model = step.Model! with { InputTokens = E2E.ModelUsage.MaxSafeInteger };
        }

        var usage = BuildReport.ComputeUsage(
            [ReportBuilders.Result(attempts: [ReportBuilders.Attempt(steps: steps)])],
            1
        );

        Assert.Equal(E2E.ModelUsage.MaxSafeInteger, usage.ModelTokens);
        Assert.Null(usage.EstimatedCostUsd);
    }

    [Fact]
    public async Task Partial_Sanitizes_malformed_judgment_counters_before_recording_events()
    {
        await using var session = await JudgeAsync(
            new ModelCallUsage
            {
                InputTokens = -1,
                OutputTokens = 3,
                EstimatedCostUsd = 0.25,
            },
            "ready"
        );

        var step = session.StepRecords.Single(item => item.Api == "agent.assert");
        var modelEvent = step.Events.First(item => item.Kind == StepEventKind.Model);
        Assert.Equal(3, modelEvent.Count);
        Assert.Null(modelEvent.InputTokens);
        Assert.Equal(3, modelEvent.OutputTokens);
        var model = step.Model!;
        Assert.Equal(1, model.Calls);
        Assert.Equal(0, model.InputTokens);
        Assert.Equal(3, model.OutputTokens);
        Assert.Equal(3, model.PeakTokensPerCall);
        Assert.Equal(TokenAccounting.AdapterUpperBound, model.TokenAccounting);
        Assert.Equal(0.25, model.EstimatedCostUsd);
        Assert.Equal("provider-default", model.Endpoint);
        Assert.Equal(ModelHttp.SdkAdapterVersion(), model.AdapterVersion);
        Assert.Equal("policy-0.3", model.PolicyVersion);

        var wire = ReportWire.Step(step)["model"]!;
        Assert.Equal("adapter-upper-bound", (string?)wire["tokenAccounting"]);
        Assert.Equal(3, (long?)wire["peakTokensPerCall"]);
        Assert.Equal("provider-default", (string?)wire["endpoint"]);
        Assert.Equal(ModelHttp.SdkAdapterVersion(), (string?)wire["adapterVersion"]);
        Assert.Equal("policy-0.3", (string?)wire["policyVersion"]);
        Assert.Equal(
            3,
            (long?)
                ReportWire.Step(step)["events"]!.AsArray().Single(item => (string?)item!["kind"] == "model")![
                    "outputTokens"
                ]
        );
    }

    [Fact]
    public async Task Counts_a_call_that_throws_with_the_judgment_provenance()
    {
        var model = new ScriptedModel(_ => throw new AgentException("MODEL_PROVIDER_FAILED", "provider down"));
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                Model = model,
                BaseUrl = "https://billing.test",
                TestTitle = "usage > throwing call",
                AssertionTimeout = TimeSpan.FromSeconds(2),
                TestTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(5),
            }
        );
        await session.Screen.NavigateAsync("/");
        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.AssertAsync("ready"));
        session.Complete(error);

        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        var step = session.StepRecords.Single(item => item.Api == "agent.assert");
        var failed = Assert.Single(step.Events, item => item.Kind == StepEventKind.Model);
        Assert.Equal(StepEventStatus.Failed, failed.Status);
        Assert.Equal("MODEL_PROVIDER_FAILED", failed.Code);
        var recorded = step.Model!;
        Assert.Equal(1, recorded.Calls);
        Assert.Equal(0, recorded.InputTokens);
        Assert.Equal(0, recorded.OutputTokens);
        Assert.Equal(TokenAccounting.AdapterUpperBound, recorded.TokenAccounting);
        Assert.Equal("provider-default", recorded.Endpoint);
        Assert.Equal(ModelHttp.SdkAdapterVersion(), recorded.AdapterVersion);
        Assert.Equal("policy-0.3", recorded.PolicyVersion);

        var wire = ReportWire.Step(step)["model"]!;
        Assert.Equal(1, (int?)wire["calls"]);
        Assert.Equal("adapter-upper-bound", (string?)wire["tokenAccounting"]);
        Assert.Equal("policy-0.3", (string?)wire["policyVersion"]);
    }

    [Fact]
    public async Task A_built_in_sdk_model_reports_the_sdk_adapter_version_and_the_judgment_policy()
    {
        var answer = ModelResponses.Judgment("holds", "ready").Content!;
        var body = new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = answer } }),
        }.ToJsonString();
        using var http = new HttpClient(new RecordingHandler(body));
        using var model = new OpenAiCompatibleModel(
            new OpenAiCompatibleModelOptions
            {
                Model = "gpt-test",
                BaseUrl = "https://models.test/v1",
                ApiKey = "k",
            },
            http
        );
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                Model = model,
                BaseUrl = "https://billing.test",
                TestTitle = "usage > built-in model",
                AssertionTimeout = TimeSpan.FromSeconds(2),
                TestTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(5),
            }
        );
        await session.Screen.NavigateAsync("/");
        await session.Agent.AssertAsync("ready");
        session.Complete(null);

        var step = session.StepRecords.Single(item => item.Api == "agent.assert");
        Assert.Equal("gpt-test", step.Model?.Model);
        Assert.Equal(ModelHttp.SdkAdapterVersion(), step.Model?.AdapterVersion);
        Assert.Equal("policy-0.3", step.Model?.PolicyVersion);
        Assert.Equal("provider-default", step.Model?.Endpoint);
    }

    [Fact]
    public async Task Partial_Retains_billed_tokens_cost_and_provider_accounting_across_rejected_then_repaired_and_terminal_MODEL_OUTPUT_INVALID_judgments()
    {
        static ModelResponse Reply(string content, int input, int output, int cacheRead, int cacheWrite, double cost) =>
            new()
            {
                Content = content,
                Usage = new ModelCallUsage
                {
                    InputTokens = input,
                    OutputTokens = output,
                    CacheReadTokens = cacheRead,
                    CacheWriteTokens = cacheWrite,
                    EstimatedCostUsd = cost,
                },
            };

        var responses = new Queue<ModelResponse>([
            Reply("{\"protocolVersion\":\"agent-judgment-1\",\"result\":true}", 300, 60, 100, 20, 0.01),
            Reply(ModelResponses.Judgment("holds", "ready").Content!, 200, 40, 50, 0, 0.005),
            Reply("not valid json", 120, 30, 0, 0, 0.003),
            Reply("{\"protocolVersion\":\"agent-judgment-1\",\"result\":false}", 180, 25, 0, 0, 0.004),
        ]);
        var model = new ScriptedModel(_ => responses.Dequeue());

        Task<E2ESession> StartAsync(string title) =>
            E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                    Model = model,
                    BaseUrl = "https://billing.test",
                    TestTitle = title,
                    CacheEnabled = false,
                }
            );

        await using var repaired = await StartAsync("repaired assert");
        await repaired.Screen.NavigateAsync("/");
        await repaired.Agent.AssertAsync("repaired");
        repaired.Complete(null);

        var repairedStep = repaired.StepRecords.Single(step => step.Api == "agent.assert");
        Assert.Equal(2, repairedStep.Model!.Calls);
        Assert.Equal(500, repairedStep.Model.InputTokens);
        Assert.Equal(100, repairedStep.Model.OutputTokens);
        Assert.Equal(360, repairedStep.Model.PeakTokensPerCall);
        Assert.Equal(150, repairedStep.Model.CacheReadTokens);
        Assert.Equal(20, repairedStep.Model.CacheWriteTokens);
        Assert.Equal(TokenAccounting.Provider, repairedStep.Model.TokenAccounting);
        Assert.Equal(0.015, repairedStep.Model.EstimatedCostUsd);
        Assert.Equal(
            [(StepEventStatus.Passed, 360L, 300L, 60L), (StepEventStatus.Passed, 240L, 200L, 40L)],
            repairedStep
                .Events.Where(item => item.Kind == StepEventKind.Model)
                .Select(item => (item.Status, item.Count!.Value, item.InputTokens!.Value, item.OutputTokens!.Value))
        );
        Assert.Single(repairedStep.Events, item => item.Kind == StepEventKind.Schema);

        await using var terminal = await StartAsync("terminal assert");
        await terminal.Screen.NavigateAsync("/");
        var error = await Assert.ThrowsAsync<AgentException>(() => terminal.Agent.AssertAsync("terminal"));
        terminal.Complete(error);

        Assert.Equal("MODEL_OUTPUT_INVALID", error.Code);
        var terminalStep = terminal.StepRecords.Single(step => step.Api == "agent.assert");
        Assert.Equal(2, terminalStep.Model!.Calls);
        Assert.Equal(300, terminalStep.Model.InputTokens);
        Assert.Equal(55, terminalStep.Model.OutputTokens);
        Assert.Equal(205, terminalStep.Model.PeakTokensPerCall);
        Assert.Equal(TokenAccounting.Provider, terminalStep.Model.TokenAccounting);
        Assert.Equal(0.007, terminalStep.Model.EstimatedCostUsd);
        Assert.Equal(2, terminalStep.Events.Count(item => item.Kind == StepEventKind.Schema));
    }
}
