// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Engine;

// Playwright for .NET holds an expiry in a float, which rounds a present-day timestamp by up to 64 seconds, and it replaces the Secure flag of a
// URL cookie. So Chromium cookies are read and set over CDP (upstream's chromium/cookies.ts), and Firefox and WebKit ones over Playwright's
// protocol, which holds a double (upstream's cookies and setCookies in browser.ts).
public sealed partial class WebEngineAdapter
{
    private sealed partial class WebSession
    {
        private bool IsChromium =>
            _options.BrowserName == BrowserName.Chromium
            || _options.Connect is not null
            || _options.Browser is not null;

        // The CDP id of each context, recorded when first read.
        private readonly object _contextIdsLock = new();
        private readonly Dictionary<IBrowserContext, string> _contextIds = new();

        /// <summary>The CDP cookie fields a storage state keeps as they are.</summary>
        private static readonly string[] StorageCookieFields =
        [
            "name",
            "value",
            "domain",
            "path",
            "expires",
            "secure",
            "httpOnly",
            "sameSite",
        ];

        // One browser session per browser, like the download behavior: a session lives as long as it may be used.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
            IBrowser,
            Lazy<Task<ICDPSession>>
        > BrowserSessions = new();

        /// <summary>
        /// Runs <paramref name="work"/> on a CDP session of the browser (the root), with the context's id, so the call does not depend on a tab.
        /// </summary>
        private async Task<T> WithBrowserSessionAsync<T>(
            Func<ICDPSession, string?, Task<T>> work,
            CancellationToken cancellationToken
        )
        {
            var context = RequireContext();
            var contextId = await RequireContextIdAsync(context).ConfigureAwait(false);
            // The browser session is cached per browser and stays open for later cookie calls.
            var cdp = await BrowserSessionAsync().ConfigureAwait(false);
            // Opening the session may outlast the caller: nothing is sent once they cancelled.
            cancellationToken.ThrowIfCancellationRequested();
            return await work(cdp, contextId).ConfigureAwait(false);
        }

        /// <summary>
        /// The CDP id of <paramref name="context"/>'s browser context, recording it on first read.
        /// </summary>
        private async Task<string> RequireContextIdAsync(IBrowserContext context)
        {
            lock (_contextIdsLock)
            {
                if (_contextIds.TryGetValue(context, out var known))
                {
                    return known;
                }
            }

            var id = await FindContextIdAsync(context).ConfigureAwait(false);
            if (id is null)
            {
                throw new EngineException(EngineErrorCodes.InvalidState, "the context has no CDP id");
            }

            lock (_contextIdsLock)
            {
                _contextIds[context] = id;
            }

            return id;
        }

        /// <summary>
        /// The CDP id of <paramref name="context"/>'s browser context: a target of the context names it, or a temporary page of
        /// the context is opened for the read.
        /// </summary>
        /// <remarks>The read does not await the target page's session detach, which does not answer while the page holds a
        /// paused request, and a route handler that sets a cookie runs inside one.
        /// </remarks>
        private async Task<string?> FindContextIdAsync(IBrowserContext context)
        {
            // A target of the context names its id.
            var open = context.Pages.FirstOrDefault(page => !page.IsClosed);
            if (open is not null)
            {
                return (await TargetIdentityAsync(open, awaitDetach: false).ConfigureAwait(false)).BrowserContextId;
            }

            // The context has no open page: one is opened for this read, then closed.
            var probe = await CreatePageAsync(context).ConfigureAwait(false);
            try
            {
                return (await TargetIdentityAsync(probe, awaitDetach: false).ConfigureAwait(false)).BrowserContextId;
            }
            finally
            {
                await probe.CloseAsync().ConfigureAwait(false);
            }
        }

