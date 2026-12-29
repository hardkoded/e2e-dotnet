// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace E2E.MobileExperimental;

internal static partial class SelectorChains
{
    /// <summary>The largest code point, which a <c>u</c> pattern reads as one character.</summary>
    private const int MaxCodePoint = 0x10FFFF;

    private const int AstralStart = 0x10000;

    /// <summary>ECMAScript's <c>\d</c> and <c>\D</c>.</summary>
    private static readonly (int Lo, int Hi)[] s_digit = [(0x30, 0x39)];

    /// <summary>ECMAScript's <c>\w</c>, which is ASCII alone.</summary>
    private static readonly (int Lo, int Hi)[] s_wordAscii = [(0x30, 0x39), (0x41, 0x5A), (0x5F, 0x5F), (0x61, 0x7A)];

    /// <summary>The <c>\w</c> of <c>iu</c>, where the long s and the Kelvin sign fold to s and k.</summary>
    private static readonly (int Lo, int Hi)[] s_wordFolded =
    [
        (0x30, 0x39),
        (0x41, 0x5A),
        (0x5F, 0x5F),
        (0x61, 0x7A),
        (0x17F, 0x17F),
        (0x212A, 0x212A),
    ];

    /// <summary>ECMAScript's <c>\s</c>, its white space and line terminators.</summary>
    private static readonly (int Lo, int Hi)[] s_space =
    [
        (0x09, 0x0D),
        (0x20, 0x20),
        (0xA0, 0xA0),
        (0x1680, 0x1680),
        (0x2000, 0x200A),
        (0x2028, 0x2029),
        (0x202F, 0x202F),
        (0x205F, 0x205F),
        (0x3000, 0x3000),
        (0xFEFF, 0xFEFF),
    ];

    /// <summary>
    /// .NET-only: a JavaScript pattern's source as a .NET one. The port writes out what .NET reads differently:
    /// <c>\d</c>, <c>\w</c> and <c>\b</c> are ECMAScript's, <c>\s</c> is its white space, <c>.</c> stops at
    /// every line terminator, <c>$</c> does not match before a final newline, <c>i</c> folds as JavaScript does,
    /// and <c>u</c> reads code points, so <c>.</c>, a class, and <c>\u{…}</c> take a whole one.
    /// </summary>
    private static string FromJavaScript(string pattern, string flags)
    {
        var multiline = flags.Contains('m', StringComparison.Ordinal);
        var dotAll = flags.Contains('s', StringComparison.Ordinal);
        var ignoreCase = flags.Contains('i', StringComparison.Ordinal);
        var unicode = flags.Contains('u', StringComparison.Ordinal);
        var word = ignoreCase && unicode ? s_wordFolded : s_wordAscii;
        var groups = CaptureCount(pattern);

        var translated = new StringBuilder(pattern.Length + 16);
        for (var at = 0; at < pattern.Length; at++)
        {
            var c = pattern[at];
            if (c == '\\' && at + 1 < pattern.Length)
            {
                var escaped = pattern[at + 1];
                if (char.IsAsciiDigit(escaped))
                {
                    translated.Append(DecimalEscape(pattern, ref at, unicode, groups));
                    continue;
                }

                if (unicode && escaped == 'u' && at + 2 < pattern.Length && pattern[at + 2] == '{')
                {
                    var braced = BracedValue(pattern, ref at);
                    translated.Append(Literal(braced, ignoreCase, unicode));
                    continue;
                }

                if (SetOf(escaped, word, unicode) is { } set)
                {
                    at++;
                    translated.Append(EmitPositive(set, unicode));
                    continue;
                }

                if (escaped == 'b')
                {
                    at++;
                    Reject(pattern, at + 1);
                    translated.Append(WordBoundary(word, positive: true));
                    continue;
                }

                if (escaped == 'B')
                {
                    at++;
                    Reject(pattern, at + 1);
                    translated.Append(WordBoundary(word, positive: false));
                    continue;
                }

                var escape = EscapeAt(pattern, ref at, unicode);
                translated.Append(
                    ignoreCase ? EmitPositive(Folded(escape.Point, escape.Point, unicode), unicode) : escape.Source
                );
                continue;
            }

            if (c == '[')
            {
                translated.Append(
                    ClassAt(pattern, ref at, unicode, ignoreCase, word)
                        ?? throw new ArgumentException("the pattern ends inside a [] class")
                );
                continue;
            }

            if (unicode && char.IsHighSurrogate(c) && at + 1 < pattern.Length && char.IsLowSurrogate(pattern[at + 1]))
            {
                at++;
                translated.Append(Literal(char.ConvertToUtf32(c, pattern[at]), ignoreCase, unicode));
                continue;
            }

            if (c == '{' && QuantifierAt(pattern, at))
            {
                var close = pattern.IndexOf('}', at + 1);
                if (close > 0)
                {
                    translated.Append(pattern, at, close - at + 1);
                    at = close;
                    continue;
                }
            }

            if ((c == '^' || c == '$') && QuantifierAt(pattern, at + 1))
            {
                throw new ArgumentException("an anchor takes no quantifier");
            }

            translated.Append(
                c switch
                {
                    '.' when dotAll => AnyCodePoint(unicode),
                    '.' => NotLineTerminator(unicode),
                    '$' when multiline => @"(?=[\n\r\u2028\u2029]|\z)",
                    '$' => @"\z",
                    '^' when multiline => @"(?<=\A|[\n\r\u2028\u2029])",
                    '^' => "^",
                    '(' or ')' or '{' or '}' or '|' or '*' or '+' or '?' => c.ToString(),
                    '\\' => throw new ArgumentException("the pattern ends with a \\"),
                    _ => Literal(c, ignoreCase, unicode),
                }
            );
        }

        return translated.ToString();
    }

