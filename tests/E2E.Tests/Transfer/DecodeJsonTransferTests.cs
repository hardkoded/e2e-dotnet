// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.Transfer;

/// <summary>Upstream's <c>describe('decodeJsonTransfer')</c> of <c>dom/tests/unit/transfer.test.ts</c>.</summary>
public sealed class DecodeJsonTransferTests
{
    private const string Value =
        """{"nodes":[{"role":"button","name":"Zażółć gęślą jaźń 🙂 日本語 \"quoted\" \\ back\nslash"}],"ids":["n1"],"truncated":false,"href":"https://example.com/?q=ä"}""";

    /// <summary>Base64 of the UTF-8 JSON, as a browser's <c>encodeJsonTransfer</c> answers it.</summary>
    private static JsonElement BrowserEncoded(string json) =>
        JsonSerializer.SerializeToElement("b:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)));

    public static TheoryData<string, string> Encodings =>
        new()
        {
            { "ASCII", """{"name":"Sign in","count":3}""" },
            { "Polish", """{"name":"Zażółć gęślą jaźń"}""" },
            { "emoji", """{"name":"🙂👍🏽 flags 🇵🇱"}""" },
            { "CJK", """{"name":"日本語のテキスト 中文 한국어"}""" },
            { "escapes", """{"name":"a \"quoted\" \\ back\nslash\t\u0000"}""" },
            { "a lone surrogate", """{"name":"\ud800 alone"}""" },
        };

    [Theory]
    [MemberData(nameof(Encodings))]
    public void Decodes_base64_of_JSON(string label, string json)
    {
        Assert.NotEmpty(label);
        Assert.Equal(json, JsonTransfer.DecodeJsonTransfer(BrowserEncoded(json)).GetRawText());
    }

    [Fact]
    public void Parses_JSON_text()
    {
        Assert.Equal(Value, JsonTransfer.DecodeJsonTransfer(JsonSerializer.SerializeToElement(Value)).GetRawText());
    }

    [Fact]
    public void Hands_back_a_structured_answer_as_it_is()
    {
        var structured = JsonDocument.Parse(Value).RootElement;
        Assert.Equal(structured.GetRawText(), JsonTransfer.DecodeJsonTransfer(structured).GetRawText());
    }

    [Fact]
    public void Fails_on_JSON_text_that_does_not_parse()
    {
        Assert.ThrowsAny<JsonException>(() =>
            JsonTransfer.DecodeJsonTransfer(JsonSerializer.SerializeToElement("""{"nodes":"""))
        );
    }
}
