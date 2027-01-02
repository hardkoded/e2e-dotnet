// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.MobileExperimental;

internal static partial class SelectorChains
{
    /// <summary>The largest code point, which a <c>u</c> pattern reads as one character.</summary>
    private const int MaxCodePoint = 0x10FFFF;

    private const int AstralStart = 0x10000;

    /// <summary>The longest source a pattern with rewritten repetitions may take.</summary>
    private const int MaxTranslatedLength = 1_000_000;

    [GeneratedRegex(@"\\[1-9k]")]
    private static partial Regex Reference();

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
        var names = CaptureNames(pattern);
        var captured = 0;
        var named = names.Exists(name => name is not null);
        // What a group captured is seen by a backreference alone.
        var referenced = names.Count > 0 && Reference().IsMatch(pattern);
        var repeated = 0;
        // The open groups. A lookbehind takes no quantifier, nor does a lookahead under u.
        var groups = new Stack<OpenGroup>();

        var translated = new StringBuilder(pattern.Length + 16);
        for (var at = 0; at < pattern.Length; at++)
        {
            var c = pattern[at];
            if (c == '\\' && at + 1 < pattern.Length)
            {
                var escaped = pattern[at + 1];
                if (char.IsAsciiDigit(escaped))
                {
                    var (group, point) = DecimalEscape(pattern, ref at, unicode, names.Count);
                    translated.Append(
                        group is { } number ? Backreference(number) : Literal(point, ignoreCase, unicode)
                    );
                    continue;
                }

                if (escaped == 'k' && (unicode || named))
                {
                    translated.Append(Backreference(NamedReference(pattern, ref at, names)));
                    continue;
                }

                if (unicode && escaped is 'p' or 'P')
                {
                    translated.Append(EmitPositive(PropertyAt(pattern, ref at, ignoreCase), unicode));
                    continue;
                }

                if (unicode && CodePointAt(pattern, ref at) is { } codePoint)
                {
                    translated.Append(Literal(codePoint, ignoreCase, unicode));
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
                    ClassAt(pattern, ref at, unicode, ignoreCase, word, named)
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

            if (c == '(')
            {
                var before = captured;
                var opening = GroupAt(pattern, ref at, ref captured);
                var lookbehind = opening is "(?<=" or "(?<!";
                var lookahead = opening is "(?=" or "(?!";
                var backward = lookbehind || (!lookahead && groups.TryPeek(out var outer) && outer.Backward);
                groups.Push(new(translated.Length, before, !lookbehind && !(unicode && lookahead), backward));
                translated.Append(opening);
                continue;
            }

            if (c == ')' && groups.TryPop(out var open))
            {
                if (!open.Quantifiable)
                {
                    Reject(pattern, at + 1);
                }

                translated.Append(c);
                if (referenced && captured > open.CapturedBefore && QuantifierAt(pattern, at + 1))
                {
                    var backwards = groups.TryPeek(out var enclosing) && enclosing.Backward;
                    Repeat(
                        translated,
                        open.Start,
                        QuantifierFrom(pattern, ref at),
                        (open.CapturedBefore + 1, captured),
                        ++repeated,
                        backwards
                    );
                    if (QuantifierAt(pattern, at + 1))
                    {
                        throw new ArgumentException("a quantifier takes no quantifier");
                    }
                }

                continue;
            }

            if (c == '{' && QuantifierAt(pattern, at))
            {
                var close = pattern.IndexOf('}', at + 1);
                translated.Append(pattern, at, close - at + 1);
                at = close;
                continue;
            }

            if (unicode && c is '{' or '}' or ']')
            {
                throw new ArgumentException($"a lone {c} is not a character that u reads");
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
                    '{' or '}' => "\\" + c,
                    ')' or '|' or '*' or '+' or '?' => c.ToString(),
                    '\\' => throw new ArgumentException("the pattern ends with a \\"),
                    _ => Literal(c, ignoreCase, unicode),
                }
            );
        }

        return translated.ToString();
    }

    /// <summary>
    /// The capturing groups of <paramref name="pattern"/> in the order their <c>(</c> opens, each with its name or
    /// <c>null</c>. A reference may come before its group, so they are read first.
    /// </summary>
    private static List<string?> CaptureNames(string pattern)
    {
        var names = new List<string?>();
        for (var at = 0; at < pattern.Length; at++)
        {
            switch (pattern[at])
            {
                case '\\':
                    at++;
                    break;
                case '[':
                    at++;
                    while (at < pattern.Length && pattern[at] != ']')
                    {
                        at += pattern[at] == '\\' ? 2 : 1;
                    }

                    break;
                case '(' when at + 1 >= pattern.Length || pattern[at + 1] != '?':
                    names.Add(null);
                    break;
                case '(' when at + 3 < pattern.Length && pattern[at + 2] == '<' && pattern[at + 3] is not ('=' or '!'):
                    var name = GroupName(pattern, at + 3);
                    if (names.Contains(name))
                    {
                        throw new ArgumentException($"two groups are named {name}");
                    }

                    names.Add(name);
                    break;
            }
        }

        return names;
    }

