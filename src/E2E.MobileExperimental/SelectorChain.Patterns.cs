// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.MobileExperimental;

internal static partial class SelectorChains
{
    /// <summary>The white space and line terminators of ECMAScript's <c>\s</c>, as the inside of a .NET class.</summary>
    private const string Space = @"\t-\r\u0020\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000\uFEFF";

    private const string NotSpace =
        @"\u0000-\u0008\u000E-\u001F\u0021-\u009F\u00A1-\u167F\u1681-\u1FFF\u200B-\u2027\u202A-\u202E\u2030-\u205E\u2060-\u2FFF\u3001-\uFEFE\uFF00-\uFFFF";

    /// <summary>
    /// .NET-only: a JavaScript pattern's source with the constructs .NET reads differently spelled out. <c>\d</c>, <c>\w</c>
    /// and <c>\b</c> are ASCII, <c>\s</c> is ECMAScript's white space, <c>.</c> stops at every line terminator, <c>$</c> does
    /// not match before a final newline, and <c>[]</c> matches nothing.
    /// </summary>
    private static string FromJavaScript(string pattern, string flags)
    {
        var multiline = flags.Contains('m', StringComparison.Ordinal);
        var dotAll = flags.Contains('s', StringComparison.Ordinal);
        var ignoreCase = flags.Contains('i', StringComparison.Ordinal);
        // With i and u, the long s and the Kelvin sign fold to s and k, so they are word characters too.
        var unicode = flags.Contains('u', StringComparison.Ordinal);
        var folded = ignoreCase && unicode;
        var word = folded ? @"A-Za-z0-9_\u017F\u212A" : "A-Za-z0-9_";
        var notWord = folded
            ? @"\u0000-\u002F\u003A-\u0040\u005B-\u005E\u0060\u007B-\u017E\u0180-\u2129\u212B-\uFFFF"
            : @"\u0000-\u002F\u003A-\u0040\u005B-\u005E\u0060\u007B-\uFFFF";

        // .NET's i would widen these sets: the complement of \w holds the Kelvin sign, which would then match k.
        string Exact(string group) => ignoreCase ? $"(?-i:{group})" : group;

        string? SetOf(char escaped) =>
            escaped switch
            {
                'd' => "0-9",
                'D' => @"\u0000-\u002F\u003A-\uFFFF",
                'w' => word,
                'W' => notWord,
                's' => Space,
                'S' => NotSpace,
                _ => null,
            };

        var translated = new StringBuilder(pattern.Length);
        for (var at = 0; at < pattern.Length; at++)
        {
            var c = pattern[at];
            if (c == '\\' && at + 1 < pattern.Length)
            {
                var escaped = pattern[at + 1];
                if (SetOf(escaped) is { } set)
                {
                    at++;
                    translated.Append(Exact($"[{set}]"));
                }
                else if (escaped == 'b')
                {
                    at++;
                    translated.Append(Exact($"(?:(?<=[{word}])(?![{word}])|(?<![{word}])(?=[{word}]))"));
                }
                else if (escaped == 'B')
                {
                    at++;
                    translated.Append(Exact($"(?:(?<=[{word}])(?=[{word}])|(?<![{word}])(?![{word}]))"));
                }
                else
                {
                    translated.Append(EscapeAt(pattern, ref at, unicode));
                }

                continue;
            }

            if (c == '[' && ClassAt(pattern, ref at, SetOf, Exact, unicode) is { } characters)
            {
                translated.Append(characters);
                continue;
            }

            translated.Append(
                c switch
                {
                    '.' when !dotAll => @"[^\n\r\u2028\u2029]",
                    '$' when multiline => @"(?=[\n\r\u2028\u2029]|\z)",
                    '$' => @"\z",
                    '^' when multiline => @"(?<=\A|[\n\r\u2028\u2029])",
                    _ => c.ToString(),
                }
            );
        }

        return translated.ToString();
    }

