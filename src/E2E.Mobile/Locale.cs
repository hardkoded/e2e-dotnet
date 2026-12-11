// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// The locale <c>device.SetLocaleAsync</c> takes, and the one agent-device reports the device held before a change, which the engine
/// puts back when the attempt ends. Upstream's <c>locale.ts</c>.
/// </summary>
internal static partial class Locale
{
    /// <summary>
    /// A language, an optional script, and an optional region: the parts both platforms keep. iOS turns the tag into <c>AppleLocale</c> by
    /// its last subtag, so a variant or an extension would be read as the region, and Android's system locale list drops neither
    /// consistently. Upstream's <c>LOCALE_SHAPE</c>, read before the canonical case is applied.
    /// </summary>
    [GeneratedRegex(@"^([A-Za-z]{2,3})(?:-([A-Za-z]{4}))?(?:-([A-Za-z]{2}|[0-9]{3}))?\z", RegexOptions.None, 1000)]
    private static partial Regex LocaleShape();

    /// <summary>
    /// The canonical BCP 47 form of a <c>device.SetLocaleAsync</c> argument (<c>"fr-fr"</c> is <c>"fr-FR"</c>), or <c>INVALID_ARGUMENT</c>
    /// before any device command. Upstream's <c>requireLocale</c>.
    /// </summary>
    public static string RequireLocale(string? locale)
    {
        if (locale is not null && LocaleShape().Match(locale) is { Success: true } shape)
        {
            var script = shape.Groups[2];
            var region = shape.Groups[3];
            return string.Concat(
                shape.Groups[1].Value.ToLowerInvariant(),
                script.Success
                    ? "-" + char.ToUpperInvariant(script.Value[0]) + script.Value[1..].ToLowerInvariant()
                    : "",
                region.Success ? "-" + region.Value.ToUpperInvariant() : ""
            );
        }

        var shown = locale is null ? "undefined" : JsonText.Quote(locale);
        throw new TestException(
            "INVALID_ARGUMENT",
            $"context.setLocale: locale must be a BCP 47 tag of a language, an optional script, and an optional region, such as 'fr-FR' or 'zh-Hans-CN', got {shown}"
        );
    }

    /// <summary>
    /// The locale agent-device reports the device held before a <c>settings locale</c> change, or <c>null</c> when it reports none: an iOS
    /// simulator with no override, or an Android device with no system locale list. <c>null</c> is restored with agent-device's
    /// <c>reset</c>. Upstream's <c>previousLocale</c>.
    /// </summary>
    public static string? PreviousLocale(JsonNode? result) =>
        result is JsonObject { } fields
        && fields["previousLocale"] is JsonValue value
        && value.TryGetValue<string>(out var previous)
        && previous.Length > 0
            ? previous
            : null;
}
