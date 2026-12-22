// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>
/// The WHATWG URL parser that upstream's <c>url-glob.ts</c> reaches through <c>URL.parse</c> and <c>URL.canParse</c>. <see cref="Uri"/> reads
/// other rules (it does not leave a custom scheme's query alone, escapes by other sets, and reads <c>/x</c> as a file path on Unix), so the
/// glob port parses with this one. It covers special and non-special schemes, relative references, dot segments, the percent-encode sets,
/// IDNA hosts and IPv4/IPv6 hosts. .NET-only: the standard library has no equivalent of <c>URL</c>.
/// </summary>
internal sealed partial class WhatwgUrl
{
    private static readonly Dictionary<string, int?> SpecialSchemes = new(StringComparer.Ordinal)
    {
        ["ftp"] = 21,
        ["file"] = null,
        ["http"] = 80,
        ["https"] = 443,
        ["ws"] = 80,
        ["wss"] = 443,
    };

    private string _scheme = "";
    private string _username = "";
    private string _password = "";
    private string? _host;
    private int? _port;
    private List<string>? _path;
    private string? _opaquePath;
    private string? _query;
    private string? _fragment;

    private WhatwgUrl() { }

    /// <summary>The serialized URL (<c>URL.href</c>).</summary>
    public string Href => Serialize();

    /// <summary>The scheme with its colon (<c>URL.protocol</c>).</summary>
    public string Protocol => _scheme + ":";

    /// <summary>The user name (<c>URL.username</c>).</summary>
    public string Username => _username;

    /// <summary>The password (<c>URL.password</c>).</summary>
    public string Password => _password;

    /// <summary>The fragment with its <c>#</c>, or empty (<c>URL.hash</c>).</summary>
    public string Hash => string.IsNullOrEmpty(_fragment) ? "" : "#" + _fragment;

    /// <summary>Clears the user name, password, query and fragment, as setting each of <c>username</c>, <c>password</c>, <c>search</c> and <c>hash</c> to <c>''</c> does.</summary>
    public void ClearSensitiveParts()
    {
        _username = "";
        _password = "";
        _query = null;
        _fragment = null;
    }

    /// <summary>The serialized host (<c>URL.hostname</c>), empty when there is none.</summary>
    public string Hostname => _host ?? "";

    /// <summary>The path (<c>URL.pathname</c>).</summary>
    public string Pathname => _opaquePath ?? string.Concat((_path ?? []).Select(segment => "/" + segment));

    /// <summary>The query with its <c>?</c>, or empty (<c>URL.search</c>).</summary>
    public string Search => string.IsNullOrEmpty(_query) ? "" : "?" + _query;

    /// <summary>
    /// Sets the query as <c>URL.search</c> does: tabs and line breaks are dropped, one leading <c>?</c> is removed, and the rest is
    /// percent-encoded with the query set of an HTTP(S) URL. An empty value clears the query.
    /// </summary>
    public void SetSearch(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var cleaned = TabsAndNewlines().Replace(value, "");
        if (cleaned.Length == 0)
        {
            _query = null;
            return;
        }

        _query = cleaned[0] == '?' ? cleaned[1..] : cleaned;
        _query = Encode(_query, SpecialQuerySet);
    }

    /// <summary>Drops the fragment, as a fetch response's <c>url</c> does: the server never sees it.</summary>
    public void RemoveFragment() => _fragment = null;

    /// <summary>The origin (<c>URL.origin</c>): scheme, host and port of a network URL, <c>null</c> for any other.</summary>
    public string Origin =>
        _scheme is "http" or "https" or "ws" or "wss" or "ftp"
            ? _scheme + "://" + _host + (_port is { } port ? ":" + port.ToString(CultureInfo.InvariantCulture) : "")
            : "null";

    /// <summary>Parses <paramref name="input"/> against <paramref name="baseHref"/> (<c>URL.parse</c>). <c>null</c> when it does not parse.</summary>
    public static WhatwgUrl? Parse(string input, string? baseHref = null)
    {
        WhatwgUrl? baseUrl = null;
        if (baseHref is not null)
        {
            baseUrl = Parse(baseHref);
            if (baseUrl is null)
            {
                return null;
            }
        }

        return ParseCore(input, baseUrl);
    }

    /// <summary><c>URL.canParse</c>.</summary>
    public static bool CanParse(string input, string? baseHref = null) => Parse(input, baseHref) is not null;

