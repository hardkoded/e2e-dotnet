// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Globalization;
using System.Text.Encodings.Web;

namespace E2E.Internal;

/// <summary>
/// .NET-only: an encoder that escapes a lone surrogate of a string, which a JavaScript string may hold, as upstream's
/// <c>JSON.stringify</c> does. The built-in encoders write U+FFFD instead. Everything else goes to <paramref name="inner"/>.
/// A <c>JsonElement</c> that holds one is read before it reaches an encoder, so it also needs <see cref="LoneSurrogateJsonElementConverter"/>.
/// </summary>
internal sealed class LoneSurrogateJavaScriptEncoder(JavaScriptEncoder inner) : JavaScriptEncoder
{
    private const int EscapeLength = 6;

    public static LoneSurrogateJavaScriptEncoder Escaping { get; } = new(JavaScriptEncoder.Default);

    public static LoneSurrogateJavaScriptEncoder Relaxed { get; } = new(JavaScriptEncoder.UnsafeRelaxedJsonEscaping);

    public override int MaxOutputCharactersPerInputCharacter => inner.MaxOutputCharactersPerInputCharacter;

    public override bool WillEncode(int unicodeScalar) => inner.WillEncode(unicodeScalar);

    public override unsafe int FindFirstCharacterToEncode(char* text, int textLength)
    {
        var lone = IndexOfLoneSurrogate(new ReadOnlySpan<char>(text, textLength));
        var first = inner.FindFirstCharacterToEncode(text, lone < 0 ? textLength : lone);
        return first < 0 ? lone : first;
    }

    public override unsafe bool TryEncodeUnicodeScalar(
        int unicodeScalar,
        char* buffer,
        int bufferLength,
        out int numberOfCharactersWritten
    ) => inner.TryEncodeUnicodeScalar(unicodeScalar, buffer, bufferLength, out numberOfCharactersWritten);

    public override OperationStatus Encode(
        ReadOnlySpan<char> source,
        Span<char> destination,
        out int charsConsumed,
        out int charsWritten,
        bool isFinalBlock = true
    )
    {
        charsConsumed = 0;
        charsWritten = 0;
        while (true)
        {
            var rest = source[charsConsumed..];
            var lone = IndexOfLoneSurrogate(rest);
            // A high surrogate that ends a block that is not the last may be the first half of a pair: inner waits for the rest.
            if (!isFinalBlock && lone == rest.Length - 1 && char.IsHighSurrogate(rest[lone]))
            {
                lone = -1;
            }

            var status = inner.Encode(
                lone < 0 ? rest : rest[..lone],
                destination[charsWritten..],
                out var consumed,
                out var written,
                lone >= 0 || isFinalBlock
            );
            charsConsumed += consumed;
            charsWritten += written;
            if (status is not OperationStatus.Done || lone < 0)
            {
                return status;
            }

            if (destination.Length - charsWritten < EscapeLength)
            {
                return OperationStatus.DestinationTooSmall;
            }

            var target = destination[charsWritten..];
            "\\u".CopyTo(target);
            ((int)source[charsConsumed]).TryFormat(target[2..], out _, "x4", CultureInfo.InvariantCulture);
            charsConsumed++;
            charsWritten += EscapeLength;
        }
    }

    /// <summary>Whether <paramref name="json"/> escapes a surrogate code unit that is not half of a pair.</summary>
    public static bool HoldsLoneSurrogateEscape(string json)
    {
        for (var i = json.IndexOf('\\', StringComparison.Ordinal); i >= 0 && i + 1 < json.Length; )
        {
            var next = i + 2;
            if (TryReadEscape(json, i, out var unit) && char.IsSurrogate(unit))
            {
                if (
                    !char.IsHighSurrogate(unit)
                    || !TryReadEscape(json, i + EscapeLength, out var low)
                    || !char.IsLowSurrogate(low)
                )
                {
                    return true;
                }

                next = i + (2 * EscapeLength);
            }

            i = next < json.Length ? json.IndexOf('\\', next) : -1;
        }

        return false;
    }

    private static bool TryReadEscape(string json, int at, out char unit)
    {
        unit = default;
        if (at + EscapeLength > json.Length || json[at] != '\\' || json[at + 1] != 'u')
        {
            return false;
        }

        if (
            !ushort.TryParse(
                json.AsSpan(at + 2, 4),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out var code
            )
        )
        {
            return false;
        }

        unit = (char)code;
        return true;
    }

    internal static int IndexOfLoneSurrogate(ReadOnlySpan<char> text)
    {
        var start = text.IndexOfAnyInRange('\ud800', '\udfff');
        if (start < 0)
        {
            return -1;
        }

        for (var i = start; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i]))
            {
                continue;
            }

            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }

            return i;
        }

        return -1;
    }
}
