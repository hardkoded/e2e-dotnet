// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>A URL pattern compiled once against the base URL (upstream's <c>UrlPattern</c>).</summary>
/// <param name="Matches">Whether a URL matches the pattern.</param>
/// <param name="Label">The pattern as a failed wait prints it: a string resolved against the base, a RegExp as written.</param>
internal sealed record UrlPattern(Func<string, bool> Matches, string Label);

/// <summary>
/// The web engine's one URL pattern grammar, Playwright's (upstream's <c>url-glob.ts</c>). <c>WaitForURLAsync</c>, <c>RouteAsync</c>,
/// <c>UnrouteAsync</c>, <c>WaitForResponseAsync</c>, and <c>WaitForRequestAsync</c> read every string as a URL glob, so one with no
/// wildcard matches that URL exactly, and a Regex against the full URL. <c>expect(browser).ToHaveURLAsync</c> compares a string exactly.
/// </summary>
internal static partial class UrlGlob
{
    /// <summary>Schemes whose URLs Playwright never resolves against a base, so a glob that starts with one stays as written.</summary>
    private static readonly string[] UnresolvedGlobSchemes = ["about:", "data:", "chrome:", "edge:", "file:"];

    private static readonly Dictionary<string, int> DefaultPorts = new(StringComparer.Ordinal)
    {
        ["http:"] = 80,
        ["ws:"] = 80,
        ["https:"] = 443,
        ["wss:"] = 443,
        ["ftp:"] = 21,
    };

    // A glob alternative can cross a delimiter. Check the actual URL component
    // only after seeing the corresponding percent-encoded bytes.
    private const string UrlPath = @"[a-z][a-z0-9+.-]*:(?:\/\/[^/?#]*\/|\/(?!\/))[^?#]*";
    private const string UrlQuery = @"[^?#]*\?[^#]*";
    private const string UrlFragment = @"[^#]*#[\s\S]*";
    private const string SpecialQuery = @"(?:https?|wss?|ftp|file):[^?#]*\?[^#]*";
    private const string PathQueryFragment = UrlPath + "|" + UrlQuery + "|" + UrlFragment;

    private static readonly Dictionary<char, string> EncodedLiterals = new()
    {
        ['\''] = EncodedLiteral('\'', SpecialQuery),
        ['`'] = EncodedLiteral('`', UrlPath + "|" + UrlFragment),
        ['"'] = EncodedLiteral('"', PathQueryFragment),
        ['<'] = EncodedLiteral('<', PathQueryFragment),
        ['>'] = EncodedLiteral('>', PathQueryFragment),
        ['^'] = EncodedLiteral('^', UrlPath),
        ['{'] = EncodedLiteral('{', UrlPath),
        ['}'] = EncodedLiteral('}', UrlPath),
        ['|'] = EncodedLiteral('|', UrlPath),
    };

