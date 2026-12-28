// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;
using E2E.Reports;
using E2E.Tests.AgentAct;

namespace E2E.Tests.ExecutorJudge;

/// <summary>
/// Upstream's "the judge an executor answers for" describe (core executor-judge.test.ts, e2e-inc/e2e#2441). The port's model is
/// an <see cref="IAgentModel"/> that gets a <see cref="ModelRequest"/>, so the call is one, and the cancellation token stands for the signal
/// and the deadline that upstream's call carries apart; the runner maps them to <c>CANCELLED</c> and <c>STEP_TIMEOUT</c> in <c>CallModelAsync</c>.
/// </summary>
public sealed class TheJudgeAnExecutorAnswersForTests
{
    private static readonly ExecutorAttempt Attempt = new() { TestId = "t", AttemptId = "a" };

    private static E2E.Internal.ExecutorJudge Judge(
        Func<ExecutorQuestion, CancellationToken, Task<ExecutorAnswer>> answer
    )
    {
        var executor = new TestExecutor("brain", (_, _) =>
            Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, ""))
        )
        {
            Version = "2",
            Answer = answer,
        };
        var resolved = ResolvedAgent.From("default", new AgentOptions { Executor = executor });
        return E2E.Internal.ExecutorJudge.Create(E2E.Internal.ExecutorJudge.AnsweringExecutor(resolved)!, Attempt);
    }

    private static ModelRequest Call(
        JsonElement? schema = null,
        IReadOnlyList<ModelImage>? images = null,
        int? maxInputTokens = null,
        IReadOnlyList<ModelTool>? tools = null
    ) =>
        new()
        {
            System = "policy",
            Messages =
            [
                new ModelMessage
                {
                    Role = "user",
                    Content = "question",
                    Images = images,
                },
            ],
            Tools = tools ?? [],
            Schema = schema,
            MaxInputTokens = maxInputTokens,
        };

    [Fact]
    public void Is_the_executor_only_when_the_agent_holds_no_judge_model()
    {
        var executor = new TestExecutor("brain", (_, _) =>
            Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, ""))
        )
        {
            Answer = (_, _) => Task.FromResult(new ExecutorAnswer { Text = "{}" }),
        };
        var mute = new TestExecutor("mute", (_, _) => Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "")));

        Assert.Same(
            executor,
            E2E.Internal.ExecutorJudge.AnsweringExecutor(
                ResolvedAgent.From("default", new AgentOptions { Executor = executor })
            )
        );
        Assert.Null(
            E2E.Internal.ExecutorJudge.AnsweringExecutor(
                ResolvedAgent.From(
                    "default",
                    new AgentOptions { Executor = executor, Judge = new ScriptedModel(_ => new ModelResponse()) }
                )
            )
        );
        Assert.Null(
            E2E.Internal.ExecutorJudge.AnsweringExecutor(
                ResolvedAgent.From("default", new AgentOptions { Executor = mute })
            )
        );
    }

    [Fact]
    public async Task Partial_Sends_the_schema_in_the_prompt_and_every_image_and_returns_the_answer()
    {
        // Partial: the text is the content, so no validated value.
        var asked = new List<ExecutorQuestion>();
        var judge = Judge(
            (question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(
                    new ExecutorAnswer
                    {
                        Text = "```json\n{\"met\":true}\n```",
                        Provider = "house",
                        ModelId = "house-1",
                        InputTokens = 7,
                        OutputTokens = 3,
                    }
                );
            }
        );
        var image = new ModelImage(new byte[4], "image/png", 10, 10);

        var response = await judge.CompleteAsync(
            Call(JsonSerializer.SerializeToElement(new { type = "object" }), [image, image]),
            CancellationToken.None
        );

        // The code fence is taken off, as a provider's text is.
        Assert.Equal("{\"met\":true}", response.Content);
        Assert.Equal(7, response.Usage!.InputTokens);
        Assert.Equal(3, response.Usage.OutputTokens);
        Assert.Equal(TokenAccounting.Provider, response.Usage.Accounting);
        var question = Assert.Single(asked);
        Assert.Contains(
            "Response schema (JSON Schema):\n{\"type\":\"object\"}",
            question.Prompt,
            StringComparison.Ordinal
        );
        Assert.Equal(2, question.Images.Count);
        Assert.Same(Attempt, question.Attempt);
        Assert.Equal("house-1", judge.Name);
        Assert.Equal("house", judge.Provider);
        Assert.Equal("local", judge.Endpoint);
        Assert.Equal("executor/2", judge.AdapterVersion);
    }

    // .NET-only (issue #3096): the grammar the executor reads is written with the same depth the mask walk reads,
    // where System.Text.Json would otherwise stop at 64 levels.
    [Fact]
    public async Task Sends_a_tool_schema_nested_deeper_than_64_levels_in_the_prompt()
    {
        const int levels = 250;
        JsonNode schema = new JsonObject { ["type"] = "string", ["description"] = "deep leaf" };
        for (var level = 0; level < levels; level++)
        {
            schema = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["inner"] = schema },
            };
        }

        var tool = new ModelTool
        {
            Name = "inspect",
            Description = "look",
            Parameters = JsonSerializer.SerializeToElement(schema, new JsonSerializerOptions { MaxDepth = 600 }),
        };
        var asked = new List<ExecutorQuestion>();
        var judge = Judge(
            (question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(new ExecutorAnswer { Text = "{}" });
            }
        );

        await judge.CompleteAsync(Call(tools: [tool]), CancellationToken.None);

        var prompt = Assert.Single(asked).Prompt;
        Assert.Equal(levels, prompt.Split("\"inner\":{").Length - 1);
        Assert.Contains("\"description\":\"deep leaf\"", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_code_of_an_error_the_executor_classified()
    {
        var judge = Judge((_, _) => throw new ConfigurationException("UNSUPPORTED_CAPABILITY", "no images"));

        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            judge.CompleteAsync(Call(), CancellationToken.None)
        );

        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
    }

    [Fact]
    public async Task Partial_Reports_any_other_failure_as_the_provider_failing_and_returns_an_invalid_answer_with_its_billed_usage()
    {
        // Partial: the runner, not the judge, validates the answer (the port's reply is the model's text), so there is no ok, issue, or
        // rawText here: the text is the content.
        var judge = Judge((_, _) => Task.FromException<ExecutorAnswer>(new InvalidOperationException("overloaded")));

        var error = await Assert.ThrowsAsync<AgentException>(() => judge.CompleteAsync(Call(), CancellationToken.None));

        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        Assert.Contains("overloaded", error.Message, StringComparison.Ordinal);

        var response = await Judge(
                (_, _) =>
                    Task.FromResult(
                        new ExecutorAnswer
                        {
                            Text = "It is met.",
                            Provider = "house",
                            ModelId = "house-1",
                            InputTokens = 42,
                            OutputTokens = 9,
                            CacheReadTokens = 12,
                            EstimatedCostUsd = 0.003,
                            Reasoning = "thought about it",
                        }
                    )
            )
            .CompleteAsync(Call(), CancellationToken.None);

        Assert.Equal("It is met.", response.Content);
        Assert.Equal("thought about it", response.ReasoningText);
        Assert.Equal(42, response.Usage!.InputTokens);
        Assert.Equal(9, response.Usage.OutputTokens);
        Assert.Equal(12, response.Usage.CacheReadTokens);
        Assert.Equal(TokenAccounting.Provider, response.Usage.Accounting);
        Assert.Equal(0.003, response.Usage.EstimatedCostUsd);
    }

    [Fact]
    public async Task Partial_Times_out_an_executor_that_ignores_the_signal_and_cancels_with_the_attempt()
    {
        // Partial: the port's judge ends with the token it is given, which is the call's own deadline and the attempt's cancel together; the
        // runner's CallModelAsync tells them apart as STEP_TIMEOUT and CANCELLED.
        var never = Judge((_, _) => new TaskCompletionSource<ExecutorAnswer>().Task);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => never.CompleteAsync(Call(), deadline.Token));

        using var cancelled = new CancellationTokenSource();
        var pending = never.CompleteAsync(Call(), cancelled.Token);
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task Refuses_a_question_over_the_input_budget_before_asking()
    {
        var asked = false;
        var judge = Judge(
            (_, _) =>
            {
                asked = true;
                return Task.FromResult(new ExecutorAnswer { Text = "{}" });
            }
        );

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            judge.CompleteAsync(Call(maxInputTokens: 5), CancellationToken.None)
        );

        Assert.Equal("STEP_BUDGET_EXHAUSTED", error.Code);
        Assert.False(asked);
    }

    [Fact]
    public async Task Counts_by_its_own_upper_bound_when_the_executor_reports_no_usable_usage_and_names_itself_when_it_names_no_model()
    {
        var judge = Judge(
            (_, _) =>
                Task.FromResult(
                    new ExecutorAnswer
                    {
                        Text = "{}",
                        InputTokens = -5,
                        EstimatedCostUsd = -1,
                        ModelId = "",
                    }
                )
        );

        var response = await judge.CompleteAsync(Call(), CancellationToken.None);

        Assert.Equal(14, response.Usage!.InputTokens);
        Assert.Equal(2, response.Usage.OutputTokens);
        Assert.Equal(TokenAccounting.AdapterUpperBound, response.Usage.Accounting);
        Assert.Null(response.Usage.EstimatedCostUsd);
        Assert.Equal("brain", judge.Name);
        Assert.Equal("brain", judge.Provider);
    }
}
