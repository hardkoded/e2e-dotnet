// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.Internal;

/// <summary>
/// .NET-only: JavaScript's <c>String.prototype.normalize</c>, which leaves a lone surrogate and U+FFFE in place where
/// <see cref="string.Normalize(NormalizationForm)"/> throws.
/// </summary>
internal static class JavaScriptNormalize
{
    /// <summary><paramref name="text"/> in <paramref name="form"/>, each run between the refused characters normalized on its own.</summary>
    public static string Normalize(string text, NormalizationForm form)
    {
        var refused = IndexOfRefused(text);
        if (refused < 0)
        {
            return text.Normalize(form);
        }

        // Neither composes with anything, so the text normalizes in the pieces around them.
        var result = new StringBuilder(text.Length);
        var rest = text.AsSpan();
        while (refused >= 0)
        {
            result.Append(rest[..refused].ToString().Normalize(form)).Append(rest[refused]);
            rest = rest[(refused + 1)..];
            refused = IndexOfRefused(rest);
        }

        return result.Append(rest.ToString().Normalize(form)).ToString();
    }

    private static int IndexOfRefused(ReadOnlySpan<char> text)
    {
        var lone = LoneSurrogateJavaScriptEncoder.IndexOfLoneSurrogate(text);
        var noncharacter = text.IndexOf('\uFFFE');
        return lone < 0 || (noncharacter >= 0 && noncharacter < lone) ? noncharacter : lone;
    }
}
