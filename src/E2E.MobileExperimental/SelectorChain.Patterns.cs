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

        // Without u, JavaScript reads a letter it gives no meaning as itself, where .NET reads \z, \A or \p as more.
        string Other(char escaped) =>
            !unicode && char.IsAsciiLetter(escaped) && !"bBcfknrtuvx".Contains(escaped, StringComparison.Ordinal)
                ? escaped.ToString()
                : $"\\{escaped}";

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
                var escaped = pattern[++at];
                if (SetOf(escaped) is { } set)
                {
                    translated.Append(Exact($"[{set}]"));
                }
                else if (escaped == 'b')
                {
                    translated.Append(Exact($"(?:(?<=[{word}])(?![{word}])|(?<![{word}])(?=[{word}]))"));
                }
                else if (escaped == 'B')
                {
                    translated.Append(Exact($"(?:(?<=[{word}])(?=[{word}])|(?<![{word}])(?![{word}]))"));
                }
                else
                {
                    translated.Append(Other(escaped));
                }

                continue;
            }

            if (c == '[' && ClassAt(pattern, ref at, SetOf, Exact, Other, unicode) is { } characters)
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
    /// The class that opens at <paramref name="at"/>, which is left on its <c>]</c>, or <c>null</c> when it never closes. Its
    /// class escapes are matched apart from its other members, since a .NET class cannot hold a complement and ignore case
    /// for only some of its members.
    /// </summary>
    private static string? ClassAt(
        string pattern,
        ref int at,
        Func<char, string?> setOf,
        Func<string, string> exact,
        Func<char, string> other,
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

        var afterSet = false;
        for (; next < pattern.Length && pattern[next] != ']'; next++)
        {
            var c = pattern[next];
            var isSet = false;
            if (c == '\\' && next + 1 < pattern.Length)
            {
                var escaped = pattern[++next];
                if (setOf(escaped) is { } set)
                {
                    sets.Append(set);
                    isSet = true;
                }
                else
                {
                    // In a class \b is a backspace, and \B is the letter.
                    members.Append(escaped == 'B' && !unicode ? "B" : other(escaped));
                }
            }
            else if (c == '-')
            {
                // A hyphen beside a class escape is itself, not a range.
                var beforeSet =
                    next + 2 < pattern.Length && pattern[next + 1] == '\\' && setOf(pattern[next + 2]) is not null;
                members.Append(afterSet || beforeSet ? @"\-" : "-");
            }
            else
            {
                // Left alone, .NET would read a [ as a subtraction, and a ^ that the split moves to the front as a negation.
                members.Append(c is '[' or '^' ? $"\\{c}" : c.ToString());
            }

            afterSet = isSet;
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
