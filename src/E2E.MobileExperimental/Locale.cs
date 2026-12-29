// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Mobile;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>locale.ts</c>.</summary>
internal static partial class Locale
{
    /// <summary>
    /// The canonical BCP 47 form of a locale of a language, an optional script, and an optional region, or
    /// <c>INVALID_ARGUMENT</c>.
    /// </summary>
    public static string RequireLocale(string? locale)
    {
        if (
            locale is not null
            && CanonicalLocales.Canonicalize(locale) is { } canonical
            && LocaleShape().IsMatch(canonical)
        )
        {
            return canonical;
        }

        var shown = locale is null ? "undefined" : LocatorExpect.Quote(locale);
        throw new TestException(
            "INVALID_ARGUMENT",
            $"context.setLocale: locale must be a BCP 47 tag of a language, an optional script, and an optional region, such as 'fr-FR' or 'zh-Hans-CN', got {shown}"
        );
    }

    /// <summary>Upstream's <c>LOCALE_SHAPE</c>.</summary>
    [GeneratedRegex(@"\A[a-z]{2,3}(?:-[A-Z][a-z]{3})?(?:-(?:[A-Z]{2}|[0-9]{3}))?\z")]
    private static partial Regex LocaleShape();
}