    /// <summary>
    /// Compiles a <c>WaitForURL</c>, <c>Route</c>, <c>Unroute</c>, <c>WaitForResponse</c>, or <c>WaitForRequest</c> string pattern in
    /// Playwright's URL glob grammar (upstream's <c>urlPattern</c>). The empty string matches any URL, and a <see cref="Regex"/> tests the
    /// full URL. A string with no <c>*</c>, <c>{</c>, <c>}</c>, or <c>\</c> matches the one URL it resolves to. <paramref name="baseOf"/> is
    /// read only for a string that needs it, so a target with no app URL takes every other pattern. A glob that nests a <c>{</c> or leaves one
    /// unmatched is <c>INVALID_ARGUMENT</c> here, before it is resolved or anything is matched.
    /// </summary>
    public static UrlPattern UrlPattern(object expected, Func<string> baseOf)
    {
        if (expected is Regex regex)
        {
            return new UrlPattern(url => regex.IsMatch(Serialized(url)), Routes.PatternLabel(regex));
        }

        var value = (string)expected;
        if (value.Length == 0)
        {
            return new UrlPattern(_ => true, "");
        }

        // Refuse a bad `{` in the glob as written, before resolving: `..` can drop the segment that holds it (`/{bad/../x`).
        UrlGlobSource(value);
        if (value.IndexOfAny(['*', '{', '}', '\\']) < 0)
        {
            // The URL parser normalizes the whole string, query included, as it does the browser's URL, so the two compare as they are.
            var baseHref = BaseFor(value, baseOf);
            var parsed = WhatwgUrl.Parse(value, baseHref);
            var exact = parsed?.Href ?? value;
            // A `|` in a path also matches its percent-encoded spelling, as Chromium reports.
            var spellings = new HashSet<string>(StringComparer.Ordinal) { exact };
            if (parsed is not null)
            {
                var encoded = PercentEncodePathPipes(exact);
                if (!string.Equals(encoded, exact, StringComparison.Ordinal))
                {
                    spellings.Add(encoded);
                }
            }

            return new UrlPattern(url => spellings.Contains(Serialized(url)), exact);
        }

        var (glob, pattern) = ResolveUrlPattern(value, baseOf);
        var authority = SchemeAndPort().Match(value);
        if (authority.Success && IsSchemePattern(authority.Groups[1].Value))
        {
            var schemePattern = new Regex(
                UrlGlobSource(authority.Groups[1].Value.ToLowerInvariant()),
                RegexOptions.CultureInvariant
            );
            var defaults = new Dictionary<string, Regex>(StringComparer.Ordinal);
            var port = long.TryParse(authority.Groups[3].Value, CultureInfo.InvariantCulture, out var parsedPort)
                ? parsedPort
                : -1;
            foreach (var (protocol, defaultPort) in DefaultPorts)
            {
                if (port == defaultPort && schemePattern.IsMatch(protocol))
                {
                    var concrete = protocol + authority.Groups[2].Value + value[authority.Length..];
                    defaults[protocol] = ResolveUrlPattern(concrete, baseOf).Pattern;
                }
            }

            return new UrlPattern(
                url =>
                {
                    var href = Serialized(url);
                    var protocol = href[..(href.IndexOf(':') + 1)];
                    return (defaults.TryGetValue(protocol, out var defaultPattern) ? defaultPattern : pattern).IsMatch(
                        href
                    );
                },
                glob
            );
        }

        return new UrlPattern(url => pattern.IsMatch(Serialized(url)), glob);
    }

    /// <summary>Keeps valid alternatives when URL normalization splits a brace group (upstream's <c>resolveUrlPattern</c>).</summary>
    private static (string Glob, Regex Pattern) ResolveUrlPattern(string input, Func<string> baseOf)
    {
        var glob = ResolveUrlGlob(input, baseOf);
        try
        {
            return (glob, new Regex(UrlGlobSource(glob), RegexOptions.CultureInvariant));
        }
        catch (TestException)
        {
            var preserved = ResolveUrlGlob(input, baseOf, true);
            return (preserved, new Regex(UrlGlobSource(preserved), RegexOptions.CultureInvariant));
        }
    }

    /// <summary>
    /// The expected URL as <c>ToHaveURL</c> compares it: a string resolved against the base, so it reads beside the absolute observed URL.
    /// A string that does not parse, and a Regex, print as written (upstream's <c>describeExpectedUrl</c>).
    /// </summary>
    public static string DescribeExpectedUrl(object expected, string baseHref) =>
        expected is string text ? WhatwgUrl.Parse(text, baseHref)?.Href ?? text : Routes.PatternLabel(expected);

    /// <summary>
    /// Whether a glob's first segment is in a scheme's place: it ends in <c>:</c> and holds no <c>?</c> or <c>#</c>, so
    /// <c>login?next=https:</c> is a relative path whose query holds a URL.
    /// </summary>
    private static bool InSchemePlace(string segment) => segment.EndsWith(':') && segment.IndexOfAny(['?', '#']) < 0;

    /// <summary>Whether a scheme segment is a pattern rather than a scheme: it holds a <c>*</c> or a <c>{</c>, as Playwright reads it.</summary>
    private static bool IsSchemePattern(string segment) => segment.Contains('*') || segment.Contains('{');

    /// <summary>The current URL as <c>urlMatches</c> compares it: serialized by the URL parser, else as given.</summary>
    private static string Serialized(string url) => WhatwgUrl.Parse(url)?.Href ?? url;

    /// <summary>The <paramref name="href"/> with every <c>|</c> in its path replaced by <c>%7C</c>, the spelling Chromium reports.</summary>
    private static string PercentEncodePathPipes(string href)
    {
        var start = href.IndexOf("://");
        start = start < 0 ? 0 : start + 3;
        while (start < href.Length && href[start] is not ('/' or '?' or '#'))
        {
            start++;
        }

        if (start >= href.Length || href[start] is not '/')
        {
            return href;
        }

        var end = start;
        while (end < href.Length && href[end] is not ('?' or '#'))
        {
            end++;
        }

        return href[..start] + href[start..end].Replace("|", "%7C") + href[end..];
    }

