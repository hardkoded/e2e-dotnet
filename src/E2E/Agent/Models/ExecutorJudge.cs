// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Internal;

/// <summary>
/// Upstream's <c>agent/model/executor-judge.ts</c>: the judgment tier on an executor's own model. <c>WaitFor</c> and <c>Extract</c>
/// call an <see cref="IAgentModel"/>; for an agent with a custom executor and no <c>Judge</c> or <c>Model</c>, this is that model over
/// <see cref="IStepExecutor.AnswerAsync"/>. An executor takes text and returns text, so the response grammar a provider would enforce
/// travels in the prompt, and the runner's own validation and repair round do the enforcing.
/// </summary>
internal sealed class ExecutorJudge : IAgentModel
{
    private readonly IStepExecutor _executor;
    private readonly ExecutorAttempt _attempt;

    // The executor names its model only once it answered; until then the report reads the executor's name.
    private volatile string? _answered;
    private volatile string? _provider;

    private ExecutorJudge(IStepExecutor executor, ExecutorAttempt attempt)
    {
        _executor = executor;
        _attempt = attempt;
    }

    /// <summary>The name the report shows: the model the executor named in its last answer, else the executor's own name.</summary>
    public string Name => _answered ?? _executor.Name;

    /// <summary>The provider the report shows: the one the executor named in its last answer, else the executor's own name.</summary>
    public string Provider => _provider ?? _executor.Name;

    /// <summary>The executor an agent's judgments run on: its own, when it answers questions and the agent holds no judge model. Upstream's <c>answeringExecutor</c>.</summary>
    public static IStepExecutor? AnsweringExecutor(ResolvedAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        return agent.Judge is null && agent.Executor is { Answers: true } executor ? executor : null;
    }

    /// <summary>The model for one attempt: its questions reach <see cref="IStepExecutor.AnswerAsync"/> with that attempt. Upstream's <c>createExecutorJudge</c>.</summary>
    public static ExecutorJudge Create(IStepExecutor executor, ExecutorAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(attempt);
        return new ExecutorJudge(executor, attempt);
    }

    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (prompt, images) = Render(request);
        var inputBound = InputUpperBound(request, prompt, images);
        ExecutorAnswer answer;
        try
        {
            // Raced here too: an executor that ignores the token must not hold the call past its deadline.
            answer = await _executor
                .AnswerAsync(
                    new ExecutorQuestion
                    {
                        System = request.System,
                        Prompt = prompt,
                        Images = images,
                        Attempt = _attempt,
                    },
                    cancellationToken
                )
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // An error the executor already classified keeps its code: a configuration error is not a provider outage.
            if (error is E2EException)
            {
                throw;
            }

            throw new AgentException(
                "MODEL_PROVIDER_FAILED",
                request.Redactor.Redact(
                    "executor " + JsonSerializer.Serialize(_executor.Name) + " failed to answer: " + error.Message
                ),
                error
            );
        }

        if (answer?.Text is not { } text)
        {
            throw new AgentException(
                "MODEL_PROVIDER_FAILED",
                "executor "
                    + JsonSerializer.Serialize(_executor.Name)
                    + " answered without text: AnswerAsync returns an ExecutorAnswer with Text"
            );
        }

