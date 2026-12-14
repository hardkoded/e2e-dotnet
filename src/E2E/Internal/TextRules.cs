// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>
/// Whitespace and string matching used by locators. Exact string matches are
/// case-sensitive after whitespace is collapsed. Inexact matches are
/// case-insensitive substrings, which is how <c>exact: false</c> behaves upstream.
/// </summary>
public static partial class TextRules
{
    /// <summary>The bytes a skip reason keeps in a report (upstream cuts it to 8192 after redacting).</summary>
    internal const int MaxSkipReasonBytes = 8192;

    /// <summary>
    /// Matches normalized text against a pattern (upstream's <c>matchesText</c>): a string is compared exactly, or as a case-insensitive
    /// substring when <paramref name="exact"/> is false; a regular expression tests the normalized text.
    /// </summary>
    public static bool MatchesText(string actual, TextMatch expected, bool exact = true)
    {
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(expected);
        var subject = Normalize(actual);
        if (expected.Pattern is not null)
        {
            return expected.Pattern.IsMatch(subject);
        }

        var text = Normalize(expected.Text ?? "");
        return exact
            ? string.Equals(subject, text, StringComparison.Ordinal)
            : subject.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// App text as one line, as upstream's <c>collapseText</c> reads it: whitespace collapsed, and a control
    /// character becomes U+FFFD, so app text cannot put it in a prompt.
    /// </summary>
    public static string Collapse(string text) =>
        string.Concat(Normalize(text).Select(character => char.IsControl(character) ? '�' : character));

    public static string Normalize(string text)
    {
        // Most node labels already use single ASCII spaces: trimming alone is the whole normalization, and
        // splitting and joining them would only allocate (upstream's `normalizeText` fast path).
        var previousWasWhitespace = false;
        foreach (var character in text)
        {
            if (!char.IsWhiteSpace(character))
            {
                previousWasWhitespace = false;
                continue;
            }

            if (previousWasWhitespace || character != ' ')
            {
                var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                return string.Join(' ', parts).Trim();
            }

            previousWasWhitespace = true;
        }

        return text.Trim();
    }

    public static bool Matches(string? actual, string expected, bool exact)
    {
        if (actual is null)
        {
            return false;
        }

        var left = Normalize(actual);
        var right = Normalize(expected);
        if (exact)
        {
            return string.Equals(left, right, StringComparison.Ordinal);
        }

        return left.Contains(right, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The text matcher rule. A pattern is tested anywhere in the subject in both modes. A string
    /// equals, or is contained by, the subject, folding case when <paramref name="ignoreCase"/> is true.
    /// <paramref name="normalize"/> collapses whitespace on both sides first.
    /// </summary>
    public static bool Compare(string actual, TextMatch expected, bool contains, bool normalize, bool? ignoreCase) =>
        CompileTextMatcher(expected, contains, normalize, ignoreCase)(actual);

    /// <summary>
    /// Upstream's <c>compileTextMatcher</c>: <see cref="Compare"/> compiled once for a pattern that is tested against many strings
    /// (every node of a tree): the pattern side is normalized here, not on every call.
    /// </summary>
    public static Func<string, bool> CompileTextMatcher(
        TextMatch expected,
        bool contains,
        bool normalize,
        bool? ignoreCase
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        Func<string, string> read = normalize ? Normalize : static text => text;
        if (expected.Pattern is { } pattern)
        {
            // The caller's Regex is the compiled pattern, reused for every candidate (upstream's `compilePattern`,
            // which caches one test per wire pattern so a query compiles it once). A .NET Regex carries no global
            // or sticky state, so IsMatch starts at the beginning for every candidate, and an invalid source has
            // already failed when the caller constructed the Regex, before any candidate is tested.
            return actual => pattern.IsMatch(read(actual));
        }

        var text = read(expected.Text ?? "");
        var comparison = ignoreCase == true ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return contains
            ? actual => read(actual).Contains(text, comparison)
            : actual => string.Equals(read(actual), text, comparison);
    }

    /// <summary>
    /// Upstream's <c>compileTextMatcher</c> with its default comparison, which reads as <see cref="MatchesText"/> does: whitespace
    /// normalized, a string compared whole, or as a case-insensitive substring when <paramref name="exact"/> is false.
    /// </summary>
    public static Func<string, bool> CompileTextMatcher(TextMatch expected, bool exact = true)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return exact
            ? CompileTextMatcher(expected, contains: false, normalize: true, ignoreCase: null)
            : CompileTextMatcher(expected, contains: true, normalize: true, ignoreCase: true);
    }

    /// <summary>
    /// Caps prose at <paramref name="maxChars"/>, marking the cut with an ellipsis. A cut never splits a surrogate pair.
    /// </summary>
    public static string Bound(string text, int maxChars)
    {
        if (text.Length <= maxChars)
        {
            return text;
        }

        var end = maxChars - 1;
        if (end > 0 && char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return text[..end] + "…";
    }

    /// <summary>
    /// Upstream's <c>boundIsAmbiguous</c>: whether <c>Bound(text, maxChars)</c> could equal what <see cref="Bound"/> makes of a different
    /// text: it cuts <paramref name="text"/>, or <paramref name="text"/> already ends like a cut.
    /// </summary>
    public static bool BoundIsAmbiguous(string text, int maxChars) =>
        text.Length > maxChars || (text.Length >= maxChars - 1 && text.EndsWith('…'));

    /// <summary>
    /// Upstream's <c>sanitizeText</c> (<c>internal/errors.ts</c>): strips ANSI escape sequences, then every C0 and C1
    /// control character except tab and newline becomes U+FFFD. Libraries color their own messages; left in, the color codes
    /// reach a report as literal text.
    /// </summary>
    public static string SanitizeText(string text) =>
        ControlCharacters().Replace(AnsiSequences().Replace(text, ""), "�");

    /// <summary>
    /// Upstream's <c>sanitizeRecordedText</c> (<c>internal/errors.ts</c>): <see cref="SanitizeText"/> that keeps <c>\r\n</c> line breaks, for
    /// text the run records (serialized errors and skip reasons). A lone <c>\r</c> still becomes U+FFFD, since on a terminal it rewinds the
    /// line and the text after it overwrites the text before.
    /// </summary>
    public static string SanitizeRecordedText(string text) =>
        RecordedControlCharacters().Replace(AnsiSequences().Replace(text, ""), "�");

    /// <summary>
    /// Upstream's <c>recordedText</c> (<c>internal/errors.ts</c>): text the run records, in the one order that keeps a value out of it. Redact,
    /// strip terminal controls, redact again, then bound. Stripping can join the halves of a value an escape split, so the second redaction
    /// catches it; the first still catches a value the strip itself would mangle. A caller that records raw text goes through here rather than
    /// spelling the order itself.
    /// </summary>
    public static string RecordedText(string text, Func<string, string> redact, int? maxBytes = null)
    {
        var recorded = redact(SanitizeRecordedText(redact(text)));
        return maxBytes is { } max ? TruncateUtf8(recorded, max) : recorded;
    }

    /// <summary>Upstream's <c>truncateUtf8</c>: cuts the text so its UTF-8 encoding fits <paramref name="maxBytes"/>, never inside a character.</summary>
    public static string TruncateUtf8(string text, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
        {
            return text;
        }

        var bytes = 0;
        var end = 0;
        while (end < text.Length)
        {
            // A surrogate pair is one character: the cut never lands between its halves.
            var width =
                char.IsHighSurrogate(text[end]) && end + 1 < text.Length && char.IsLowSurrogate(text[end + 1]) ? 2 : 1;
            var size = Encoding.UTF8.GetByteCount(text.AsSpan(end, width));
            if (bytes + size > maxBytes)
            {
                break;
            }

            bytes += size;
            end += width;
        }

        return text[..end];
    }

    /// <summary>
    /// Upstream's <c>withHint</c>: appends a remedy to a message, as a clause after a one-line message and on its own line after a
    /// multi-line one, so the hint never dangles off a sentence that already ended.
    /// </summary>
    public static string WithHint(string message, string hint)
    {
        if (hint.Length == 0)
        {
            return message;
        }

        var text = message.TrimEnd();
        return text + (text.Contains('\n', StringComparison.Ordinal) ? "\n" : "; ") + hint;
    }

    [GeneratedRegex(
        "\\u001B\\[[0-?]*[ -/]*[@-~]|\\u001B\\][^\\u0007\\u001B]*(?:\\u0007|\\u001B\\\\)|\\u009B[0-?]*[ -/]*[@-~]|\\u001B[@-Z\\\\-_]"
    )]
    private static partial Regex AnsiSequences();

    [GeneratedRegex("[\\u0000-\\u0008\\u000b-\\u001f\\u007f-\\u009f]")]
    private static partial Regex ControlCharacters();

    // C0/C1 control characters except tab, newline, and a carriage return that starts a \r\n.
    [GeneratedRegex("[\\u0000-\\u0008\\u000b\\u000c\\u000e-\\u001f\\u007f-\\u009f]|\\r(?!\\n)")]
    private static partial Regex RecordedControlCharacters();
}
