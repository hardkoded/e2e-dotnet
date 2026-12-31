// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <content>
/// Upstream's redirect handling of <c>chromium/network.ts</c>, for the hops Playwright never routes, and the configured headers
/// Playwright takes out of a routed request's overrides.
/// </content>
internal static partial class Network
{
    /// <summary>
    /// Upstream's <c>dropOnGet</c> of <c>RedirectHeaders</c>: a redirect that turns a continued request into a GET leaves behind the
    /// body headers the decision only carried over. Playwright replays every continued header on each redirect hop and never
    /// routes it, so the hop is edited by a CDP <c>Fetch</c> session on the browser target (.NET-only), which Chromium runs
    /// after Playwright's page session. The session is detached when the last context it serves closes.
    /// <para>Playwright also drops the headers it counts as the browser's own from an override, <c>Sec-GPC</c> and <c>DNT</c>
    /// among them, which upstream sends: the same session puts those on a request the engine noted, and on its hops.</para>
    /// <para>With configured headers it also scopes them hop by hop, as upstream's <c>redirectHeaders</c> and
    /// <c>withoutConfigured</c> do.</para>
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

        // The configured headers Playwright takes out of an override, which upstream sends (its browserOwned lets them through).
        private static readonly string[] Withheld = ["dnt", "sec-gpc"];

        // A request that gets no response, such as a cancelled one, leaves its entry, so the oldest goes past this many.
        private const int Kept = 256;

        private static readonly TimeSpan AttachTimeout = TimeSpan.FromSeconds(5);

        private static readonly ConditionalWeakTable<IBrowser, Lazy<Task<RedirectHeaders?>>> s_browsers = new();

        private static readonly ConditionalWeakTable<IPage, Lazy<Task<bool>>> s_refreshed = new();

        private readonly Lock _lock = new();

        // Continued and not yet paused: what the hops of each may lose, and what they gain.
        private readonly List<(string Method, string Url, Edits Edits)> _continued = [];

        // By network ID, which every hop of one request keeps.
        private readonly ConcurrentDictionary<string, Edits> _redirects = new();

        private readonly Queue<string> _order = new();

        private readonly HashSet<IBrowserContext> _contexts = [];

        private readonly IBrowser _browser;

        private readonly ICDPSession _session;

        private bool _detached;

        // Whether the session pauses requests of every resource type, not only those that carry a body.
        private bool _everyResource;

        // Each context's scope: sessions of different apps share one browser.
        private readonly Dictionary<IBrowserContext, Scope> _scopes = [];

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
        /// With <paramref name="configured"/> headers, requests of every resource type are paused, since any of them can be
        /// redirected out of <paramref name="origins"/>.
        /// </summary>
        public static async Task AttachAsync(
            IBrowserContext context,
            IReadOnlyDictionary<string, string>? configured = null,
            IReadOnlySet<string>? origins = null
        )
        {
            if (context.Browser is not { } browser || browser.BrowserType.Name != "chromium")
            {
                return;
            }

            while (true)
            {
                var attaching = s_browsers.GetValue(browser, key => new(() => StartAsync(key)));
                if (await attaching.Value.ConfigureAwait(false) is not { } listener)
                {
                    s_browsers.Remove(browser);
                    return;
                }

                if (listener.Serve(context))
                {
                    if (configured is { Count: > 0 } && origins is not null)
                    {
                        lock (listener._lock)
                        {
                            listener._scopes[context] = new(configured, origins);
                        }

                        await listener.PauseEveryResourceAsync().ConfigureAwait(false);
                    }

                    break;
                }
            }

            await Task.WhenAll(context.Pages.Select(page => RefreshOnceAsync(context, page))).ConfigureAwait(false);
        }

