// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Codec = global::E2E.Engine.Transfer;

namespace E2E.Tests.Transfer;

/// <summary>Upstream's <c>describe('encodeJsonTransfer')</c> of <c>packages/dom/tests/unit/transfer.test.ts</c>.</summary>
public sealed class EncodeJsonTransferTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Answers_JSON_text_with_no_native_base64_encoder(bool base64)
    {
        var sent = TransferValues.EncodeInRealm(TransferValues.ValueJson, base64);
        Assert.NotNull(sent);
        using var expected = JsonDocument.Parse(TransferValues.ValueJson);
        using var actual = JsonDocument.Parse(Codec.DecodeJsonTransfer<JsonElement>(sent).ToString());
        Assert.Equal(expected.RootElement.ToString(), actual.RootElement.ToString());
        Assert.False(sent.StartsWith("b:", StringComparison.Ordinal));
    }

    public static TheoryData<string, string> Patches =>
        new()
        {
            { "JSON.stringify is replaced", "JSON.stringify = () => \"{}\";" },
            { "JSON.stringify is a bound function", "JSON.stringify = (() => \"{}\").bind(null);" },
            {
                "Object.prototype has toJSON",
                "Object.defineProperty(Object.prototype, \"toJSON\", { value: () => \"x\", configurable: true });"
            },
            {
                "Array.prototype has toJSON",
                "Object.defineProperty(Array.prototype, \"toJSON\", { value: () => \"x\", configurable: true });"
            },
            {
                "Function.prototype.toString throws",
                "Function.prototype.toString = () => { throw new Error(\"no\"); };"
            },
        };

    [Theory]
    [MemberData(nameof(Patches))]
    public void Answers_the_value_as_it_is_when_the_page_changes_its_serializer(string label, string patch)
    {
        GC.KeepAlive(label);
        Assert.Null(TransferValues.EncodeInRealm(TransferValues.ValueJson, true, patch, out var sameObject));
        Assert.True(sameObject);
    }
}
