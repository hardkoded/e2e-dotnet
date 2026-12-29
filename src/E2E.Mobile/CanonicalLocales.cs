// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Mobile;

/// <summary>
/// .NET-only: what <c>Intl.getCanonicalLocales</c> answers, which upstream's <c>locale.ts</c> calls and .NET has no
/// equivalent of, for the tags that can name a language, an optional script, and an optional region: the case is
/// canonicalized and CLDR's aliases are replaced (<c>iw-IL</c> to <c>he-IL</c>, <c>eng-US</c> to <c>en-US</c>).
/// </summary>
internal static partial class CanonicalLocales
{
    private static readonly Dictionary<string, string> s_languages = Pairs(Languages);

    private static readonly Dictionary<string, string> s_regions = Pairs(Regions);

    private static readonly Dictionary<string, string> s_signLanguages = Pairs(SignLanguages);

    private static readonly Dictionary<string, Dictionary<string, string>> s_successors = SuccessorLists
        .SelectMany(list =>
        {
            var successors = Pairs(list[1]);
            return list[0].Split(' ').Select(region => (region, successors));
        })
        .ToDictionary(entry => entry.region, entry => entry.successors, StringComparer.Ordinal);

    /// <summary>
    /// The canonical form of <paramref name="locale"/>, or <c>null</c> when it is no tag of a language, an optional script,
    /// and an optional region. A variant that CLDR replaces (<c>sv-aaland</c> is <c>sv-AX</c>) leaves such a tag too.
    /// </summary>
    public static string? Canonicalize(string locale)
    {
        if (Tag().Match(locale) is not { Success: true } tag)
        {
            return null;
        }

#pragma warning disable CA1308 // The canonical case of a language, a variant, and a script's tail is lower case.
        var language = tag.Groups["language"].Value.ToLowerInvariant();
        var script = tag.Groups["script"].Value.ToLowerInvariant();
        var region = tag.Groups["region"].Value.ToUpperInvariant();
        var variants = tag.Groups["variant"].Captures.Select(capture => capture.Value.ToLowerInvariant()).ToArray();
#pragma warning restore CA1308
        if (script.Length > 0)
        {
            script = char.ToUpperInvariant(script[0]) + script[1..];
        }

        // ICU reads a lone bh or tw in lower case as itself, and as an alias in any other case or before another subtag.
        if (language is "bh" or "tw" && locale is not ("bh" or "tw"))
        {
            language = language == "bh" ? "bho" : "ak";
        }

        if (s_languages.TryGetValue(language, out var alias))
        {
            // An alias can name a script or a region too (sh is sr-Latn), which the tag's own take precedence over.
            var parts = alias.Split('-');
            language = parts[0];
            foreach (var part in parts.Skip(1))
            {
                if (part.Length == 4)
                {
                    script = script.Length > 0 ? script : part;
                }
                else
                {
                    region = region.Length > 0 ? region : part;
                }
            }
        }

        if (script == "Qaai")
        {
            script = "Zinh";
        }

        var signedCountry = false;
        if (language == "sgn" && s_signLanguages.TryGetValue(region, out var signed))
        {
            (language, region, signedCountry) = (signed, "", true);
        }

        if (s_regions.TryGetValue(region, out var replacement))
        {
            var successors = s_successors.GetValueOrDefault(region);
            region = successors?.GetValueOrDefault($"{language}-{script}")
                ?? successors?.GetValueOrDefault(language)
                ?? replacement;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var variant in variants)
        {
            if (!seen.Add(variant))
            {
                return null;
            }

            switch (variant)
            {
                case "aaland":
                    region = region.Length > 0 || signedCountry ? region : "AX";
                    break;
                case "arevmda":
                    language = language == "hy" ? "hyw" : language;
                    break;
                case "saaho":
                    language = language == "aa" ? "ssy" : language;
                    break;
                case "bokmal":
                    language = language == "no" ? "nb" : language;
                    break;
                case "nynorsk":
                    language = language == "no" ? "nn" : language;
                    break;
                case "hakka":
                    language = language == "zh" ? "hak" : language;
                    break;
                case "xiang":
                    language = language == "zh" ? "hsn" : language;
                    break;
                case "lojban":
                    language = language == "art" ? "jbo" : language;
                    break;
                case "guoyu" when language == "zh":
                    break;
                case "gaulish" when language == "cel":
                    language = "xtg";
                    break;
                case "arevela":
                    break;
                default:
                    return null;
            }
        }

        return string.Join('-', new[] { language, script, region }.Where(part => part.Length > 0));
    }

    private static Dictionary<string, string> Pairs(string list) =>
        list.Split(';')
            .Select(pair => pair.Split(':'))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);

    [GeneratedRegex(
        @"\A(?<language>[A-Za-z]{2,3})(?:-(?<script>[A-Za-z]{4}))?(?:-(?<region>[A-Za-z]{2}|[0-9]{3}))?(?:-(?<variant>[A-Za-z]{5,8}))*\z",
        RegexOptions.None,
        1000
    )]
    private static partial Regex Tag();
}