    /// <summary>Percent-encodes a string as JavaScript's <c>encodeURIComponent</c>. Throws <see cref="FormatException"/> for a lone surrogate.</summary>
    public static string EncodeUriComponent(string value)
    {
        var builder = new StringBuilder();
        foreach (var rune in EnumerateRunes(value))
        {
            if (rune.IsAscii && (char.IsAsciiLetterOrDigit((char)rune.Value) || "-_.!~*'()".Contains((char)rune.Value)))
            {
                builder.Append((char)rune.Value);
                continue;
            }

            var bytes = new byte[4];
            var count = rune.EncodeToUtf8(bytes);
            for (var i = 0; i < count; i++)
            {
                builder.Append('%').Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private static IEnumerable<Rune> EnumerateRunes(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                yield return new Rune(value[i], value[i + 1]);
                i++;
            }
            else if (char.IsSurrogate(value[i]))
            {
                throw new FormatException("URI malformed");
            }
            else
            {
                yield return new Rune(value[i]);
            }
        }
    }

    private static WhatwgUrl? ParseCore(string raw, WhatwgUrl? baseUrl)
    {
        var input = TabsAndNewlines().Replace(raw.Trim(Enumerable.Range(0, 0x21).Select(c => (char)c).ToArray()), "");
        var url = new WhatwgUrl();
        var schemeMatch = SchemePrefix().Match(input);
        string rest;
        if (schemeMatch.Success)
        {
            url._scheme = schemeMatch.Value[..^1].ToLowerInvariant();
            rest = input[schemeMatch.Length..];
            return ParseWithScheme(url, rest, baseUrl);
        }

        if (baseUrl is null)
        {
            return null;
        }

        if (baseUrl._opaquePath is not null)
        {
            if (!input.StartsWith('#'))
            {
                return null;
            }

            url.CopyBase(baseUrl);
            url._opaquePath = baseUrl._opaquePath;
            url._path = null;
            url._query = baseUrl._query;
            url._fragment = Encode(input[1..], FragmentSet);
            return url;
        }

        return ParseRelative(url, input, baseUrl);
    }

    private static WhatwgUrl? ParseWithScheme(WhatwgUrl url, string rest, WhatwgUrl? baseUrl)
    {
        var special = IsSpecial(url._scheme);
        if (url._scheme == "file")
        {
            return ParseFile(url, rest, baseUrl);
        }

        if (special)
        {
            if (baseUrl is not null && baseUrl._scheme == url._scheme && !StartsWithTwoSlashes(rest))
            {
                return ParseRelative(url, rest, baseUrl);
            }

            var trimmed = rest.TrimStart('/', '\\');
            return ParseAuthorityAndRest(url, trimmed);
        }

        if (rest.StartsWith("//", StringComparison.Ordinal))
        {
            return ParseAuthorityAndRest(url, rest[2..]);
        }

        if (rest.StartsWith('/'))
        {
            return ParsePathQueryFragment(url, rest[1..], leadingSlash: true);
        }

        // An opaque path: everything up to the query and fragment, encoded as C0 controls.
        var (path, query, fragment) = Split(rest);
        url._opaquePath = Encode(path, C0ControlSet);
        url._query = query is null ? null : Encode(query, C0ControlSet);
        url._fragment = fragment is null ? null : Encode(fragment, FragmentSet);
        return url;
    }

    private static WhatwgUrl? ParseFile(WhatwgUrl url, string rest, WhatwgUrl? baseUrl)
    {
        url._host = "";
        var slashes = rest.TakeWhile(c => c is '/' or '\\').Count();
        if (slashes >= 2)
        {
            var afterSlashes = rest[2..];
            var end = afterSlashes.IndexOfAny(['/', '\\', '?', '#']);
            var hostText = end < 0 ? afterSlashes : afterSlashes[..end];
            var remainder = end < 0 ? "" : afterSlashes[end..];
            if (hostText.Length > 0)
            {
                var host = ParseHost(hostText, special: true);
                if (host is null)
                {
                    return null;
                }

                url._host = host == "localhost" ? "" : host;
            }

            return AfterAuthority(url, remainder);
        }

        if (slashes == 1)
        {
            if (baseUrl is { _scheme: "file" })
            {
                url._host = baseUrl._host;
            }

            return ParsePathQueryFragment(url, rest[1..], leadingSlash: true);
        }

        if (baseUrl is { _scheme: "file" })
        {
            return ParseRelative(url, rest, baseUrl);
        }

        return ParsePathQueryFragment(url, rest, leadingSlash: true);
    }

    private static WhatwgUrl? ParseAuthorityAndRest(WhatwgUrl url, string text)
    {
        var special = IsSpecial(url._scheme);
        var end = text.IndexOfAny(special ? ['/', '\\', '?', '#'] : ['/', '?', '#']);
        var authority = end < 0 ? text : text[..end];
        var remainder = end < 0 ? "" : text[end..];
        var at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            var credentials = authority[..at];
            authority = authority[(at + 1)..];
            var colon = credentials.IndexOf(':');
            url._username = Encode(colon < 0 ? credentials : credentials[..colon], UserinfoSet);
            url._password = colon < 0 ? "" : Encode(credentials[(colon + 1)..], UserinfoSet);
            if (authority.Length == 0)
            {
                return null;
            }
        }

        string hostText = authority;
        string? portText = null;
        var inBrackets = false;
        for (var i = 0; i < authority.Length; i++)
        {
            if (authority[i] == '[')
            {
                inBrackets = true;
            }
            else if (authority[i] == ']')
            {
                inBrackets = false;
            }
            else if (authority[i] == ':' && !inBrackets)
            {
                hostText = authority[..i];
                portText = authority[(i + 1)..];
                break;
            }
        }

        if (hostText.Length == 0 && (special || portText is not null || at >= 0))
        {
            return null;
        }

        var host = ParseHost(hostText, special);
        if (host is null)
        {
            return null;
        }

        url._host = host;
        if (!string.IsNullOrEmpty(portText))
        {
            if (
                !portText.All(char.IsAsciiDigit)
                || !int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
                || port > 65535
            )
            {
                return null;
            }

            url._port =
                SpecialSchemes.TryGetValue(url._scheme, out var defaultPort) && defaultPort == port ? null : port;
        }

        return AfterAuthority(url, remainder);
    }