    /// <summary>Escapes one character for literal use inside a regex source.</summary>
    private static string EscapeRegexChar(string ch) =>
        ch.Length == 1 && (char.IsAsciiLetterOrDigit(ch[0]) || ch[0] is '_' or '-') ? ch : "\\" + ch;

    private static string EncodedLiteral(char character, string component)
    {
        var encoded = character == '\'' ? "%27" : WhatwgUrl.EncodeUriComponent(character.ToString());
        return $"(?:{EscapeRegexChar(character.ToString())}|(?={encoded})(?<=^(?:{component})){encoded})";
    }

    /// <summary>
    /// One literal glob character as a regex source. Printable punctuation that the browser encodes follows the rules of its URL
    /// component. Other printable ASCII stays literal, and non-ASCII text and spaces match their encoding.
    /// </summary>
    private static string LiteralSource(string ch)
    {
        if (ch.Length == 1 && EncodedLiterals.TryGetValue(ch[0], out var spelling))
        {
            return spelling;
        }

        if (ch.Length == 1 && ch[0] >= 0x21 && ch[0] <= 0x7e)
        {
            return EscapeRegexChar(ch);
        }

        string encoded;
        try
        {
            encoded = WhatwgUrl.EncodeUriComponent(ch);
        }
        catch (FormatException)
        {
            return EscapeRegexChar(ch);
        }

        return string.Concat(encoded.Select(c => EscapeRegexChar(c.ToString())));
    }

    /// <summary>
    /// The base a string resolves against, read only when the string needs one. A real or globbed scheme and a full URL stand alone, while
    /// <c>a_b:/x</c> and <c>login?next=https://...</c> are relative. <c>http:/x</c>, <c>http:x</c>, and a globbed <c>http{,s}:/x</c> are
    /// relative to a base of that scheme, and the full URLs they parse to on a target with no app URL.
    /// </summary>
    private static string? BaseFor(string glob, Func<string> baseOf)
    {
        var first = glob.Split('/', 2)[0];
        var noAuthority =
            NoAuthoritySpecial().IsMatch(glob)
            || (
                InSchemePlace(first)
                && IsSchemePattern(first)
                && !glob.StartsWith(first + "//", StringComparison.Ordinal)
            );
        if (noAuthority)
        {
            try
            {
                return baseOf();
            }
            catch (TestException)
            {
                return null;
            }
        }

        var scheme = InSchemePlace(first) && (RealScheme().IsMatch(first) || IsSchemePattern(first));
        return scheme || WhatwgUrl.CanParse(glob) ? null : baseOf();
    }

    private static readonly char[] ComponentPunctuation = ['\'', '`', '"', '<', '>', '^'];

    /// <summary>Find a punctuation-bearing authority using the URL parser's slash and base rules.</summary>
    private static int AuthoritySegment(string[] segments, string? baseHref, string tag)
    {
        var first = StartControls().Replace(segments[0], "");
        first = TabsAndNewlines().Replace(first, "");
        var scheme = SchemePrefix().Match(first) is { Success: true } match ? match.Value : "";
        var index = -1;
        for (var i = 0; i < segments.Length; i++)
        {
            if (i == 0 ? first != scheme : TabsAndNewlines().Replace(segments[i], "") != "")
            {
                index = i;
                break;
            }
        }

        if (index < 0 || segments[index].IndexOfAny(ComponentPunctuation) < 0)
        {
            return -1;
        }

        var prefix = index == 0 ? scheme : string.Join('/', segments.Take(index)) + "/";
        var host = tag + "authority";
        return WhatwgUrl.Parse(prefix + host, baseHref)?.Hostname == host ? index : -1;
    }

