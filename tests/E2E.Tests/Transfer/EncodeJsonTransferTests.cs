// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Transfer;

/// <summary>
/// Upstream's <c>describe('encodeJsonTransfer')</c> of <c>dom/tests/unit/transfer.test.ts</c>. Upstream runs the encoder's source in a fresh
/// <c>node:vm</c> realm, after the page's own script patched it; the port runs it in a fresh Chromium page, whose own <c>TextEncoder</c> and
/// <c>toBase64</c> are native, so the "no native base64 encoder" case deletes <c>toBase64</c> there as a page would.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class EncodeJsonTransferTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    private const string Value =
        """{"nodes":[{"role":"button","name":"Zażółć gęślą jaźń 🙂 日本語 \"quoted\" \\ back\nslash"}],"ids":["n1"],"truncated":false,"href":"https://example.com/?q=ä"}""";

    /// <summary>Runs the encoder's source in a fresh page after <paramref name="patch"/> runs there as the page's own script.</summary>
    private async Task<(JsonElement Sent, string Expected)> EncodeInRealmAsync(bool base64, string patch)
    {
        var page = await chromium.NewPageAsync();
        try
        {
            var answer = await page.EvaluateAsync<JsonElement>(
                """
                (args) => {
                  const value = JSON.parse(args.value);
                  const expected = JSON.stringify(value);
                  const encode = new Function(`return (${args.source});`)();
                  (0, eval)(args.patch);
                  return { sent: encode(value, args.base64), expected };
                }
                """,
                new
                {
                    value = Value,
                    source = JsonTransfer.EncodeJsonTransfer,
                    base64,
                    patch,
                }
            );
            return (answer.GetProperty("sent").Clone(), answer.GetProperty("expected").GetString()!);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Answers_JSON_text_with_no_native_base64_encoder_base64(bool base64)
    {
        var (sent, expected) = await EncodeInRealmAsync(base64, "delete Uint8Array.prototype.toBase64;");
        Assert.Equal(JsonValueKind.String, sent.ValueKind);
        Assert.Equal(expected, sent.GetString());
        Assert.Equal(Value, JsonTransfer.DecodeJsonTransfer(sent).GetRawText());
    }

    [Theory]
    [InlineData("JSON.stringify is replaced", """JSON.stringify = () => "{}";""")]
    [InlineData("JSON.stringify is a bound function", """JSON.stringify = (() => "{}").bind(null);""")]
    [InlineData(
        "Object.prototype has toJSON",
        """Object.defineProperty(Object.prototype, "toJSON", { value: () => "x", configurable: true });"""
    )]
    [InlineData(
        "Array.prototype has toJSON",
        """Object.defineProperty(Array.prototype, "toJSON", { value: () => "x", configurable: true });"""
    )]
    [InlineData(
        "Function.prototype.toString throws",
        """Function.prototype.toString = () => { throw new Error("no"); };"""
    )]
    public async Task Answers_the_value_as_it_is_when(string label, string patch)
    {
        Assert.NotEmpty(label);
        var (sent, _) = await EncodeInRealmAsync(true, patch);
        Assert.Equal(JsonValueKind.Object, sent.ValueKind);
        Assert.Equal("n1", sent.GetProperty("ids")[0].GetString());
    }
}
