// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.Internal;

/// <summary>
/// .NET-only: writes a <see cref="JsonElement"/> that holds a lone surrogate, which a JavaScript string may hold and
/// <c>System.Text.Json</c> refuses to write, by copying its JSON text, as upstream's <c>JSON.stringify</c> passes such a string through.
/// </summary>
internal sealed class LoneSurrogateJsonElementConverter : JsonConverter<JsonElement>
{
    public override JsonElement Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonElement.ParseValue(ref reader);

    public override void Write(Utf8JsonWriter writer, JsonElement value, JsonSerializerOptions options)
    {
        if (value.ValueKind is not JsonValueKind.Undefined && HoldsSurrogateEscape(value.GetRawText()))
        {
            // Validated: a document parsed with comments or trailing commas allowed keeps them in its text.
            writer.WriteRawValue(value.GetRawText());
            return;
        }

        value.WriteTo(writer);
    }

    /// <summary>Whether <paramref name="json"/> escapes a surrogate code unit, paired or not.</summary>
    public static bool HoldsSurrogateEscape(string json) => json.Contains("\\ud", StringComparison.OrdinalIgnoreCase);
}
