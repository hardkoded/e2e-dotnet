// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;

namespace E2E.Engine;

/// <summary>
/// How a read's JSON data crosses a JSON protocol (DevTools, WebDriver BiDi). Chromium passes a string answer with any non-ASCII character
/// in it about twice as slow as one in pure ASCII, so the page sends such JSON as base64 of its UTF-8 bytes, which is ASCII, and the engine
/// decodes them; WebKit gains a little too. Pure-ASCII JSON, which base64 only grows by a third, and every answer on Firefox, where base64 is
/// slower, stay JSON text. Port of upstream's <c>packages/dom/src/transfer.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Transfer
{
    /// <summary>
    /// Encodes <c>value</c> in the page for one protocol answer. A page that replaced the serializer or put a <c>toJSON</c> on the prototypes
    /// every value inherits gets the value back as it is, for the protocol's own structured copy. With <c>base64</c>, JSON with a non-ASCII
    /// character goes as base64 when the page's encoders are native; otherwise, and for pure-ASCII JSON, the JSON text. Self-contained, sent
    /// as source text: JSON text starts with <c>{</c>, <c>[</c>, <c>"</c>, a digit, or a literal, never with <c>b:</c>. Upstream's
    /// <c>encodeJsonTransfer</c>.
    /// </summary>
    public const string EncodeJsonTransfer = """
        function encodeJsonTransfer(value, base64) {
          let json;
          try {
            if (
              typeof JSON.stringify !== 'function' ||
              !/^function stringify\(\)\s*\{\s*\[native code\]\s*\}$/.test(Function.prototype.toString.call(JSON.stringify)) ||
              'toJSON' in Object.prototype ||
              'toJSON' in Array.prototype
            ) return value;
            json = JSON.stringify(value);
          } catch {
            // A page can also replace the intrinsics that tell its serializer apart.
            return value;
          }
          if (!base64) return json;
          try {
            // Compact JSON.stringify escapes every control character (< 0x20), so any
            // unit outside 0x20-0x7f is non-ASCII. Scanning before TextEncoder avoids
            // allocating and discarding a full UTF-8 buffer on pure-ASCII reads.
            if (!/[^\x20-\x7f]/.test(json)) return json;
            const Encoder = globalThis.TextEncoder;
            const encode = typeof Encoder === 'function' ? Encoder.prototype.encode : undefined;
            const toBase64 = typeof Uint8Array === 'function' ? Uint8Array.prototype.toBase64 : undefined;
            if (
              typeof encode === 'function' &&
              typeof toBase64 === 'function' &&
              /^function TextEncoder\(\)\s*\{\s*\[native code\]\s*\}$/.test(Function.prototype.toString.call(Encoder)) &&
              /^function encode\(\)\s*\{\s*\[native code\]\s*\}$/.test(Function.prototype.toString.call(encode)) &&
              /^function toBase64\(\)\s*\{\s*\[native code\]\s*\}$/.test(Function.prototype.toString.call(toBase64))
            ) {
              const sent = toBase64.call(encode.call(new Encoder(), json));
              if (typeof sent === 'string') return `b:${sent}`;
            }
          } catch {
            // An encoder the page broke leaves the JSON text, which needs none.
          }
          return json;
        }
        """;

    /// <summary>Whether <paramref name="browser"/> takes JSON with non-ASCII text faster as base64 (<c>encodeJsonTransfer</c>'s <c>base64</c>). Upstream's <c>prefersBase64Transfer</c>.</summary>
    public static bool PrefersBase64Transfer(BrowserName browser) => browser != BrowserName.Firefox;

    /// <summary>
    /// Decodes what <c>encodeJsonTransfer</c> answered back into the value it encoded. Unchecked: the caller holds the page's answer to no
    /// more than the page's structured answer would be held. Upstream's <c>decodeJsonTransfer</c>, for the answer that is a string.
    /// </summary>
    /// <exception cref="JsonException">The answer is JSON text that does not parse.</exception>
    public static T? DecodeJsonTransfer<T>(string answer, JsonSerializerOptions? options = null)
    {
        string json;
        if (answer.StartsWith("b:", StringComparison.Ordinal))
        {
            try
            {
                json = Encoding.UTF8.GetString(Convert.FromBase64String(answer[2..]));
            }
            catch (FormatException cause)
            {
                throw new JsonException("the page's base64 answer is not base64", cause);
            }
        }
        else
        {
            json = answer;
        }

        return JsonSerializer.Deserialize<T>(json, options);
    }

    /// <summary>The same, for an answer the protocol may have copied as structured data instead of a string. Upstream's <c>decodeJsonTransfer</c>.</summary>
    public static T? DecodeJsonTransfer<T>(JsonElement answer, JsonSerializerOptions? options = null) =>
        answer.ValueKind == JsonValueKind.String
            ? DecodeJsonTransfer<T>(answer.GetString()!, options)
            : answer.Deserialize<T>(options);
}
