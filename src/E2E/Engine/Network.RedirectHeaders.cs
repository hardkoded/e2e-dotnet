// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <content>Upstream's redirect handling of <c>chromium/network.ts</c>, for the hops Playwright never routes.</content>
internal static partial class Network
{
    /// <summary>
    /// Upstream's <c>dropOnGet</c> of <c>RedirectHeaders</c>: a redirect that turns a continued request into a GET leaves behind the
    /// body headers the decision only carried over. Playwright replays every continued header on each redirect hop and never
    /// routes it, so the hop is edited by a CDP <c>Fetch</c> session on the browser target (.NET-only), which Chromium runs
    /// after Playwright's page session. The session is detached when the last context it serves closes.
    /// </summary>
    internal sealed class RedirectHeaders
    {
        private static readonly string[] BodyHeaders =
        [
            "content-type",
            "content-encoding",
            "content-language",
            "content-location",
        ];

        // Where a request that carries a body comes from: forms, fetch and XHR, and beacons.
        private static readonly string[] ResourceTypes = ["Document", "XHR", "Fetch", "Ping"];

        // A request that gets no response, such as a cancelled one, leaves its entry, so the oldest goes past this many.
        private const int Kept = 256;

        private static readonly TimeSpan AttachTimeout = TimeSpan.FromSeconds(5);

        private static readonly ConditionalWeakTable<IBrowser, Lazy<Task<RedirectHeaders?>>> s_browsers = new();

        private static readonly ConditionalWeakTable<IPage, Lazy<Task<bool>>> s_refreshed = new();

        private readonly Lock _lock = new();

        // Continued and not yet paused: what the hops of each may lose.
        private readonly List<(string Method, string Url, IReadOnlyDictionary<string, string> Drop)> _continued = [];

        // By network ID, which every hop of one request keeps.
        private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> _redirects = new();

        private readonly Queue<string> _order = new();

        private readonly HashSet<IBrowserContext> _contexts = [];

        private readonly IBrowser _browser;

        private readonly ICDPSession _session;

        private bool _detached;

        private RedirectHeaders(IBrowser browser, ICDPSession session)
        {
            _browser = browser;
            _session = session;
        }

        /// <summary>How many requests of <paramref name="browser"/> still have hops to edit: upstream's <c>redirects.size</c>.</summary>
        public static int Count(IBrowser browser) =>
            s_browsers.TryGetValue(browser, out var attached) && attached.Value.Result is { } listener
                ? listener._redirects.Count
                : 0;

        /// <summary>
        /// Listens on the context's browser before Playwright routes on it. Documents loaded earlier take the listener after
        /// their <c>Fetch</c> domain is enabled once more. A browser that is not Chromium, or gives no CDP session, is left as is.
        /// </summary>
        public static async Task AttachAsync(IBrowserContext context)
        {
            if (context.Browser is not { } browser || browser.BrowserType.Name != "chromium")
            {
                return;
            }

            while (true)
            {
                var attaching = s_browsers.GetValue(browser, static key => new(() => StartAsync(key)));
                if (await attaching.Value.ConfigureAwait(false) is not { } listener)
                {
                    s_browsers.Remove(browser);
                    return;
                }

                if (listener.Serve(context))
                {
                    break;
                }
            }

            await Task.WhenAll(context.Pages.Select(page => RefreshOnceAsync(context, page))).ConfigureAwait(false);
        }

        /// <summary>
        /// Notes a request about to be continued with <paramref name="sent"/>: the body headers that only repeat the request's own
        /// are dropped when a redirect makes it a GET. A header the decision changed, or one of <paramref name="configured"/>, stays.
        /// </summary>
        public static void Continued(
            IBrowser? browser,
            IRequest request,
            string url,
            string method,
            IEnumerable<KeyValuePair<string, string>> sent,
            IReadOnlyDictionary<string, string>? configured
        )
        {
            method = method.ToUpperInvariant();
            if (
                method is "GET" or "HEAD" or "OPTIONS"
                || browser is null
                || !s_browsers.TryGetValue(browser, out var attached)
                || !attached.IsValueCreated
                || !attached.Value.IsCompletedSuccessfully
                || attached.Value.Result is not { } listener
            )
            {
                return;
            }

            var drop = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, value) in sent)
            {
                if (
                    BodyHeaders.Contains(name, StringComparer.OrdinalIgnoreCase)
                    && request.Headers.TryGetValue(name.ToLowerInvariant(), out var own)
                    && own == value
                    && configured?.Keys.Contains(name, StringComparer.OrdinalIgnoreCase) != true
                )
                {
                    drop[name] = value;
                }
            }

            if (drop.Count == 0)
            {
                return;
            }

