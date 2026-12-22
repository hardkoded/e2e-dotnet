// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E;
using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;
using EngineEvaluation = E2E.Engine.Evaluation;

namespace E2E.Tests.Evaluation;

/// <summary>
/// <c>describe('pageValueEncoder')</c> of upstream's <c>evaluation.test.ts</c>. The encoder is page source here, so each case builds its value
/// in a live page and reads back the text it encodes, or the reason it refuses.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class PageValueEncoderTests
{
    /// <summary>Encodes the value <paramref name="valueSource"/> builds in the page: the text, or the reason the encoder threw.</summary>
    private static async Task<(string? Text, string? Invalid)> EncodeAsync(IEngineSession session, string valueSource)
    {
        var result = await ((IBrowserSession)session).EvaluateAsync(
            $$"""
            () => {
              const encode = ({{EngineEvaluation.PageValueEncoder}})();
              try {
                return JSON.stringify({ text: encode(({{valueSource}})) });
              } catch (cause) {
                return JSON.stringify({ invalid: cause.invalid });
              }
            }
            """,
            null,
            hasArg: false,
            CancellationToken.None
        );
        using var parsed = JsonDocument.Parse(result!.Value.GetString()!);
        var value = parsed.RootElement;
        return (
            value.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString()
                : null,
            value.TryGetProperty("invalid", out var invalid) ? invalid.GetString() : null
        );
    }

    /// <summary>Upstream's <c>roundTrip</c>: what the host decodes from the text the page encodes.</summary>
    private static async Task<JsonElement> RoundTripAsync(IEngineSession session, string valueSource)
    {
        var (text, invalid) = await EncodeAsync(session, valueSource);
        Assert.Null(invalid);
        return Decode(text!);
    }

    private static JsonElement Decode(string wire) =>
        EngineEvaluation.DecodeEvaluation("{\"ok\":true,\"value\":" + wire + "}")!.Value;

    [Theory]
    [InlineData("({ a: [1, 'b', null, true], c: { d: -1.5 } })")]
    [InlineData("'tab\\t \"quoted\" \\\\ \\u0000 \\u2028 \\ud83d\\ude00'")]
    [InlineData("[]")]
    [InlineData("({})")]
    [InlineData("""JSON.parse('{"__proto__":{"admin":true}}')""")]
    public async Task Encodes_text_that_decodes_back_to_the_value(string valueSource)
    {
        await RunAsync(string.Empty, async session =>
        {
            var expected = await ((IBrowserSession)session).EvaluateAsync(
                "() => JSON.stringify(" + valueSource + ")",
                null,
                hasArg: false,
                CancellationToken.None
            );
            var decoded = await RoundTripAsync(session, valueSource);
            using var document = JsonDocument.Parse(expected!.Value.GetString()!);
            Assert.True(JsonElement.DeepEquals(document.RootElement, decoded), decoded.GetRawText());
        });
    }

    [Fact]
    public async Task Keeps_a_lone_surrogate()
    {
        await RunAsync(string.Empty, async session =>
        {
            var (text, _) = await EncodeAsync(session, "'\\ud800'");
            Assert.Equal("\"\\ud800\"", text);
        });
    }

    [Theory]
    [InlineData("NaN", "Number.NaN", "contains a non-finite number")]
    [InlineData("a Date", "({ when: new Date(0) })", "must be JSON-safe")]
    [InlineData("a Map", "[new Map()]", "must be JSON-safe")]
    [InlineData("an object with toJSON", "new (class { toJSON() { return 1; } })()", "must be JSON-safe")]
    [InlineData("a bigint", "({ id: 1n })", "must be JSON-safe, found bigint")]
    [InlineData("a symbol", "[Symbol('x')]", "must be JSON-safe, found symbol")]
    [InlineData("an undefined member", "({ missing: undefined })", "must be JSON-safe, found undefined")]
    [InlineData("a function", "(() => 1)", "must be JSON-safe, found function")]
    public async Task Rejects(string label, string valueSource, string invalid)
    {
        Assert.NotEmpty(label);
        await RunAsync(string.Empty, async session =>
        {
            var (text, reason) = await EncodeAsync(session, valueSource);
            Assert.Null(text);
            Assert.Equal(invalid, reason);
        });
    }

    // Partial: upstream also asserts the two decoded places are one object, which a JsonElement cannot be.
    [Fact]
    public async Task Partial_rejects_a_cycle_and_keeps_a_shared_object_shared()
    {
        await RunAsync(string.Empty, async session =>
        {
            const string source = "(() => { const shared = { sku: 'a' }; return [shared, shared]; })()";
            var (text, _) = await EncodeAsync(session, source);
            Assert.Equal("[0,[[1,[\"sku\",\"a\"]],[2,1]]]", text);
            var decoded = Decode(text!);
            Assert.Equal("[{\"sku\":\"a\"},{\"sku\":\"a\"}]", decoded.GetRawText());
            var (_, cycle) = await EncodeAsync(
                session,
                "(() => { const cyclic = {}; cyclic.self = cyclic; return cyclic; })()"
            );
            Assert.Equal("contains a cycle", cycle);
        });
    }

    [Fact]
    public async Task Rejects_a_shared_result_that_would_hold_too_many_values_once_each_object_counts_at_every_place_it_appears()
    {
        await RunAsync(string.Empty, async session =>
        {
            var (text, _) = await EncodeAsync(
                session,
                "(() => { let doubled = 0; for (let level = 0; level < 40; level++) doubled = [doubled, doubled]; return doubled; })()"
            );
            var error = Assert.Throws<TestException>(() => Decode(text!));
            Assert.Equal("INVALID_ARGUMENT", error.Code);
        });
    }

    // .NET-only: the host writes a shared object at every place, so a result far under the value limit can outgrow JsonDocument.
    [Fact]
    public void Rejects_a_shared_result_too_large_to_write_out()
    {
        var zeros = string.Join(',', Enumerable.Repeat('0', 1000));
        var repeats = string.Concat(Enumerable.Repeat(",[2,1]", 70_000));
        var error = Assert.Throws<TestException>(() => Decode("[0,[[0,[" + zeros + "]]" + repeats + "]]"));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.StartsWith("evaluate result holds a shared object", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Decodes_a_result_nested_deeper_than_the_host_stack_allows_recursion()
    {
        const int depth = 20_000;
        var wire = string.Concat(Enumerable.Repeat("[1,[\"next\",", depth)) + "null" + new string(']', depth * 2);
        var node = Decode(wire);
        var levels = 0;
        for (; node.ValueKind != JsonValueKind.Null; node = node.GetProperty("next"))
        {
            levels += 1;
        }

        Assert.Equal(depth, levels);
    }

    [Fact]
    public async Task Encodes_a_null_prototype_object()
    {
        await RunAsync(string.Empty, async session =>
        {
            var decoded = await RoundTripAsync(session, "Object.assign(Object.create(null), { sku: 'a' })");
            Assert.Equal("{\"sku\":\"a\"}", decoded.GetRawText());
        });
    }

    [Fact]
    public async Task Returns_no_text_for_an_undefined_root()
    {
        await RunAsync(string.Empty, async session =>
        {
            var (text, invalid) = await EncodeAsync(session, "undefined");
            Assert.Null(text);
            Assert.Null(invalid);
        });
    }
}