        _answered = Named(answer.ModelId);
        _provider = Named(answer.Provider);
        var usage = UsageOf(answer, inputBound);
        return request.Schema is null && request.Tools.Count > 0
            ? ToolResponse(request, text, usage, answer.Reasoning)
            : new ModelResponse
            {
                Content = Unfence(text),
                Usage = usage,
                ReasoningText = answer.Reasoning,
            };
    }

    // The request as one question: a conversation is flattened into one prompt, the earlier answers and rejections in it, and the
    // grammar the provider would enforce (the schema, or the tools) travels as text.
    private static (string Prompt, IReadOnlyList<ExecutorImage> Images) Render(ModelRequest request)
    {
        var parts = new List<string>();
        var images = new List<ExecutorImage>();
        foreach (var message in request.Messages)
        {
            switch (message.Role)
            {
                case "assistant":
                    var said = string.Join(
                        "\n",
                        new[] { message.Content }
                            .Concat(
                                (message.ToolCalls ?? []).Select(call =>
                                    "{\"tool\":"
                                    + JsonSerializer.Serialize(call.Name)
                                    + ",\"arguments\":"
                                    + call.Arguments.GetRawText()
                                    + "}"
                                )
                            )
                            .Where(part => !string.IsNullOrWhiteSpace(part))
                    );
                    parts.Add("Your previous answer:\n" + said);
                    break;
                case "tool":
                    parts.Add("Result of " + (message.Name ?? "the tool") + ":\n" + message.Content);
                    break;
                default:
                    if (!string.IsNullOrEmpty(message.Content))
                    {
                        parts.Add(message.Content);
                    }

                    images.AddRange(
                        (message.Images ?? []).Select(image => new ExecutorImage(
                            image.Data,
                            image.MediaType,
                            image.Width,
                            image.Height
                        ))
                    );
                    break;
            }
        }

        if (request.Schema is { } schema)
        {
            parts.Add("Response schema (JSON Schema):\n" + schema.GetRawText());
        }
        else if (request.Tools.Count > 0)
        {
            parts.Add(ToolGrammar(request.Tools));
        }

        return (string.Join("\n\n", parts), images);
    }

    // The tools as the response grammar: the port's extract is a tool call, so the reply names one tool and its arguments, as one object
    // that the response schema describes.
    private static string ToolGrammar(IReadOnlyList<ModelTool> tools)
    {
        var options = new JsonArray();
        foreach (var tool in tools)
        {
            options.Add(
                new JsonObject
                {
                    ["description"] = tool.Description,
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["tool"] = new JsonObject { ["const"] = tool.Name },
                        ["arguments"] = JsonNode.Parse(tool.Parameters.GetRawText()),
                    },
                    ["required"] = new JsonArray("tool", "arguments"),
                }
            );
        }

        return "Response schema (JSON Schema):\n" + new JsonObject { ["oneOf"] = options }.ToJsonString();
    }

    // The reply of a tool-offering request: the call the executor named, or the text when it named none, which the runner repairs.
    private static ModelResponse ToolResponse(
        ModelRequest request,
        string text,
        ModelCallUsage usage,
        string? reasoning
    )
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(Unfence(text));
        }
        catch (JsonException)
        {
            return new ModelResponse
            {
                Content = text,
                Usage = usage,
                ReasoningText = reasoning,
            };
        }

        if (
            parsed is JsonObject call
            && call["tool"]?.GetValue<string>() is { } name
            && request.Tools.Any(tool => string.Equals(tool.Name, name, StringComparison.Ordinal))
        )
        {
            return new ModelResponse
            {
                ToolCalls =
                [
                    new ModelToolCall
                    {
                        Id = "call_" + name + "_" + Guid.NewGuid().ToString("N"),
                        Name = name,
                        Arguments = JsonSerializer.SerializeToElement(call["arguments"] ?? new JsonObject()),
                    },
                ],
                Usage = usage,
                ReasoningText = reasoning,
            };
        }

        return new ModelResponse
        {
            Content = text,
            Usage = usage,
            ReasoningText = reasoning,
        };
    }

    /// <summary>A reply with the code fence around it taken off, which a model may add. Model text is never evaluated as code.</summary>
    internal static string Unfence(string text)
    {
        var trimmed = text.Trim();
        if (
            trimmed.StartsWith("```", StringComparison.Ordinal)
            && trimmed.EndsWith("```", StringComparison.Ordinal)
            && trimmed.Length >= 6
        )
        {
            var body = trimmed[3..^3];
            if (body.StartsWith("json", StringComparison.Ordinal))
            {
                body = body[4..];
            }

            return body.Trim();
        }

        return trimmed;
    }

    // The pre-flight ceiling of one request: its input upper bound, or STEP_BUDGET_EXHAUSTED before anything is sent when that is over
    // the agent's maxInputTokens. Upstream's inputUpperBound.
    private static int InputUpperBound(ModelRequest request, string prompt, IReadOnlyList<ExecutorImage> images)
    {
        var bound =
            ModelAdapter.TokenUpperBound(request.System)
            + ModelAdapter.TokenUpperBound(prompt)
            + images.Sum(image => ModelAdapter.ImageTokenUpperBound(image.Width, image.Height));
        if (request.MaxInputTokens is { } max && bound > max)
        {
            throw new AgentException(
                "STEP_BUDGET_EXHAUSTED",
                "model input upper bound "
                    + bound.ToString(CultureInfo.InvariantCulture)
                    + " exceeds the agent's maxInputTokens "
                    + max.ToString(CultureInfo.InvariantCulture)
            );
        }

        return bound;
    }

    // What the executor reported of the call, where it is a usable count; the adapter's upper bound where it reported none.
    private static ModelCallUsage UsageOf(ExecutorAnswer answer, int inputBound)
    {
        var reported = Counted(answer.InputTokens) && Counted(answer.OutputTokens);
        return new ModelCallUsage
        {
            InputTokens = reported ? answer.InputTokens!.Value : inputBound,
            OutputTokens = reported ? answer.OutputTokens!.Value : ModelAdapter.TokenUpperBound(answer.Text),
            CacheReadTokens = Counted(answer.CacheReadTokens) ? answer.CacheReadTokens : null,
            CacheWriteTokens = Counted(answer.CacheWriteTokens) ? answer.CacheWriteTokens : null,
            EstimatedCostUsd = answer.EstimatedCostUsd is { } cost && double.IsFinite(cost) && cost >= 0 ? cost : null,
        };
    }

    private static bool Counted(int? value) => value is >= 0;

    private static string? Named(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