            lock (listener._lock)
            {
                listener._continued.Add((method, Normalize(url), drop));
                if (listener._continued.Count > Kept)
                {
                    listener._continued.RemoveAt(0);
                }
            }
        }

        private static string Normalize(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
            {
                return url;
            }

            return parsed.GetLeftPart(UriPartial.Query);
        }

        private static async Task<RedirectHeaders?> StartAsync(IBrowser browser)
        {
            var opening = browser.NewBrowserCDPSessionAsync();
            ICDPSession? session = null;
            try
            {
                session = await opening.WaitAsync(AttachTimeout).ConfigureAwait(false);
                var listener = new RedirectHeaders(browser, session);
                session.Event("Fetch.requestPaused").OnEvent += (_, paused) =>
                {
                    if (paused is { } payload)
                    {
                        _ = listener.ContinueAsync(payload);
                    }
                };
                await session
                    .SendAsync(
                        "Fetch.enable",
                        new Dictionary<string, object>
                        {
                            ["patterns"] = ResourceTypes
                                .Select(type => new Dictionary<string, object> { ["resourceType"] = type })
                                .ToArray(),
                        }
                    )
                    .WaitAsync(AttachTimeout)
                    .ConfigureAwait(false);
                return listener;
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // A session that lands late, or never enabled, is let go.
                _ = session is null
                    ? opening.ContinueWith(
                        static done => done.IsCompletedSuccessfully ? DetachAsync(done.Result) : Task.CompletedTask,
                        TaskScheduler.Default
                    )
                    : DetachAsync(session);
                return null;
            }
        }

        private static async Task DetachAsync(ICDPSession session)
        {
            try
            {
                await session.DetachAsync().WaitAsync(AttachTimeout).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // The browser is gone, and its sessions with it.
            }
        }

        private static async Task RefreshOnceAsync(IBrowserContext context, IPage page)
        {
            var refreshing = s_refreshed.GetValue(page, key => new(() => RefreshAsync(context, key)));
            if (!await refreshing.Value.ConfigureAwait(false))
            {
                s_refreshed.Remove(page);
            }
        }

        // Enabling the domain makes Chromium rebuild the loaders of the page's documents, with every listener in them.
        private static async Task<bool> RefreshAsync(IBrowserContext context, IPage page)
        {
            try
            {
                var session = await context.NewCDPSessionAsync(page).WaitAsync(AttachTimeout).ConfigureAwait(false);
                try
                {
                    await session.SendAsync("Fetch.enable").WaitAsync(AttachTimeout).ConfigureAwait(false);
                    await session.SendAsync("Fetch.disable").WaitAsync(AttachTimeout).ConfigureAwait(false);
                }
                finally
                {
                    await DetachAsync(session).ConfigureAwait(false);
                }

                return true;
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // A page that closed, or is too busy: the next route tries again.
                return false;
            }
        }

        // Counts the context in; false once the listener has detached, when the caller attaches a new one.
        private bool Serve(IBrowserContext context)
        {
            lock (_lock)
            {
                if (_detached)
                {
                    return false;
                }

                if (_contexts.Add(context))
                {
                    context.Close += (_, _) => Release(context);
                }

                return true;
            }
        }

        private void Release(IBrowserContext context)
        {
            lock (_lock)
            {
                _contexts.Remove(context);
                if (_contexts.Count > 0 || _detached)
                {
                    return;
                }

                _detached = true;
                s_browsers.Remove(_browser);
            }

            _ = DetachAsync(_session);
        }

        private async Task ContinueAsync(JsonElement paused)
        {
            var arguments = new Dictionary<string, object>
            {
                ["requestId"] = paused.GetProperty("requestId").GetString()!,
            };
            var request = paused.GetProperty("request");
            if (paused.TryGetProperty("networkId", out var id) && id.GetString() is { } networkId)
            {
                var method = request.GetProperty("method").GetString()!;

                // A tracked request is paused at its responses too, to learn where it ends.
                if (
                    paused.TryGetProperty("responseStatusCode", out _)
                    || paused.TryGetProperty("responseErrorReason", out _)
                )
                {
                    Forget(networkId, paused);
                }
                else if (_redirects.TryGetValue(networkId, out var drop))
                {
                    // Kept for every later hop, as upstream keeps its redirects: Playwright replays the headers on each.
                    arguments["interceptResponse"] = true;
                    if (method == "GET")
                    {
                        arguments["headers"] = Without(request, drop);
                    }
                }
                else if (Remember(networkId, method, request))
                {
                    arguments["interceptResponse"] = true;
                }
            }

            try
            {
                await _session.SendAsync("Fetch.continueRequest", arguments).ConfigureAwait(false);
            }
            catch (PlaywrightException)
            {
                // The request or its page is gone.
            }
        }

        private static Dictionary<string, object>[] Without(
            JsonElement request,
            IReadOnlyDictionary<string, string> drop
        ) =>
            request
                .GetProperty("headers")
                .EnumerateObject()
                .Select(header => (header.Name, Value: header.Value.GetString()!))
                // The network stack adds the cookies itself.
                .Where(header =>
                    !header.Name.Equals("cookie", StringComparison.OrdinalIgnoreCase)
                    && !(drop.TryGetValue(header.Name, out var dropped) && dropped == header.Value)
                )
                .Select(header => new Dictionary<string, object> { ["name"] = header.Name, ["value"] = header.Value })
                .ToArray();

        // Upstream's forgetRequest. A redirect response ends its hop, not the request.
        private void Forget(string networkId, JsonElement paused)
        {
            if (
                !paused.TryGetProperty("responseStatusCode", out var status)
                || status.GetInt32() is not (301 or 302 or 303 or 307 or 308)
            )
            {
                _redirects.TryRemove(networkId, out _);
            }
        }

        private bool Remember(string networkId, string method, JsonElement request)
        {
            var url = Normalize(request.GetProperty("url").GetString()!);
            var headers = request
                .GetProperty("headers")
                .EnumerateObject()
                .ToDictionary(
                    header => header.Name,
                    header => header.Value.GetString(),
                    StringComparer.OrdinalIgnoreCase
                );
            lock (_lock)
            {
                var index = _continued.FindIndex(entry =>
                    entry.Method == method
                    && entry.Url == url
                    && entry.Drop.All(pair => headers.GetValueOrDefault(pair.Key) == pair.Value)
                );
                if (index < 0)
                {
                    return false;
                }

                _redirects[networkId] = _continued[index].Drop;
                _continued.RemoveAt(index);
                _order.Enqueue(networkId);
                while (_order.Count > Kept)
                {
                    _redirects.TryRemove(_order.Dequeue(), out _);
                }

                return true;
            }
        }
    }
}