        /// <summary>
        /// Pauses requests of every resource type once <paramref name="sent"/>, a test route's header overrides, holds a header
        /// Playwright withholds: <see cref="Continued"/> takes it with the configured ones.
        /// </summary>
        public static async Task WatchAsync(IBrowser? browser, IReadOnlyDictionary<string, string>? sent)
        {
            if (
                WithheldOf(sent).Count > 0
                && browser is not null
                && s_browsers.TryGetValue(browser, out var attached)
                && await attached.Value.ConfigureAwait(false) is { } listener
            )
            {
                await listener.PauseEveryResourceAsync().ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Notes a request about to be continued with <paramref name="sent"/>: the body headers that only repeat the request's own
        /// are dropped when a redirect makes it a GET. A header the decision changed, or one of <paramref name="configured"/>, stays.
        /// The <paramref name="configured"/> headers Playwright withholds are put on the request and its hops, and so are those
        /// of <paramref name="sent"/>. A redirect hop outside the context's allowed origins goes back to <paramref name="beneath"/>, the headers a
        /// test route gave, or else the request's own.
        /// </summary>
        public static void Continued(
            IBrowserContext? context,
            IRequest request,
            string url,
            string method,
            IEnumerable<KeyValuePair<string, string>> sent,
            IReadOnlyDictionary<string, string>? configured,
            IReadOnlyDictionary<string, string>? beneath = null
        )
        {
            method = method.ToUpperInvariant();
            var add = WithheldOf(sent);
            foreach (var (name, value) in WithheldOf(configured))
            {
                add[name] = value;
            }

            if (
                context?.Browser is not { } browser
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
                    method is not ("GET" or "HEAD" or "OPTIONS")
                    && BodyHeaders.Contains(name, StringComparer.OrdinalIgnoreCase)
                    && request.Headers.TryGetValue(name.ToLowerInvariant(), out var own)
                    && own == value
                    && configured?.Keys.Contains(name, StringComparer.OrdinalIgnoreCase) != true
                )
                {
                    drop[name] = value;
                }
            }

            var under = new Dictionary<string, string>(beneath ?? request.Headers, StringComparer.OrdinalIgnoreCase);
            // As upstream, the request's own Authorization does not return on a redirect; one a test route set does.
            if (
                request.Headers.TryGetValue("authorization", out var authorization)
                && under.GetValueOrDefault("authorization") == authorization
            )
            {
                under.Remove("authorization");
            }

            lock (listener._lock)
            {
                var edits = new Edits(
                    drop,
                    add,
                    under,
                    listener._scopes.TryGetValue(context, out var scope) ? scope : null
                );
                listener._continued.Add((method, Normalize(url), edits));
                if (listener._continued.Count > Kept)
                {
                    listener._continued.RemoveAt(0);
                }
            }
        }

        private static Dictionary<string, string> WithheldOf(IEnumerable<KeyValuePair<string, string>>? headers)
        {
            var withheld = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, value) in headers ?? [])
            {
                if (Withheld.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    // An override and a configured header can differ only in case: the configured one is listed last.
                    withheld[name] = value;
                }
            }

