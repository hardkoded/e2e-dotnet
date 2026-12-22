// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Internal;

/// <summary>
/// The checks of <c>context.setCookies</c> (upstream's <c>cookies.ts</c>). The shapes its <c>Cookie</c> type refuses (a value that
/// is not an array, a wrong field type, an unknown key) do not compile against <see cref="BrowserCookie"/>.
/// </summary>
internal static class Cookies
{
    /// <summary>Upstream's <c>MAX_EXPIRES</c>: the end of the year 9999.</summary>
    private const double MaxExpires = 253_402_300_799;

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly string[] SameSite = ["Strict", "Lax", "None"];

    /// <summary>Upstream's <c>validateCookies</c>: refuses the whole list with <c>INVALID_ARGUMENT</c> before any cookie is set.</summary>
    public static void ValidateCookies(IReadOnlyList<BrowserCookie> cookies)
    {
        if (cookies is null)
        {
            throw new TestException("INVALID_ARGUMENT", "context.setCookies takes an array of cookies, got null");
        }

        for (var index = 0; index < cookies.Count; index++)
        {
            var label = string.Create(CultureInfo.InvariantCulture, $"context.setCookies cookies[{index}]");
            if (cookies[index] is not { } cookie)
            {
                throw new TestException("INVALID_ARGUMENT", label + " must be an object, got null");
            }

            if (CookieProblem(cookie) is { } problem)
            {
                throw new TestException("INVALID_ARGUMENT", label + " " + problem);
            }
        }
    }

    /// <summary>Upstream's <c>isExpiry</c>: a Unix timestamp in seconds, or <c>-1</c> for a session cookie.</summary>
    public static bool IsExpiry(double expires) => expires == -1 || (expires >= 0 && expires <= MaxExpires);

    /// <summary>Upstream's <c>cookieProblem</c>.</summary>
    private static string? CookieProblem(BrowserCookie cookie)
    {
        if (cookie.Name is null)
        {
            return "name must be a string, got null";
        }

        if (cookie.Value is null)
        {
            return "value must be a string, got null";
        }

        if (cookie.Domain is { } domain && !IsHostName(domain))
        {
            return "domain must be a host name like \"example.com\" or \".example.com\", got " + Quoted(domain);
        }

        if (cookie.Url is not null && (cookie.Domain is not null || cookie.Path is not null))
        {
            return "takes url, or domain with an optional path, not both";
        }

        if (cookie.Url is null && cookie.Domain is null)
        {
            return "needs a url, or a domain with an optional path";
        }

        if (cookie.Expires is { } expires && !IsExpiry(expires))
        {
            return "expires must be a Unix timestamp in seconds (not milliseconds), got "
                + expires.ToString(CultureInfo.InvariantCulture);
        }

        if (cookie.SameSite is { } sameSite && !SameSite.Contains(sameSite, StringComparer.Ordinal))
        {
            return "sameSite must be \"Strict\", \"Lax\", or \"None\", got " + Quoted(sameSite);
        }

        return null;
    }

    /// <summary>Upstream's <c>isHostName</c>: the domain is the host the URL parser reads out of it, as written or in unicode.</summary>
    private static bool IsHostName(string domain)
    {
        var host = domain.StartsWith('.') ? domain[1..] : domain;
        if (WhatwgUrl.Parse("http://" + host) is not { } url)
        {
            return false;
        }

        var written = host.ToLowerInvariant();
        var hostname = url.Hostname;
        var labels = (hostname.EndsWith('.') ? hostname[..^1] : hostname).Split('.');
        return !labels.Contains("") && (hostname == written || DomainToUnicode(hostname) == written);
    }

    /// <summary>Node's <c>url.domainToUnicode</c>: empty for a name that does not decode.</summary>
    private static string DomainToUnicode(string hostname)
    {
        try
        {
            return new IdnMapping { AllowUnassigned = true, UseStd3AsciiRules = false }.GetUnicode(hostname);
        }
        catch (ArgumentException)
        {
            return "";
        }
    }

    /// <summary>A string as upstream's <c>describe</c> writes it (<c>JSON.stringify</c>).</summary>
    private static string Quoted(string value) => JsonSerializer.Serialize(value, Json);
}
