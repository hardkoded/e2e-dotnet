// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Internal;

public static partial class Urls
{
    private readonly record struct UrlSpan(int Start, int End, string Raw);

    /// <summary>Finds the start of the RFC 3986 scheme immediately preceding <paramref name="sep"/> (<c>://</c>), advancing past leading digits and punctuation. Upstream's <c>schemeStartBefore</c>.</summary>
    private static int? SchemeStartBefore(string text, int sep, int floor)
    {
        var start = sep;
        while (start > floor && IsSchemeChar(text[start - 1]))
        {
            start--;
        }

        while (start < sep && !char.IsAsciiLetter(text[start]))
        {
            start++;
        }

        return start < sep ? start : null;
    }

    private static bool IsSchemeChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '+' or '.' or '-';

    private static bool EndsSpan(char c) => char.IsWhiteSpace(c) || c is '"' or '<' or '>';

    /// <summary>
    /// Finds <c>scheme://...</c> URL spans in <paramref name="text"/> in linear time, avoiding regex backtracking on long messages while
    /// preserving apostrophes, backticks, and nested <c>scheme://</c> values inside query strings and fragments. Upstream's <c>findUrlSpans</c>.
    /// </summary>
    private static List<UrlSpan> FindUrlSpans(string text)
    {
        var spans = new List<UrlSpan>();
        var search = 0;
        while (search < text.Length)
        {
            var sep = text.IndexOf("://", search, StringComparison.Ordinal);
            if (sep == -1)
            {
                break;
            }

            if (SchemeStartBefore(text, sep, search) is not { } start)
            {
                search = sep + 3;
                continue;
            }

            char? openQuote = start > 0 ? text[start - 1] : null;
            // Cap before a subsequent scheme marker only while still outside query/fragment so nested redirect URLs stay inside the outer span.
            var nextSep = text.IndexOf("://", sep + 3, StringComparison.Ordinal);
            var cap = text.Length;
            if (nextSep != -1 && SchemeStartBefore(text, nextSep, sep + 3) is { } nextStart)
            {
                var hasQueryOrHash = false;
                for (var i = sep + 3; i < nextStart; i++)
                {
                    var c = text[i];
                    if (c is '?' or '#')
                    {
                        hasQueryOrHash = true;
                        break;
                    }

                    if (EndsSpan(c))
                    {
                        break;
                    }
                }

                if (!hasQueryOrHash)
                {
                    cap = nextStart;
                }
            }

            var end = sep + 3;
            while (end < cap)
            {
                var ch = text[end];
                if (EndsSpan(ch))
                {
                    break;
                }

                // Only treat ' or ` as a closing delimiter when the URL opened with that quote and is followed by whitespace/end.
                if (ch is '\'' or '`' && ch == openQuote && (end + 1 == cap || char.IsWhiteSpace(text[end + 1])))
                {
                    break;
                }

                end++;
            }

            var advanceTo = end;
            while (end > sep + 3 && text[end - 1] is ')' or ',' or '.' or ';' or ':' or '!' or '?')
            {
                end--;
            }

            spans.Add(new UrlSpan(start, end, text[start..end]));
            search = advanceTo > sep + 3 ? advanceTo : sep + 3;
        }

        return spans;
    }

    /// <summary>True when a parsed URL carries userinfo, a query string, or a fragment. Upstream's <c>isSensitiveParsedUrl</c>.</summary>
    private static bool IsSensitiveParsedUrl(WhatwgUrl parsed) =>
        parsed.Username != "" || parsed.Password != "" || parsed.Search != "" || parsed.Hash != "";

    /// <summary>Fallback check when a candidate URL fails to parse (malformed brackets with credentials or query). Upstream's <c>isSensitiveRawUrl</c>.</summary>
    private static bool IsSensitiveRawUrl(string raw)
    {
        var sep = raw.IndexOf("://", StringComparison.Ordinal);
        if (sep == -1)
        {
            return false;
        }

        var body = raw[(sep + 3)..];
        var slash = body.IndexOf('/');
        var authority = slash == -1 ? body : body[..slash];
        return authority.Contains('@', StringComparison.Ordinal)
            || body.Contains('?', StringComparison.Ordinal)
            || body.Contains('#', StringComparison.Ordinal);
    }

    /// <summary>Residual query/fragment token (<c>callback?code=...</c>, <c>/cb?token=...</c>, <c>.//cb?t=1</c>) after <c>scheme://</c> redaction. Upstream's <c>RESIDUAL_QUERY_OR_HASH</c>.</summary>
    [GeneratedRegex(@"\S[?#]\S", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ResidualQueryOrHash();

    /// <summary>Protocol-relative userinfo (<c>//user:pass@host</c>) after <c>scheme://</c> redaction. Upstream's <c>PROTOCOL_RELATIVE_USERINFO</c>.</summary>
    [GeneratedRegex(
        @"(?:^|[\s""'`(,=<:])//[^\s""<>/?#]+@",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex ProtocolRelativeUserinfo();

    /// <summary>
    /// True when <paramref name="text"/> still contains an unredacted query/fragment marker or protocol-relative userinfo after
    /// <see cref="RedactUrlsInText"/>. Navigation failure paths fail closed to a generic fallback when this triggers. Upstream's <c>hasResidualSensitiveUrl</c>.
    /// </summary>
    internal static bool HasResidualSensitiveUrl(string text) =>
        ResidualQueryOrHash().IsMatch(text) || ProtocolRelativeUserinfo().IsMatch(text);

    /// <summary>True when free-form text contains a sensitive <c>scheme://</c> URL or residual query/fragment/protocol-relative userinfo. Upstream's <c>containsSensitiveUrl</c>.</summary>
    internal static bool ContainsSensitiveUrl(string text)
    {
        foreach (var span in FindUrlSpans(text))
        {
            var parsed = WhatwgUrl.Parse(span.Raw);
            if (parsed is not null ? IsSensitiveParsedUrl(parsed) : IsSensitiveRawUrl(span.Raw))
            {
                return true;
            }
        }

        return HasResidualSensitiveUrl(text);
    }

    /// <summary>Strips userinfo, query strings, and fragments from <c>scheme://</c> URLs inside free-form error text. Upstream's <c>redactUrlsInText</c>.</summary>
    internal static string RedactUrlsInText(string text)
    {
        var spans = FindUrlSpans(text);
        if (spans.Count == 0)
        {
            return text;
        }

        var output = new StringBuilder();
        var cursor = 0;
        foreach (var (start, end, raw) in spans)
        {
            var parsed = WhatwgUrl.Parse(raw);
            if (parsed is not null)
            {
                if (!IsSensitiveParsedUrl(parsed))
                {
                    continue;
                }

                parsed.ClearSensitiveParts();
                output.Append(text, cursor, start - cursor).Append(parsed.Href);
            }
            else
            {
                if (!IsSensitiveRawUrl(raw))
                {
                    continue;
                }

                output.Append(text, cursor, start - cursor).Append("<redacted-url>");
            }

            cursor = end;
        }

        return cursor == 0 ? text : output.Append(text, cursor, text.Length - cursor).ToString();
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
