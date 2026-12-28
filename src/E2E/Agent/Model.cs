// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>One turn of the agent model. Tool calls are executed by the agent, never by the model itself.</summary>
public interface IAgentModel
{
    /// <summary>Provider and model id, printed in the run summary. Changing it does not miss the replay cache.</summary>
    string Name { get; }

    Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken);
}

public sealed class ModelRequest
{
    public required string System { get; init; }

    public required IReadOnlyList<ModelMessage> Messages { get; init; }

    public required IReadOnlyList<ModelTool> Tools { get; init; }

    /// <summary>
    /// The agent's provider options, keyed by provider, for the model to pass on. Null when none are set.
    /// <see cref="OpenAiCompatibleModel"/> adds the entry under its provider name to the request body.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }

    /// <summary>
    /// Upstream's <c>ProviderHints.markLatest</c>, which only the act tool loop calls: the next turn repeats everything up
    /// to the newest message, so <see cref="AnthropicModel"/> marks that message for caching. Judgments and extractions leave it off.
    /// </summary>
    public bool MarkLatest { get; init; }

    /// <summary>
    /// Upstream's <c>ModelCall.schema</c>: a closed response grammar the provider is asked to fill as structured output. When it is
    /// set, <see cref="Tools"/> is empty and the model answers with one JSON object that matches it, as <see cref="ModelResponse.Content"/>;
    /// the agent validates that text itself. Null for a turn that offers tools. A custom <see cref="IAgentModel"/> must handle it.
    /// </summary>
    public JsonElement? Schema { get; init; }

    /// <summary>Upstream's <c>ModelCall.schemaName</c>: the name sent with <see cref="Schema"/>, for the providers that name a structured output.</summary>
    public string? SchemaName { get; init; }

    /// <summary>Upstream's <c>ModelCall.maxRetries</c>: provider transport retries for this call. Null keeps <see cref="ModelHttp.TransportRetries"/>.</summary>
    public int? MaxRetries { get; init; }

    /// <summary>
    /// Upstream's <c>ModelCall.toolChoice</c> (the AI SDK's <c>toolChoice</c>): how the model must use the tools it is offered. Null leaves
    /// the choice to the provider, which is <see cref="ModelToolChoice.Auto"/>. The act tool loop asks for <see cref="ModelToolChoice.Required"/>
    /// and names <c>complete_step</c> on its forced-conclusion turns. A custom <see cref="IAgentModel"/> that cannot force a tool may ignore it.
    /// </summary>
    public ModelToolChoice? ToolChoice { get; init; }

    /// <summary>
    /// Upstream's <c>ModelCall.maxInputTokens</c>: the agent's ceiling for one request, for a model that renders the request itself
    /// (<c>ExecutorJudge</c>) and so only knows its final size. Null checks nothing.
    /// </summary>
    internal int? MaxInputTokens { get; init; }

    /// <summary>Redacts the secrets of the step from a provider failure that quotes the response body.</summary>
    internal Redactor Redactor { get; init; } = Redactor.None;
}

public sealed class ModelMessage
{
    public required string Role { get; init; }

    public string? Content { get; init; }

    /// <summary>
    /// Upstream's <c>error-text</c> tool output: the call failed before its text was read (the SDK refused it, or the tool threw), so the
    /// failure streak counts it whatever the text says. Read by the loop's guards only; no provider receives it.
    /// </summary>
    internal bool ErrorText { get; init; }

    public IReadOnlyList<ModelToolCall>? ToolCalls { get; init; }

    public string? ToolCallId { get; init; }

    public string? Name { get; init; }

    /// <summary>The reasoning the model returned with this turn, sent back as it came: encrypted items for <see cref="OpenAiResponsesModel"/>, signed thinking blocks for <see cref="AnthropicModel"/>, thought parts for <see cref="GoogleModel"/>, the <c>reasoningContent</c> blocks for <see cref="BedrockModel"/>, the reasoning text as a JSON string for <see cref="OpenAiCompatibleModel"/>.</summary>
    public IReadOnlyList<JsonElement>? ReasoningItems { get; init; }

    /// <summary>The images that go with a <c>user</c> turn, after its text. A provider sends them as the turn's image parts; on any other role they are not sent.</summary>
    public IReadOnlyList<ModelImage>? Images { get; init; }
}

/// <summary>An image a model reads: the encoded bytes of a screenshot, already sized for the model.</summary>
/// <param name="Data">The encoded image.</param>
/// <param name="MediaType">The media type of <paramref name="Data"/>, such as <c>image/png</c>.</param>
/// <param name="Width">Width in image pixels.</param>
/// <param name="Height">Height in image pixels.</param>
public sealed record ModelImage(byte[] Data, string MediaType, int Width, int Height);

