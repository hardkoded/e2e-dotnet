// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.MobileExperimental;

/// <summary>
/// Upstream's <c>links.ts</c>. A device link is any app's custom scheme, so it is checked against a list of refused schemes: the ones
/// that read local content or inline a document, and the browser wrappers that carry one inside.
/// </summary>
internal static partial class Links
{
    /// <summary>The schemes a device link may not take: the ones that read local content or inline a document, and the browser wrappers that carry one inside. Upstream's <c>REFUSED_LINK_SCHEMES</c>.</summary>
    private static readonly HashSet<string> RefusedLinkSchemes =
    [
        "file:",
        "data:",
        "javascript:",
        "view-source:",
        "blob:",
        "filesystem:",
    ];

    /// <summary>
    /// Whether a link's scheme (with its colon, as <c>Uri.Scheme + ":"</c>) is one no app link may take, in any case. A device link is any app's
    /// custom scheme, so links are checked against this list rather than the http(s) rule navigation follows. Upstream's <c>isRefusedLinkScheme</c>.
    /// </summary>
    internal static bool IsRefusedLinkScheme(string protocol)
    {
        ArgumentNullException.ThrowIfNull(protocol);
        return RefusedLinkSchemes.Contains(protocol.ToLowerInvariant());
    }

    /// <summary>The schemes a device refuses beside the ones every link refuses. Upstream's <c>DEVICE_REFUSED_SCHEMES</c>.</summary>
    private static readonly HashSet<string> DeviceRefusedSchemes = ["intent:", "content:"];

    /// <summary>The C0 controls and the space, which a browser trims off both ends of a URL.</summary>
    private static readonly char[] EdgeCharacters = [.. Enumerable.Range(0, 0x21).Select(code => (char)code)];

    /// <summary>What the report shows for a link that did not parse, or an app id that looks like a link.</summary>
    private const string LinkPlaceholder = "<link>";

    private static readonly Dictionary<string, int> DefaultPorts = new()
    {
        ["http"] = 80,
        ["https"] = 443,
        ["ftp"] = 21,
        ["ws"] = 80,
        ["wss"] = 443,
    };

