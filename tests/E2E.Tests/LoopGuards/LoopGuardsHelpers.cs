// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Tests.LoopGuards;

/// <summary>The pieces upstream's <c>loop guards</c> describe shares with the describes inside it (loop-guards.test.ts).</summary>
internal static class LoopGuardsHelpers
{
    public static readonly HashSet<string> Waiting = ["observe", "screenshot"];

    private static int s_id;

    // One call and its result, as the transcript holds them.
    public static List<E2E.ModelMessage> Turn(string toolName, string text, string input = "{}")
    {
        var id = "c" + Interlocked.Increment(ref s_id);
        return
        [
            new()
            {
                Role = "assistant",
                ToolCalls =
                [
                    new E2E.ModelToolCall
                    {
                        Id = id,
                        Name = toolName,
                        Arguments = JsonDocument.Parse(input).RootElement,
                    },
                ],
            },
            new()
            {
                Role = "tool",
                ToolCallId = id,
                Name = toolName,
                Content = text,
            },
        ];
    }

    public static LoopGuardVerdict Verdict(List<E2E.ModelMessage> messages) =>
        E2E.LoopGuards.CheckLoopGuards(
            E2E.LoopGuards.ExtractGuardCalls(messages, "complete_step", Waiting),
            E2E.LoopGuards.DefaultLoopGuardThresholds,
            Waiting
        );

    public static List<E2E.ModelMessage> Repeat(int count, Func<int, List<E2E.ModelMessage>> make) =>
        [.. Enumerable.Range(0, count).SelectMany(make)];
}