    /// <summary>
    /// The escape whose backslash is at <paramref name="at"/>, which is left on its last character. Without <c>u</c>,
    /// JavaScript reads a letter it gives no meaning, or one without its digits, as itself, where .NET refuses it or reads
    /// <c>\z</c>, <c>\A</c> or <c>\p</c> as more.
    /// </summary>
    private static string EscapeAt(string pattern, ref int at, bool unicode)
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
            at += digits + 1;
            return whole;
        }

        if (escaped == 'c')
        {
            if (at + 2 < pattern.Length && char.IsAsciiLetter(pattern[at + 2]))
            {
                at += 2;
                return $@"\c{pattern[at]}";
            }

            // The backslash is itself, and the c is read next.
            if (!unicode)
            {
                return @"\\";
            }
        }

        at++;
        return
            !unicode
            && (char.IsAsciiLetter(escaped) || escaped == '_')
            && !"bBfknrtv".Contains(escaped, StringComparison.Ordinal)
            ? escaped.ToString()
            : $"\\{escaped}";
    }

    /// <summary>
    /// The class that opens at <paramref name="at"/>, which is left on its <c>]</c>, or <c>null</c> when it never closes. Its
    /// class escapes are matched apart from its other members, since a .NET class cannot hold a complement and ignore case
    /// for only some of its members.
    /// </summary>
    private static string? ClassAt(
        string pattern,
        ref int at,
        Func<char, string?> setOf,
        Func<string, string> exact,
        bool unicode
    )
    {
        var sets = new StringBuilder();
        var members = new StringBuilder();
        var next = at + 1;
        var negated = next < pattern.Length && pattern[next] == '^';
        if (negated)
        {
            next++;
        }

        // One member: a class escape's set, or the .NET spelling of one character.
        (string? Set, string Member) Atom()
        {
            var c = pattern[next];
            if (c != '\\' || next + 1 >= pattern.Length)
            {
                next++;
                // Left alone, .NET would read a hyphen as a range, a [ as a subtraction, and a ^ that the split moves to
                // the front as a negation.
                // .NET does not let an escaped hyphen start a range, so a hyphen is spelled by its code.
                return (
                    null,
                    c == '-' ? @"\x2D"
                    : c is '[' or '^' ? $"\\{c}"
                    : c.ToString()
                );
            }

            var escaped = pattern[next + 1];
            if (setOf(escaped) is { } set)
            {
                next += 2;
                return (set, "");
            }

            if (escaped == '-')
            {
                next += 2;
                return (null, @"\x2D");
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
                return (null, $@"\x{control:X2}");
            }

            // In a class \b is a backspace, and \B is the letter.
            if (escaped == 'B' && !unicode)
            {
                next += 2;
                return (null, "B");
            }

            var member = EscapeAt(pattern, ref next, unicode);
            next++;
            return (null, member);
        }

        void Add((string? Set, string Member) atom)
        {
            sets.Append(atom.Set);
            members.Append(atom.Member);
        }

        while (next < pattern.Length && pattern[next] != ']')
        {
            var first = Atom();
            if (next + 1 >= pattern.Length || pattern[next] != '-' || pattern[next + 1] == ']')
            {
                Add(first);
                continue;
            }

            next++;
            var last = Atom();
            if (first.Set is null && last.Set is null)
            {
                members.Append(first.Member).Append('-').Append(last.Member);
                continue;
            }

            // A range with a class escape at one end is its two ends and a hyphen.
            Add(first);
            members.Append(@"\x2D");
            Add(last);
        }

        if (next >= pattern.Length)
        {
            return null;
        }

        at = next;
        var not = negated ? "^" : "";
        if (sets.Length == 0)
        {
            return members.Length > 0 ? $"[{not}{members}]"
                : negated ? @"[\s\S]"
                : "(?!)";
        }

        if (members.Length == 0)
        {
            return exact($"[{not}{sets}]");
        }

        var either = $"(?:{exact($"[{sets}]")}|[{members}])";
        return negated ? $@"(?:(?!{either})[\s\S])" : either;
    }
}
