// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Bidi.Install;
using Cookie = E2E.Engine.BrowserCookie;

namespace E2E.Bidi;

/// <summary>
/// A cookie's scope: where a request carries it. .NET-only: the structural parameter type of upstream's <c>cookieMatchesUrl</c>
/// (<c>{ domain, path, secure }</c>), which C# has no inline form for.
/// </summary>
/// <param name="Domain">The cookie's domain.</param>
/// <param name="Path">The cookie's path.</param>
/// <param name="Secure">Whether the cookie is secure.</param>
internal sealed record CookieScope(string Domain, string Path, bool Secure);

/// <summary>
/// The cookies <c>context.setCookies</c> takes, checked before the URL rule or the browser sees them, as <c>@e2e-dev/web</c> checks them.
/// A cookie the browser would refuse is the test's mistake, not the engine's. Port of upstream's <c>packages/bidi/src/cookies.ts</c>.
/// .NET-only holder name: C# has no free functions. The unknown-key and wrong-type checks of upstream's untyped <c>Cookie</c> are the C# type's.
/// </summary>
internal static partial class Cookies
{
    /// <summary>The latest <c>expires</c> taken: the end of the year 9999, in seconds. Upstream's <c>MAX_EXPIRES</c>.</summary>
    private const long MaxExpires = 253_402_300_799;

    private static readonly string[] s_sameSite = ["Strict", "Lax", "None"];

    /// <summary>Resolves a cookie URL under the harness's URL rule; only http(s) holds cookies. Upstream's <c>resolveCookieUrl</c>.</summary>
    public static string ResolveCookieUrl(string url, Func<string, string> resolveUrl)
    {
        ArgumentNullException.ThrowIfNull(resolveUrl);
        var target = resolveUrl(url);
        if (!HttpScheme().IsMatch(target))
        {
            throw new ConfigurationException("POLICY_DENIED", $"cookie URL must be http(s): {target}");
        }

        return target;
    }

    /// <summary>
    /// The absolute URLs <c>context.cookies</c> filters by, or null for no filter. A null element is the hole of upstream's sparse array: it
    /// is refused like any other non-string. Upstream's <c>resolveCookieUrls</c>.
    /// </summary>
    public static IReadOnlyList<string>? ResolveCookieUrls(
        IReadOnlyList<string?>? urls,
        Func<string, string> resolveUrl
    )
    {
        ArgumentNullException.ThrowIfNull(resolveUrl);
        if (urls is null)
        {
            return null;
        }

        var resolved = new List<string>(urls.Count);
        foreach (var url in urls)
        {
            if (url is null)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"context.cookies takes a URL or an array of URLs, got {Describe(url)}"
                );
            }