    /// <summary>
    /// Resolves a relative URL glob against the base URL, as Playwright's <c>resolveGlobBase</c> does: each path segment that holds a glob
    /// character is swapped for a placeholder the URL parser leaves alone, the rest resolves, and the segments go back, lowercased where
    /// they landed in the origin (the scheme and host match in any case). Unlike Playwright, which hides a <c>#</c> in a placeholder and so
    /// lets a <c>..</c> after it eat a path segment, a fragment is held behind its <c>#</c> like a query. A glob that starts with <c>*</c>
    /// matches any origin and stays as written; so does one that starts with an unresolved scheme, or does not parse against the base.
    /// </summary>
    private static string ResolveUrlGlob(string glob, Func<string> baseOf, bool preserveDotSegments = false)
    {
        if (glob.StartsWith('*'))
        {
            return glob;
        }

        var baseHref = BaseFor(glob, baseOf);
        if (UnresolvedGlobSchemes.Any(scheme => glob.StartsWith(scheme, StringComparison.Ordinal)))
        {
            return glob;
        }

        // Match the URL parser's input preprocessing before placeholders hide literal whitespace.
        var segments = TabsAndNewlines().Replace(StartAndEndControls().Replace(glob, ""), "").Split('/');
        var first = segments[0];
        var schemeGlob = InSchemePlace(first) && IsSchemePattern(first) ? first.ToLowerInvariant() : null;
        if (schemeGlob is not null)
        {
            // The placeholder scheme must keep the explicit port for non-default matches.
            var explicitPort = SchemeAndPort().Match(glob);
            segments[0] =
                explicitPort.Success
                && long.TryParse(explicitPort.Groups[3].Value, CultureInfo.InvariantCulture, out var port)
                && port == DefaultPorts["http:"]
                    ? "https:"
                    : "http:";
        }

        // The URL parser can create marker text, for example by decoding a hostname.
        var normalizedGlob = WhatwgUrl.Parse(string.Join('/', segments), baseHref)?.Href;
        var normalizedBase = baseHref is null ? null : WhatwgUrl.Parse(baseHref)?.Href;
        var tag = "$_";
        while (
            new[] { glob, baseHref, normalizedGlob, normalizedBase }.Any(input =>
                input?.Contains(tag, StringComparison.Ordinal) == true
            )
        )
        {
            tag += "_";
        }

        var authority = AuthoritySegment(segments, baseHref, tag);
        var originals = new Dictionary<string, string>(StringComparer.Ordinal);
        string Hold(string original)
        {
            if (original.Length == 0)
            {
                return "";
            }

            // A marker ends without the leading '$', so adjacent input cannot start a marker inside it.
            var placeholder = tag + originals.Count.ToString(CultureInfo.InvariantCulture) + "z";
            originals[placeholder] = original;
            return placeholder;
        }

        var relative = string.Join(
            '/',
            segments.Select(
                (segment, index) =>
                {
                    if (index == 0 && InSchemePlace(segment))
                    {
                        return segment;
                    }

                    // Leave a literal host or dot segment visible to the URL parser even
                    // when the query or fragment that follows it contains a wildcard.
                    var end = segment.IndexOfAny(['?', '#']);
                    var prefix = end == -1 ? segment : segment[..end];
                    var suffix = end == -1 ? "" : segment[end] + Hold(segment[(end + 1)..]);
                    if (prefix.IndexOfAny(['*', '{', '}', '\\']) >= 0)
                    {
                        return Hold(prefix) + suffix;
                    }

                    if (preserveDotSegments && DotSegment().IsMatch(prefix))
                    {
                        return Hold(prefix) + suffix;
                    }

                    if (index == authority)
                    {
                        return prefix + suffix;
                    }

                    // A delimiter in an earlier alternative does not determine the actual
                    // component of a literal in this segment. Preserve its spelling.
                    return string.Concat(
                            prefix.Select(c => ComponentPunctuation.Contains(c) ? Hold(c.ToString()) : c.ToString())
                        ) + suffix;
                }
            )
        );
        var url = WhatwgUrl.Parse(relative, baseHref);
        if (url is null)
        {
            return glob;
        }

        // Glob syntax from the input is held in markers. Escape syntax introduced by host normalization.
        var href = SchemeAndHost()
            .Replace(url.Href, match =>
                match.Groups[1].Value + HostGlobSyntax().Replace(match.Groups[2].Value, m => "\\" + m.Value)
            );
        var resolved = Regex.Replace(
            href,
            Regex.Escape(tag) + "[0-9]+z",
            match =>
            {
                if (!originals.TryGetValue(match.Value, out var original))
                {
                    return match.Value;
                }

                return url.Origin.Contains(match.Value, StringComparison.Ordinal)
                    ? original.ToLowerInvariant()
                    : original;
            },
            RegexOptions.CultureInvariant
        );
        return schemeGlob is null ? resolved : schemeGlob + resolved[url.Protocol.Length..];
    }

