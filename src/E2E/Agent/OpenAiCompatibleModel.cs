// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Chat-completions client for OpenAI and any server that speaks the same tool-call JSON.
/// Set <see cref="OpenAiCompatibleModelOptions.BaseUrl"/> to a local server such as
/// <c>http://127.0.0.1:11434/v1</c>. The API key is optional for servers that do not check one.
/// <see cref="ModelProviders"/> has presets for OpenRouter, the Vercel AI Gateway, SpaceXAI, and Ollama.
/// </summary>
public sealed class OpenAiCompatibleModel : IAgentModel, IDisposable
{
    private readonly OpenAiCompatibleModelOptions _options;
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public OpenAiCompatibleModel(OpenAiCompatibleModelOptions options, HttpClient? httpClient = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Model);
        _options = options;
        if (httpClient is null)
        {
            _http = new HttpClient { Timeout = ModelHttp.Timeout };
            _ownsClient = true;
        }
        else
        {
            _http = httpClient;
            _ownsClient = false;
        }
    }

    public string Name => _options.Model;

    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            ModelEndpoint.Build(_options.BaseUrl, "/chat/completions", _options.QueryParameters)
        );
        ModelEndpoint.Authorize(message, _options.ResolveApiKey(), _options.ApiKeyHeader);
        ModelEndpoint.AddHeaders(message, _options.Headers);
        message.Content = ModelHttp.Json(BuildBody(request));
        var body = await ModelHttp
            .SendAsync(_http, message, request.Redactor, cancellationToken, maxRetries: request.MaxRetries)
            .ConfigureAwait(false);
        return ModelHttp.Parse(body, Parse);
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
        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = request.System },
        };
        foreach (var message in request.Messages)
        {
            if (message.ToolCalls is { Count: > 0 })
            {
                var calls = new JsonArray();
                foreach (var call in message.ToolCalls)
                {
                    calls.Add(
                        new JsonObject
                        {
                            ["id"] = call.Id,
                            ["type"] = "function",
                            ["function"] = new JsonObject
                            {
                                ["name"] = call.Name,
                                ["arguments"] = ModelHttp.ArgumentsText(call.Arguments),
                            },
                        }
                    );
                }

                var assistant = new JsonObject { ["role"] = "assistant", ["content"] = message.Content ?? "" };
                AddReasoning(assistant, message);
                assistant["tool_calls"] = calls;
                messages.Add(assistant);
            }
            else if (string.Equals(message.Role, "tool", StringComparison.Ordinal))
            {
                messages.Add(
                    new JsonObject
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = message.ToolCallId,
                        ["content"] = message.Content ?? "",
                    }
                );
            }
            else
            {
                var turn = new JsonObject { ["role"] = message.Role, ["content"] = message.Content ?? "" };
                var images = ModelHttp.UserImages(message);
                if (images.Count > 0)
                {
                    var parts = new JsonArray
                    {
                        new JsonObject { ["type"] = "text", ["text"] = message.Content ?? "" },
                    };
                    foreach (var image in images)
                    {
                        parts.Add(
                            new JsonObject
                            {
                                ["type"] = "image_url",
                                ["image_url"] = new JsonObject { ["url"] = ModelHttp.DataUrl(image) },
                            }
                        );
                    }

                    turn["content"] = parts;
                }

                AddReasoning(turn, message);
                messages.Add(turn);
            }
        }

        var tools = new JsonArray();
        foreach (var tool in request.Tools)
        {
            tools.Add(
                new JsonObject
                {
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = tool.Name,
                        ["description"] = tool.Description,
                        ["parameters"] = ModelHttp.Node(tool.Parameters),
                    },
                }
            );
        }

        var payload = new JsonObject { ["model"] = _options.Model, ["messages"] = messages };

        // A request that asks for structured output offers no tool, and a server rejects an empty tool list.
        if (tools.Count > 0)
        {
            payload["tools"] = tools;
            payload["tool_choice"] = request.ToolChoice switch
            {
                { Type: "required" } => "required",
                { Type: "tool" } => new JsonObject
                {
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = request.ToolChoice.ToolName },
                },
                _ => "auto",
            };
        }

        // Not strict: strict mode refuses keywords such as maxLength, and the agent validates the answer itself.
        if (request.Schema is { } schema && _options.JsonSchemaResponseFormat)
        {
            payload["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject
                {
                    ["name"] = request.SchemaName ?? "response",
                    ["schema"] = ModelHttp.Node(schema),
                    ["strict"] = false,
                },
            };
        }

        // OpenAI caches prompt prefixes on its own and takes a routing key, one per system prompt. Nothing is stored.
        // Upstream sends this to Responses models and to openai/* models on the gateway, not to chat completions.
        if (_options.PromptCacheHints ?? IsGatewayOpenAi())
        {
            payload["prompt_cache_key"] = ModelHttp.PromptCacheKey(request.System);
            payload["store"] = false;
        }

        // Provider options ride the request body as given, so a field such as reasoning_effort reaches the server.
        ModelHttp.MergeProviderOptions(
            payload,
            request,
            _options.Provider,
            "model",
            "messages",
            "tools",
            "tool_choice"
        );

        // The AI SDK spells the effort reasoningEffort and sends it as reasoning_effort.
        if (payload.Remove("reasoningEffort", out var effort))
        {
            payload["reasoning_effort"] = effort;
        }

        return payload;
    }

    // A model that thinks aloud gets its earlier reasoning back as reasoning_content, as the AI SDK sends it.
    private static void AddReasoning(JsonObject assistant, ModelMessage message)
    {
        var reasoning = string.Concat((message.ReasoningItems ?? []).Select(item => item.GetString()));
        if (string.Equals(message.Role, "assistant", StringComparison.Ordinal) && reasoning.Length > 0)
        {
            assistant["reasoning_content"] = reasoning;
        }
    }

    private bool IsGatewayOpenAi()
    {
        return string.Equals(_options.Provider, "gateway", StringComparison.Ordinal)
            && _options.Model.StartsWith("openai/", StringComparison.Ordinal);
    }

    private ModelResponse Parse(JsonElement root)
    {
        var choice = root.GetProperty("choices")[0];
        var message = choice.GetProperty("message");
        string? content = null;
        if (
            message.TryGetProperty("content", out var contentElement)
            && contentElement.ValueKind == JsonValueKind.String
        )
        {
            content = contentElement.GetString();
        }

        // A refusal comes in its own field, with no content. It is surfaced as text; anything but a non-empty string is ignored.
        var refusal = ModelHttp.OptionalString(message, "refusal");
        var hasRefusal = !string.IsNullOrEmpty(refusal);
        if (hasRefusal)
        {
            content += refusal;
        }

        var calls = new List<ModelToolCall>();
        if (message.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.ValueKind == JsonValueKind.Array)
        {
            foreach (var call in toolCalls.EnumerateArray())
            {
                var function = call.GetProperty("function");
                var arguments = function.GetProperty("arguments");
                calls.Add(
                    new ModelToolCall
                    {
                        Id =
                            call.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                                ? id.GetString() ?? "call"
                                : ModelHttp.FallbackCallId(),
                        Name = function.GetProperty("name").GetString() ?? "",
                        Arguments =
                            arguments.ValueKind == JsonValueKind.Object
                                ? arguments.Clone()
                                : ModelHttp.Arguments(arguments.GetString()),
                    }
                );
            }
        }

        // Servers spell the reasoning text reasoning_content, or reasoning.
        var reasoning = new List<JsonElement>();
        foreach (var name in new[] { "reasoning_content", "reasoning" })
        {
            if (
                message.TryGetProperty(name, out var text)
                && text.ValueKind == JsonValueKind.String
                && text.GetString()!.Length > 0
            )
            {
                reasoning.Add(text.Clone());
                break;
            }
        }

        ModelCallUsage? usage = null;
        if (root.TryGetProperty("usage", out var usageElement) && usageElement.ValueKind == JsonValueKind.Object)
        {
            var details = ModelHttp.Details(usageElement, "prompt_tokens_details");
            usage = new ModelCallUsage
            {
                InputTokens = ModelHttp.Int(usageElement, "prompt_tokens"),
                OutputTokens = ModelHttp.Int(usageElement, "completion_tokens"),
                CacheReadTokens = details is null ? null : ModelHttp.OptionalInt(details.Value, "cached_tokens"),
                CacheWriteTokens = details is null ? null : ModelHttp.OptionalInt(details.Value, "cache_write_tokens"),
                EstimatedCostUsd = ModelHttp.OptionalCost(usageElement, "cost"),
            };
        }

        var finish = ModelHttp.OptionalString(choice, "finish_reason");
        return new ModelResponse
        {
            Content = content,
            ToolCalls = calls,
            Usage = usage,
            ReasoningItems = reasoning,
            ReasoningText = ModelHttp.ReasoningText(reasoning.Select(item => item.GetString() ?? "")),
            FinishReason = MapOpenAiCompatibleFinishReason(finish, hasRefusal),
            RawFinishReason = finish,
            ResponseId = ModelHttp.OptionalString(root, "id"),
            ProviderMetadata = CostMetadata(usage?.EstimatedCostUsd),
        };
    }

    // The billed cost as the AI SDK's provider holds it: the gateway's { cost } string, OpenRouter's { usage: { cost } }.
    private IReadOnlyDictionary<string, JsonElement>? CostMetadata(double? cost)
    {
        if (cost is not { } billed)
        {
            return null;
        }

        return _options.Provider switch
        {
            "gateway" => new Dictionary<string, JsonElement>
            {
                ["gateway"] = JsonSerializer.SerializeToElement(
                    new { cost = billed.ToString("R", CultureInfo.InvariantCulture) }
                ),
            },
            "openrouter" => new Dictionary<string, JsonElement>
            {
                ["openrouter"] = JsonSerializer.SerializeToElement(new { usage = new { cost = billed } }),
            },
            _ => null,
        };
    }

    // The AI SDK's mapOpenAICompatibleFinishReason.
    private static string MapOpenAiCompatibleFinishReason(string? finishReason, bool hasRefusal) =>
        finishReason switch
        {
            // OpenAI reports a completed response for a refusal, so the refusal is why it ended.
            "stop" => hasRefusal ? ModelResponse.ContentFilter : "stop",
            "length" => "length",
            "content_filter" => ModelResponse.ContentFilter,
            "function_call" or "tool_calls" => "tool-calls",
            _ => "other",
        };
}