        /// <summary>One browser session per browser: a session lives as long as it may be used.</summary>
        private async Task<ICDPSession> BrowserSessionAsync()
        {
            var browser = _browser
                ?? throw new EngineException(
                    EngineErrorCodes.InvalidState,
                    "the session has no browser to open a browser session on"
                );
            var entry = BrowserSessions.GetValue(browser, static candidate => new Lazy<Task<ICDPSession>>(
                candidate.NewBrowserCDPSessionAsync
            ));
            try
            {
                return await entry.Value.ConfigureAwait(false);
            }
            catch
            {
                BrowserSessions.Remove(browser);
                throw;
            }
        }

        /// <summary>The CDP parameters of a <c>Storage.setCookies</c> or <c>Storage.getCookies</c> call: the cookies, and the context id when the browser has several.</summary>
        private static Dictionary<string, object> StorageCallParams(
            IReadOnlyList<Dictionary<string, object>>? cookies,
            string? contextId
        )
        {
            var args = new Dictionary<string, object>();
            if (cookies is not null)
            {
                args["cookies"] = cookies;
            }

            if (contextId is not null)
            {
                args["browserContextId"] = contextId;
            }

            return args;
        }

        /// <summary>Sends upstream's <c>Storage.getCookies</c> with the context id.</summary>
        private static Task<JsonElement?> SendStorageGetCookies(ICDPSession cdp, string? contextId) =>
            cdp.SendAsync("Storage.getCookies", StorageCallParams(null, contextId));

