// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Internal;

public static partial class Urls
{
    [GeneratedRegex(
        @"[a-z][a-z0-9+.-]{0,31}://[^\s""<>]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex UrlInText();

    [GeneratedRegex(
        @"(^|[\s""'`(,=<:])//[^\s""<>/?#]{1,2048}@",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex UserinfoWithoutScheme();

    [GeneratedRegex(
        @"((?:^|[\s""'`(,=<:])\.{0,2}/[^\s""<>?#]{0,2048})([?#][A-Za-z0-9_%$~-][^\s""<>]*)",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex QueryOfRootedPath();

    [GeneratedRegex(
        @"[?#][A-Za-z0-9_%$~-][A-Za-z0-9_%$.~+-]{0,255}(?:\[[A-Za-z0-9_%-]{0,255}\]){0,8}=[^\s""<>]*",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex NamedQueryValue();

    private const string TrailingPunctuationChars = "),.;:!?'`";

    // The punctuation a match ends in, which belongs to the sentence around a URL.
    private static string Trailing(string match)
    {
        var end = match.Length;
        while (end > 0 && TrailingPunctuationChars.Contains(match[end - 1], StringComparison.Ordinal))
        {
            end--;
        }

        return match[end..];
    }

    /// <summary>
    /// Strips what may carry a credential from URLs inside free-form error text: userinfo, query strings, and fragments of
    /// <c>scheme://</c> URLs, userinfo after a bare <c>//</c>, the query of a rooted path, and named query values. Upstream's
    /// <c>redactUrlsInText</c>.
    /// </summary>
    internal static string RedactUrlsInText(string text)
    {
        var redacted = UrlInText()
            .Replace(
                text,
                match =>
                {
                    var after = Trailing(match.Value);
                    var raw = match.Value[..^after.Length];
                    if (WhatwgUrl.Parse(raw) is not { } parsed)
                    {
                        return raw.AsSpan().IndexOfAny('@', '?', '#') >= 0 ? "<redacted-url>" + after : match.Value;
                    }

                    var href = parsed.Href;
                    parsed.ClearSensitiveParts();
                    return parsed.Href == href ? match.Value : parsed.Href + after;
                }
            );
        redacted = UserinfoWithoutScheme().Replace(redacted, "$1//");
        redacted = QueryOfRootedPath()
            .Replace(redacted, match => match.Groups[1].Value + Trailing(match.Groups[2].Value));
        return NamedQueryValue().Replace(redacted, match => Trailing(match.Value));
    }

    /// <summary>
    /// Shared redaction rule for HTTP(S) URLs and custom-scheme deep links: strips credentials, query strings, and fragments; keeps
    /// relative paths as written unless they carry userinfo. Upstream's <c>navigationLabel</c>.
    /// </summary>
    internal static string NavigationLabel(string? input, string? baseHref = null)
    {
        if (input is null)
        {
            return "";
        }

        var trimmed = input.Trim();
        // Without a base, a string that looks like a first segment with userinfo is not a URL at all.
        if (baseHref is null && !HasSchemeWithBase(trimmed) && TrailingUserinfo(trimmed))
        {
            return "";
        }

        var parsed = baseHref is null ? WhatwgUrl.Parse(trimmed) : null;
        parsed ??= WhatwgUrl.Parse(trimmed, baseHref ?? "https://example.invalid/");
        if (parsed is null)
        {
            return "";
        }

        if (parsed.Username != "" || parsed.Password != "")
        {
            parsed.ClearSensitiveParts();
            return parsed.Href;
        }

        var cut = trimmed.AsSpan().IndexOfAny('?', '#');
        return cut < 0 ? trimmed : trimmed[..cut];
    }

    // Upstream pattern: the first at comes before any path, query, or fragment separator.
    private static bool TrailingUserinfo(string input)
    {
        var start = input.Length > 0 && input[0] == '/' ? 1 : 0;
        var at = input.IndexOf('@', start);
        if (at < 0)
        {
            return false;
        }

        for (var i = start; i < at; i++)
        {
            if (input[i] is '/' or '?' or '#')
            {
                return false;
            }
        }

        return true;
    }

    // Upstream pattern: a scheme, then colon and two slashes.
    private static bool HasSchemeWithBase(string input)
    {
        var index = 0;
        if (index >= input.Length || !char.IsAsciiLetter(input[index]))
        {
            return false;
        }

        index++;
        while (index < input.Length && (char.IsAsciiLetterOrDigit(input[index]) || input[index] is '-' or '+' or '.'))
        {
            index++;
        }

        return index + 2 < input.Length && input[index] == ':' && input[index + 1] == '/' && input[index + 2] == '/';
    }
}