public sealed class OpenAiCompatibleModelOptions
{
    public required string Model { get; init; }

    public string BaseUrl { get; init; } = "https://api.openai.com/v1";

    /// <summary>
    /// The key this client reads in <see cref="ModelRequest.ProviderOptions"/>. Its fields are added
    /// to the chat-completions body as given. Defaults to <c>openai</c>.
    /// </summary>
    public string Provider { get; init; } = "openai";

    public string? ApiKey { get; init; }

    /// <summary>Environment variable read when <see cref="ApiKey"/> is empty. Defaults to <c>OPENAI_API_KEY</c>.</summary>
    public string ApiKeyEnv { get; init; } = "OPENAI_API_KEY";

    /// <summary>A second environment variable read when the first is unset, such as the Vercel OIDC token.</summary>
    public string? ApiKeyFallbackEnv { get; init; }

    /// <summary>
    /// The header that carries the key. Null (the default) sends <c>Authorization: Bearer</c>; Azure OpenAI
    /// takes <c>api-key</c>.
    /// </summary>
    public string? ApiKeyHeader { get; init; }

    /// <summary>Headers added to every request. The identity headers (<c>User-Agent</c>, <c>HTTP-Referer</c>, <c>X-Title</c>) replace the same names set here.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>Query parameters added to every request URL, such as Azure's <c>api-version</c>.</summary>
    public IReadOnlyDictionary<string, string>? QueryParameters { get; init; }

