// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using Jint;
using Codec = global::E2E.Engine.Transfer;

namespace E2E.Tests.Transfer;

/// <summary>.NET-only helpers shared by the two classes of upstream's <c>transfer.test.ts</c>: its <c>VALUE</c>, <c>browserEncoded</c>, and <c>encodeInRealm</c>.</summary>
internal static class TransferValues
{
    /// <summary>Upstream's <c>VALUE</c>, as JSON text.</summary>
    public const string ValueJson = """
        {"nodes":[{"role":"button","name":"Zażółć gęślą jaźń 🙂 日本語 \"quoted\" \\ back\nslash"}],"ids":["n1"],"truncated":false,"href":"https://example.com/?q=ä"}
        """;

    /// <summary>Base64 of the UTF-8 JSON, as a browser's <c>encodeJsonTransfer</c> answers it. Upstream's <c>browserEncoded</c>.</summary>
    public static string BrowserEncoded(string json) => "b:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

    /// <summary>
    /// Runs the encoder's source in a fresh realm, as an engine sends it to a page, after <paramref name="patch"/> runs there as the page's
    /// own script. A realm without a native <c>TextEncoder</c> takes the JSON-text path: the base64 path runs only in a browser, which the
    /// web engine's integration tests cover. Upstream's <c>encodeInRealm</c>; the answer is its JSON text, and null when the realm answered
    /// the value as it is (the realm's own object, which has no text).
    /// </summary>
    public static string? EncodeInRealm(string json, bool base64, string patch = "") =>
        EncodeInRealm(json, base64, patch, out _);

    /// <summary>The same, and whether the answer is the very object the realm encoded (<c>toBe(VALUE)</c>).</summary>
    public static string? EncodeInRealm(string json, bool base64, string patch, out bool sameObject)
    {
        using var realm = new Jint.Engine();
        realm.Execute(patch);
        realm.Execute($"globalThis.encode = {Codec.EncodeJsonTransfer};");
        realm.Execute(
            $"globalThis.input = JSON.parse({JsonSerializer.Serialize(json)}); globalThis.sent = encode(input, {(base64 ? "true" : "false")});"
        );
        sameObject = realm.Evaluate("sent === input").AsBoolean();
        return realm.Evaluate("typeof sent === 'string'").AsBoolean() ? realm.Evaluate("sent").AsString() : null;
    }
}