/// <summary>
/// The AI SDK's <c>ToolChoice</c>: <c>auto</c> lets the model answer in prose or call any offered tool, <c>required</c> makes it call some
/// tool, and a named tool makes it call that one. Each provider sends its own form of it (Anthropic's <c>any</c>, Bedrock's <c>any</c>,
/// OpenAI's <c>required</c>, Gemini's <c>ANY</c>).
/// </summary>
public sealed record ModelToolChoice
{
    private ModelToolChoice(string type, string? toolName = null)
    {
        Type = type;
        ToolName = toolName;
    }

    /// <summary>The model decides whether to call a tool (<c>auto</c>).</summary>
    public static ModelToolChoice Auto { get; } = new("auto");

    /// <summary>The model must call some tool (<c>required</c>).</summary>
    public static ModelToolChoice Required { get; } = new("required");

    /// <summary>The model must call the tool named <paramref name="toolName"/> (the SDK's <c>{ type: 'tool', toolName }</c>).</summary>
    public static ModelToolChoice Tool(string toolName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);
        return new("tool", toolName);
    }

    /// <summary><c>auto</c>, <c>required</c>, or <c>tool</c>.</summary>
    public string Type { get; }

    /// <summary>The tool a <c>tool</c> choice names. Null for the other two.</summary>
    public string? ToolName { get; }

    /// <summary>Whether the choice makes the model call a tool (anything but <c>auto</c>).</summary>
    public bool Forced => Type != "auto";
}

/// <summary>
/// One of upstream's call warnings (<c>CallWarning</c>): the provider changed the request instead of failing it. A provider that sends
/// <c>auto</c> in place of the forced tool choice it was asked for says so with <c>Type</c> <c>unsupported</c> and <c>Feature</c> <c>toolChoice</c>.
/// </summary>
/// <param name="Type">The kind of warning, such as <c>unsupported</c>.</param>
/// <param name="Feature">The request feature it is about, such as <c>toolChoice</c>.</param>
/// <param name="Details">What the provider did about it. Provider text: redact it before it reaches a message.</param>
public sealed record ModelWarning(string Type, string? Feature = null, string? Details = null);

public sealed class ModelTool
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    public required JsonElement Parameters { get; init; }
}

public sealed class ModelToolCall
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required JsonElement Arguments { get; init; }

    /// <summary>
    /// What the provider attached to the call, keyed by provider (such as <c>google</c>: <c>{ "thoughtSignature": "..." }</c>), which the
    /// call carries back on the next turn (upstream's <c>providerMetadata</c> of a tool call part). null when it attached none.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement>? ProviderMetadata { get; init; }
}

public sealed class ModelCallUsage
{
    public int InputTokens { get; init; }

    public int OutputTokens { get; init; }

    /// <summary>Input tokens the provider served from its prompt cache, when it reports the split. A part of <see cref="InputTokens"/>.</summary>
    public int? CacheReadTokens { get; init; }

    /// <summary>Input tokens the provider wrote to its prompt cache, when it reports the split. A part of <see cref="InputTokens"/>.</summary>
    public int? CacheWriteTokens { get; init; }

    /// <summary>The billed cost of the call in US dollars, when the provider reports one.</summary>
    public double? EstimatedCostUsd { get; init; }

    // Upstream's ModelUsage.accounting (agent/model/adapter.ts). Internal, as upstream's adapter is: null reads as provider counts.
    internal E2E.Reports.TokenAccounting? Accounting { get; init; }
}

public sealed class ModelResponse
{
    public string? Content { get; init; }

    public IReadOnlyList<ModelToolCall> ToolCalls { get; init; } = [];

    public ModelCallUsage? Usage { get; init; }

    /// <summary>The reasoning of the turn that the model can take back, to replay on the next turn. Empty when the model gave none.</summary>
    public IReadOnlyList<JsonElement> ReasoningItems { get; init; } = [];

    /// <summary>
    /// The reasoning text of the turn (upstream's <c>StepResult.reasoningText</c>), null when the model gave none. Provider text: the
    /// step's <c>model</c> event carries it only after the redactor and a 600-character bound.
    /// </summary>
    public string? ReasoningText { get; init; }

    /// <summary>
    /// What the provider attached to the whole turn, keyed by provider (such as <c>gateway</c>: <c>{ "cost": "0.0001" }</c>), as upstream's
    /// <c>StepResult.providerMetadata</c>. The step's trace carries it as <c>providerMetadata</c> of the step end, redacted. null when the
    /// provider attached none.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement>? ProviderMetadata { get; init; }

