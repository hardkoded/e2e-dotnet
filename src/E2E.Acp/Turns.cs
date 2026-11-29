// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp;

/// <summary>What a step and a judgment both need of one prompt turn. Upstream's <c>turns.ts</c>.</summary>
internal static class Turns
{
    /// <summary>One prompt turn as one model call, with what the agent reported of it. Upstream's <c>turnUsage</c> (the port's earlier <c>RecordTurn</c>).</summary>
    public static ExecutorModelCall Usage(AcpSession session, TurnReport report)
    {
        var usage = report.Usage;
        return new ExecutorModelCall
        {
            StartedAt = report.StartedAt,
            DurationMs = report.DurationMs,
            Provider = session.AgentName,
            ModelId = session.ModelId,
            InputTokens = usage is null ? null : InputTokens(usage),
            OutputTokens = usage is null ? null : Clamp(usage.OutputTokens),
            CacheReadTokens = usage?.CachedReadTokens is { } read ? Clamp(read) : null,
            CacheWriteTokens = usage?.CachedWriteTokens is { } write ? Clamp(write) : null,
            EstimatedCostUsd = report.CostUsd,
        };
    }

    /// <summary>The turn as the answer to a question: its text, with what the agent reported of the call.</summary>
    public static ExecutorAnswer Answer(AcpSession session, TurnReport report, string text)
    {
        var call = Usage(session, report);
        return new ExecutorAnswer
        {
            Text = text,
            StartedAt = call.StartedAt,
            DurationMs = call.DurationMs,
            Provider = call.Provider,
            ModelId = call.ModelId,
            InputTokens = call.InputTokens,
            OutputTokens = call.OutputTokens,
            CacheReadTokens = call.CacheReadTokens,
            CacheWriteTokens = call.CacheWriteTokens,
            EstimatedCostUsd = call.EstimatedCostUsd,
        };
    }

    /// <summary>Pixels as the base64 image an ACP prompt or an MCP tool result carries. Upstream's <c>encodeImage</c>.</summary>
    public static PromptImage EncodeImage(byte[] data, string mediaType) =>
        new(Convert.ToBase64String(data), mediaType);

    /// <summary>
    /// The turn's input tokens with the cached ones included, as e2e counts them. ACP leaves open whether an agent's <c>inputTokens</c>
    /// include them: the Claude adapter's do not (its total adds the cache on top), Codex's do (its total is input and output alone).
    /// </summary>
    private static int InputTokens(TurnUsage usage)
    {
        var cached = (usage.CachedReadTokens ?? 0) + (usage.CachedWriteTokens ?? 0);
        var cacheApart = cached > 0 && usage.TotalTokens >= usage.InputTokens + usage.OutputTokens + cached;
        return Clamp(cacheApart ? usage.InputTokens + cached : usage.InputTokens);
    }

    private static int Clamp(long tokens) => (int)Math.Clamp(tokens, 0, int.MaxValue);
}