    /// <summary>The group name that starts at <paramref name="start"/> and ends before a <c>&gt;</c>.</summary>
    private static string GroupName(string pattern, int start)
    {
        var close = pattern.IndexOf('>', start);
        var name = close < 0 ? "" : pattern[start..close];
        var first = true;
        foreach (var rune in name.EnumerateRunes())
        {
            var part =
                Rune.IsLetter(rune)
                || rune.Value is '$' or '_'
                || (!first && (Rune.IsDigit(rune) || rune.Value is 0x200C or 0x200D || IsMarkOrConnector(rune)));
            if (!part)
            {
                throw new ArgumentException($"{name} is not a group name");
            }

            first = false;
        }

        return first ? throw new ArgumentException("a group name is empty or never closed") : name;
    }

    private static bool IsMarkOrConnector(Rune rune) =>
        Rune.GetUnicodeCategory(rune)
            is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.ConnectorPunctuation;

    /// <summary>
    /// The opening of the group at <paramref name="at"/>, which is left on its last character. .NET numbers named
    /// groups after the others, so every capture is named for its JavaScript number.
    /// </summary>
    private static string GroupAt(string pattern, ref int at, ref int captured)
    {
        if (at + 1 >= pattern.Length || pattern[at + 1] != '?')
        {
            return $"(?<{CaptureName(++captured)}>";
        }

        foreach (var prefix in (ReadOnlySpan<string>)["(?:", "(?=", "(?!", "(?<=", "(?<!"])
        {
            if (string.CompareOrdinal(pattern, at, prefix, 0, prefix.Length) == 0)
            {
                at += prefix.Length - 1;
                return prefix;
            }
        }

        if (at + 2 < pattern.Length && pattern[at + 2] == '<' && pattern.IndexOf('>', at + 3) is var close and > 0)
        {
            at = close;
            return $"(?<{CaptureName(++captured)}>";
        }

        throw new ArgumentException("a (? does not start a group that JavaScript reads");
    }

    private static string CaptureName(int number) => string.Create(CultureInfo.InvariantCulture, $"g{number}");

    /// <summary>
    /// A reference to the group <paramref name="number"/>, which matches empty while the group has not captured,
    /// as in JavaScript. Under <c>i</c> the text it compares is already canonical (<see cref="JavaScriptRegExp"/>).
    /// </summary>
    private static string Backreference(int number)
    {
        var name = CaptureName(number);
        return $@"(?:(?({name})\k<{name}>))";
    }

    /// <summary>
    /// JavaScript clears the captures of a quantified atom at each repetition, and drops a repetition past the
    /// minimum that matches empty. .NET does neither, so the atom that starts at <paramref name="start"/> is written
    /// to capture empty in each of its groups before it runs, which a reference reads as it reads no capture, and
    /// each optional repetition must end elsewhere than it began. Inside a lookbehind .NET runs right to left, so
    /// what runs first is written last.
    /// </summary>
    private static void Repeat(
        StringBuilder translated,
        int start,
        (int Min, int? Max, bool Lazy) quantifier,
        (int First, int Last) captures,
        int number,
        bool backward
    )
    {
        var atom = translated.ToString(start, translated.Length - start);
        translated.Length = start;
        var empty = string.Concat(
            Enumerable.Range(captures.First, captures.Last - captures.First + 1).Select(n => $"(?<{CaptureName(n)}>)")
        );
        var from = string.Create(CultureInfo.InvariantCulture, $"r{number}");
        var (min, max, lazy) = quantifier;

        var mandatory = backward ? $"(?:{atom}{empty})" : $"(?:{empty}{atom})";
        var required = min == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"{mandatory}{{{min}}}");
        var optional = "";
        if (max != min)
        {
            var progressing = backward
                ? $@"(?:(?<!\A\k<{from}>){atom}{empty}(?<=(?<{from}>[\s\S]*)))"
                : $@"(?:(?=(?<{from}>[\s\S]*)){empty}{atom}(?!\k<{from}>\z))";
            var bounds = max is { } most ? string.Create(CultureInfo.InvariantCulture, $"{{0,{most - min}}}") : "*";
            optional = progressing + bounds + (lazy ? "?" : "");
        }

        // A group repeated no times is still one a reference may name.
        var none = max == 0 ? $"(?:{atom}){{0}}" : "";
        translated.Append(backward ? optional + required : required + optional).Append(none);