    /// <summary>
    /// Compiles a URL glob to a regex source matching the whole URL, in Playwright's grammar: <c>*</c> matches within one path segment,
    /// <c>**</c> across <c>/</c> (a <c>**</c> segment may also match none), <c>{a,b}</c> matches either, and <c>\</c> escapes the next
    /// character. <c>?</c> and everything else is literal, so a query string reads as written, with literals encoded by
    /// <see cref="LiteralSource"/>. A nested or unbalanced <c>{</c> is <c>INVALID_ARGUMENT</c>.
    /// </summary>
    private static string UrlGlobSource(string glob)
    {
        TestException Invalid(string problem) =>
            new("INVALID_ARGUMENT", "URL glob " + Routes.PatternLabel(glob) + " " + problem);

        // The whole character (code point) at `index`, so an astral one is encoded as one.
        string CharAt(int index) =>
            char.IsHighSurrogate(glob[index]) && index + 1 < glob.Length && char.IsLowSurrogate(glob[index + 1])
                ? glob.Substring(index, 2)
                : glob[index].ToString();

        var source = new StringBuilder("^");
        var inGroup = false;
        for (var i = 0; i < glob.Length; i++)
        {
            var ch = CharAt(i);
            if (ch == "\\" && i + 1 < glob.Length)
            {
                var next = CharAt(i + 1);
                source.Append(LiteralSource(next));
                i += next.Length;
                continue;
            }

            if (ch == "*")
            {
                var before = i > 0 ? glob[i - 1] : (char?)null;
                var stars = 1;
                while (i + 1 < glob.Length && glob[i + 1] == '*')
                {
                    stars++;
                    i++;
                }

                if (stars == 1)
                {
                    source.Append("([^/]*)");
                }
                else if (i + 1 < glob.Length && glob[i + 1] == '/')
                {
                    source.Append(before == '/' ? "((.+/)|)" : "(.*/)");
                    i++;
                }
                else
                {
                    source.Append("(.*)");
                }

                continue;
            }

            if (ch == "{")
            {
                if (inGroup)
                {
                    throw Invalid("nests a '{'");
                }

                inGroup = true;
                source.Append('(');
            }
            else if (ch == "}")
            {
                if (!inGroup)
                {
                    throw Invalid("has an unmatched '}'");
                }

                inGroup = false;
                source.Append(')');
            }
            else if (ch == "," && inGroup)
            {
                source.Append('|');
            }
            else
            {
                source.Append(LiteralSource(ch));
            }

            i += ch.Length - 1;
        }

        if (inGroup)
        {
            throw Invalid("has an unmatched '{'");
        }

        return source.Append("\\z").ToString();
    }

    [GeneratedRegex("^(?:https?|wss?|ftp):(?!//)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoAuthoritySpecial();

    [GeneratedRegex("^[a-z][a-z0-9+.-]*:$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RealScheme();

    [GeneratedRegex("^[a-z][a-z0-9+.-]*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SchemePrefix();

    // The URL parser strips these characters at the start of its input.
    [GeneratedRegex("^[\\x00-\\x20]+", RegexOptions.CultureInvariant)]
    private static partial Regex StartControls();

    // The URL parser strips these characters at the start and end of its input.
    [GeneratedRegex("^[\\x00-\\x20]+|[\\x00-\\x20]+\\z", RegexOptions.CultureInvariant)]
    private static partial Regex StartAndEndControls();

    // A scheme (a glob alternative passes as a pattern), an authority, and an explicit port before the path or end.
    [GeneratedRegex(
        "^((?:[a-z0-9+.*-]|\\{[a-z0-9+.*,-]*\\})+:)(//[^/?#]*?):(\\d+)(?=[/?#]|\\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex SchemeAndPort();

    // The scheme and authority of a serialized URL, as host normalization writes them.
    [GeneratedRegex("^(\\w[\\w+.-]*://)([^/?#]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SchemeAndHost();

    // Glob syntax that host normalization introduces, not held in a marker.
    [GeneratedRegex("[*{}]", RegexOptions.CultureInvariant)]
    private static partial Regex HostGlobSyntax();

    // A literal dot segment, including percent-encoded spells, as the URL parser resolves it.
    [GeneratedRegex("^(?:\\.|%2e){1,2}\\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DotSegment();

    [GeneratedRegex("[\\t\\n\\r]", RegexOptions.CultureInvariant)]
    private static partial Regex TabsAndNewlines();
}
