// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;

namespace E2E.Electron;

/// <summary>.NET-only: JavaScript's <c>JSON.stringify</c> of a string, which upstream's messages use to quote a key, a URL, or a title.</summary>
internal static class JsonQuote
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The text in double quotes, escaping only what <c>JSON.stringify</c> escapes.</summary>
    public static string Of(string text) => JsonSerializer.Serialize(text, s_options);
}