    /// <summary>Upstream's call <c>warnings</c> (<c>StepResult.warnings</c>): what the provider changed in the request without failing it. Empty when it changed nothing.</summary>
    public IReadOnlyList<ModelWarning> Warnings { get; init; } = [];

    /// <summary>
    /// Why the turn ended, as the AI SDK's finish reason: <c>stop</c>, <c>length</c> (cut off by a token limit), <c>tool-calls</c>,
    /// <see cref="ContentFilter"/> (the provider refused the request), <see cref="ErrorFinish"/>, or <c>other</c>. The built-in providers
    /// always set it. A custom <see cref="IAgentModel"/> may leave it null, which the agent reads as <c>stop</c>. A structured answer
    /// (<see cref="ModelRequest.Schema"/>) is not read after <c>tool-calls</c>, or after any reason but <c>stop</c> with no content.
    /// </summary>
    public string? FinishReason { get; init; }

    /// <summary>The provider's own word for the stop, such as <c>refusal</c>, when it sent one. Provider text: redact it before it reaches a message.</summary>
    public string? RawFinishReason { get; init; }

    /// <summary>
    /// The provider's id of this response (upstream's <c>StepResult.response.id</c>), which the AI trace writes as
    /// <c>gen_ai.response.id</c>. Null when the provider sent none. Set by the built-in providers only.
    /// </summary>
    internal string? ResponseId { get; init; }

    /// <summary>The finish reason of a turn the provider refused (upstream's <c>content-filter</c>).</summary>
    public const string ContentFilter = "content-filter";

    /// <summary>The finish reason of a turn the provider ended on an error (upstream's <c>error</c>), whatever text came with it. A built-in provider reports it for a stop word the AI SDK reads as an error, such as Gemini's <c>MALFORMED_FUNCTION_CALL</c>.</summary>
    public const string ErrorFinish = "error";
}

/// <summary>Builds the tool calls a <see cref="ScriptedModel"/> (or a test) returns.</summary>
public static class ModelResponses
{
    private static int s_callIds;

    public static ModelResponse Done(string status, string summary, string? errorCode = null)
    {
        return Call(
            VerdictTool.Name,
            errorCode is null
                ? new { status, summary }
                : (object)
                    new
                    {
                        status,
                        summary,
                        errorCode,
                    }
        );
    }

    /// <summary>
    /// A judge's answer: one <c>agent-judgment-2</c> object as the content of the turn. <paramref name="verdict"/> is
    /// <c>holds</c>, <c>fails</c>, or <c>inconclusive</c>.
    /// </summary>
    public static ModelResponse Judgment(string verdict, string explanation)
    {
        return new ModelResponse
        {
            Content = JsonSerializer.Serialize(
                new
                {
                    protocolVersion = "agent-judgment-2",
                    explanation,
                    verdict,
                },
                JsonDefaults.Options
            ),
        };
    }

    /// <summary>An extractor's answer: one <c>agent-extract-2</c> object with the data found as the content of the turn.</summary>
    public static ModelResponse Extraction(object? value)
    {
        return new ModelResponse
        {
            Content = new JsonObject
            {
                ["found"] = true,
                ["value"] = JsonSerializer.SerializeToNode(value, JsonDefaults.Options),
                ["missing"] = null,
            }.ToJsonString(),
        };
    }

    /// <summary>An extractor's answer for data the screen does not show: <c>found: false</c> and what is missing.</summary>
    public static ModelResponse NotFound(string missing)
    {
        return new ModelResponse
        {
            Content = new JsonObject
            {
                ["found"] = false,
                ["value"] = null,
                ["missing"] = missing,
            }.ToJsonString(),
        };
    }

    public static ModelResponse Tap(string role, string name)
    {
        return Call("tap", new { role, name });
    }

    public static ModelResponse Fill(string role, string name, string value)
    {
        return Call(
            "type",
            new
            {
                role,
                name,
                value,
            }
        );
    }

    public static ModelResponse Call(string name, object arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(arguments);
        return new ModelResponse
        {
            ToolCalls =
            [
                new ModelToolCall
                {
                    // A provider's call ids are unique in a conversation, and the loop guard keeps what a look showed by id.
                    Id =
                        "call_"
                        + name
                        + "_"
                        + Interlocked.Increment(ref s_callIds).ToString(CultureInfo.InvariantCulture),
                    Name = name,
                    Arguments = JsonSerializer.SerializeToElement(arguments, JsonDefaults.Options),
                },
            ],
        };
    }
}

