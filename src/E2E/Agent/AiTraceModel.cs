// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json;
using E2E.Internal;

namespace E2E;

/// <summary>
/// No upstream equivalent: upstream's recorder is an AI SDK telemetry integration, so every model call reaches it without a call site
/// knowing. The port has no AI SDK, so each place that asks a model for a turn goes through here, and the telemetry events the SDK would
/// have fired are fired from this one seam. The text is redacted on its way in, as the model's own request was.
/// </summary>
internal static class AiTraceModel
{
    /// <summary>Asks <paramref name="model"/> for one turn, and records it when <paramref name="recorder"/> is set.</summary>
    public static async Task<ModelResponse> CompleteAsync(
        AiTraceRecorder? recorder,
        IAgentModel model,
        ModelRequest request,
        CancellationToken cancellationToken,
        object? generation = null
    )
    {
        var turn = await BeginAsync(recorder, model, request, cancellationToken, generation).ConfigureAwait(false);
        turn.End();
        return turn.Response;
    }

    /// <summary>
    /// Asks <paramref name="model"/> for one turn and leaves the generation open, as the AI SDK does while a turn's tools run: the caller
    /// runs each tool through <see cref="AiTraceTurn.ExecuteToolAsync"/>, so a generation a tool starts is a child of this step, and then
    /// calls <see cref="AiTraceTurn.End"/>. Turns made with the same <paramref name="generation"/> are the steps of one generation, as the
    /// steps of one <c>generateText</c> call are.
    /// </summary>
    public static async Task<AiTraceTurn> BeginAsync(
        AiTraceRecorder? recorder,
        IAgentModel model,
        ModelRequest request,
        CancellationToken cancellationToken,
        object? generation = null
    )
    {
        if (recorder is null)
        {
            return new AiTraceTurn(
                await model.CompleteAsync(request, cancellationToken).ConfigureAwait(false),
                null,
                null,
                null
            );
        }

        var redactor = request.Redactor;
        var callId = Guid.NewGuid().ToString("n");
        var typeName = model.GetType().Name;
        var provider =
            typeName.Length > "Model".Length && typeName.EndsWith("Model", StringComparison.Ordinal)
                ? typeName[..^"Model".Length]
                : null;
        var instructions = redactor.Redact(request.System);
        var messages = request.Messages.Select(message => Message(message, redactor)).ToList();
        // The AI SDK reports the choice as it was asked for: { type: 'required' }, or { type: 'tool', toolName }.
        var toolChoice = request.ToolChoice switch
        {
            { Type: "tool" } choice => Obj("tool", ("toolName", choice.ToolName)),
            { } choice => Obj(choice.Type),
            _ => Obj("auto"),
        };
        recorder.OnStart(new AiTraceStartEvent(callId, "ai.generateText", GenerationKey: generation));
        recorder.OnStepStart(
            new AiTraceStepStartEvent(callId, 0, provider, model.Name, instructions, messages, toolChoice)
        );
        recorder.OnLanguageModelCallStart(
            new AiTraceModelCallStartEvent(
                callId,
                instructions,
                messages,
                request.Tools.Select(Tool).ToList(),
                toolChoice
            )
        );
        var started = Stopwatch.GetTimestamp();
        ModelResponse response;
        try
        {
            response = await model.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            recorder.OnError(
                new AiTraceErrorEvent(
                    callId,
                    ex is OperationCanceledException ? "the call was cancelled" : redactor.Redact(ex.Message),
                    ProviderStatus(ex),
                    ex.GetType().Name
                )
            );
            throw;
        }

        recorder.OnLanguageModelCallEnd(
            new AiTraceModelCallEndEvent(callId, Stopwatch.GetElapsedTime(started).TotalMilliseconds)
        );
        var content = new List<object?>();
        if (!string.IsNullOrEmpty(response.Content))
        {
            content.Add(Obj("text", ("text", redactor.Redact(response.Content))));
        }

        // The SDK holds a generated part's provider data as providerMetadata, and the same part in a message as providerOptions.
        var messageContent = new List<object?>(content);
        content.AddRange(response.ToolCalls.Select(call => ToolCall(call, redactor, "providerMetadata")));
        messageContent.AddRange(response.ToolCalls.Select(call => ToolCall(call, redactor, "providerOptions")));
        var stepEnd = new AiTraceStepEndEvent(
            callId,
            0,
            content,
            response.FinishReason ?? (response.ToolCalls.Count > 0 ? "tool-calls" : "stop"),
            response.Usage is null ? null : Usage(response.Usage),
            new AiTraceResponse(
                Id: response.ResponseId,
                ModelId: model.Name,
                Timestamp: DateTimeOffset.UtcNow,
                Messages: [Obj(null, ("role", "assistant"), ("content", messageContent))]
            ),
            response.ProviderMetadata is { } providerMetadata ? ProviderMetadata(providerMetadata, redactor) : null
        );
        return new AiTraceTurn(response, recorder, callId, stepEnd);
    }

