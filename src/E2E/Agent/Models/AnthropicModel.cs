// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Anthropic Messages API client. The system prompt and the newest message carry cache breakpoints, as
/// upstream marks them, so each turn of a tool loop reads the previous turn's prefix from the cache.
/// </summary>
public sealed class AnthropicModel : IAgentModel, IDisposable
{
    private static readonly JsonObject Breakpoint = new() { ["type"] = "ephemeral" };

    private readonly AnthropicModelOptions _options;
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public AnthropicModel(AnthropicModelOptions options, HttpClient? httpClient = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Model);
        _options = options;
        _http = httpClient ?? new HttpClient { Timeout = ModelHttp.Timeout };
        _ownsClient = httpClient is null;
    }

    public string Name => _options.Model;

    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            ModelEndpoint.Build(_options.BaseUrl, "/messages", null)
        );
        var apiKey = _options.ResolveApiKey();
        if (apiKey is not null)
        {
            message.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        }

        message.Headers.TryAddWithoutValidation("anthropic-version", _options.Version);
        ModelEndpoint.AddHeaders(message, _options.Headers);
        var payload = BuildBody(request);
        message.Content = ModelHttp.Json(payload);
        var body = await ModelHttp
            .SendAsync(_http, message, request.Redactor, cancellationToken, maxRetries: request.MaxRetries)
            .ConfigureAwait(false);
        var response = ModelHttp.Parse(body, Parse);
        if (ModelHttp.DowngradesToolChoice(request, ModelHttp.Thinks(payload["thinking"])))
        {
            response = ModelHttp.WithToolChoiceDowngrade(response, request.ToolChoice!);
        }

        return request.Schema is null ? response : ModelHttp.StructuredAnswer(response);
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _http.Dispose();
        }
    }

    internal JsonObject BuildBody(ModelRequest request)
    {
        var messages = new JsonArray();
        foreach (var message in request.Messages)
        {
            if (message.ToolCalls is { Count: > 0 })
            {
                var content = Thinking(message);
                if (!string.IsNullOrEmpty(message.Content))
                {
                    content.Add(new JsonObject { ["type"] = "text", ["text"] = message.Content });
                }

                foreach (var call in message.ToolCalls)
                {
                    content.Add(
                        new JsonObject
                        {
                            ["type"] = "tool_use",
                            ["id"] = call.Id,
                            ["name"] = call.Name,
                            ["input"] = ModelHttp.ArgumentsObject(call.Arguments),
                        }
                    );
                }

                Append(messages, "assistant", content);
            }
            else if (string.Equals(message.Role, "tool", StringComparison.Ordinal))
            {
                Append(
                    messages,
                    "user",
                    new JsonArray
                    {
                        new JsonObject
                        {
                            ["type"] = "tool_result",
                            ["tool_use_id"] = message.ToolCallId,
                            ["content"] = message.Content ?? "",
                        },
                    }
                );
            }
            else
            {
                var role = string.Equals(message.Role, "assistant", StringComparison.Ordinal) ? "assistant" : "user";
                var content = role == "assistant" ? Thinking(message) : [];
                content.Add(
                    new JsonObject
                    {
                        ["type"] = "text",
                        ["text"] = string.IsNullOrEmpty(message.Content) ? "(empty)" : message.Content,
                    }
                );
                foreach (var image in ModelHttp.UserImages(message))
                {
                    content.Add(
                        new JsonObject
                        {
                            ["type"] = "image",
                            ["source"] = new JsonObject
                            {
                                ["type"] = "base64",
                                ["media_type"] = image.MediaType,
                                ["data"] = Convert.ToBase64String(image.Data),
                            },
                        }
                    );
                }

                Append(messages, role, content);
            }
        }

        if (
            _options.CacheBreakpoints
            && request.MarkLatest
            && messages.Count > 0
            && messages[^1]?["content"] is JsonArray { Count: > 0 } latest
        )
        {
            latest[^1]!["cache_control"] = Breakpoint.DeepClone();
        }

        var system = new JsonObject { ["type"] = "text", ["text"] = request.System };
        if (_options.CacheBreakpoints)
        {
            system["cache_control"] = Breakpoint.DeepClone();
        }

        var tools = new JsonArray();
        foreach (var tool in request.Tools)
        {
            tools.Add(
                new JsonObject
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    ["input_schema"] = ModelHttp.Node(tool.Parameters),
                }
            );
        }

        // A structured answer is the input of one tool the model is made to call.
        if (request.Schema is { } schema)
        {
            tools.Add(
                new JsonObject
                {
                    ["name"] = ModelHttp.JsonToolName,
                    ["description"] = ModelHttp.JsonToolDescription(request),
                    ["input_schema"] = ModelHttp.Node(schema),
                }
            );
        }

        var payload = new JsonObject
        {
            ["model"] = _options.Model,
            ["max_tokens"] = _options.MaxTokens,
            ["system"] = new JsonArray { system },
            ["messages"] = messages,
        };

        if (tools.Count > 0)
        {
            payload["tools"] = tools;
            payload["tool_choice"] = ToolChoice(request.ToolChoice);
        }

        ModelHttp.MergeProviderOptions(
            payload,
            request,
            _options.Provider,
            "model",
            "messages",
            "tools",
            "system",
            "tool_choice"
        );

        // Forcing a tool is refused while the model thinks, so the request asks for auto and the response says so (see CompleteAsync).
        if (ModelHttp.DowngradesToolChoice(request, ModelHttp.Thinks(payload["thinking"])))
        {
            payload["tool_choice"] = ToolChoice(ModelToolChoice.Auto);
        }

        // Forcing a tool is refused while the model thinks, so a request that thinks only offers the tool.
        if (request.Schema is not null && !payload.ContainsKey("thinking"))
        {
            payload["tool_choice"] = new JsonObject { ["type"] = "tool", ["name"] = ModelHttp.JsonToolName };
        }

        return payload;
    }

    // The AI SDK's mapping: required is Anthropic's any, a named tool is a tool choice with its name.
    private static JsonObject ToolChoice(ModelToolChoice? choice) =>
        choice switch
        {
            { Type: "required" } => new JsonObject { ["type"] = "any" },
            { Type: "tool" } => new JsonObject { ["type"] = "tool", ["name"] = choice.ToolName },
            _ => new JsonObject { ["type"] = "auto" },
        };

    // The thinking blocks of an earlier turn go back as they came, signature and all, ahead of its text and tool calls.
    private static JsonArray Thinking(ModelMessage message)
    {
        var blocks = new JsonArray();
        foreach (var item in message.ReasoningItems ?? [])
        {
            blocks.Add(JsonNode.Parse(item.GetRawText()));
        }

        return blocks;
    }

    /// <summary>Anthropic wants turns to alternate, so consecutive turns of one role share a message.</summary>
    private static void Append(JsonArray messages, string role, JsonArray content)
    {
        if (
            messages.Count > 0
            && messages[^1]?["role"]?.GetValue<string>() == role
            && messages[^1]?["content"] is JsonArray previous
        )
        {
            foreach (var part in content.ToArray())
            {
                content.Remove(part);
                previous.Add(part);
            }

            return;
        }

        messages.Add(new JsonObject { ["role"] = role, ["content"] = content });
    }

    internal static ModelResponse Parse(JsonElement root)
    {
        var text = new List<string>();
        var calls = new List<ModelToolCall>();
        var thinking = new List<JsonElement>();
        var reasoningText = new List<string>();
        foreach (var block in root.GetProperty("content").EnumerateArray())
        {
            switch (block.GetProperty("type").GetString())
            {
                // A thinking block can only be sent back with its signature, and a redacted one with its data. Its text is reported either way.
                case "thinking":
                    if (ModelHttp.OptionalString(block, "thinking") is { } thought)
                    {
                        reasoningText.Add(thought);
                    }

                    if (
                        block.TryGetProperty("signature", out var signature)
                        && signature.ValueKind == JsonValueKind.String
                    )
                    {
                        thinking.Add(block.Clone());
                    }

                    break;
                case "redacted_thinking"
                    when block.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.String:
                    thinking.Add(block.Clone());
                    break;
                case "text":
                    text.Add(block.GetProperty("text").GetString() ?? "");
                    break;
                case "tool_use":
                    calls.Add(
                        new ModelToolCall
                        {
                            Id = block.GetProperty("id").GetString() ?? ModelHttp.FallbackCallId(),
                            Name = block.GetProperty("name").GetString() ?? "",
                            Arguments =
                                block.TryGetProperty("input", out var input) && input.ValueKind == JsonValueKind.Object
                                    ? input.Clone()
                                    : ModelHttp.Arguments(null),
                        }
                    );
                    break;
            }
        }

        ModelCallUsage? usage = null;
        if (root.TryGetProperty("usage", out var usageElement) && usageElement.ValueKind == JsonValueKind.Object)
        {
            usage = new ModelCallUsage
            {
                InputTokens =
                    ModelHttp.Int(usageElement, "input_tokens")
                    + ModelHttp.Int(usageElement, "cache_read_input_tokens")
                    + ModelHttp.Int(usageElement, "cache_creation_input_tokens"),
                OutputTokens = ModelHttp.Int(usageElement, "output_tokens"),
                CacheReadTokens = ModelHttp.OptionalInt(usageElement, "cache_read_input_tokens"),
                CacheWriteTokens = ModelHttp.OptionalInt(usageElement, "cache_creation_input_tokens"),
            };
        }

        var stop = ModelHttp.OptionalString(root, "stop_reason");
        return new ModelResponse
        {
            Content = text.Count == 0 ? null : string.Concat(text),
            ToolCalls = calls,
            Usage = usage,
            ReasoningItems = thinking,
            ReasoningText = ModelHttp.ReasoningText(reasoningText),
            FinishReason = MapAnthropicStopReason(stop),
            RawFinishReason = stop,
            ResponseId = ModelHttp.OptionalString(root, "id"),
        };
    }

    // The AI SDK's mapAnthropicStopReason. ModelHttp.StructuredAnswer reads a tool_use of the forced json tool as a stop.
    private static string MapAnthropicStopReason(string? finishReason) =>
        finishReason switch
        {
            "pause_turn" or "end_turn" or "stop_sequence" => "stop",
            "refusal" => ModelResponse.ContentFilter,
            "schema_enforcement_failed" => ModelResponse.ErrorFinish,
            "tool_use" => "tool-calls",
            "max_tokens" or "model_context_window_exceeded" => "length",
            _ => "other",
        };
}

