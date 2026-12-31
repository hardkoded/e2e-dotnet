// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.Internal;

/// <summary>
/// .NET-only: reads a string value that holds a lone surrogate. A page's string may hold one
/// and <c>System.Text.Json</c> refuses to read it, where upstream's <c>JSON.parse</c> reads it.
/// </summary>
internal sealed class LoneSurrogateStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType is not JsonTokenType.String)
        {
            throw new JsonException("The JSON value is not a string.");
        }

        return ReadString(ref reader);
    }

    /// <summary>The string or property name the reader is on, a lone surrogate included.</summary>
    internal static string ReadString(ref Utf8JsonReader reader)
    {
        try
        {
            return reader.GetString()!;
        }
        catch (InvalidOperationException)
        {
            // A lone surrogate escape, such as the six characters backslash-u-d-8-0-0: unescape the raw text by hand.
            return Unescape(
                reader.HasValueSequence
                    ? Encoding.UTF8.GetString(reader.ValueSequence)
                    : Encoding.UTF8.GetString(reader.ValueSpan)
            );
        }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);

    internal static string Unescape(string raw)
    {
        var text = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] != '\\' || i + 1 >= raw.Length)
            {
                text.Append(raw[i]);
                continue;
            }

            var next = raw[++i];
            switch (next)
            {
                case 'b':
                    text.Append('\b');
                    break;
                case 'f':
                    text.Append('\f');
                    break;
                case 'n':
                    text.Append('\n');
                    break;
                case 'r':
                    text.Append('\r');
                    break;
                case 't':
                    text.Append('\t');
                    break;
                case 'u'
                    when i + 4 < raw.Length
                        && int.TryParse(
                            raw.AsSpan(i + 1, 4),
                            NumberStyles.AllowHexSpecifier,
                            CultureInfo.InvariantCulture,
                            out var code
                        ):
                    text.Append((char)code);
                    i += 4;
                    break;
                default:
                    text.Append(next);
                    break;
            }
        }

        return text.ToString();
    }
}