    /// <summary>
    /// Whether requests carry a prompt-cache key and <c>store: false</c>. Null (the default) sends them only to
    /// <c>openai/*</c> models on the gateway, as upstream does; chat completions elsewhere get neither. Provider options win over both.
    /// </summary>
    public bool? PromptCacheHints { get; init; }

    /// <summary>
    /// Whether a request that asks for structured output sends <c>response_format</c> <c>json_schema</c>. On by default. .NET-only: a
    /// server that rejects the field (some local servers and proxies answer 400) takes <c>false</c>, and the judge's prompt, which asks for
    /// one JSON object, is the only thing that asks for the grammar; the agent validates the answer either way.
    /// </summary>
    public bool JsonSchemaResponseFormat { get; init; } = true;

    /// <summary>
    /// .NET-only: whether a call with no key configured fails with <c>MODEL_UNAVAILABLE</c> naming the unset variable, before any request is
    /// sent (upstream's <c>withMissingCredentialNamed</c>, whose AI SDK providers require a key). Off by default, so a client of a local
    /// server that needs none sends no key. <see cref="ModelProviders"/> and a config provider turn it on for the hosted providers.
    /// </summary>
    public bool RequireApiKey { get; init; }

    public string? ResolveApiKey()
    {
        var key = !string.IsNullOrWhiteSpace(ApiKey)
            ? ApiKey
            : ModelHttp.Environment(ApiKeyEnv) ?? ModelHttp.Environment(ApiKeyFallbackEnv);
        return RequireApiKey && !ModelHttp.CarriesAuth(Headers)
            ? ModelHttp.RequireCredential(key, ApiKey, ApiKeyEnv, ApiKeyFallbackEnv)
            : key;
    }
}

/// <summary>URL and header plumbing the HTTP model clients share.</summary>
internal static class ModelEndpoint
{
    public static Uri Build(string baseUrl, string path, IReadOnlyDictionary<string, string>? query)
    {
        var url = baseUrl.TrimEnd('/') + path;
        if (query is { Count: > 0 })
        {
            url +=
                (url.Contains('?', StringComparison.Ordinal) ? "&" : "?")
                + string.Join(
                    '&',
                    query.Select(pair => Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value))
                );
        }

        return new Uri(url);
    }

    public static void Authorize(HttpRequestMessage message, string? apiKey, string? header)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return;
        }

        if (header is null || string.Equals(header, "Authorization", StringComparison.OrdinalIgnoreCase))
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
        else
        {
            message.Headers.TryAddWithoutValidation(header, apiKey);
        }
    }

    public static void AddHeaders(HttpRequestMessage message, IReadOnlyDictionary<string, string>? headers)
    {
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            message.Headers.Remove(name);
            message.Headers.TryAddWithoutValidation(name, value);
        }
    }
}
