// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text.Json;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Engine;

// Cookies on Chromium (upstream's chromium/cookies.ts). They are read and set over CDP, because Playwright for .NET holds an expiry in a float,
// which rounds a present-day timestamp by up to 64 seconds, and it replaces the Secure flag of a URL cookie.
public sealed partial class WebEngine
{
    private sealed partial class WebSession
    {
        private bool IsChromium =>
            _options.BrowserName == BrowserName.Chromium
            || _options.Connect is not null
            || _options.Browser is not null;

        /// <summary>
        /// Runs <paramref name="work"/> on a CDP session of the context's cookie jar. CDP reaches it through a page: the current tab,
        /// or with none open (the app is closed after a storage reset or restore) one opened for this call alone.
        /// </summary>
        private async Task<T> WithCookieSessionAsync<T>(
            Func<ICDPSession, Task<T>> work,
            CancellationToken cancellationToken
        )
        {
            var context = RequireContext();
            IPage? tab;
            lock (_pageLock)
            {
                tab = _page is { IsClosed: false } current ? current : null;
            }

            var page = tab ?? await CreatePageAsync(context).ConfigureAwait(false);
            try
            {
                var cdp = await context.NewCDPSessionAsync(page).ConfigureAwait(false);
                try
                {
                    // Opening the page or the session may outlast the caller: nothing is sent once they cancelled.
                    cancellationToken.ThrowIfCancellationRequested();
                    return await work(cdp).ConfigureAwait(false);
                }
                finally
                {
                    // Not awaited: the detach of a page session does not answer while the page holds a paused request, and a
                    // route handler that sets a cookie runs inside one.
                    _ = DetachQuietlyAsync(cdp);
                }
            }
            finally
            {
                if (tab is null)
                {
                    await page.CloseAsync().ConfigureAwait(false);
                }
            }
        }

        /// <summary>Upstream's <c>setCookies</c>. The list is already validated and every URL resolved.</summary>
        private Task SetCookiesOverCdpAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken)
        {
            var batch = cookies.Select(CookieParam).ToArray();
            return WithCookieSessionAsync(
                cdp => cdp.SendAsync("Network.setCookies", new() { ["cookies"] = batch }),
                cancellationToken
            );
        }

        /// <summary>The CDP parameters of one cookie, refusing <c>sameSite: 'None'</c> on a cookie that ends up not <c>Secure</c>.</summary>
        private static Dictionary<string, object> CookieParam(BrowserCookie cookie, int index)
        {
            var url = cookie.Url is null ? null : WhatwgUrl.Parse(cookie.Url)!;
            var secure = cookie.Secure ?? (url is null ? null : url.Protocol == "https:");
            if (cookie.SameSite == "None" && secure != true)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"context.setCookies cookies[{index}] sameSite \"None\" requires secure: true"
                    )
                );
            }

            var param = new Dictionary<string, object> { ["name"] = cookie.Name, ["value"] = cookie.Value };
            if (url is null)
            {
                param["domain"] = cookie.Domain!;
                param["path"] = cookie.Path ?? "/";
            }
            else
            {
                // An https URL would make Chromium turn a cookie that says secure: false into a Secure one.
                if (!(cookie.Secure == false && url.Protocol == "https:"))
                {
                    param["url"] = url.Href;
                }

                param["domain"] = url.Hostname;
                var slash = url.Pathname.LastIndexOf('/');
                param["path"] = slash > 0 ? url.Pathname[..slash] : "/";
            }

            if (secure is { } flag)
            {
                param["secure"] = flag;
            }

            if (cookie.Expires is { } expires)
            {
                param["expires"] = expires;
            }

            if (cookie.HttpOnly is { } httpOnly)
            {
                param["httpOnly"] = httpOnly;
            }

            if (cookie.SameSite is { } sameSite)
            {
                param["sameSite"] = sameSite;
            }

            return param;
        }

        /// <summary>
        /// Upstream's <c>getCookies</c>: every cookie of the context, or those a request to <paramref name="urls"/> would carry,
        /// from one CDP read.
        /// </summary>
        private async Task<IReadOnlyList<BrowserCookie>> GetCookiesOverCdpAsync(
            IReadOnlyList<string>? urls,
            CancellationToken cancellationToken
        )
        {
            if (urls is { Count: 0 })
            {
                return [];
            }

            var targets = urls?.Select(url => WhatwgUrl.Parse(url)!).ToArray();
            var result = await WithCookieSessionAsync(cdp => cdp.SendAsync("Network.getAllCookies"), cancellationToken)
                .ConfigureAwait(false);
            return result!
                .Value.GetProperty("cookies")
                .EnumerateArray()
                .Select(ReadCookie)
                .Where(cookie => targets is null || targets.Any(url => Matches(cookie, url)))
                .ToList();
        }

        private static BrowserCookie ReadCookie(JsonElement cookie)
        {
            var expires = cookie.GetProperty("expires").GetDouble();
            return new BrowserCookie
            {
                Name = cookie.GetProperty("name").GetString()!,
                Value = cookie.GetProperty("value").GetString()!,
                Domain = cookie.GetProperty("domain").GetString()!,
                Path = cookie.GetProperty("path").GetString()!,
                Expires = expires >= 0 ? (long)Math.Floor(expires) : null,
                HttpOnly = cookie.GetProperty("httpOnly").GetBoolean(),
                Secure = cookie.GetProperty("secure").GetBoolean(),
                SameSite = cookie.TryGetProperty("sameSite", out var sameSite) ? sameSite.GetString() : "Lax",
            };
        }

        /// <summary>Upstream's <c>matches</c>: whether a request to <paramref name="url"/> would carry the cookie.</summary>
        private static bool Matches(BrowserCookie cookie, WhatwgUrl url)
        {
            var (hostname, pathname, protocol) = (url.Hostname, url.Pathname, url.Protocol);
            if (protocol is not ("https:" or "http:"))
            {
                return false;
            }

            var local =
                hostname is "localhost" or "[::1]"
                || hostname.EndsWith(".localhost", StringComparison.Ordinal)
                || (hostname.StartsWith("127.", StringComparison.Ordinal) && IPAddress.TryParse(hostname, out _));
            if (cookie.Secure == true && protocol != "https:" && !local)
            {
                return false;
            }

            var domain = cookie.Domain!;
            if (
                hostname != domain
                && !(domain.StartsWith('.') && ("." + hostname).EndsWith(domain, StringComparison.Ordinal))
            )
            {
                return false;
            }

            var path = cookie.Path!;
            return pathname == path
                || (
                    pathname.StartsWith(path, StringComparison.Ordinal)
                    && (path.EndsWith('/') || pathname[path.Length] == '/')
                );
        }
    }
}