    private static WhatwgUrl? AfterAuthority(WhatwgUrl url, string remainder)
    {
        var special = IsSpecial(url._scheme);
        return StartsWithSlash(remainder, special)
            ? ParsePathQueryFragment(url, remainder[1..], leadingSlash: true)
            : ParsePathQueryFragment(url, remainder, leadingSlash: false);
    }

    private static WhatwgUrl? ParseRelative(WhatwgUrl url, string input, WhatwgUrl baseUrl)
    {
        url._scheme = baseUrl._scheme;
        var special = IsSpecial(url._scheme);
        if (special ? StartsWithTwoSlashes(input) : input.StartsWith("//", StringComparison.Ordinal))
        {
            if (url._scheme == "file")
            {
                return ParseFile(url, input, baseUrl);
            }

            return ParseAuthorityAndRest(url, special ? input.TrimStart('/', '\\') : input[2..]);
        }

        url.CopyBase(baseUrl);
        if (StartsWithSlash(input, special))
        {
            url._path = [];
            return ParsePathQueryFragment(url, input[1..], leadingSlash: true);
        }

        var (path, query, fragment) = Split(input);
        if (path.Length == 0)
        {
            url._path = [.. baseUrl._path ?? []];
            url._query = query is not null ? Encode(query, special ? SpecialQuerySet : QuerySet) : baseUrl._query;
            url._fragment = fragment is null ? null : Encode(fragment, FragmentSet);
            return url;
        }

        var segments = new List<string>(baseUrl._path ?? []);
        if (segments.Count > 0)
        {
            segments.RemoveAt(segments.Count - 1);
        }

        url._path = segments;
        return ParsePathQueryFragment(url, input, leadingSlash: false);
    }

    private static WhatwgUrl? ParsePathQueryFragment(WhatwgUrl url, string text, bool leadingSlash)
    {
        var special = IsSpecial(url._scheme);
        var (path, query, fragment) = Split(text);
        var segments = url._path ?? [];
        var parts = special ? path.Replace('\\', '/').Split('/') : path.Split('/');
        for (var i = 0; i < parts.Length && (leadingSlash || path.Length > 0); i++)
        {
            var part = parts[i];
            var last = i == parts.Length - 1;
            if (IsDoubleDot(part))
            {
                if (segments.Count > 0)
                {
                    segments.RemoveAt(segments.Count - 1);
                }

                if (last)
                {
                    segments.Add("");
                }
            }
            else if (IsSingleDot(part))
            {
                if (last)
                {
                    segments.Add("");
                }
            }
            else
            {
                segments.Add(Encode(part, PathSet));
            }
        }

        url._path = segments;
        if (special && segments.Count == 0)
        {
            segments.Add("");
        }

        url._query = query is null ? null : Encode(query, special ? SpecialQuerySet : QuerySet);
        url._fragment = fragment is null ? null : Encode(fragment, FragmentSet);
        return url;
    }

