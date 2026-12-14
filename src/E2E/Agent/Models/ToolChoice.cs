// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>
/// Upstream's <c>agent/model/tool-choice.ts</c>: recognizes a provider refusing a forced tool choice. The act loop asks for a tool call
/// on every turn (<c>required</c>) and names <c>complete_step</c> on the final ones; some models reject that request shape outright (Anthropic's
/// Claude Fable 5.1 answers HTTP 400 with <c>tool_choice: type "tool" and "any" are not supported for this model.</c>; DeepSeek's V4
/// models think by default and answer a forced choice with <c>Thinking mode does not support this tool_choice</c>; Meta's Muse Spark
/// models answer <c>only "auto" is supported for tool_choice</c>), and a gateway forwards the provider's words. The loop reacts to this
/// refusal differently from any other provider failure: the same request with <c>auto</c> and an instruction to answer with tool calls
/// can still succeed, where a 5xx needs only time.
/// </summary>
internal static class ToolChoice
{
    /// <summary>Upstream's <c>MAX_CAUSE_DEPTH</c>: the longest cause chain walked; a wrapped error rarely nests deeper.</summary>
    private const int MaxCauseDepth = 8;

    /// <summary>Upstream's <c>FORCED_CHOICE_PATTERNS</c>.</summary>
    private static readonly Regex[] ForcedChoicePatterns =
    [
        Pattern("tool_choice.*not supported"), // Anthropic
        Pattern(@"\bThinking may not be enabled when tool_choice forces tool use\b"), // Anthropic manual thinking
        Pattern("does not support (?:this |the )?tool_choice"), // DeepSeek V4 in thinking mode (its default)
        Pattern("tool_choice.*(?:unsupported|is not allowed|cannot be)"), // OpenAI-compatible proxies
        Pattern(@"only\W+auto\W+is supported for\W+tool_choice"), // Meta Muse Spark
        Pattern("(?:forced|required) tool (?:choice|call|use).*not supported"), // generic
        Pattern("does not support (?:forced|required) tool"), // generic
    ];

    /// <summary>
    /// Upstream's <c>MODEL_WIDE_PATTERNS</c>: refusals that name the model itself rather than the request's settings. The model refuses a
    /// forced choice whatever <c>providerOptions</c> say.
    /// </summary>
    private static readonly Regex[] ModelWidePatterns =
    [
        Pattern("tool_choice.*not supported for this model"), // Anthropic: Claude Fable 5.1
        Pattern(@"only\W+auto\W+is supported for\W+tool_choice"), // Meta Muse Spark
    ];

    // Upstream's AUTO_TOOL_CHOICE: what each model refused or downgraded once. Upstream's WeakMap is keyed by the SDK model object, which
    // a worker builds once and shares across tests. The port builds a provider model per session, so a model object is the key for a
    // model the caller owns (a ScriptedModel, a custom IAgentModel), and the provider type with the model id is the key for the built-in
    // provider models, whose objects do not outlive a session. .NET-only.
    private static readonly object AutoToolChoiceLock = new();

    private static readonly ConditionalWeakTable<IAgentModel, AutoMemory> ModelMemories = new();

    private static readonly Dictionary<string, AutoMemory> ProviderMemories = new(StringComparer.Ordinal);

    /// <summary>
    /// Upstream's <c>isForcedToolChoiceDowngraded</c>: whether a call warning says the provider sent <c>auto</c> in place of the forced
    /// choice it was asked for. The AI SDK's Anthropic provider does this itself for models it knows reject forced tool use, so the
    /// request succeeds and no refusal ever reaches the loop.
    /// </summary>
    public static bool IsForcedToolChoiceDowngraded(ModelWarning warning)
    {
        ArgumentNullException.ThrowIfNull(warning);
        return string.Equals(warning.Type, "unsupported", StringComparison.Ordinal)
            && string.Equals(warning.Feature, "toolChoice", StringComparison.Ordinal);
    }