        // An atom with a minimum is written twice, so nested ones grow by doubling, and siblings add up.
        if (translated.Length > MaxTranslatedLength)
        {
            throw new ArgumentException("the pattern nests repeated groups too deeply beside a backreference");
        }
    }

    /// <summary>The quantifier after <paramref name="at"/>, which is left on its last character.</summary>
    private static (int Min, int? Max, bool Lazy) QuantifierFrom(string pattern, ref int at)
    {
        at++;
        (int Min, int? Max) bounds;
        switch (pattern[at])
        {
            case '*':
                bounds = (0, null);
                break;
            case '+':
                bounds = (1, null);
                break;
            case '?':
                bounds = (0, 1);
                break;
            default:
                var close = pattern.IndexOf('}', at);
                var counts = pattern[(at + 1)..close].Split(',');
                var min = Count(counts[0]);
                bounds = (
                    min,
                    counts.Length == 1 ? min
                    : counts[1].Length == 0 ? null
                    : Count(counts[1])
                );
                at = close;
                break;
        }

        if (bounds.Max < bounds.Min)
        {
            throw new ArgumentException("a quantifier's numbers are out of order");
        }

        var lazy = at + 1 < pattern.Length && pattern[at + 1] == '?';
        at += lazy ? 1 : 0;
        return (bounds.Min, bounds.Max, lazy);

        static int Count(string digits) =>
            int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                ? count
                : throw new ArgumentException($"{digits} is more repetitions than a quantifier takes");
    }

    /// <summary>The number of the group a <c>\k&lt;name&gt;</c> at <paramref name="at"/> names.</summary>
    private static int NamedReference(string pattern, ref int at, List<string?> names)
    {
        if (at + 2 >= pattern.Length || pattern[at + 2] != '<')
        {
            throw new ArgumentException(@"\k is not followed by a <name>");
        }

        var name = GroupName(pattern, at + 3);
        var number = names.IndexOf(name) + 1;
        if (number == 0)
        {
            throw new ArgumentException($"no group is named {name}");
        }

        at += name.Length + 3;
        return number;
    }

    /// <summary>
    /// The code point of a <c>\u{…}</c> escape, or of the two <c>\uXXXX</c> escapes of a surrogate pair, as <c>u</c>
    /// reads them, leaving <paramref name="at"/> on the last character. <c>null</c> for any other escape.
    /// </summary>
    private static int? CodePointAt(string pattern, ref int at)
    {
        if (at + 2 >= pattern.Length || pattern[at + 1] != 'u')
        {
            return null;
        }

        if (pattern[at + 2] == '{')
        {
            return BracedValue(pattern, ref at);
        }

        if (HexUnit(pattern, at) is not { } unit)
        {
            return null;
        }

        at += 5;
        if (char.IsHighSurrogate(unit) && HexUnit(pattern, at + 1) is { } low && char.IsLowSurrogate(low))
        {
            at += 6;
            return char.ConvertToUtf32(unit, low);
        }

        return unit;
    }

    /// <summary>The code unit of a <c>\uXXXX</c> escape that starts at <paramref name="at"/>, or <c>null</c>.</summary>
    private static char? HexUnit(string pattern, int at) =>
        at + 5 < pattern.Length
        && pattern[at] == '\\'
        && pattern[at + 1] == 'u'
        && ushort.TryParse(
            pattern.AsSpan(at + 2, 4),
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture,
            out var unit
        )
            ? (char)unit
            : null;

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
            && !"bBfnrtv".Contains(escaped, StringComparison.Ordinal)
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
            ? "nrtfv".Contains(escaped, StringComparison.Ordinal)
            : @"^$\.*+?()[]{}|/".Contains(escaped, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="at"/> starts a quantifier, which an assertion takes none of.</summary>
    private static bool QuantifierAt(string pattern, int at)
    {
        if (at >= pattern.Length || pattern[at] != '{')
        {
            return at < pattern.Length && pattern[at] is '*' or '+' or '?';
        }

        // Only a whole {n}, {n,} or {n,m}: without u, any other { is itself.
        var next = at + 1;
        bool Digits()
        {
            var start = next;
            while (next < pattern.Length && char.IsAsciiDigit(pattern[next]))
            {
                next++;
            }

            return next > start;
        }

        if (!Digits())
        {
            return false;
        }

        if (next < pattern.Length && pattern[next] == ',')
        {
            next++;
            Digits();
        }

        return next < pattern.Length && pattern[next] == '}';
    }

    private static void Reject(string pattern, int at)
    {
        if (QuantifierAt(pattern, at))
        {
            throw new ArgumentException("an assertion takes no quantifier");
        }
    }

    /// <summary>A <c>\</c> digit escape outside a class, where it is a backreference only when the group exists.</summary>
    private static (int? Group, int Point) DecimalEscape(string pattern, ref int at, bool unicode, int groups)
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
            return (value, 0);
        }

        // Without u a decimal escape past the last group is a legacy octal escape or the digit itself.
        if (unicode)
        {
            if (digits == "0")
            {
                at = start;
                return (null, 0);
            }

            throw new ArgumentException($@"\{digits} is not a backreference, and u reads it as no escape");
        }

        if (digits[0] is '8' or '9')
        {
            at = start;
            return (null, digits[0]);
        }

        var (taken, octal) = Octal(digits);
        at = start + taken - 1;
        return (null, octal);
    }

    /// <summary>The code point of a <c>\u{…}</c> escape, which only <c>u</c> reads.</summary>
    private static int BracedValue(string pattern, ref int at)
    {
        var close = pattern.IndexOf('}', at + 3);
        var hex = close < 0 ? "" : pattern[(at + 3)..close];
        var significant = hex.TrimStart('0');
        if (hex.Length == 0 || significant.Length > 6 || !hex.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException($@"\u{{{hex}}} is not a code point");
        }

        var value =
            significant.Length == 0 ? 0 : int.Parse(significant, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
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
    private static string? ClassAt(
        string pattern,
        ref int at,
        bool unicode,
        bool ignoreCase,
        (int Lo, int Hi)[] word,
        bool named
    )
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
                if (unicode && (escaped != '0' || (next + 2 < pattern.Length && char.IsAsciiDigit(pattern[next + 2]))))
                {
                    throw new ArgumentException($@"\{escaped} is not an escape that u reads in a class");
                }

                var (taken, point) = Octal(pattern.AsSpan(next + 1));
                next += 1 + taken;
                return ([], point);
            }

            if (unicode && CodePointAt(pattern, ref next) is { } codePoint)
            {
                next++;
                return ([], codePoint);
            }

            if (unicode && escaped is 'p' or 'P')
            {
                var property = PropertyAt(pattern, ref next, ignoreCase);
                next++;
                return (property, null);
            }

            if (SetOf(escaped, word, unicode) is { } set)
            {
                next += 2;
                return (set, null);
            }

            // With a named group in the pattern, \k is a reference, which a class has none of.
            if (escaped == 'k' && named)
            {
                throw new ArgumentException(@"\k is not an escape that a class reads beside a named group");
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
        // One alternative for each run of high surrogates that take the same low ones: a property has thousands of
        // ranges, and an alternative for each would be tried one by one.
        var lows = new SortedDictionary<int, List<(int Lo, int Hi)>>();
        foreach (var (lo, hi) in astral)
        {
            var highLo = 0xD800 + ((lo - AstralStart) >> 10);
            var highHi = 0xD800 + ((hi - AstralStart) >> 10);
            for (var high = highLo; high <= highHi; high++)
            {
                var lowLo = high == highLo ? 0xDC00 + ((lo - AstralStart) & 0x3FF) : 0xDC00;
                var lowHi = high == highHi ? 0xDC00 + ((hi - AstralStart) & 0x3FF) : 0xDFFF;
                if (!lows.TryGetValue(high, out var ranges))
                {
                    lows[high] = ranges = [];
                }

                ranges.Add((lowLo, lowHi));
            }
        }

        var merged = new List<(int HighLo, int HighHi, string Low)>();
        foreach (var (high, ranges) in lows)
        {
            var low = ranges is [var (lo, hi)] ? Unit(lo, hi) : "[" + ClassBody(ranges) + "]";
            if (merged.Count > 0 && merged[^1].HighHi + 1 == high && merged[^1].Low == low)
            {
                merged[^1] = (merged[^1].HighLo, high, low);
                continue;
            }

            merged.Add((high, high, low));
        }

        var parts = merged.Select(pair => Unit(pair.HighLo, pair.HighHi) + pair.Low);
        return merged.Count == 1 ? parts.First() : "(?:" + string.Join("|", parts) + ")";
    }

    private static string Unit(int lo, int hi) => lo == hi ? Hex4(lo) : $"[{Hex4(lo)}-{Hex4(hi)}]";

    private static string Hex4(int value) => $@"\u{value:X4}";

    /// <summary>The complement of <paramref name="ranges"/> within the code points a pattern of <paramref name="unicode"/> reads.</summary>
    private static (int Lo, int Hi)[] Complement((int Lo, int Hi)[] ranges, bool unicode)
    {
        var result = new List<(int Lo, int Hi)>();
        var last = unicode ? MaxCodePoint : 0xFFFF;
        var at = 0;
        foreach (var (lo, hi) in ranges)
        {
            if (at < lo)
            {
                result.Add((at, lo - 1));
            }

            at = hi + 1;
        }

        if (at <= last)
        {
            result.Add((at, last));
        }

        return result.ToArray();
    }

    private readonly record struct OpenGroup(int Start, int CapturedBefore, bool Quantifiable, bool Backward);
}