    /// <summary>The capturing groups of <paramref name="pattern"/>, which decide whether <c>\1</c> is a backreference.</summary>
    private static int CaptureCount(string pattern)
    {
        var count = 0;
        for (var at = 0; at < pattern.Length; at++)
        {
            switch (pattern[at])
            {
                case '\\':
                    at++;
                    break;
                case '[':
                    at++;
                    if (at < pattern.Length && pattern[at] == '^')
                    {
                        at++;
                    }

                    while (at < pattern.Length && pattern[at] != ']')
                    {
                        at += pattern[at] == '\\' ? 2 : 1;
                    }

                    break;
                case '(' when at + 1 >= pattern.Length || pattern[at + 1] != '?':
                case '(' when at + 3 < pattern.Length && pattern[at + 2] == '<' && pattern[at + 3] is not ('=' or '!'):
                    count++;
                    break;
            }
        }

        return count;
    }

    /// <summary>
    /// The character a <c>\</c> escape means, with its .NET source. A <c>\x</c> or <c>\u</c> whose digits are
    /// short or not hex, a <c>\c</c> without a letter, and a letter JavaScript gives no meaning are themselves,
    /// where .NET refuses them or reads <c>\z</c>, <c>\A</c> or <c>\p</c> as more.
    /// </summary>
    private static (string Source, int Point) EscapeAt(string pattern, ref int at, bool unicode)
    {
        var escaped = pattern[at + 1];
        var digits = escaped switch
        {
            'x' => 2,
            'u' => 4,
            _ => 0,
        };
        if (
            digits > 0
            && at + 1 + digits < pattern.Length
            && pattern.Skip(at + 2).Take(digits).All(char.IsAsciiHexDigit)
        )
        {
            var whole = pattern.Substring(at, digits + 2);
            var value = int.Parse(pattern.AsSpan(at + 2, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            at += digits + 1;
            return (whole, value);
        }

        if (escaped == 'c')
        {
            if (at + 2 < pattern.Length && char.IsAsciiLetter(pattern[at + 2]))
            {
                var control = pattern[at + 2];
                at += 2;
                return ($@"\c{control}", char.ToUpperInvariant(control) - 'A' + 1);
            }

            if (!unicode)
            {
                return (@"\\", '\\');
            }
        }

        at++;
        if (unicode && !UnicodeEscape(escaped))
        {
            throw new ArgumentException($@"\{escaped} is not an escape that u reads");
        }

        if (
            !unicode
            && (char.IsAsciiLetter(escaped) || escaped == '_')
            && !"bBfknrtv".Contains(escaped, StringComparison.Ordinal)
        )
        {
            return (escaped.ToString(), escaped);
        }

        var point = escaped switch
        {
            'n' => 0x0A,
            'r' => 0x0D,
            't' => 0x09,
            'f' => 0x0C,
            'v' => 0x0B,
            'b' => 0x08,
            _ => (int)escaped,
        };
        return ($"\\{escaped}", point);
    }

    /// <summary>The escapes a <c>u</c> pattern accepts after a <c>\</c>; every other one is a syntax error.</summary>
    private static bool UnicodeEscape(char escaped) =>
        char.IsAsciiLetter(escaped)
            ? "nrtfvpPk".Contains(escaped, StringComparison.Ordinal)
            : @"^$\.*+?()[]{}|/".Contains(escaped, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="at"/> starts a quantifier, which an assertion takes none of.</summary>
    private static bool QuantifierAt(string pattern, int at) =>
        at < pattern.Length
        && (
            pattern[at] is '*' or '+' or '?'
            || (pattern[at] == '{' && at + 1 < pattern.Length && char.IsAsciiDigit(pattern[at + 1]))
        );

    private static void Reject(string pattern, int at)
    {
        if (QuantifierAt(pattern, at))
        {
            throw new ArgumentException("an assertion takes no quantifier");
        }
    }

    /// <summary>A <c>\</c> digit escape outside a class, where it is a backreference only when the group exists.</summary>
    private static string DecimalEscape(string pattern, ref int at, bool unicode, int groups)
    {
        var start = at + 1;
        var end = start;
        while (end < pattern.Length && char.IsAsciiDigit(pattern[end]))
        {
            end++;
        }

        var digits = pattern[start..end];
        var value = digits.Length > 7 ? int.MaxValue : int.Parse(digits, CultureInfo.InvariantCulture);
        if (digits[0] != '0' && value <= groups)
        {
            at = end - 1;
            return "\\" + digits;
        }

        // Without u a decimal escape past the last group is a legacy octal escape or the digit itself.
        if (unicode)
        {
            if (digits == "0")
            {
                at = start;
                return @"\u0000";
            }

            throw new ArgumentException($@"\{digits} is not a backreference, and u reads it as no escape");
        }

        if (digits[0] is '8' or '9')
        {
            at = start;
            return digits[0].ToString();
        }

        var limit = digits[0] <= '3' ? 3 : 2;
        var taken = 0;
        var octal = 0;
        while (taken < limit && taken < digits.Length && digits[taken] is >= '0' and <= '7')
        {
            octal = (octal * 8) + (digits[taken] - '0');
            taken++;
        }

        at = start + taken - 1;
        return $@"\u{octal:X4}";
    }

    /// <summary>The code point of a <c>\u{…}</c> escape, which only <c>u</c> reads.</summary>
    private static int BracedValue(string pattern, ref int at)
    {
        var close = pattern.IndexOf('}', at + 3);
        var hex = close < 0 ? "" : pattern[(at + 3)..close];
        if (hex.Length is < 1 or > 6 || !hex.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException($@"\u{{{hex}}} is not a code point");
        }

        var value = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (value > MaxCodePoint)
        {
            throw new ArgumentException($@"\u{{{hex}}} is not a code point");
        }

        at = close;
        return value;
    }

    /// <summary>The set of a class escape, or <c>null</c> when <paramref name="escaped"/> is not one.</summary>
    private static (int Lo, int Hi)[]? SetOf(char escaped, (int Lo, int Hi)[] word, bool unicode) =>
        escaped switch
        {
            'd' => s_digit,
            'D' => Complement(s_digit, unicode),
            'w' => word,
            'W' => Complement(word, unicode),
            's' => s_space,
            'S' => Complement(s_space, unicode),
            _ => null,
        };

    private static string WordBoundary((int Lo, int Hi)[] word, bool positive)
    {
        var inside = "[" + ClassBody(word) + "]";
        return positive
            ? $"(?:(?<={inside})(?!{inside})|(?<!{inside})(?={inside}))"
            : $"(?:(?<={inside})(?={inside})|(?<!{inside})(?!{inside}))";
    }

    /// <summary>
    /// The class that opens at <paramref name="at"/>, which is left on its <c>]</c>, or <c>null</c> when it never
    /// closes. Its escapes and its members are read into one set of code points, and its case is folded here.
    /// </summary>
    private static string? ClassAt(string pattern, ref int at, bool unicode, bool ignoreCase, (int Lo, int Hi)[] word)
    {
        var ranges = new List<(int Lo, int Hi)>();
        var next = at + 1;
        var negated = next < pattern.Length && pattern[next] == '^';
        if (negated)
        {
            next++;
        }

        void Add(int lo, int hi)
        {
            foreach (var range in ignoreCase ? Folded(lo, hi, unicode) : [(lo, hi)])
            {
                ranges.Add(range);
            }
        }

        // A class escape's set is already case-complete, so it is taken as it is where a member is folded.
        void AddSet((int Lo, int Hi)[] set, int? point)
        {
            if (point is { } value)
            {
                Add(value, value);
            }
            else
            {
                ranges.AddRange(set);
            }
        }

        ((int Lo, int Hi)[] Set, int? Point) Atom()
        {
            var c = pattern[next];
            if (c != '\\' || next + 1 >= pattern.Length)
            {
                next++;
                if (unicode && char.IsHighSurrogate(c) && next < pattern.Length && char.IsLowSurrogate(pattern[next]))
                {
                    var pair = char.ConvertToUtf32(c, pattern[next++]);
                    return ([], pair);
                }

                return ([], c);
            }

            var escaped = pattern[next + 1];
            if (char.IsAsciiDigit(escaped))
            {
                var (taken, point) = Octal(pattern.AsSpan(next + 1));
                next += 1 + taken;
                return ([], point);
            }

            if (unicode && escaped == 'u' && next + 2 < pattern.Length && pattern[next + 2] == '{')
            {
                var value = BracedValue(pattern, ref next);
                next++;
                return ([], value);
            }

            if (SetOf(escaped, word, unicode) is { } set)
            {
                next += 2;
                return (set, null);
            }

            if (escaped == '-')
            {
                next += 2;
                return ([], 0x2D);
            }

            // Without u, a class reads \c and a digit or _ as a control character too.
            if (
                escaped == 'c'
                && !unicode
                && next + 2 < pattern.Length
                && (char.IsAsciiDigit(pattern[next + 2]) || pattern[next + 2] == '_')
            )
            {
                var control = pattern[next + 2] % 32;
                next += 3;
                return ([], control);
            }

            // In a class \b is a backspace, and \B is the letter.
            if (escaped == 'b')
            {
                next += 2;
                return ([], 0x08);
            }

            if (escaped == 'B' && !unicode)
            {
                next += 2;
                return ([], 'B');
            }

            var escape = EscapeAt(pattern, ref next, unicode);
            next++;
            return ([], escape.Point);
        }

        while (next < pattern.Length && pattern[next] != ']')
        {
            var first = Atom();
            if (next + 1 >= pattern.Length || pattern[next] != '-' || pattern[next + 1] == ']')
            {
                AddSet(first.Set, first.Point);
                continue;
            }

            // A '-' beside a class escape is its two ends and the hyphen, which only a pattern without u allows.
            if (first.Point is not { } lo)
            {
                if (unicode)
                {
                    throw new ArgumentException($"{pattern[at..(next + 1)]} is not a class that u reads");
                }

                AddSet(first.Set, first.Point);
                Add(0x2D, 0x2D);
                next++;
                var last = Atom();
                AddSet(last.Set, last.Point);
                continue;
            }

            next++;
            var second = Atom();
            if (second.Point is { } hi)
            {
                if (lo > hi)
                {
                    throw new ArgumentException($"{pattern[at..(next)]} is a range out of order");
                }

                Add(lo, hi);
                continue;
            }

            if (unicode)
            {
                throw new ArgumentException($"{pattern[at..(next + 1)]} is not a class that u reads");
            }

            Add(lo, lo);
            Add(0x2D, 0x2D);
            AddSet(second.Set, second.Point);
        }

        if (next >= pattern.Length)
        {
            return null;
        }

        at = next;
        var positive = EmitPositive(ranges, unicode);
        return negated ? Negation(positive, unicode) : positive;
    }

    /// <summary>The one or two digits a <c>\</c> digit escape is inside a class, where it is never a backreference.</summary>
    private static (int Taken, int Point) Octal(ReadOnlySpan<char> digits)
    {
        if (digits[0] is '8' or '9')
        {
            return (1, digits[0]);
        }

        var limit = digits[0] <= '3' ? 3 : 2;
        var taken = 0;
        var value = 0;
        while (taken < limit && taken < digits.Length && digits[taken] is >= '0' and <= '7')
        {
            value = (value * 8) + (digits[taken] - '0');
            taken++;
        }

        return (taken, value);
    }

    private static string Literal(int codePoint, bool ignoreCase, bool unicode) =>
        EmitPositive(ignoreCase ? Folded(codePoint, codePoint, unicode) : [(codePoint, codePoint)], unicode);

    /// <summary>A code point's fold class, or a range's, as code point ranges, the range itself included.</summary>
    private static List<(int Lo, int Hi)> Folded(int low, int high, bool unicode)
    {
        var ranges = new List<(int Lo, int Hi)> { (low, high) };
        foreach (var point in SelectorFolds.CasedBetween(low, high))
        {
            foreach (var member in SelectorFolds.ClassOf(point, unicode))
            {
                ranges.Add((member, member));
            }
        }

        return ranges;
    }

    private static string EmitPositive(IEnumerable<(int Lo, int Hi)> input, bool unicode)
    {
        var ranges = Normalize(input);
        var bmp = new List<(int Lo, int Hi)>();
        var astral = new List<(int Lo, int Hi)>();
        foreach (var (lo, hi) in ranges)
        {
            if (lo <= 0xFFFF)
            {
                bmp.Add((lo, Math.Min(hi, 0xFFFF)));
            }

            if (hi > 0xFFFF)
            {
                astral.Add((Math.Max(lo, AstralStart), hi));
            }
        }

        if (!unicode)
        {
            return bmp.Count == 0 ? "(?!)" : "[" + ClassBody(bmp) + "]";
        }

        // With u a class reads code points, so a surrogate that belongs to a pair is not a member of its own.
        if (astral.Count == 0 && bmp.All(range => range.Hi < 0xD800 || range.Lo > 0xDFFF))
        {
            return bmp.Count == 0 ? "(?!)" : "[" + ClassBody(bmp) + "]";
        }

        var plain = new List<(int Lo, int Hi)>();
        var high = new List<(int Lo, int Hi)>();
        var low = new List<(int Lo, int Hi)>();
        foreach (var (lo, hi) in bmp)
        {
            AddSurrogatePart(plain, lo, Math.Min(hi, 0xD7FF));
            AddSurrogatePart(high, Math.Max(lo, 0xD800), Math.Min(hi, 0xDBFF));
            AddSurrogatePart(low, Math.Max(lo, 0xDC00), Math.Min(hi, 0xDFFF));
            AddSurrogatePart(plain, Math.Max(lo, 0xE000), hi);
        }

        var parts = new List<string>();
        if (plain.Count > 0)
        {
            parts.Add("[" + ClassBody(plain) + "]");
        }

        if (high.Count > 0)
        {
            parts.Add("[" + ClassBody(high) + @"](?![\uDC00-\uDFFF])");
        }

        if (low.Count > 0)
        {
            parts.Add(@"(?<![\uD800-\uDBFF])[" + ClassBody(low) + "]");
        }

        if (astral.Count > 0)
        {
            parts.Add(AstralBody(astral));
        }

        return parts.Count == 0 ? "(?!)" : "(?:" + string.Join("|", parts) + ")";
    }

    private static void AddSurrogatePart(List<(int Lo, int Hi)> ranges, int lo, int hi)
    {
        if (lo <= hi)
        {
            ranges.Add((lo, hi));
        }
    }

    /// <summary>A negated class, which takes one code point that the positive class does not.</summary>
    private static string Negation(string positive, bool unicode) =>
        positive == "(?!)" ? AnyCodePoint(unicode) : $"(?:(?!(?:{positive})){AnyCodePoint(unicode)})";

    /// <summary>One code point, or one code unit without <c>u</c>. A pair is never split into its halves.</summary>
    private static string AnyCodePoint(bool unicode) =>
        unicode ? $"(?:{Pair}|{NotSurrogate(any: true)}|{LoneHigh}|{LoneLow})" : @"[\s\S]";

    /// <summary>One code point that is not a line terminator, or one code unit without <c>u</c>.</summary>
    private static string NotLineTerminator(bool unicode) =>
        unicode ? $"(?:{Pair}|{NotSurrogate(any: false)}|{LoneHigh}|{LoneLow})" : @"[^\n\r\u2028\u2029]";

    private const string Pair = @"[\uD800-\uDBFF][\uDC00-\uDFFF]";

    private const string LoneHigh = @"[\uD800-\uDBFF](?![\uDC00-\uDFFF])";

    private const string LoneLow = @"(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]";

    private static string NotSurrogate(bool any) =>
        any ? @"[\u0000-\uD7FF\uE000-\uFFFF]" : @"[^\n\r\u2028\u2029\uD800-\uDFFF]";

    private static List<(int Lo, int Hi)> Normalize(IEnumerable<(int Lo, int Hi)> input)
    {
        var sorted = input.OrderBy(range => range.Lo).ThenBy(range => range.Hi).ToList();
        var merged = new List<(int Lo, int Hi)>();
        foreach (var (lo, hi) in sorted)
        {
            if (merged.Count > 0 && lo <= merged[^1].Hi + 1)
            {
                merged[^1] = (merged[^1].Lo, Math.Max(merged[^1].Hi, hi));
            }
            else
            {
                merged.Add((lo, hi));
            }
        }

        return merged;
    }

    private static string ClassBody(IEnumerable<(int Lo, int Hi)> ranges)
    {
        var body = new StringBuilder();
        foreach (var (lo, hi) in ranges)
        {
            body.Append(Hex4(lo));
            if (hi != lo)
            {
                body.Append('-').Append(Hex4(hi));
            }
        }

        return body.ToString();
    }

    /// <summary>The code point ranges above the BMP, as the surrogate pairs .NET reads.</summary>
    private static string AstralBody(List<(int Lo, int Hi)> astral)
    {
        var pairs = new List<(int HighLo, int HighHi, int LowLo, int LowHi)>();
        foreach (var (lo, hi) in astral)
        {
            var highLo = 0xD800 + ((lo - AstralStart) >> 10);
            var highHi = 0xD800 + ((hi - AstralStart) >> 10);
            for (var high = highLo; high <= highHi; high++)
            {
                var lowLo = high == highLo ? 0xDC00 + ((lo - AstralStart) & 0x3FF) : 0xDC00;
                var lowHi = high == highHi ? 0xDC00 + ((hi - AstralStart) & 0x3FF) : 0xDFFF;
                pairs.Add((high, high, lowLo, lowHi));
            }
        }

        var merged = new List<(int HighLo, int HighHi, int LowLo, int LowHi)>();
        foreach (var pair in pairs)
        {
            if (
                merged.Count > 0
                && merged[^1].HighHi + 1 == pair.HighLo
                && merged[^1].LowLo == pair.LowLo
                && merged[^1].LowHi == pair.LowHi
            )
            {
                merged[^1] = (merged[^1].HighLo, pair.HighHi, pair.LowLo, pair.LowHi);
                continue;
            }

            merged.Add(pair);
        }

        var parts = merged.Select(pair => Unit(pair.HighLo, pair.HighHi) + Unit(pair.LowLo, pair.LowHi));
        return merged.Count == 1 ? parts.First() : "(?:" + string.Join("|", parts) + ")";
    }

    private static string Unit(int lo, int hi) => lo == hi ? Hex4(lo) : $"[{Hex4(lo)}-{Hex4(hi)}]";

    private static string Hex4(int value) => $@"\u{value:X4}";

    /// <summary>The complement of <paramref name="ranges"/> within the code points a pattern of <paramref name="unicode"/> reads.</summary>
    private static (int Lo, int Hi)[] Complement((int Lo, int Hi)[] ranges, bool unicode)
    {
        var result = new List<(int Lo, int Hi)>();
        var at = 0;
        foreach (var (lo, hi) in ranges)
        {
            if (at < lo)
            {
                result.Add((at, lo - 1));
            }

            at = hi + 1;
        }

        if (at <= 0xFFFF)
        {
            result.Add((at, 0xFFFF));
        }

        if (unicode)
        {
            result.Add((AstralStart, MaxCodePoint));
        }

        return result.ToArray();
    }
}
