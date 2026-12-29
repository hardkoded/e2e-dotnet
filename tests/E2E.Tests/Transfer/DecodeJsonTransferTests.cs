// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Internal;
using Codec = global::E2E.Engine.Transfer;

namespace E2E.Tests.Transfer;

/// <summary>Upstream's <c>describe('decodeJsonTransfer')</c> of <c>packages/dom/tests/unit/transfer.test.ts</c>.</summary>
public sealed class DecodeJsonTransferTests
{
    public static TheoryData<string, string, string?> Values =>
        new()
        {
            { "ASCII", """{"name":"Sign in","count":3}""", "Sign in" },
            { "Polish", """{"name":"Zażółć gęślą jaźń"}""", "Zażółć gęślą jaźń" },
            { "emoji", """{"name":"🙂👍🏽 flags 🇵🇱"}""", "🙂👍🏽 flags 🇵🇱" },
            { "CJK", """{"name":"日本語のテキスト 中文 한국어"}""", "日本語のテキスト 中文 한국어" },
            { "escapes", """{"name":"a \"quoted\" \\ back\nslash\t\u0000"}""", "a \"quoted\" \\ back\nslash\t\0" },
            { "a lone surrogate", """{"name":"\ud800 alone"}""", null }, // null: xunit would carry the lone surrogate as U+FFFD.
        };

    [Theory]
    [MemberData(nameof(Values))]
    public void Decodes_base64_of_JSON(string label, string json, string? name)
    {
        GC.KeepAlive(label);
        var decoded = Codec.DecodeJsonTransfer<JsonElement>(TransferValues.BrowserEncoded(json));
        using var original = JsonDocument.Parse(json);
        Assert.Equal(original.RootElement.GetRawText(), decoded.GetRawText());
        var typed = Codec.DecodeJsonTransfer<Named>(
            TransferValues.BrowserEncoded(json),
            JsonDefaults.ObservationOptions
        );
        Assert.Equal(name ?? "\ud800 alone", typed!.Name);
    }

    private sealed record Named(string Name);

    [Fact]
    public void Parses_JSON_text()
    {
        using var original = JsonDocument.Parse(TransferValues.ValueJson);
        var decoded = Codec.DecodeJsonTransfer<JsonElement>(TransferValues.ValueJson);
        Assert.Equal(original.RootElement.GetRawText(), decoded.GetRawText());
    }

    [Fact]
    public void Hands_back_a_structured_answer_as_it_is()
    {
        using var value = JsonDocument.Parse(TransferValues.ValueJson);
        var decoded = Codec.DecodeJsonTransfer<JsonElement>(value.RootElement);
        Assert.Equal(value.RootElement.GetRawText(), decoded.GetRawText());
    }

    [Fact]
    public void Fails_on_JSON_text_that_does_not_parse() =>
        Assert.ThrowsAny<JsonException>(() =>
            Codec.DecodeJsonTransfer<Dictionary<string, JsonElement>>("""{"nodes":""")
        );
}