    private static (string Path, string? Query, string? Fragment) Split(string text)
    {
        string? fragment = null;
        var hash = text.IndexOf('#');
        if (hash >= 0)
        {
            fragment = text[(hash + 1)..];
            text = text[..hash];
        }

        string? query = null;
        var question = text.IndexOf('?');
        if (question >= 0)
        {
            query = text[(question + 1)..];
            text = text[..question];
        }

        return (text, query, fragment);
    }

    private static bool StartsWithTwoSlashes(string text) =>
        text.Length >= 2 && text[0] is '/' or '\\' && text[1] is '/' or '\\';

    private static bool StartsWithSlash(string text, bool special) =>
        text.Length > 0 && (text[0] == '/' || (special && text[0] == '\\'));

    private static bool IsSpecial(string scheme) => SpecialSchemes.ContainsKey(scheme);

    private static bool IsSingleDot(string segment) =>
        segment == "." || string.Equals(segment, "%2e", StringComparison.OrdinalIgnoreCase);

    private static bool IsDoubleDot(string segment) =>
        segment.ToLowerInvariant() is ".." or ".%2e" or "%2e." or "%2e%2e";

    private static string? ParseHost(string input, bool special)
    {
        if (input.StartsWith('['))
        {
            // A zone ID ("%12") is not part of a URL host, though IPAddress reads one.
            if (!input.EndsWith(']') || input.Contains('%'))
            {
                return null;
            }

            return
                IPAddress.TryParse(input[1..^1], out var address)
                && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
                ? "[" + SerializeIpv6(address) + "]"
                : null;
        }

        if (!special)
        {
            if (input.Any(c => ForbiddenHostChars.Contains(c) || c <= 0x1F || c == 0x7F))
            {
                return null;
            }

            return Encode(input, C0ControlSet);
        }

        string domain;
        try
        {
            domain = Uri.UnescapeDataString(input);
        }
        catch (UriFormatException)
        {
            return null;
        }

        string ascii;
        try
        {
            ascii = domain.All(char.IsAscii)
                ? domain.ToLowerInvariant()
                : new IdnMapping { AllowUnassigned = true, UseStd3AsciiRules = false }.GetAscii(
                    domain.ToLowerInvariant()
                );
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (
            ascii.Length == 0
            || ascii.Any(c =>
                ForbiddenHostChars.Contains(c) || ForbiddenDomainChars.Contains(c) || c <= 0x20 || c == 0x7F
            )
        )
        {
            return null;
        }

        return ParseIpv4(ascii) is { } numeric ? (numeric.Length == 0 ? null : numeric) : ascii;
    }

    /// <summary>
    /// The IPv6 serializer of the URL standard: hexadecimal pieces with the first longest run of zeros compressed.
    /// <c>IPAddress.ToString</c> writes an IPv4-mapped address dotted instead.
    /// </summary>
    private static string SerializeIpv6(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        var pieces = Enumerable.Range(0, 8).Select(i => (bytes[2 * i] << 8) | bytes[(2 * i) + 1]).ToArray();
        var (start, length) = (-1, 1);
        for (int i = 0, run = 0; i < pieces.Length; i++)
        {
            run = pieces[i] == 0 ? run + 1 : 0;
            if (run > length)
            {
                (start, length) = (i - run + 1, run);
            }
        }

        static string Join(IEnumerable<int> part) =>
            string.Join(':', part.Select(piece => piece.ToString("x", CultureInfo.InvariantCulture)));

        return start < 0 ? Join(pieces) : Join(pieces.Take(start)) + "::" + Join(pieces.Skip(start + length));
    }

    /// <summary>The IPv4 serialization of a host whose last label is a number, <c>""</c> when it is not an address, <c>null</c> when it is no number.</summary>
    private static string? ParseIpv4(string host)
    {
        var parts = host.Split('.').ToList();
        if (parts[^1].Length == 0 && parts.Count > 1)
        {
            parts.RemoveAt(parts.Count - 1);
        }

        var lastPart = parts[^1];
        if (lastPart.Length == 0 || !(lastPart.All(char.IsAsciiDigit) || LooksHex(lastPart)))
        {
            return null;
        }

        if (parts.Count > 4)
        {
            return "";
        }

        var numbers = new List<long>();
        foreach (var part in parts)
        {
            if (part.Length == 0 || !TryParseNumber(part, out var number))
            {
                return "";
            }

            numbers.Add(number);
        }

        for (var i = 0; i < numbers.Count - 1; i++)
        {
            if (numbers[i] > 255)
            {
                return "";
            }
        }

        if (numbers[^1] >= Math.Pow(256, 5 - numbers.Count))
        {
            return "";
        }

        var ipv4 = numbers[^1];
        for (var i = 0; i < numbers.Count - 1; i++)
        {
            ipv4 += numbers[i] * (long)Math.Pow(256, 3 - i);
        }

        return string.Join(
            '.',
            Enumerable.Range(0, 4).Select(i => ((ipv4 >> (8 * (3 - i))) & 0xFF).ToString(CultureInfo.InvariantCulture))
        );
    }

    private static bool LooksHex(string part) =>
        part.Length >= 2 && part[0] == '0' && part[1] is 'x' or 'X' && part[2..].All(char.IsAsciiHexDigit);

    private static bool TryParseNumber(string part, out long number)
    {
        number = 0;
        if (part.Length >= 2 && part[0] == '0' && part[1] is 'x' or 'X')
        {
            part = part[2..];
            return part.Length == 0
                || long.TryParse(part, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number);
        }

        if (part.Length >= 2 && part[0] == '0')
        {
            try
            {
                number = Convert.ToInt64(part[1..], 8);
                return true;
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
            {
                return false;
            }
        }

        return long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    private void CopyBase(WhatwgUrl baseUrl)
    {
        _scheme = baseUrl._scheme;
        _username = baseUrl._username;
        _password = baseUrl._password;
        _host = baseUrl._host;
        _port = baseUrl._port;
        _path = [];
        _opaquePath = null;
        _query = null;
        _fragment = null;
    }

    private string Serialize()
    {
        var builder = new StringBuilder(_scheme).Append(':');
        if (_host is not null)
        {
            builder.Append("//");
            if (_username.Length > 0 || _password.Length > 0)
            {
                builder.Append(_username);
                if (_password.Length > 0)
                {
                    builder.Append(':').Append(_password);
                }

                builder.Append('@');
            }

            builder.Append(_host);
            if (_port is { } port)
            {
                builder.Append(':').Append(port.ToString(CultureInfo.InvariantCulture));
            }
        }
        else if (_opaquePath is null && _path is { Count: > 1 } && _path[0].Length == 0)
        {
            builder.Append("/.");
        }

        if (_opaquePath is not null)
        {
            builder.Append(_opaquePath);
        }
        else
        {
            foreach (var segment in _path ?? [])
            {
                builder.Append('/').Append(segment);
            }
        }

        if (_query is not null)
        {
            builder.Append('?').Append(_query);
        }

        if (_fragment is not null)
        {
            builder.Append('#').Append(_fragment);
        }

        return builder.ToString();
    }

    private static string Encode(string text, Func<int, bool> set)
    {
        var builder = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (!set(rune.Value))
            {
                builder.Append(rune.ToString());
                continue;
            }

            var bytes = new byte[4];
            var count = rune.EncodeToUtf8(bytes);
            for (var i = 0; i < count; i++)
            {
                builder.Append('%').Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private static bool C0ControlSet(int c) => c <= 0x1F || c > 0x7E;

    private static bool FragmentSet(int c) => C0ControlSet(c) || c is ' ' or '"' or '<' or '>' or '`';

    private static bool QuerySet(int c) => C0ControlSet(c) || c is ' ' or '"' or '#' or '<' or '>';

    private static bool SpecialQuerySet(int c) => QuerySet(c) || c == '\'';

    private static bool PathSet(int c) => QuerySet(c) || c is '?' or '^' or '`' or '{' or '}';

    private static bool UserinfoSet(int c) =>
        PathSet(c) || c is '/' or ':' or ';' or '=' or '@' or '[' or '\\' or ']' or '|';

    private const string ForbiddenHostChars = "\t\n\r #/:<>?@[\\]^|";

    private const string ForbiddenDomainChars = "%";

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]*:")]
    private static partial Regex SchemePrefix();

    [GeneratedRegex("[\t\n\r]")]
    private static partial Regex TabsAndNewlines();
}