    /// <summary>
    /// Upstream's <c>isForcedToolCallSkipped</c>: whether a turn under a forced choice came back as a finished reply without a tool call.
    /// The AI SDK throws <c>AI_ToolChoiceViolationError</c> for that, which is how a downgrading provider's prose answer surfaces; the
    /// port reads the same fact off the response (<see cref="ToolChoiceViolationException"/>). A reply cut off by the token limit or a
    /// content filter says nothing about the provider and does not count.
    /// </summary>
    public static bool IsForcedToolCallSkipped(object? error) =>
        error is ToolChoiceViolationException { FinishReason: "stop" };

    /// <summary>
    /// Upstream's <c>forcedToolChoiceRefusal</c> (replacing <c>isForcedToolChoiceRejected</c>): whether a provider failure says the model
    /// does not accept a forced tool choice, and if so, what the refusal depends on. Reads the message of the error and of everything it
    /// wraps. Only a 4xx counts: a gateway or proxy that fails for its own reasons while quoting the request never reads as a model
    /// limitation. Returns <see langword="null"/> for any other failure. The port's failure message already quotes the response body
    /// (<c>HTTP 400: {body}</c>), where upstream reads <c>responseBody</c> apart.
    /// </summary>
    public static ForcedToolChoiceRefusal? ForcedToolChoiceRefusal(Exception? error)
    {
        var current = error;
        ForcedToolChoiceRefusal? refusal = null;
        for (var depth = 0; depth < MaxCauseDepth && current is not null; depth++)
        {
            if (current is AgentException { ProviderStatus: { } status } && (status < 400 || status >= 500))
            {
                return null;
            }

            if (refusal != E2E.Internal.ForcedToolChoiceRefusal.Model)
            {
                if (ModelWidePatterns.Any(pattern => pattern.IsMatch(current.Message)))
                {
                    refusal = E2E.Internal.ForcedToolChoiceRefusal.Model;
                }
                else if (ForcedChoicePatterns.Any(pattern => pattern.IsMatch(current.Message)))
                {
                    refusal = E2E.Internal.ForcedToolChoiceRefusal.Options;
                }
            }

            // Upstream's `cause ?? lastError`: the last attempt of a spent retry chain stands in for a missing cause.
            current = current.InnerException ?? (current as RetryError)?.LastError;
        }

        return refusal;
    }

    /// <summary>Upstream's <c>prefersAutoToolChoice</c>: whether earlier steps learned that <paramref name="model"/> needs <c>auto</c> under <paramref name="providerOptions"/>.</summary>
    public static bool PrefersAutoToolChoice(
        IAgentModel model,
        IReadOnlyDictionary<string, JsonElement>? providerOptions
    )
    {
        lock (AutoToolChoiceLock)
        {
            if (!TryGetMemory(model, out var memory))
            {
                return false;
            }

            return memory.Model || memory.Options.Contains(ProviderOptionsScope(providerOptions));
        }
    }

    /// <summary>
    /// Upstream's <c>rememberAutoToolChoice</c>: records that <paramref name="model"/> rejected or downgraded forced tool choice, for the
    /// model or under <paramref name="providerOptions"/>. Upstream skips options with no JSON form (a <c>bigint</c>, a cycle); every
    /// <see cref="JsonElement"/> that is set has one, so the port always has a key.
    /// </summary>
    public static void RememberAutoToolChoice(
        IAgentModel model,
        IReadOnlyDictionary<string, JsonElement>? providerOptions,
        ForcedToolChoiceRefusal refusal
    )
    {
        lock (AutoToolChoiceLock)
        {
            if (!TryGetMemory(model, out var memory))
            {
                memory = new AutoMemory();
                if (ProviderModelKey(model) is { } key)
                {
                    ProviderMemories[key] = memory;
                }
                else
                {
                    ModelMemories.AddOrUpdate(model, memory);
                }
            }

            if (refusal == E2E.Internal.ForcedToolChoiceRefusal.Model)
            {
                memory.Model = true;
            }
            else
            {
                memory.Options.Add(ProviderOptionsScope(providerOptions));
            }
        }
    }

    private static bool TryGetMemory(IAgentModel model, [NotNullWhen(true)] out AutoMemory? memory) =>
        ProviderModelKey(model) is { } key
            ? ProviderMemories.TryGetValue(key, out memory)
            : ModelMemories.TryGetValue(model, out memory);

