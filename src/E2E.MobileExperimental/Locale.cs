// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>locale.ts</c>.</summary>
internal static partial class Locale
{
    /// <summary>
    /// The canonical BCP 47 form of a locale of a language, an optional script, and an optional region, or
    /// <c>INVALID_ARGUMENT</c>. .NET has no <c>Intl.getCanonicalLocales</c>: the case is canonicalized here.
    /// </summary>
    public static string RequireLocale(string? locale)
    {
        if (locale is not null && LocaleShape().Match(locale) is { Success: true } shape)
        {
            var script = shape.Groups[2];
            var region = shape.Groups[3];
#pragma warning disable CA1308 // The canonical case of a language and of a script's tail is lower case.
            return string.Concat(
                shape.Groups[1].Value.ToLowerInvariant(),
                script.Success
                    ? "-" + char.ToUpperInvariant(script.Value[0]) + script.Value[1..].ToLowerInvariant()
                    : "",
                region.Success ? "-" + region.Value.ToUpperInvariant() : ""
            );
#pragma warning restore CA1308
        }

        var shown = locale is null ? "undefined" : LocatorExpect.Quote(locale);
        throw new TestException(
            "INVALID_ARGUMENT",
            $"context.setLocale: locale must be a BCP 47 tag of a language, an optional script, and an optional region, such as 'fr-FR' or 'zh-Hans-CN', got {shown}"
        );
    }

    /// <summary>Upstream's <c>LOCALE_SHAPE</c>, read before the canonical case is applied.</summary>
    [GeneratedRegex(@"\A([A-Za-z]{2,3})(?:-([A-Za-z]{4}))?(?:-([A-Za-z]{2}|[0-9]{3}))?\z")]
    private static partial Regex LocaleShape();
}