        /// <summary>Upstream's <c>setCookies</c>. The list is already validated and every URL resolved.</summary>
        private Task SetCookiesOverCdpAsync(
            IReadOnlyList<BrowserCookie> cookies,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            var batch = cookies.Select(CookieParam).ToArray();
            return WithBrowserSessionAsync(
                (cdp, contextId) =>
                {
                    // Opening the session may outlast the deadline: a call that already failed sets nothing.
                    budget.ThrowIfExpired();
                    return cdp.SendAsync("Storage.setCookies", StorageCallParams(batch, contextId));
                },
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
                param["path"] = DefaultPath(url);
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

        /// <summary>The default path of a URL-form cookie (RFC 6265, section 5.1.4).</summary>
        private static string DefaultPath(WhatwgUrl url)
        {
            var slash = url.Pathname.LastIndexOf('/');
            return slash > 0 ? url.Pathname[..slash] : "/";
        }

        /// <summary>
        /// Upstream's <c>setCookies</c> of <c>browser.ts</c>. A URL cookie with an explicit <c>secure</c> is sent as its domain and path,
        /// because Playwright takes <c>secure</c> from a <c>url</c>.
        /// </summary>
        private Task SetCookiesOverProtocolAsync(IReadOnlyList<BrowserCookie> cookies)
        {
            var batch = cookies.Select(cookie =>
            {
                var url = cookie.Url is not null && cookie.Secure is not null ? WhatwgUrl.Parse(cookie.Url)! : null;
                return new
                {
                    cookie.Name,
                    cookie.Value,
                    Url = url is null ? cookie.Url : null,
                    Domain = url?.Hostname ?? (cookie.Url is null ? cookie.Domain : null),
                    Path = url is not null ? DefaultPath(url)
                    : cookie.Url is null ? cookie.Path ?? "/"
                    : null,
                    cookie.Expires,
                    cookie.HttpOnly,
                    cookie.Secure,
                    cookie.SameSite,
                };
            });
            return SendCookieMessageAsync("AddCookiesAsync", new { Cookies = batch });
        }

        /// <summary>Upstream's <c>cookies</c> of <c>browser.ts</c>.</summary>
        private async Task<IReadOnlyList<BrowserCookie>> GetCookiesOverProtocolAsync(
            IReadOnlyList<string>? urls,
            CancellationToken cancellationToken
        )
        {
            // The driver reads an empty list as no filter; a list that came out empty must not widen to every site's cookies.
            if (urls is { Count: 0 })
            {
                return [];
            }

            cancellationToken.ThrowIfCancellationRequested();
            var result = await SendCookieMessageAsync("CookiesAsync", new { Urls = urls ?? [] }).ConfigureAwait(false);
            return result.GetProperty("cookies").EnumerateArray().Select(ReadCookie).ToList();
        }

        /// <summary>
        /// Calls <paramref name="method"/> of the context's internal protocol channel, which has no public form that keeps a double.
        /// Returns the result as JSON, or an undefined element for a method with none.
        /// </summary>
        private async Task<JsonElement> SendCookieMessageAsync(string method, object args)
        {
            var context = RequireContext();
            var assembly = typeof(IBrowserContext).Assembly;
            var channel = assembly
                .GetType("Microsoft.Playwright.Impl.ChannelOwner")
                ?.GetField("_channel", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(context);
            var noTimeout = assembly
                .GetType("Microsoft.Playwright.Impl.TimeoutSettings")
                ?.GetField("NoTimeout", BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null);
            var send = channel?.GetType().GetMethod(method);
            if (noTimeout is null || send?.GetParameters() is not [var first, _])
            {
                // A newer Playwright than the port was built against moved its internals.
                throw new TestException(
                    "UNSUPPORTED_CAPABILITY",
                    $"cookies on Firefox and WebKit do not work with Microsoft.Playwright {assembly.GetName().Version}; "
                        + "use the version E2E depends on"
                );
            }

            var parameters = JsonSerializer
                .SerializeToElement(args, JsonSerializerOptions.Web)
                .Deserialize(first.ParameterType, JsonSerializerOptions.Web);
            var sent = (Task)send.Invoke(channel, [parameters, noTimeout])!;
            await sent.ConfigureAwait(false);
            if (!send.ReturnType.IsGenericType)
            {
                return default;
            }

            var result = send.ReturnType.GetProperty(nameof(Task<object>.Result))!;
            return JsonSerializer.SerializeToElement(
                result.GetValue(sent),
                result.PropertyType,
                JsonSerializerOptions.Web
            );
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
            var result = await WithBrowserSessionAsync(SendStorageGetCookies, cancellationToken).ConfigureAwait(false);
            return result!
                .Value.GetProperty("cookies")
                .EnumerateArray()
                .Select(ReadCookie)
                .Where(cookie => targets is null || targets.Any(url => Matches(cookie, url)))
                .ToList();
        }

        /// <summary>
        /// The <c>cookies</c> of upstream's <c>exportStorageState</c> (<c>chromium/storage.ts</c>). Playwright's
        /// <c>storageState</c> reports <c>Lax</c> for a cookie with no <c>SameSite</c>, so a Chromium snapshot takes its
        /// cookies from CDP, which leaves the field out.
        /// </summary>
        private async Task<JsonArray> ExportStorageCookiesAsync(CancellationToken cancellationToken)
        {
            var result = await WithBrowserSessionAsync(SendStorageGetCookies, cancellationToken).ConfigureAwait(false);
            var cookies = new JsonArray();
            foreach (var cookie in result!.Value.GetProperty("cookies").EnumerateArray())
            {
                var saved = new JsonObject();
                foreach (var field in StorageCookieFields)
                {
                    if (cookie.TryGetProperty(field, out var value))
                    {
                        saved[field] = JsonNode.Parse(value.GetRawText());
                    }
                }

                if (cookie.TryGetProperty("partitionKey", out var partitionKey))
                {
                    saved["partitionKey"] = partitionKey.GetProperty("topLevelSite").GetString();
                    saved["_crHasCrossSiteAncestor"] = partitionKey.GetProperty("hasCrossSiteAncestor").GetBoolean();
                }

                cookies.Add(saved);
            }

            return cookies;
        }

        /// <summary>
        /// Upstream's <c>clearCookies</c> of <c>chromium/cookies.ts</c> with a filter: each matching cookie is deleted by its
        /// stored name, domain, path, and partition, on a page's session. Playwright expires it through a URL instead, which
        /// escapes the path, so a cookie of a path such as <c>/My App</c> stays. With no usable page, each is expired on the
        /// browser session, as upstream does.
        /// </summary>
        private async Task ClearCookiesOverCdpAsync(
            CookieFilter options,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            var context = RequireContext();
            var result = await WithBrowserSessionAsync(SendStorageGetCookies, cancellationToken).ConfigureAwait(false);
            var selected = result!
                .Value.GetProperty("cookies")
                .EnumerateArray()
                .Where(cookie =>
                    Selects(options.Name, cookie.GetProperty("name").GetString()!)
                    && Selects(options.Domain, cookie.GetProperty("domain").GetString()!)
                    && Selects(options.Path, cookie.GetProperty("path").GetString()!)
                )
                .ToList();
            if (selected.Count == 0)
            {
                return;
            }

            // A call that already failed deletes nothing.
            budget.ThrowIfExpired();
            cancellationToken.ThrowIfCancellationRequested();
            var page = context.Pages.FirstOrDefault(open => !open.IsClosed && !Crashed(open));
            if (
                page is not null
                && await TryDeleteOnPageAsync(page, selected, budget, cancellationToken).ConfigureAwait(false)
            )
            {
                return;
            }

            var expired = selected.Select(ExpiredParams).ToArray();
            await WithBrowserSessionAsync(
                    (cdp, contextId) =>
                    {
                        budget.ThrowIfExpired();
                        return cdp.SendAsync("Storage.setCookies", StorageCallParams(expired, contextId));
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Deletes <paramref name="cookies"/> on a session of <paramref name="page"/>. False when the page closed under the
        /// call, as upstream's <c>isDetached</c> check: the browser session needs no page.
        /// </summary>
        private async Task<bool> TryDeleteOnPageAsync(
            IPage page,
            IReadOnlyList<JsonElement> cookies,
            OperationBudget budget,
            CancellationToken cancellationToken
        )
        {
            try
            {
                var session = await page.Context.NewCDPSessionAsync(page).ConfigureAwait(false);
                try
                {
                    budget.ThrowIfExpired();
                    cancellationToken.ThrowIfCancellationRequested();
                    await Task.WhenAll(
                            cookies.Select(cookie => session.SendAsync("Network.deleteCookies", DeleteParams(cookie)))
                        )
                        .ConfigureAwait(false);
                    return true;
                }
                finally
                {
                    // Not awaited: a detach does not answer while the page holds a paused request.
                    _ = DetachQuietlyAsync(session);
                }
            }
            catch (PlaywrightException) when (page.IsClosed)
            {
                return false;
            }
        }

        private static Dictionary<string, object> ExpiredParams(JsonElement cookie)
        {
            var args = new Dictionary<string, object> { ["expires"] = 1 };
            foreach (
                var field in (ReadOnlySpan<string>)
                    ["name", "value", "domain", "path", "secure", "httpOnly", "partitionKey"]
            )
            {
                if (cookie.TryGetProperty(field, out var value))
                {
                    args[field] = value;
                }
            }

            return args;
        }

        private static bool Selects(TextMatch? filter, string value) =>
            filter is null
            || (
                filter.Pattern is { } pattern
                    ? pattern.IsMatch(value)
                    : string.Equals(filter.Text, value, StringComparison.Ordinal)
            );

        private static Dictionary<string, object> DeleteParams(JsonElement cookie)
        {
            var args = new Dictionary<string, object>();
            foreach (var field in (ReadOnlySpan<string>)["name", "domain", "path", "partitionKey"])
            {
                if (cookie.TryGetProperty(field, out var value))
                {
                    args[field] = value;
                }
            }

            return args;
        }

        private static BrowserContextClearCookiesOptions ClearOptions(CookieFilter options) =>
            new()
            {
                Name = options.Name?.Text,
                NameRegex = options.Name?.Pattern,
                Domain = options.Domain?.Text,
                DomainRegex = options.Domain?.Pattern,
                Path = options.Path?.Text,
                PathRegex = options.Path?.Pattern,
            };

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
                SameSite = cookie.TryGetProperty("sameSite", out var sameSite) ? sameSite.GetString() : null,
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