    // The HTTP status of a provider rejection, as upstream's error.statusCode carries on the SDK's APICallError. The port's model
    // clients throw it on AgentException from ModelHttp, and a transport error can still carry it as an HttpRequestException.
    private static int? ProviderStatus(Exception ex) =>
        ex switch
        {
            AgentException { ProviderStatus: { } status } => status,
            RetryError { LastError: { } last } => ProviderStatus(last),
            HttpRequestException { StatusCode: { } status } => (int)status,
            _ => null,
        };

    // The SDK's usage: the totals, with the input split it reports (upstream's inputTokenDetails).
    private static Dictionary<string, object?> Usage(ModelCallUsage usage)
    {
        var value = Obj(null, ("inputTokens", usage.InputTokens), ("outputTokens", usage.OutputTokens));
        if (usage.CacheReadTokens is not null || usage.CacheWriteTokens is not null)
        {
            var details = Obj(
                null,
                ("cacheReadTokens", usage.CacheReadTokens),
                ("cacheWriteTokens", usage.CacheWriteTokens)
            );
            if (usage.CacheReadTokens is { } read && usage.CacheWriteTokens is { } write)
            {
                details["noCacheTokens"] = Math.Max(0, usage.InputTokens - read - write);
            }

            value["inputTokenDetails"] = details;
        }

        return value;
    }

    private static Dictionary<string, object?> Message(ModelMessage message, Redactor redactor)
    {
        switch (message.Role)
        {
            case "assistant":
                var parts = new List<object?>();
                if (!string.IsNullOrEmpty(message.Content))
                {
                    parts.Add(Obj("text", ("text", redactor.Redact(message.Content))));
                }

                parts.AddRange((message.ToolCalls ?? []).Select(call => ToolCall(call, redactor, "providerOptions")));
                return Obj(null, ("role", "assistant"), ("content", parts));
            case "tool":
                var result = Obj(
                    "tool-result",
                    ("toolCallId", message.ToolCallId),
                    ("toolName", message.Name),
                    ("output", Obj("text", ("value", message.Content is null ? "" : redactor.Redact(message.Content))))
                );
                return Obj(null, ("role", "tool"), ("content", new List<object?> { result }));
            default:
                var text = message.Content is null ? null : redactor.Redact(message.Content);
                if (message.Images is not { Count: > 0 } images)
                {
                    return Obj(null, ("role", message.Role), ("content", text));
                }

                var content = new List<object?>();
                if (text is not null)
                {
                    content.Add(Obj("text", ("text", text)));
                }

                content.AddRange(
                    images.Select(image => Obj("image", ("image", image.Data), ("mediaType", image.MediaType)))
                );
                return Obj(null, ("role", message.Role), ("content", content));
        }
    }

    // The call as the SDK holds it, with the provider's data on it (such as a Gemini thought signature) redacted like any provider text.
    private static Dictionary<string, object?> ToolCall(ModelToolCall call, Redactor redactor, string providerKey)
    {
        var part = Obj(
            "tool-call",
            ("toolCallId", call.Id),
            ("toolName", call.Name),
            ("input", Tree(call.Arguments, redactor))
        );
        if (call.ProviderMetadata is { } metadata)
        {
            part[providerKey] = ProviderMetadata(metadata, redactor);
        }

        return part;
    }