            resolved.Add(ResolveCookieUrl(url, resolveUrl));
        }

        return resolved;
    }

    /// <summary>The step label of a <c>context.cookies</c> call: the URLs as the test wrote them. Upstream's <c>cookieUrlsLabel</c>.</summary>
    public static string CookieUrlsLabel(IReadOnlyList<string?>? urls) =>
        urls is null ? "" : string.Join(", ", urls.Where(url => url is not null));

    /// <summary>Throws <c>INVALID_ARGUMENT</c> naming the first field the <c>Cookie</c> type does not allow. Upstream's <c>validateCookies</c>.</summary>
    public static void ValidateCookies(IReadOnlyList<Cookie?>? cookies)
    {
        if (cookies is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"context.setCookies takes an array of cookies, got {Describe(null)}"
            );
        }

        for (var index = 0; index < cookies.Count; index += 1)
        {
            var label = $"context.setCookies cookies[{index.ToString(CultureInfo.InvariantCulture)}]";
            if (cookies[index] is not { } cookie)
            {
                throw new TestException("INVALID_ARGUMENT", $"{label} must be an object, got {Describe(null)}");
            }

            if (CookieProblem(cookie) is { } problem)
            {
                throw new TestException("INVALID_ARGUMENT", $"{label} {problem}");
            }
        }
    }

    /// <summary>
    /// Whether a request to <paramref name="url"/> would carry the cookie: its domain matches the URL's host (a leading dot, or a cookie the
    /// browser stored for a parent domain, takes every subdomain), its path is a prefix of the URL's path on a segment boundary, and a secure
    /// cookie goes only to https or a loopback host. Upstream's <c>cookieMatchesUrl</c>.
    /// </summary>
    public static bool CookieMatchesUrl(CookieScope cookie, string url)
    {
        ArgumentNullException.ThrowIfNull(cookie);
        var target = new Uri(url);
        var host = target.Host.ToLowerInvariant();
        var domain = cookie.Domain.ToLowerInvariant();
        if (domain.StartsWith('.'))
        {
            domain = domain[1..];
        }

        if (host != domain && !(cookie.Domain.StartsWith('.') && host.EndsWith($".{domain}", StringComparison.Ordinal)))
        {
            return false;
        }

        var path = target.AbsolutePath == "" ? "/" : target.AbsolutePath;
        var prefix = cookie.Path == "" ? "/" : cookie.Path;
        if (
            path != prefix
            && !(
                path.StartsWith(prefix, StringComparison.Ordinal)
                && (prefix.EndsWith('/') || path[prefix.Length] == '/')
            )
        )
        {
            return false;
        }

        return !cookie.Secure
            || target.Scheme == "https"
            || host == "localhost"
            || host == "127.0.0.1"
            || host == "[::1]";
    }

    /// <summary>
    /// A stored cookie's SameSite as the fixture names it, or null for none. The protocol answers <c>default</c> for a cookie set with no
    /// SameSite: Chromium treats one as <c>Lax</c>, which the web engine reports too; Firefox, on the engine's profile, applies none, and
    /// refuses <c>None</c> on a cookie that is not secure, so the field is left out and the cookie can be set again as it was read. Upstream's
    /// <c>sameSiteOf</c>, whose <c>{ sameSite?: ... }</c> is the port's nullable string.
    /// </summary>
    public static string? SameSiteOf(string? sameSite, BrowserName browser) =>
        sameSite switch
        {
            "strict" => "Strict",
            "lax" => "Lax",
            "none" => "None",
            _ => browser == BrowserName.Chromium ? "Lax" : null,
        };

    private static string? CookieProblem(Cookie cookie)
    {
        // Name and Value are `required` strings: a null one gets past the type with `null!` or a binder.
        if (cookie.Name is null)
        {
            return $"name must be a string, got {Describe(null)}";
        }

        if (cookie.Value is null)
        {
            return $"value must be a string, got {Describe(null)}";
        }

        var domain = cookie.Domain;
        if (domain is not null && !IsHostName(domain))
        {
            return $"domain must be a host name like \"example.com\" or \".example.com\", got {Describe(domain)}";
        }

        if (cookie.Url is not null && (domain is not null || cookie.Path is not null))
        {
            return "takes url, or domain with an optional path, not both";
        }

        if (cookie.Url is null && domain is null)
        {
            return "needs a url, or a domain with an optional path";
        }

        if (cookie.Expires is { } expires && !IsExpiry(expires))
        {
            return $"expires must be a Unix timestamp in seconds (not milliseconds), got {Describe(expires)}";
        }

        return cookie.SameSite is { } sameSite && !s_sameSite.Contains(sameSite, StringComparer.Ordinal)
            ? $"sameSite must be \"Strict\", \"Lax\", or \"None\", got {Describe(sameSite)}"
            : null;
    }

    /// <summary>Seconds from 0 through the end of the year 9999, or <c>-1</c> for a session cookie.</summary>
    private static bool IsExpiry(long expires) => expires == -1 || (expires >= 0 && expires <= MaxExpires);

    /// <summary>
    /// Whether <paramref name="domain"/>, less a leading dot, parses back as only that host in the origin <c>setCookies</c> checks it
    /// under, changed at most in case or to punycode, with no empty label but a trailing dot's. A host the parser rewrites
    /// (<c>1.2.3</c> to <c>1.2.0.3</c>, <c>%41.com</c> to <c>a.com</c>) would put the URL rule on another host than the cookie's.
    /// </summary>
    private static bool IsHostName(string domain)
    {
        var host = domain.StartsWith('.') ? domain[1..] : domain;
        if (!Uri.TryCreate($"http://{host}", UriKind.Absolute, out var url))
        {
            return false;
        }

        var written = host.ToLowerInvariant();
        var hostname = url.IdnHost;
        var labels = (hostname.EndsWith('.') ? hostname[..^1] : hostname).Split('.');
        return !labels.Contains("", StringComparer.Ordinal) && (hostname == written || url.Host == written);
    }

    /// <summary>
    /// A value as an error message shows it: a string quoted, another primitive as written, anything else by its kind, never serialized.
    /// Null is <c>undefined</c>: the port's missing value, as an option left out is.
    /// </summary>
    private static string Describe(object? value) =>
        value switch
        {
            null => "undefined",
            string text => JsonSerializer.Serialize(text, s_quote),
            bool flag => flag ? "true" : "false",
            long number => number.ToString(CultureInfo.InvariantCulture),
            _ => "an object",
        };

    private static readonly JsonSerializerOptions s_quote = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [GeneratedRegex(@"^https?:", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex HttpScheme();
}