public sealed class AnthropicModelOptions
{
    public required string Model { get; init; }

    /// <summary>The API root; requests go to <c>{BaseUrl}/messages</c>.</summary>
    public string BaseUrl { get; init; } = "https://api.anthropic.com/v1";

    /// <summary>The key this client reads in <see cref="ModelRequest.ProviderOptions"/>. Its fields are added to the body as given.</summary>
    public string Provider { get; init; } = "anthropic";

    public string? ApiKey { get; init; }

    /// <summary>Environment variable read when <see cref="ApiKey"/> is empty. Defaults to <c>ANTHROPIC_API_KEY</c>.</summary>
    public string ApiKeyEnv { get; init; } = "ANTHROPIC_API_KEY";

    /// <summary>The <c>anthropic-version</c> header.</summary>
    public string Version { get; init; } = "2023-06-01";

    /// <summary>The output cap each call sends. The Messages API requires one.</summary>
    public int MaxTokens { get; init; } = 8192;

    /// <summary>Marks the system prompt and the newest message as cache breakpoints. On by default, as upstream.</summary>
    public bool CacheBreakpoints { get; init; } = true;

    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>
    /// .NET-only: whether a call with no key configured fails with <c>MODEL_UNAVAILABLE</c> naming the unset variable, before any request is
    /// sent (upstream's <c>withMissingCredentialNamed</c>, whose AI SDK providers require a key). Off by default, so a client of a local
    /// server that needs none sends no key. <see cref="ModelProviders"/> and a config provider turn it on for the hosted providers.
    /// </summary>
    public bool RequireApiKey { get; init; }

    public string? ResolveApiKey()
    {
        var key = string.IsNullOrWhiteSpace(ApiKey) ? ModelHttp.Environment(ApiKeyEnv) : ApiKey;
        return RequireApiKey && !ModelHttp.CarriesAuth(Headers)
            ? ModelHttp.RequireCredential(key, ApiKey, ApiKeyEnv, null)
            : key;
    }
}
