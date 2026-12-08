// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E;

/// <summary>
/// The part of upstream's <c>provider-hints.ts</c> that the tool loop asks for: <c>afterEdit</c>. The port has no
/// <c>providerHints</c> function, so the loop asks the model it was given. Anthropic binds every thinking block to the prefix
/// that produced it (the system prompt, the tool list and every message before the block) and can reject a replayed block whose prefix changed.
/// The loop keeps the system prompt of a step fixed; when it rewrites an earlier message (a history shrunk, or one an executor's
/// <see cref="ToolLoopExecutorOptions.PrepareMessages"/> changed), the reasoning from that message on is left out of the next request.
/// </summary>
internal static partial class ProviderHints
{
    /// <summary>
    /// The history to send once the message at <paramref name="index"/> was rewritten since the last request. Where the provider binds
    /// reasoning to the prefix (<see cref="AnthropicModel"/>), the reasoning from that message on is left out: text and tool calls stay,
    /// and a reply that was only reasoning goes. Dropping thinking from the end of a history is allowed, dropping it from the middle
    /// is not, which is why everything after the edit goes. Returns the input list when nothing is dropped. Called with index 0 to drop all
    /// reasoning when the tool list narrows: the block is also bound to the tool list, and the first forced turn, which offers only
    /// <c>complete_step</c>, leaves out all earlier reasoning; a repair turn after it keeps the forced reply's own.
    /// </summary>
    public static IReadOnlyList<ModelMessage> AfterEdit(
        IAgentModel? model,
        IReadOnlyList<ModelMessage> messages,
        int index
    )
    {
        ArgumentNullException.ThrowIfNull(messages);
        return SpeaksAnthropic(model) ? WithoutReasoningFrom(messages, index) : messages;
    }

    /// <summary>
    /// Upstream's <c>speaksAnthropic</c>, which reads a provider and model id: the port asks the model object instead. An
    /// <see cref="AnthropicModel"/> does, and so does a <see cref="BedrockModel"/> whose id names Anthropic behind an optional region
    /// prefix (<c>eu.anthropic.claude-…</c>), which replays the same signed thinking. A Bedrock application inference profile ARN
    /// names no model and is not recognized, as upstream. The port has no Vertex or OpenRouter client that replays Anthropic thinking.
    /// </summary>
    private static bool SpeaksAnthropic(IAgentModel? model) =>
        model is AnthropicModel
        || (model is BedrockModel && BedrockAnthropicId().IsMatch(model.Name.ToLowerInvariant()));

    [GeneratedRegex(@"(?:^|\.)anthropic\.claude")]
    private static partial Regex BedrockAnthropicId();

    private static IReadOnlyList<ModelMessage> WithoutReasoningFrom(IReadOnlyList<ModelMessage> messages, int index)
    {
        var changed = false;
        var next = new List<ModelMessage>(messages.Count);
        for (var position = 0; position < messages.Count; position++)
        {
            var message = messages[position];
            if (position < index || message.Role != "assistant" || message.ReasoningItems is not { Count: > 0 })
            {
                next.Add(message);
                continue;
            }

            changed = true;
            if (string.IsNullOrEmpty(message.Content) && message.ToolCalls is not { Count: > 0 })
            {
                continue;
            }

            next.Add(
                new ModelMessage
                {
                    Role = message.Role,
                    Content = message.Content,
                    ToolCalls = message.ToolCalls,
                    ToolCallId = message.ToolCallId,
                    Name = message.Name,
                    Images = message.Images,
                }
            );
        }

        return changed ? next : messages;
    }
}
