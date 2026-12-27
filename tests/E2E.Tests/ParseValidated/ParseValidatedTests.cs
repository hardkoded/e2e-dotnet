// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json.Nodes;

namespace E2E.Tests.ParseValidated;

/// <summary>Upstream's <c>describe('parseValidated')</c> (<c>parse-validated.test.ts</c>): text-mode model replies, read in linear time.</summary>
public sealed class ParseValidatedTests
{
    private static ProtocolValidation<JsonNode?> Any(JsonNode? value) => ProtocolValidation<JsonNode?>.Success(value);

    private static ProtocolValidation<JsonNode?> Parse(string text) =>
        ModelAdapter.ParseValidated<JsonNode?>(Any, text);

    private static void AssertReads(string json, string text)
    {
        var result = Parse(text);
        Assert.True(result.Ok);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(json), result.Value));
    }

    private static void AssertRefuses(string text)
    {
        var result = Parse(text);
        Assert.False(result.Ok);
        Assert.Equal("response text is not a single JSON value", result.Issue);
    }

    [Fact]
    public void Reads_a_bare_value_a_fenced_one_and_one_fenced_as_json()
    {
        AssertReads("{\"total\": 3}", " {\"total\": 3} ");
        AssertReads("{\"total\": 3}", "```\n{\"total\": 3}\n```");
        AssertReads("{\"total\": 3}", "```json\n{\"total\": 3}\n```");
    }

    [Theory]
    [InlineData("JSON", "```JSON\n{\"total\": 3}\n```")]
    [InlineData("Json", "```Json\n{\"total\": 3}\n```")]
    [InlineData("jsonc", "```jsonc\n{\"total\": 3}\n```")]
    [InlineData("JSON with CRLF", "```JSON\r\n{\"total\": 3}\r\n```")]
    [InlineData("json on one line", "```json {\"total\": 3}```")]
    [InlineData("json on one line with no space", "```json{\"total\": 3}```")]
    [InlineData("jsonc on one line with no space", "```jsonc{\"total\": 3}```")]
    public void Reads_a_fence_tagged(string name, string text)
    {
        Assert.NotNull(name);
        AssertReads("{\"total\": 3}", text);
    }

    [Theory]
    [InlineData("jsontrue", "```jsontrue```")]
    [InlineData("jsoncfalse", "```jsoncfalse```")]
    [InlineData("json5", "```json5\n{\"total\": 3}\n```")]
    [InlineData("json, with text after the fence", "```json\n{\"total\": 3}\n```\nDone.")]
    [InlineData("jsonc, with a comment", "```jsonc\n// the sum\n{\"total\": 3}\n```")]
    [InlineData("json after a space", "``` json\n{\"total\": 3}\n```")]
    public void Refuses_a_fence_tagged(string name, string text)
    {
        Assert.NotNull(name);
        AssertRefuses(text);
    }

    [Fact]
    public void Refuses_an_unclosed_fence_before_a_long_whitespace_run_without_backtracking_over_it()
    {
        var started = Stopwatch.StartNew();
        AssertRefuses("```" + new string(' ', 300_000) + "x");
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(1));
    }
}
