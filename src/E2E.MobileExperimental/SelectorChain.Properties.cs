// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using UC = System.Globalization.UnicodeCategory;

namespace E2E.MobileExperimental;

/// <summary>
/// .NET-only: the <c>\p{…}</c> of a <c>u</c> pattern, which .NET reads one code unit at a time and by its short
/// names alone. The general categories are read over all code points; .NET has no data for scripts or binary
/// properties, which <c>SelectorProperties.generate.mjs</c> writes.
/// </summary>
internal static partial class SelectorChains
{
    private static readonly ConcurrentDictionary<string, (int Lo, int Hi)[]> s_properties = new(StringComparer.Ordinal);

    private static readonly Dictionary<string, UC[]> s_categories = Categories();

    /// <summary>The scripts and binary properties, by each name ECMAScript gives them.</summary>
    private static readonly Lazy<Dictionary<string, string>> s_propertyData = new(ParsePropertyData);

    /// <summary>The set of the <c>\p{…}</c> or <c>\P{…}</c> at <paramref name="at"/>, which is left on its <c>}</c>.</summary>
    private static (int Lo, int Hi)[] PropertyAt(string pattern, ref int at, bool ignoreCase)
    {
        var open = at + 2;
        var close = open < pattern.Length && pattern[open] == '{' ? pattern.IndexOf('}', open) : -1;
        if (close < 0)
        {
            throw new ArgumentException($@"\{pattern[at + 1]} is not followed by a {{property}}");
        }

        var set = Property(pattern[(open + 1)..close]);
        if (pattern[at + 1] == 'P')
        {
            set = Complement(set, unicode: true);
        }

        at = close;
        return ignoreCase
            ? Normalize(set.SelectMany(range => Folded(range.Lo, range.Hi, unicode: true))).ToArray()
            : set;
    }

    private static (int Lo, int Hi)[] Property(string name)
    {
        switch (name)
        {
            case "Any":
                return [(0, MaxCodePoint)];
            case "ASCII":
                return [(0, 0x7F)];
            case "Assigned":
                return Complement(Property("Cn"), unicode: true);
        }

        var equals = name.IndexOf('=', StringComparison.Ordinal);
        var value = equals >= 0 && name[..equals] is "gc" or "General_Category" ? name[(equals + 1)..] : name;
        if (s_categories.TryGetValue(value, out var categories))
        {
            return s_properties.GetOrAdd(value, static (_, wanted) => RangesOf(wanted), categories);
        }

        return s_propertyData.Value.TryGetValue(name, out var data)
            ? s_properties.GetOrAdd(name, static (_, encoded) => Ranges(encoded), data)
            : throw new ArgumentException($@"\p{{{name}}} is not a property that u reads");
    }

    private static Dictionary<string, string> ParsePropertyData()
    {
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in PropertyData.Split('|'))
        {
            var colon = entry.IndexOf(':', StringComparison.Ordinal);
            foreach (var name in entry[..colon].Split(' '))
            {
                properties[name] = entry[(colon + 1)..];
            }
        }

        return properties;
    }

    private static (int Lo, int Hi)[] Ranges(string encoded) =>
        encoded
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(range =>
            {
                var ends = range.Split('-');
                var lo = int.Parse(ends[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return (lo, int.Parse(ends[^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            })
            .ToArray();

    private static (int Lo, int Hi)[] RangesOf(UC[] categories)
    {
        var ranges = new List<(int Lo, int Hi)>();
        var start = -1;
        for (var point = 0; point <= MaxCodePoint + 1; point++)
        {
            var member = point <= MaxCodePoint && categories.Contains(CharUnicodeInfo.GetUnicodeCategory(point));
            if (member && start < 0)
            {
                start = point;
            }
            else if (!member && start >= 0)
            {
                ranges.Add((start, point - 1));
                start = -1;
            }
        }

        return [.. ranges];
    }

    /// <summary>ECMAScript's names of the general categories and of their groups.</summary>
    private static Dictionary<string, UC[]> Categories()
    {
        var categories = new Dictionary<string, UC[]>(StringComparer.Ordinal);

        void Add(string names, params UC[] members)
        {
            foreach (var name in names.Split(' '))
            {
                categories[name] = members;
            }
        }

        Add("Lu Uppercase_Letter", UC.UppercaseLetter);
        Add("Ll Lowercase_Letter", UC.LowercaseLetter);
        Add("Lt Titlecase_Letter", UC.TitlecaseLetter);
        Add("Lm Modifier_Letter", UC.ModifierLetter);
        Add("Lo Other_Letter", UC.OtherLetter);
        Add("LC Cased_Letter", UC.UppercaseLetter, UC.LowercaseLetter, UC.TitlecaseLetter);
        Add("L Letter", UC.UppercaseLetter, UC.LowercaseLetter, UC.TitlecaseLetter, UC.ModifierLetter, UC.OtherLetter);
        Add("Mn Nonspacing_Mark", UC.NonSpacingMark);
        Add("Mc Spacing_Mark", UC.SpacingCombiningMark);
        Add("Me Enclosing_Mark", UC.EnclosingMark);
        Add("M Mark Combining_Mark", UC.NonSpacingMark, UC.SpacingCombiningMark, UC.EnclosingMark);
        Add("Nd Decimal_Number digit", UC.DecimalDigitNumber);
        Add("Nl Letter_Number", UC.LetterNumber);
        Add("No Other_Number", UC.OtherNumber);
        Add("N Number", UC.DecimalDigitNumber, UC.LetterNumber, UC.OtherNumber);
        Add("Pc Connector_Punctuation", UC.ConnectorPunctuation);
        Add("Pd Dash_Punctuation", UC.DashPunctuation);
        Add("Ps Open_Punctuation", UC.OpenPunctuation);
        Add("Pe Close_Punctuation", UC.ClosePunctuation);
        Add("Pi Initial_Punctuation", UC.InitialQuotePunctuation);
        Add("Pf Final_Punctuation", UC.FinalQuotePunctuation);
        Add("Po Other_Punctuation", UC.OtherPunctuation);
        Add(
            "P Punctuation punct",
            UC.ConnectorPunctuation,
            UC.DashPunctuation,
            UC.OpenPunctuation,
            UC.ClosePunctuation,
            UC.InitialQuotePunctuation,
            UC.FinalQuotePunctuation,
            UC.OtherPunctuation
        );
        Add("Sm Math_Symbol", UC.MathSymbol);
        Add("Sc Currency_Symbol", UC.CurrencySymbol);
        Add("Sk Modifier_Symbol", UC.ModifierSymbol);
        Add("So Other_Symbol", UC.OtherSymbol);
        Add("S Symbol", UC.MathSymbol, UC.CurrencySymbol, UC.ModifierSymbol, UC.OtherSymbol);
        Add("Zs Space_Separator", UC.SpaceSeparator);
        Add("Zl Line_Separator", UC.LineSeparator);
        Add("Zp Paragraph_Separator", UC.ParagraphSeparator);
        Add("Z Separator", UC.SpaceSeparator, UC.LineSeparator, UC.ParagraphSeparator);
        Add("Cc Control cntrl", UC.Control);
        Add("Cf Format", UC.Format);
        Add("Cs Surrogate", UC.Surrogate);
        Add("Co Private_Use", UC.PrivateUse);
        Add("Cn Unassigned", UC.OtherNotAssigned);
        Add("C Other", UC.Control, UC.Format, UC.Surrogate, UC.PrivateUse, UC.OtherNotAssigned);
        return categories;
    }
}
