// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using ToolOutputs = global::E2E.ToolOutput;

namespace E2E.Tests.ToolOutput;

/// <summary>
/// Upstream's <c>describe('toolOutputTexts')</c> (<c>tool-output.test.ts</c>). A JSON tree holds no <c>toJSON</c>, <c>Date</c>,
/// <c>undefined</c>, function, symbol, cycle, or BigInt, so the parts of an upstream <c>it</c> that need one are not ported.
/// </summary>
public sealed class ToolOutputTextsTests
{
    private static JsonNode Parse(string json) => JsonNode.Parse(json)!;

    private static void Expect(string[] texts, bool truncated, (IReadOnlyList<string> Texts, bool Truncated) actual)
    {
        Assert.Equal(texts, actual.Texts);
        Assert.Equal(truncated, actual.Truncated);
    }

    [Fact]
    public void Lists_strings_and_finite_numbers_as_the_model_reads_them()
    {
        var output = Parse(
            """{"id":"TK-1","count":3,"at":"2026-01-02T03:04:05.000Z","skip":[true,null,""],"nested":{"url":"https://e2e.com/a"}}"""
        );
        Expect(
            ["TK-1", "3", "2026-01-02T03:04:05.000Z", "https://e2e.com/a"],
            false,
            ToolOutputs.ToolOutputTexts(output, 100)
        );
        Expect(["plain"], false, ToolOutputs.ToolOutputTexts(System.Text.Json.Nodes.JsonValue.Create("plain"), 100));
        Expect([], false, ToolOutputs.ToolOutputTexts(null, 100));
    }

    [Fact]
    public void Lists_an_object_key_with_a_digit_in_it_and_neither_a_worded_key_nor_an_array_index()
    {
        Assert.Equal(
            ["TK-7", "open", "ok", "a", "b"],
            ToolOutputs.ToolOutputTexts(Parse("""{"TK-7":"open","status":"ok","rows":["a","b"]}"""), 100).Texts
        );
        Assert.Equal(["TK-11"], ToolOutputs.ToolOutputTexts(Parse("""{"TK-11":null}"""), 100).Texts);
    }

    [Fact]
    public void Stops_at_the_limit_and_says_the_list_is_not_the_whole_result()
    {
        Expect(["a", "b"], true, ToolOutputs.ToolOutputTexts(Parse("""["a","b","c"]"""), 2));
        Expect(["a", "b"], false, ToolOutputs.ToolOutputTexts(Parse("""["a","b"]"""), 2));
        Expect([], true, ToolOutputs.ToolOutputTexts(Parse("""["a"]"""), 0));
        Expect([], false, ToolOutputs.ToolOutputTexts(Parse("[]"), 0));
    }

    [Fact]
    public void Cuts_a_string_past_the_kept_length_and_says_so()
    {
        var (texts, truncated) = ToolOutputs.ToolOutputTexts(
            System.Text.Json.Nodes.JsonValue.Create(new string('x', ToolOutputs.MaxToolOutputBytes + 1)),
            10
        );
        Assert.Equal(ToolOutputs.MaxToolOutputBytes, texts[0].Length);
        Assert.True(truncated);
    }
}
