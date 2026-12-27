// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.NoOutputError;

/// <summary>
/// <c>describe('empty and invalid model output')</c> of upstream <c>tests/unit/no-output-error.test.ts</c>. Upstream calls the AI SDK
/// adapter's <c>generate</c> and reads its result; the port's model is an <see cref="IAgentModel"/> whose reply the runner validates, so
/// each test runs an <c>agent.assert</c> and reads the step and the error. The port has no structured/plain split.
/// </summary>
public sealed class NoOutputErrorTests
{
    private static async Task<E2ESession> StartAsync(IAgentModel model) =>
        await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(
                    new DocumentWorld().Map("/", page => page.Paragraph("page content"))
                ),
                Model = model,
                BaseUrl = "https://todos.test",
                TestTitle = "no output",
                CacheEnabled = false,
            }
        );

    private static ModelCallUsage Usage(double cost) =>
        new()
        {
            InputTokens = 100,
            OutputTokens = 20,
            EstimatedCostUsd = cost,
        };

    // Runs one judgment that the model never answers usably, and returns its step.
    private static async Task<(AgentException Error, StepRecord Step, ScriptedModel Model)> JudgeAsync(
        ModelResponse response
    )
    {
        var model = new ScriptedModel(_ => response);
        await using var session = await StartAsync(model);
        await session.Screen.NavigateAsync("/");

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            session.Agent.AssertAsync("the page shows the target token")
        );
        session.Complete(error);
        return (error, session.StepRecords.Single(step => step.Api == "agent.assert"), model);
    }

    // Both calls, the first and its repair, are billed to the step.
    private static void AssertBilled(StepRecord step, double cost)
    {
        Assert.Equal(2, step.Model!.Calls);
        Assert.Equal(200, step.Model.InputTokens);
        Assert.Equal(40, step.Model.OutputTokens);
        Assert.Equal(TokenAccounting.Provider, step.Model.TokenAccounting);
        Assert.Equal(cost * 2, step.Model.EstimatedCostUsd);
    }

    [Fact]
    public async Task Structured_call_empty_output_on_a_length_finish_returns_an_invalid_result_with_provider_usage()
    {
        var (error, step, model) = await JudgeAsync(
            new ModelResponse
            {
                Content = "",
                FinishReason = "length",
                RawFinishReason = "max_tokens",
                Usage = Usage(0.015),
            }
        );

        // No text, so the repair round shows no previous response.
        Assert.DoesNotContain("previous response:", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);

        Assert.Equal("MODEL_OUTPUT_INVALID", error.Code);
        Assert.Contains(
            "model returned no structured output (finish reason: max_tokens)",
            error.Message,
            StringComparison.Ordinal
        );
        AssertBilled(step, 0.015);
    }

    [Fact]
    public async Task Structured_call_an_error_finish_stays_MODEL_PROVIDER_FAILED()
    {
        var (error, _, _) = await JudgeAsync(
            new ModelResponse { FinishReason = ModelResponse.ErrorFinish, RawFinishReason = "error" }
        );

        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        Assert.Equal("infrastructure", ErrorSerializer.Classify(error).Category);
        Assert.Contains("error finish (raw finish reason: error)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Structured_call_an_empty_content_filter_finish_is_MODEL_REFUSED()
    {
        var (error, _, _) = await JudgeAsync(
            new ModelResponse { FinishReason = ModelResponse.ContentFilter, RawFinishReason = "content-filter" }
        );

        Assert.Equal("MODEL_REFUSED", error.Code);
        Assert.Equal("test", ErrorSerializer.Classify(error).Category);
    }

    [Fact]
    public async Task Structured_call_tool_calls_with_text_keeps_the_raw_text_and_usage_on_the_invalid_result()
    {
        var (error, step, model) = await JudgeAsync(
            new ModelResponse
            {
                Content = "{\"a\":1}",
                FinishReason = "tool-calls",
                Usage = Usage(0.001),
            }
        );

        Assert.Contains("finish reason: tool-calls", error.Message, StringComparison.Ordinal);

        // The raw text travels to the repair round.
        Assert.Contains(
            "previous response: {\"a\":1}",
            model.Requests[1].Messages[0].Content,
            StringComparison.Ordinal
        );
        AssertBilled(step, 0.001);
    }

    [Fact]
    public async Task Partial_Structured_call_invalid_JSON_or_failed_protocol_validation_returns_provider_usage_cost_and_reasoning()
    {
        var (error, step, _) = await JudgeAsync(
            new ModelResponse
            {
                Content = "{\"wrong\":true}",
                ReasoningText = "checking screen",
                Usage = new ModelCallUsage
                {
                    InputTokens = 240,
                    OutputTokens = 35,
                    CacheReadTokens = 40,
                    CacheWriteTokens = 10,
                    EstimatedCostUsd = 0.004,
                },
            }
        );

        Assert.Equal("MODEL_OUTPUT_INVALID", error.Code);
        Assert.Equal(480, step.Model!.InputTokens);
        Assert.Equal(70, step.Model.OutputTokens);
        Assert.Equal(80, step.Model.CacheReadTokens);
        Assert.Equal(20, step.Model.CacheWriteTokens);
        Assert.Equal(TokenAccounting.Provider, step.Model.TokenAccounting);
        Assert.Equal(0.008, step.Model.EstimatedCostUsd);
        Assert.All(step.Events.Where(item => item.Kind == StepEventKind.Model), item =>
            Assert.Equal("checking screen", item.Reasoning)
        );
    }

    [Fact]
    public async Task Partial_Plain_call_an_error_finish_is_MODEL_PROVIDER_FAILED()
    {
        var (error, _, _) = await JudgeAsync(
            new ModelResponse
            {
                Content = "{\"a\":1}",
                FinishReason = ModelResponse.ErrorFinish,
                RawFinishReason = "error",
            }
        );

        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        Assert.Equal("infrastructure", ErrorSerializer.Classify(error).Category);
        Assert.Contains("error finish (raw finish reason: error)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Plain_call_a_finished_reply_that_is_not_JSON_returns_an_invalid_result_with_its_text_and_usage()
    {
        var (error, step, model) = await JudgeAsync(new ModelResponse { Content = "OK", Usage = Usage(0.002) });

        Assert.Equal("MODEL_OUTPUT_INVALID", error.Code);
        Assert.Contains("previous response: OK", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        AssertBilled(step, 0.002);
    }
}