    /// <summary>
    /// What reads as a link rather than as an app: a <c>scheme:rest</c> string with no whitespace. A display name with a space
    /// (<c>Notes: Pro</c>) does not. Upstream's <c>LINK_SHAPE</c>.
    /// </summary>
    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9+.-]*):\S+\z")]
    private static partial Regex LinkShape();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*:")]
    private static partial Regex SchemePrefix();

    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9+.-]*):(.*)\z", RegexOptions.Singleline)]
    private static partial Regex SchemeSplit();

    /// <summary>Whether this string reads as a link rather than as an app. Upstream's <c>isLink</c>.</summary>
    public static bool IsLink(string value) => LinkShape().IsMatch(value.Trim());

    private static readonly HashSet<string> WebSchemes = new(StringComparer.Ordinal) { "http:", "https:" };

    /// <summary>
    /// <c>app.linkBase</c> as a target declares it: an absolute URL, or a bare custom scheme (<c>shopapp://</c>), with no query or
    /// fragment for a path to land after. The message never echoes the value: it may carry a token. Upstream's <c>checkLinkBase</c>.
    /// </summary>
    internal static string? CheckLinkBase(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationException("INVALID_CONFIG", $"app.linkBase must be a non-empty string");
        }

        if (!TryParseBase(value.Trim(), out var scheme))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"app.linkBase must be an absolute URL such as https://shop.example.com or a scheme such as shopapp://"
            );
        }

        if (IsRefusedLinkScheme(scheme + ":"))
        {
            throw new ConfigurationException("INVALID_CONFIG", $"app.linkBase names a refused scheme, {scheme}:");
        }

        // Checked on the raw string, which a path joins as written: the URL parser trims whitespace and drops an empty `?` or `#`.
        if (value.AsSpan().IndexOfAny('?', '#') >= 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"app.linkBase must have no query or fragment: a path joins its end"
            );
        }

        return string.Equals(value.Trim(), value, StringComparison.Ordinal)
            ? value
            : throw new ConfigurationException("INVALID_CONFIG", $"app.linkBase must have no surrounding whitespace");
    }

    private static bool TryParseBase(string value, out string scheme)
    {
        var match = SchemeSplit().Match(value);
        scheme = match.Success ? match.Groups[1].Value.ToLowerInvariant() : "";
        return match.Success && TryParse(value, out _);
    }

    /// <summary>
    /// .NET-only: a parsed link's <c>href</c>, what is sent to a device. <see cref="Uri.AbsoluteUri"/> rewrites a custom scheme's
    /// link (it lowercases the authority and adds a slash), where upstream's <c>URL</c> keeps what was written, so only a special
    /// scheme's link is read from it.
    /// </summary>
    public static string Href(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (DefaultPorts.ContainsKey(url.Scheme) || url.Scheme == "file")
        {
            return url.AbsoluteUri;
        }

        var written = url.OriginalString.Trim(EdgeCharacters);
        Span<byte> bytes = stackalloc byte[4];
        var href = new StringBuilder(url.Scheme).Append(':');
        foreach (var rune in written[(written.IndexOf(':', StringComparison.Ordinal) + 1)..].EnumerateRunes())
        {
            if (rune.Value is > ' ' and < 0x7F and not ('"' or '<' or '>'))
            {
                href.Append((char)rune.Value);
                continue;
            }

            foreach (var part in bytes[..rune.EncodeToUtf8(bytes)])
            {
                href.Append('%').Append(part.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return href.ToString();
    }

    // As a URL parser reads it: a special scheme takes a backslash as a slash, and any number of slashes before its authority.
    private static bool TryParse(string value, [NotNullWhen(true)] out Uri? url)
    {
        var match = SchemeSplit().Match(value);
        if (match.Success && DefaultPorts.ContainsKey(match.Groups[1].Value.ToLowerInvariant()))
        {
            value = match.Groups[1].Value + "://" + match.Groups[2].Value.Replace('\\', '/').TrimStart('/');
        }

        return Uri.TryCreate(value, UriKind.Absolute, out url);
    }

    /// <summary>
    /// The link a path opens under a link base: an absolute link as given, else the path joined to the base with one slash, none after a
    /// bare scheme (<c>shopapp://</c> and <c>/orders/42</c> join to <c>shopapp://orders/42</c>). Upstream's <c>joinLink</c>.
    /// </summary>
    public static string JoinLink(string linkBase, string link)
    {
        ArgumentNullException.ThrowIfNull(linkBase);
        ArgumentNullException.ThrowIfNull(link);
        if (SchemePrefix().IsMatch(link))
        {
            return link;
        }

        var tail = link.TrimStart('/');
        return linkBase.EndsWith("://", StringComparison.Ordinal)
            ? linkBase + tail
            : linkBase.TrimEnd('/') + "/" + tail;
    }

    /// <summary>
    /// The link <c>navigate</c> opens for <paramref name="input"/>, as <c>app.open(path)</c> or the agent wrote it. With a link base, a path
    /// joins it, and a link may take http(s) or the base's own scheme; without one, a path is <c>APP_URL_REQUIRED</c> and a link may take
    /// http(s) alone. A link with credentials is refused: they would reach the report and the cache. The agent names the link and a screen
    /// can tell it to, so any other scheme (<c>tel:</c>, <c>sms:</c>, another app's) would let app content dial, text, or run something on
    /// the device; a test opens one with <c>screen.navigate</c>. Upstream's <c>navigationLink</c>.
    /// </summary>
    public static Uri NavigationLink(string input, string? linkBase)
    {
        ArgumentNullException.ThrowIfNull(input);
        var trimmed = input.Trim();
        if (linkBase is null && !SchemePrefix().IsMatch(trimmed))
        {
            throw new ConfigurationException(
                "APP_URL_REQUIRED",
                "navigation needs app.linkBase to join a path to; the target declares none"
            );
        }

        // Never echoed: a link that failed to parse may carry a token anywhere.
        var joined = linkBase is null ? trimmed : JoinLink(linkBase, trimmed);
        if (!SchemePrefix().IsMatch(joined) || !TryParse(joined, out var url))
        {
            throw new ConfigurationException("POLICY_DENIED", "navigate needs a well-formed link");
        }

        DenyForbiddenScheme(url.Scheme + ":");

        // A path joined to a bare scheme reads its first segment as the authority, so `user:pass@host/path` would become userinfo.
        if (url.UserInfo.Length > 0)
        {
            throw new ConfigurationException("POLICY_DENIED", "navigate refuses a link with credentials");
        }

        var own = linkBase is null ? null : SchemeSplit().Match(linkBase).Groups[1].Value.ToLowerInvariant() + ":";
        if (!WebSchemes.Contains(url.Scheme + ":") && url.Scheme + ":" != own)
        {
            var allowed = own is null
                ? "http(s); declare app.linkBase to open a path or a link on its scheme"
                : $"http(s) or the link base's {own}";
            throw new ConfigurationException(
                "POLICY_DENIED",
                $"forbidden URL scheme: {url.Scheme}:; navigate takes {allowed}"
            );
        }

        return url;
    }

    /// <summary>
    /// The link <c>screen.navigate</c> opens for <paramref name="input"/>: a link of any scheme but a refused one, as <see cref="LinkTarget"/>
    /// parses it, or a path joined to <c>app.linkBase</c> (<c>APP_URL_REQUIRED</c> without one). Upstream's <c>screenLink</c>.
    /// </summary>
    public static Uri ScreenLink(string input, string? linkBase)
    {
        if (input is null)
        {
            throw new TestException("INVALID_ARGUMENT", "screen.navigate takes the link or path to open, as a string");
        }

        var trimmed = input.Trim();
        if (SchemePrefix().IsMatch(trimmed))
        {
            return LinkTarget(trimmed);
        }

        if (linkBase is null)
        {
            throw new ConfigurationException(
                "APP_URL_REQUIRED",
                "screen.navigate() needs app.linkBase to join a path to; the target declares none"
            );
        }

        return LinkTarget(JoinLink(linkBase, trimmed));
    }

    /// <summary>
    /// Parses a link a test asked to open. A string that is not an absolute URL is
    /// <c>INVALID_ARGUMENT</c>; a <c>file:</c>, <c>data:</c>, <c>javascript:</c>, <c>view-source:</c>,
    /// <c>blob:</c>, or <c>filesystem:</c> link is <c>POLICY_DENIED</c>, as it is for <c>app.open</c> on the
    /// web. The message never echoes the input: a malformed link can carry a magic-link token in its query,
    /// path, or userinfo, and nothing about a string that failed to parse says which part is safe to repeat.
    /// </summary>
    public static Uri LinkTarget(string input)
    {
        // As a browser reads a URL: edge whitespace and control characters go, and so do tabs and line breaks anywhere.
        var text = new string(input.Where(character => character is not ('\t' or '\n' or '\r')).ToArray()).Trim(
            EdgeCharacters
        );
        if (!SchemePrefix().IsMatch(text) || !TryParse(text, out var url))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "screen.navigate needs a path or an absolute URL such as myapp://orders/42 or https://example.com/verify"
            );
        }

        DenyForbiddenScheme(url.Scheme + ":");
        return url;
    }

    /// <summary>
    /// Refuses a link where an app is named by bundle id, package, or display name: one with a refused scheme is
    /// <c>POLICY_DENIED</c>, any other <c>INVALID_ARGUMENT</c> pointing at <c>screen.navigate</c>. The message never echoes the
    /// link, whose query may carry a magic-link token. Upstream's <c>assertAppId</c>.
    /// </summary>
    public static void AssertAppId(string app)
    {
        var link = LinkShape().Match(app.Trim());
        if (!link.Success)
        {
            return;
        }

        DenyForbiddenScheme(link.Groups[1].Value.ToLowerInvariant() + ":");
        throw new TestException(
            "INVALID_ARGUMENT",
            "an app opens by bundle id, package, or display name; open a deep link or web link with screen.navigate"
        );
    }

    /// <summary>
    /// The link as the report shows it: read as a URL parser reads it, then without its userinfo, query, or
    /// fragment, any of which may carry a credential (a magic link's one-time token, a <c>user:password@</c>
    /// login). A step label is kept for as long as the report is. A string that does not parse is never
    /// echoed, as <see cref="LinkTarget"/> never echoes it, and the label is a placeholder.
    /// </summary>
    public static string LinkLabel(string input)
    {
        // As a URL parser reads it: tabs and line breaks go anywhere, and edge whitespace and control characters go.
        var text = new string(input.Where(character => character is not ('\t' or '\n' or '\r')).ToArray()).Trim(
            EdgeCharacters
        );
        var scheme = SchemeSplit().Match(text);
        if (!scheme.Success)
        {
            return LinkPlaceholder;
        }

        var name = scheme.Groups[1].Value.ToLowerInvariant();
        var rest = scheme.Groups[2].Value;
        if (!DefaultPorts.TryGetValue(name, out var defaultPort) && name != "file")
        {
            return NonSpecialLabel(name, rest);
        }

        // A special scheme reads a backslash as a slash and takes any number of slashes before the authority.
        rest = rest.Replace('\\', '/');
        var start = 0;
        while (start < rest.Length && rest[start] == '/')
        {
            start++;
        }

        rest = rest[start..];
        var end = rest.AsSpan().IndexOfAny('/', '?', '#');
        var authority = end < 0 ? rest : rest[..end];
        var path = end < 0 ? string.Empty : rest[end..];
        var host = Authority(authority, out var port, lowercase: true);
        if (host is null || (host.Length == 0 && name != "file"))
        {
            return LinkPlaceholder;
        }

        var portText =
            port is null || port == defaultPort
                ? string.Empty
                : ":" + port.Value.ToString(CultureInfo.InvariantCulture);
        return name + "://" + host + portText + PathLabel(path, special: true);
    }

    /// <summary>
    /// The label of an <c>openApp</c> step: the app id as it is. <see cref="AssertAppId"/> refuses a link,
    /// but the step is labeled before it runs, so a string shaped like a link gets the placeholder instead
    /// of whatever userinfo it carries.
    /// </summary>
    public static string AppLabel(string app) => IsLink(app) ? LinkPlaceholder : app;

    private static string NonSpecialLabel(string scheme, string rest)
    {
        if (!rest.StartsWith("//", StringComparison.Ordinal))
        {
            // No authority: the path (or an opaque path) is all there is, and an @ in it is no userinfo.
            return scheme + ":" + PathLabel(rest, special: false);
        }

        rest = rest[2..];
        var end = rest.AsSpan().IndexOfAny('/', '?', '#');
        var authority = end < 0 ? rest : rest[..end];
        var path = end < 0 ? string.Empty : rest[end..];
        var host = Authority(authority, out var port, lowercase: false);
        if (host is null)
        {
            return LinkPlaceholder;
        }

        return scheme
            + "://"
            + host
            + (port is null ? string.Empty : ":" + port.Value.ToString(CultureInfo.InvariantCulture))
            + PathLabel(path, special: false);
    }

    /// <summary>The host and port of an authority, without its userinfo; <c>null</c> when it has a host or port no URL parser accepts.</summary>
    private static string? Authority(string authority, out int? port, bool lowercase)
    {
        port = null;
        var host = authority[(authority.LastIndexOf('@') + 1)..];
        var colon = host.StartsWith('[') ? host.IndexOf("]:", StringComparison.Ordinal) + 1 : host.LastIndexOf(':');
        if (colon > 0)
        {
            var digits = host[(colon + 1)..];
            host = host[..colon];
            if (digits.Length > 0)
            {
                if (
                    !digits.All(char.IsAsciiDigit)
                    || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                    || number > 65535
                )
                {
                    return null;
                }

                port = number;
            }
        }

        if (
            host.Any(character =>
                character <= ' '
                || character is '#' or '/' or '<' or '>' or '?' or '@' or '\\' or '^' or '|' or '%' or '\u007f'
            )
        )
        {
            return null;
        }

        return lowercase ? host.ToLowerInvariant() : host;
    }

    private static string PathLabel(string rest, bool special)
    {
        var cut = rest.AsSpan().IndexOfAny('?', '#');
        var path = (cut < 0 ? rest : rest[..cut]).Replace(" ", "%20", StringComparison.Ordinal);
        return special && path.Length == 0 ? "/" : path;
    }

    private static void DenyForbiddenScheme(string protocol)
    {
        if (IsRefusedLinkScheme(protocol) || DeviceRefusedSchemes.Contains(protocol.ToLowerInvariant()))
        {
            throw new ConfigurationException("POLICY_DENIED", $"forbidden URL scheme: {protocol}");
        }
    }
}
