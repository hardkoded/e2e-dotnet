// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Engine;

// Cookies on Chromium (upstream's chromium/cookies.ts). They go over CDP, because Playwright for .NET holds an expiry in a float,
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
        /// Runs <paramref name="work"/> on a CDP session of the context's cookie jar. CDP reaches it through a page, so with none
        /// open (the app is closed after a storage reset or restore) one of the attempt's own is opened for the call.
        /// </summary>
        private async Task<T> WithCookieSessionAsync<T>(Func<ICDPSession, Task<T>> work)
        {
            var context = RequireContext();
            var open = context.Pages.FirstOrDefault(page => !page.IsClosed);
            var page = open ?? await CreatePageAsync(context).ConfigureAwait(false);
            try
            {
                var cdp = await context.NewCDPSessionAsync(page).ConfigureAwait(false);
                try
                {
                    return await work(cdp).ConfigureAwait(false);
                }
                finally
                {
                    await cdp.DetachAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                if (open is null)
                {
                    await page.CloseAsync().ConfigureAwait(false);
                }
            }
        }

        /// <summary>Upstream's <c>setCookies</c>. The list is already validated and every URL resolved.</summary>
        private Task SetCookiesOverCdpAsync(IReadOnlyList<BrowserCookie> cookies)
        {
            var batch = cookies.Select(CookieParam).ToArray();
            return WithCookieSessionAsync(cdp => cdp.SendAsync("Network.setCookies", new() { ["cookies"] = batch }));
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

        /// <summary>The expiry of every persistent cookie of the context as Chromium holds it, by name, domain and path.</summary>
        private Task<Dictionary<(string Name, string Domain, string Path), long>> CookieExpiriesAsync() =>
            WithCookieSessionAsync(async cdp =>
            {
                var result = await cdp.SendAsync("Network.getAllCookies").ConfigureAwait(false);
                var expiries = new Dictionary<(string, string, string), long>();
                foreach (var cookie in result!.Value.GetProperty("cookies").EnumerateArray())
                {
                    var expires = cookie.GetProperty("expires").GetDouble();
                    if (expires >= 0)
                    {
                        expiries[(Text(cookie, "name"), Text(cookie, "domain"), Text(cookie, "path"))] = (long)
                            Math.Floor(expires);
                    }
                }

                return expiries;
            });

        private static string Text(JsonElement cookie, string name) => cookie.GetProperty(name).GetString() ?? "";
    }
}
