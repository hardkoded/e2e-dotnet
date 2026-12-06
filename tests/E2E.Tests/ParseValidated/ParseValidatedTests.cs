// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json.Nodes;

namespace E2E.Tests.ParseValidated;

/// <summary>
/// Upstream's <c>describe('parseValidated')</c> (<c>parse-validated.test.ts</c>). Partial: the port has no <c>parseValidated</c>; a text reply
/// is read by <c>ExecutorJudge.Unfence</c> and <see cref="JsonNode.Parse(string, JsonNodeOptions?, System.Text.Json.JsonDocumentOptions)"/>,
/// so the tests go through those and check no <c>MODEL_OUTPUT_INVALID</c> code.
/// </summary>
public sealed class ParseValidatedTests
{
    private static JsonNode? Read(string text) => JsonNode.Parse(E2E.Internal.ExecutorJudge.Unfence(text));

    [Fact]
    public void Partial_Reads_a_bare_value_a_fenced_one_and_one_fenced_as_json()
    {
        var expected = JsonNode.Parse("{\"total\": 3}");
        Assert.True(JsonNode.DeepEquals(expected, Read(" {\"total\": 3} ")));
        Assert.True(JsonNode.DeepEquals(expected, Read("```\n{\"total\": 3}\n```")));
        Assert.True(JsonNode.DeepEquals(expected, Read("```json\n{\"total\": 3}\n```")));
    }

    [Fact]
    public void Partial_Refuses_an_unclosed_fence_before_a_long_whitespace_run_without_backtracking_over_it()
    {
        var started = Stopwatch.StartNew();
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => Read("```" + new string(' ', 300_000) + "x"));
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(1));
    }
}