    // What a provider attached, keyed by provider, with every key and string redacted like any provider text.
    private static Dictionary<string, object?> ProviderMetadata(
        IReadOnlyDictionary<string, JsonElement> metadata,
        Redactor redactor
    ) =>
        metadata.ToDictionary(
            entry => redactor.Redact(entry.Key),
            entry => Tree(entry.Value, redactor),
            StringComparer.Ordinal
        );

    private static Dictionary<string, object?> Tool(ModelTool tool) =>
        Obj(
            null,
            ("name", tool.Name),
            ("description", tool.Description),
            ("inputSchema", tool.Parameters.ValueKind == JsonValueKind.Undefined ? null : tool.Parameters.Clone())
        );

    // The JSON a model produced or was sent, with every string redacted: a secret the model echoed stops here.
    private static object? Tree(JsonElement element, Redactor redactor) =>
        element.ValueKind switch
        {
            JsonValueKind.Object => element
                .EnumerateObject()
                .ToDictionary(
                    property => property.Name,
                    property => Tree(property.Value, redactor),
                    StringComparer.Ordinal
                ),
            JsonValueKind.Array => element.EnumerateArray().Select(item => Tree(item, redactor)).ToList(),
            JsonValueKind.String => redactor.Redact(element.GetString()!),
            _ => element.Clone(),
        };

    private static Dictionary<string, object?> Obj(string? type, params (string Key, object? Value)[] fields)
    {
        var value = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (type is not null)
        {
            value["type"] = type;
        }

        foreach (var (key, field) in fields)
        {
            value[key] = field;
        }

        return value;
    }
}

/// <summary>
/// No upstream equivalent (see <see cref="AiTraceModel"/>): the AI SDK's one <c>generateText</c> call spans all the turns of an agent
/// loop, so the loop holds its generation open and ends it when it exits, including on error.
/// </summary>
internal sealed class AiTraceGeneration(AiTraceRecorder? recorder) : IDisposable
{
    /// <summary>The key the loop's turns share.</summary>
    public object Key { get; } = new();

    /// <summary>Ends the generation; safe to call more than once.</summary>
    public void Dispose() => recorder?.EndGeneration(Key);
}

/// <summary>
/// No upstream equivalent (see <see cref="AiTraceModel"/>): one model turn whose generation is still open. The AI SDK ends the step and
/// the generation after the turn's tools ran, and runs each tool under <c>executeTool</c> with the generation's call id.
/// </summary>
internal sealed class AiTraceTurn(
    ModelResponse response,
    AiTraceRecorder? recorder,
    string? callId,
    AiTraceStepEndEvent? stepEnd
) : IDisposable
{
    private int _ended;

    public ModelResponse Response { get; } = response;

    /// <summary>
    /// Runs a tool of this turn as an <c>execute_tool</c> span, so a generation it starts is attributed to the step that called it.
    /// <paramref name="result"/> is the text the span keeps of what the tool returned.
    /// </summary>
    public Task<T> ExecuteToolAsync<T>(ModelToolCall call, Func<Task<T>> execute, Func<T, string?> result) =>
        recorder is null || callId is null
            ? execute()
            : recorder.ExecuteTool(callId, call.Id, call.Name, call.Arguments, execute, result);

    /// <summary>Ends the step and the generation, as <see cref="End"/> does.</summary>
    public void Dispose() => End();

    /// <summary>Ends the step and the generation. Safe to call more than once.</summary>
    public void End()
    {
        if (recorder is null || callId is null || stepEnd is null || Interlocked.Exchange(ref _ended, 1) != 0)
        {
            return;
        }

        recorder.OnStepEnd(stepEnd);
        recorder.OnEnd(new AiTraceEndEvent(callId));
    }
}