/// <summary>
/// Returns whatever the callback decides for each request. Records every request. A callback that serves both the act loop
/// and the judge may answer a judgment (a request with a <see cref="ModelRequest.Schema"/>) with <see cref="ModelResponses.Done"/>:
/// <c>passed</c> reads as <c>holds</c>, a <c>failed</c> without the code <c>ASSERTION_INCONCLUSIVE</c> as <c>fails</c>, and a
/// <c>blocked</c> or inconclusive one as <c>inconclusive</c>. <see cref="ModelResponses.Judgment"/> answers it directly. A tool call that names its node by
/// <c>role</c> and <c>name</c> (or <c>testId</c>) reaches the agent as a <c>target</c> id, the one the screens in the request list for it.
/// </summary>
public sealed partial class ScriptedModel : IAgentModel
{
    private readonly Func<ModelRequest, ModelResponse> _next;

    public ScriptedModel(Func<ModelRequest, ModelResponse> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        _next = next;
    }

    public string Name => "scripted";

    public int CallCount { get; private set; }

    public List<ModelRequest> Requests { get; } = [];

    public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CallCount++;
        Requests.Add(request);
        var response = Targeted(request, _next(request));
        return Task.FromResult(request.Schema is null ? response : AsJudgment(response));
    }

    // A scripted call may name a node by role and name (or test id), as a person reads the screen; the tools take the node id alone, so the
    // call is rewritten to the id the screens in this request list for it. A node no screen lists becomes an id that matches nothing.
    private static ModelResponse Targeted(ModelRequest request, ModelResponse response)
    {
        if (
            response.ToolCalls.Count == 0
            || !response.ToolCalls.Any(call =>
                call.Arguments.ValueKind == JsonValueKind.Object && NamesNode(call.Arguments)
            )
        )
        {
            return response;
        }

        var calls = response
            .ToolCalls.Select(call =>
                call.Arguments.ValueKind == JsonValueKind.Object && NamesNode(call.Arguments)
                    ? new ModelToolCall
                    {
                        Id = call.Id,
                        Name = call.Name,
                        Arguments = Retarget(request, call.Arguments),
                        ProviderMetadata = call.ProviderMetadata,
                    }
                    : call
            )
            .ToList();
        return new ModelResponse
        {
            Content = response.Content,
            ToolCalls = calls,
            Usage = response.Usage,
            ReasoningText = response.ReasoningText,
            ProviderMetadata = response.ProviderMetadata,
        };
    }

    private static bool NamesNode(JsonElement arguments) =>
        !arguments.TryGetProperty("target", out _)
        && (
            arguments.TryGetProperty("role", out _)
            || arguments.TryGetProperty("name", out _)
            || arguments.TryGetProperty("testId", out _)
        );

    private static JsonElement Retarget(ModelRequest request, JsonElement arguments)
    {
        var role = Args.String(arguments, "role");
        var name = Args.String(arguments, "name");
        var testId = Args.String(arguments, "testId");
        var id = "missing";
        foreach (
            var line in request
                .Messages.Where(message => message.Content is not null)
                .SelectMany(message => message.Content!.Split('\n'))
        )
        {
            var match = ListedNode().Match(line);
            if (!match.Success)
            {
                continue;
            }

            if (
                testId is not null
                    ? match.Groups["testid"].Value == testId
                    : (role is null || match.Groups["role"].Value == role)
                        && (name is null || match.Groups["name"].Value == name)
            )
            {
                id = match.Groups["id"].Value;
            }
        }

        var rewritten = new System.Text.Json.Nodes.JsonObject { ["target"] = id };
        foreach (
            var property in arguments
                .EnumerateObject()
                .Where(property => property.Name is not ("role" or "name" or "testId"))
        )
        {
            rewritten[property.Name] = System.Text.Json.Nodes.JsonNode.Parse(property.Value.GetRawText());
        }

        return JsonSerializer.SerializeToElement(rewritten);
    }

    [GeneratedRegex(
        @"^\s*(?:added |changed )?#(?<id>[A-Za-z0-9_.\-]+) (?<role>[^\s""]+)(?: ""(?<name>[^""]*)"")?(?:.*? testid=""(?<testid>[^""]*)"")?",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex ListedNode();

    private static ModelResponse AsJudgment(ModelResponse response)
    {
        var done = response.ToolCalls.FirstOrDefault(call =>
            string.Equals(call.Name, VerdictTool.Name, StringComparison.Ordinal)
        );
        if (done is null || response.Content is not null)
        {
            return response;
        }

        var status = Args.String(done.Arguments, "status");
        var code = Args.String(done.Arguments, "errorCode");
        var verdict = status switch
        {
            "passed" => "holds",
            "failed" when code != "ASSERTION_INCONCLUSIVE" => "fails",
            _ => "inconclusive",
        };
        return new ModelResponse
        {
            Content = ModelResponses.Judgment(verdict, Args.String(done.Arguments, "summary") ?? "").Content,
            Usage = response.Usage,
            ReasoningText = response.ReasoningText,
            ProviderMetadata = response.ProviderMetadata,
        };
    }
}

/// <summary>The input bounds of upstream's <c>agent/model/adapter.ts</c>, which the observation budget and the judgment pre-flight share.</summary>
internal static class ModelAdapter
{
    /// <summary>Side of the square patch tile-based vision encoders consume an image in.</summary>
    private const int ImageTilePx = 28;

    /// <summary>
    /// Parses exactly one JSON value from response text, tolerating a code fence (upstream's <c>parseJsonObject</c>). Model text is
    /// never evaluated as code, and is read in linear time: no regular expression backtracks over it.
    /// </summary>
    internal static ProtocolValidation<System.Text.Json.Nodes.JsonNode?> ParseJsonObject(string text)
    {
        try
        {
            return ProtocolValidation<System.Text.Json.Nodes.JsonNode?>.Success(
                System.Text.Json.Nodes.JsonNode.Parse(Unfence(text))
            );
        }
        catch (Exception cause) when (cause is JsonException or ArgumentException)
        {
            // A duplicate key reads as ArgumentException on some runtimes; either way the text is no single JSON value.
            return ProtocolValidation<System.Text.Json.Nodes.JsonNode?>.Fail(
                "response text is not a single JSON value"
            );
        }
    }

    /// <summary>
    /// A text reply as the call's value: one JSON value that passes the call's own validation (upstream's <c>parseValidated</c>).
    /// </summary>
    internal static ProtocolValidation<TValue> ParseValidated<TValue>(
        Func<System.Text.Json.Nodes.JsonNode?, ProtocolValidation<TValue>> validate,
        string text
    )
    {
        ArgumentNullException.ThrowIfNull(validate);
        var parsed = ParseJsonObject(text);
        return parsed.Ok ? validate(parsed.Value) : ProtocolValidation<TValue>.Fail(parsed.Issue!);
    }

    /// <summary>A reply with the code fence around it taken off, which a model may add.</summary>
    internal static string Unfence(string text)
    {
        var trimmed = text.Trim();
        if (
            trimmed.StartsWith("```", StringComparison.Ordinal)
            && trimmed.EndsWith("```", StringComparison.Ordinal)
            && trimmed.Length >= 6
        )
        {
            var inner = trimmed[3..^3];
            return inner[FenceTagLength(inner)..].Trim();
        }

        return trimmed;
    }

    /// <summary>
    /// Fence tags read as JSON, in any case. Their order doesn't matter: <see cref="FenceTagLength"/> requires the tag to end there, so <c>json</c> never matches the start of <c>jsonc</c>.
    /// </summary>
    private static readonly string[] JsonFenceTags = ["jsonc", "json"];

    /// <summary>
    /// The length of the JSON tag that opens a fence's text, or 0. A tag must end there: <c>jsontrue</c> is an unknown tag, and stays in the body.
    /// </summary>
    private static int FenceTagLength(string inner)
    {
        foreach (var tag in JsonFenceTags)
        {
            if (
                inner.StartsWith(tag, StringComparison.OrdinalIgnoreCase)
                && !(inner.Length > tag.Length && IsTagChar(inner[tag.Length]))
            )
            {
                return tag.Length;
            }
        }

        return 0;
    }

    private static bool IsTagChar(char c) =>
        c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '-';

    /// <summary>
    /// Conservative token upper bound. UTF-8 byte length bounds every byte-level tokenizer from above, so it is used when a provider
    /// reports no usage and for the pre-flight ceiling. Every budget that mixes with this one (reserves, ledger size, observation size)
    /// is therefore in the same byte-scaled units, not in real tokens.
    /// </summary>
    public static int TokenUpperBound(string text) => System.Text.Encoding.UTF8.GetByteCount(text);

    /// <summary>
    /// Conservative token bound for one image: vision providers bill images by fixed-size patches rather than bytes, so the count of
    /// patches covering the image bounds every such encoder from above.
    /// </summary>
    public static int ImageTokenUpperBound(int width, int height) =>
        (int)Math.Ceiling(Math.Max(1, width) / (double)ImageTilePx)
        * (int)Math.Ceiling(Math.Max(1, height) / (double)ImageTilePx);
}
