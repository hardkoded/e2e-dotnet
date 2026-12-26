// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Internal;

namespace E2E.Tests.JsonValue;

/// <summary>.NET-only: no upstream it. <c>request</c> writes its <c>json</c> body with this encoder.</summary>
public sealed class LoneSurrogateJavaScriptEncoderTests
{
    private static readonly JsonSerializerOptions Options = new() { Encoder = LoneSurrogateJavaScriptEncoder.Relaxed };

    // Not a theory: an attribute argument is stored as UTF-8, which turns a lone surrogate into U+FFFD.
    [Fact]
    public void Writes_a_lone_surrogate_as_an_escape()
    {
        Assert.Equal("\"a\\ud800\"", JsonSerializer.Serialize("a\ud800", Options));
        Assert.Equal(
            "\"\\udc00<\\uD83D\\uDE00\\ud800\"",
            JsonSerializer.Serialize("\udc00<\ud83d\ude00\ud800", Options)
        );
        Assert.Equal("\"\\ud800\\uD800\\uDC00\"", JsonSerializer.Serialize("\ud800\ud800\udc00", Options));
    }

    [Fact]
    public void Writes_a_lone_surrogate_far_into_a_long_string()
    {
        var text = new string('"', 5000) + "\ud800";

        var written = JsonSerializer.Serialize(text, Options);

        Assert.EndsWith("\\\"\\ud800\"", written, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"\\ud800\"", true)]
    [InlineData("\"\\uDC00\"", true)]
    [InlineData("\"\\uD800\\uD800\\uDC00\"", true)]
    [InlineData("\"\\uD83D\\uDE00\"", false)]
    [InlineData("\"\\\\ud800\"", false)]
    public void Finds_a_lone_surrogate_escape(string json, bool expected) =>
        Assert.Equal(expected, LoneSurrogateJavaScriptEncoder.HoldsLoneSurrogateEscape(json));
}