            return withheld;
        }

        private async Task PauseEveryResourceAsync()
        {
            lock (_lock)
            {
                if (_everyResource)
                {
                    return;
                }
            }

            // Enabling again replaces the patterns. Fails only once the browser is gone.
            var enabled = _session.SendAsync(
                "Fetch.enable",
                new Dictionary<string, object>
                {
                    ["patterns"] = new[] { new Dictionary<string, object> { ["urlPattern"] = "*" } },
                }
            );
            try
            {
                await ((Task)enabled).WaitAsync(AttachTimeout).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // As a listener that cannot enable: left as is, and the next route tries again.
                return;
            }

            lock (_lock)
            {
                _everyResource = true;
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
            // Fails only once the browser is gone, and its sessions with it.
            await session.DetachAsync().WaitAsync(AttachTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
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
                _scopes.Remove(context);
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
                else if (_redirects.TryGetValue(networkId, out var tracked))
                {
                    // Kept for every later hop, as upstream keeps its redirects: Playwright replays the headers on each.
                    arguments["interceptResponse"] = true;
                    arguments["headers"] = Edited(
                        request,
                        method == "GET" ? tracked.Drop : null,
                        tracked,
                        redirected: true
                    );
                }
                else
                {
                    var redirected = paused.TryGetProperty("redirectedRequestId", out _);
                    if (
                        (redirected ? Redirected(networkId, request) : Remember(networkId, method, request)) is
                        { } first
                    )
                    {
                        arguments["interceptResponse"] = true;
                        arguments["headers"] = Edited(request, null, first, redirected);
                    }
                }
            }

            // Fails only when the request or its page is gone.
            await ((Task)_session.SendAsync("Fetch.continueRequest", arguments)).ConfigureAwait(
                ConfigureAwaitOptions.SuppressThrowing
            );
        }

        // A hop of a request that was never continued, which gains the configured headers once it lands on an allowed
        // origin. The pause does not name its context, so it gains them only while every context has the same scope.
        private Edits? Redirected(string networkId, JsonElement request)
        {
            var own = HeadersOf(request);
            own.Remove("authorization");
            var none = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            lock (_lock)
            {
                if (_scopes.Count == 0)
                {
                    return null;
                }

                var scope = _scopes.Values.First();
                if (
                    _scopes.Count != _contexts.Count
                    || _scopes.Values.Any(other => !other.Origins.SetEquals(scope.Origins))
                )
                {
                    return null;
                }

                var edits = new Edits(none, none, own, scope);
                Track(networkId, edits);
                return edits;
            }
        }

        private static Dictionary<string, string> HeadersOf(JsonElement request) =>
            request
                .GetProperty("headers")
                .EnumerateObject()
                .ToDictionary(
                    header => header.Name,
                    header => header.Value.GetString()!,
                    StringComparer.OrdinalIgnoreCase
                );

        private Dictionary<string, object>[] Edited(
            JsonElement request,
            IReadOnlyDictionary<string, string>? drop,
            Edits edits,
            bool redirected
        )
        {
            var headers = HeadersOf(request);
            // The network stack adds the cookies itself.
            headers.Remove("cookie");
            foreach (var (name, value) in drop ?? new Dictionary<string, string>())
            {
                if (headers.GetValueOrDefault(name) == value)
                {
                    headers.Remove(name);
                }
            }

            foreach (var (name, value) in edits.Add)
            {
                headers.Remove(name);
                headers[name] = value;
            }

            if (edits.Scope is { } scope)
            {
                // Upstream's scope, hop by hop: the configured headers ride only a hop to an allowed origin.
                if (
                    ProtectedApp.ConfiguredHeadersFor(
                        request.GetProperty("url").GetString()!,
                        scope.Origins,
                        scope.Headers
                    ) is
                    { } configured
                )
                {
                    foreach (var (name, value) in configured)
                    {
                        headers.Remove(name);
                        headers[name] = value;
                    }
                }
                else
                {
                    // The first hop is as it was continued: only a configured value leaves it.
                    WithoutConfigured(
                        headers,
                        scope.Headers,
                        redirected ? edits.Beneath : new Dictionary<string, string>(headers)
                    );
                }
            }

            return headers
                .Select(header => new Dictionary<string, object> { ["name"] = header.Key, ["value"] = header.Value })
                .ToArray();
        }

        // Upstream's withoutConfigured: a configured name goes back to what was beneath it, unless that is the configured
        // value itself.
        private static void WithoutConfigured(
            Dictionary<string, string> carried,
            IReadOnlyDictionary<string, string> configured,
            IReadOnlyDictionary<string, string> beneath
        )
        {
            foreach (var name in configured.Keys)
            {
                var own = beneath
                    .FirstOrDefault(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase))
                    .Value;
                carried.Remove(name);
                if (own is not null && own != configured[name])
                {
                    carried[name] = own;
                }
            }
        }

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

        private Edits? Remember(string networkId, string method, JsonElement request)
        {
            var url = Normalize(request.GetProperty("url").GetString()!);
            var headers = HeadersOf(request);
            lock (_lock)
            {
                bool Matches((string Method, string Url, Edits Edits) entry) =>
                    entry.Method == method
                    && entry.Url == url
                    && entry.Edits.Drop.All(pair => headers.GetValueOrDefault(pair.Key) == pair.Value);
                var index = _continued.FindIndex(Matches);
                if (index < 0)
                {
                    return null;
                }

                NarrowScopes(Matches);

                var edits = _continued[index].Edits;
                Track(networkId, edits);
                _continued.RemoveAt(index);

                return edits;
            }
        }

        // Called under the lock. Contexts that request the same URL at once cannot be told apart by their pauses, so each
        // of those requests keeps only the origins all of them allow.
        private void NarrowScopes(Predicate<(string Method, string Url, Edits Edits)> matches)
        {
            var scopes = _continued.FindAll(matches).Select(entry => entry.Edits.Scope).OfType<Scope>().ToList();
            if (scopes.Count < 2 || scopes.TrueForAll(scope => scope.Origins.SetEquals(scopes[0].Origins)))
            {
                return;
            }

            var common = scopes[0].Origins.ToHashSet(StringComparer.Ordinal);
            foreach (var scope in scopes)
            {
                common.IntersectWith(scope.Origins);
            }

            for (var i = 0; i < _continued.Count; i++)
            {
                var (method, url, edits) = _continued[i];
                if (edits.Scope is { } scope && matches(_continued[i]))
                {
                    _continued[i] = (method, url, edits with { Scope = scope with { Origins = common } });
                }
            }
        }

        // Called under the lock.
        private void Track(string networkId, Edits edits)
        {
            _redirects[networkId] = edits;
            _order.Enqueue(networkId);
            while (_order.Count > Kept)
            {
                _redirects.TryRemove(_order.Dequeue(), out _);
            }
        }

        // Upstream's headers and credentialScope settings, for one context.
        private sealed record Scope(IReadOnlyDictionary<string, string> Headers, IReadOnlySet<string> Origins);

        private sealed record Edits(
            IReadOnlyDictionary<string, string> Drop,
            IReadOnlyDictionary<string, string> Add,
            IReadOnlyDictionary<string, string> Beneath,
            Scope? Scope
        );
    }
}