    private static string? ProviderModelKey(IAgentModel model) =>
        model is IDisposable ? model.GetType().FullName + ":" + model.Name : null;

    // Upstream's providerOptionsScope: the canonical JSON of the options with sorted keys, or "" (which no JSON text equals) when there
    // are none.
    private static string ProviderOptionsScope(IReadOnlyDictionary<string, JsonElement>? providerOptions)
    {
        if (providerOptions is null)
        {
            return "";
        }

        var root = new JsonObject();
        foreach (var (key, value) in providerOptions)
        {
            root[key] = SortKeys(value);
        }

        return SortKeys(JsonSerializer.SerializeToElement(root))?.ToJsonString() ?? "";
    }

    // Upstream's sortKeys: recursively sorts the keys of a parsed JSON value, so equal options give equal text.
    private static JsonNode? SortKeys(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.Array => new JsonArray([.. value.EnumerateArray().Select(SortKeys)]),
            JsonValueKind.Object => SortedObject(value),
            JsonValueKind.Undefined => null,
            _ => JsonNode.Parse(value.GetRawText()),
        };

    private static JsonObject SortedObject(JsonElement value)
    {
        var sorted = new JsonObject();
        foreach (var property in value.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            sorted[property.Name] = SortKeys(property.Value);
        }

        return sorted;
    }

    private static Regex Pattern(string source) =>
        new(source, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}

/// <summary>
/// Upstream's <c>ForcedToolChoiceRefusal</c>: what a forced-tool-choice refusal depends on: the model itself (<see cref="Model"/>), or
/// what the request carried, such as manual extended thinking in <c>providerOptions</c> (<see cref="Options"/>).
/// </summary>
internal enum ForcedToolChoiceRefusal
{
    /// <summary>The model refuses a forced choice whatever the options say.</summary>
    Model,

    /// <summary>The refusal comes from what the request carried.</summary>
    Options,
}

/// <summary>What one model refused: the whole model, or the option sets that caused a refusal or downgrade.</summary>
internal sealed class AutoMemory
{
    public bool Model { get; set; }

    public HashSet<string> Options { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The AI SDK's <c>AI_ToolChoiceViolationError</c>, for a turn under a forced tool choice that answered without a tool call. The SDK
/// throws it; the port's loop builds it from the response so <see cref="ToolChoice.IsForcedToolCallSkipped"/> reads the same fact.
/// .NET-only: the port's models return a response where the SDK throws.
/// </summary>
internal sealed class ToolChoiceViolationException(string finishReason)
    : Exception("Model response did not contain a tool call even though tool choice was required.")
{
    /// <summary>The finish reason of the reply: <c>stop</c> for a finished one, anything else for a reply cut off or filtered.</summary>
    public string FinishReason { get; } = finishReason;
}

/// <summary>
/// The AI SDK's <c>RetryError</c> (<c>reason: 'maxRetriesExceeded'</c>): a request whose retries are spent, carrying every attempt's
/// failure and the last one. <see cref="ToolChoice.ForcedToolChoiceRefusal"/> follows <see cref="LastError"/> as upstream follows
/// <c>cause ?? lastError</c>. <c>ModelHttp.SendAsync</c> attaches it as the inner exception of the <c>AgentException</c> it throws once
/// its retries are spent (an <c>AgentException</c> stays the type callers match; it is sealed and public).
/// </summary>
internal sealed class RetryError(string message, IReadOnlyList<Exception> errors, string reason = "maxRetriesExceeded")
    : Exception(message)
{
    /// <summary>Upstream's <c>reason</c>: <c>maxRetriesExceeded</c> for spent retries, <c>abort</c> for a chain the deadline cut short.</summary>
    public string Reason { get; } = reason;

    /// <summary>Upstream's <c>errors</c>: the failure of each attempt, oldest first.</summary>
    public IReadOnlyList<Exception> Errors { get; } = [.. errors];

    /// <summary>Upstream's <c>lastError</c>: the failure of the final attempt.</summary>
    public Exception? LastError => Errors.Count > 0 ? Errors[^1] : null;
}
