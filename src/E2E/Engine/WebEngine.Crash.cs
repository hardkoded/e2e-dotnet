// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// A tab whose renderer crashed (upstream's <c>crashedFlag</c>, <c>markCrashed</c> and <c>throwIfCrashed</c> of
/// <c>chromium/page.ts</c>): every read, action and input fails at once until a navigation or a reload recovers it.
/// </summary>
public sealed partial class WebEngineAdapter
{
    /// <summary>
    /// <c>throwIfAnyCrashed</c> for an unroute that matches no route, which reaches the session with nothing to remove.
    /// </summary>
    internal static void ThrowIfAnyCrashed(IBrowserSession session)
    {
        if (session is IEngineSession engine && EngineSession.Unwrap(engine) is WebSession web)
        {
            web.ThrowIfAnyCrashed();
        }
    }

    private sealed partial class WebSession
    {
        // Each page's crash, which the input in flight on it waits for too.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, TaskCompletionSource> _crashes =
            new();

        private TaskCompletionSource CrashOf(IPage page) =>
            _crashes.GetValue(page, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

        private void MarkCrashed(IPage page) => CrashOf(page).TrySetResult();

        private bool Crashed(IPage page) => CrashOf(page).Task.IsCompleted;

        /// <summary>
        /// Awaits an input's <paramref name="work"/>, failing it when <paramref name="page"/> crashes first (upstream's
        /// <c>failPending</c>): a renderer that crashed may never answer it.
        /// </summary>
        private async Task UnlessCrashedAsync(IPage page, Task work, string label)
        {
            var first = await Task.WhenAny(work, CrashOf(page).Task).ConfigureAwait(false);
            if (first != work && !work.IsCompleted)
            {
                _ = work.ContinueWith(
                    static task => task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default
                );
                throw WebErrors.PageCrashedWhileSent(label);
            }

            await work.ConfigureAwait(false);
        }

        /// <summary>Fails a call on a crashed page; <see cref="Page"/> names the tab the call is on.</summary>
        private void ThrowIfCrashed(IPage page)
        {
            if (Crashed(page))
            {
                throw WebErrors.PageCrashed();
            }
        }

        /// <summary>
        /// Fails a call that reaches every tab while any of them is crashed (upstream's <c>throwIfAnyCrashed</c>): a renderer that
        /// crashed may never answer it.
        /// </summary>
        internal void ThrowIfAnyCrashed()
        {
            foreach (var page in _context?.Pages ?? [])
            {
                if (!page.IsClosed)
                {
                    ThrowIfCrashed(page);
                }
            }
        }

        /// <summary>The tab's history of a crashed page, which the browser still holds (.NET-only, <see cref="RestoreHistoryAsync"/>).</summary>
        private sealed record TabHistory(IReadOnlyList<string> Urls, int Index);

        /// <summary>The attribute of a document that stands in for a history entry until the entry is loaded.</summary>
        private const string StandInAttribute = "data-e2e-restored";

        private async Task<TabHistory?> TabHistoryAsync(IPage page, OperationBudget budget)
        {
            if (_options.BrowserName != BrowserName.Chromium)
            {
                return null;
            }

            try
            {
                var session = await HistorySessionAsync(page, budget).ConfigureAwait(false);
                var history = await budget
                    .WithinAsync(session.SendAsync("Page.getNavigationHistory"))
                    .ConfigureAwait(false);
                string[] urls =
                [
                    .. history!
                        .Value.GetProperty("entries")
                        .EnumerateArray()
                        .Select(static entry => entry.GetProperty("url").GetString() ?? ""),
                ];
                return new TabHistory(urls, history.Value.GetProperty("currentIndex").GetInt32());
            }
            catch (PlaywrightException)
            {
                // The tab is recovered all the same, with an empty history.
                return null;
            }
        }

        /// <summary>
        /// .NET-only: what a new page takes over from the crashed one it replaces. <paramref name="SessionStorage"/> maps each
        /// origin to the JSON of its entries.
        /// </summary>
        private sealed record CrashedTab(string Url, TabHistory? History, Dictionary<string, string> SessionStorage);

        // Read once per crashed page: the read moves in its history, so a later recovery of the page reuses it.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<
            IPage,
            Lazy<Task<CrashedTab>>
        > _crashedTabs = new();

        private async Task<CrashedTab> CrashedTabAsync(IPage page, string url, OperationBudget budget)
        {
            var entry = _crashedTabs.GetValue(page, candidate => new Lazy<Task<CrashedTab>>(async () =>
            {
                var history = await TabHistoryAsync(candidate, budget).ConfigureAwait(false);
                var storage = history is null
                    ? []
                    : await TabSessionStorageAsync(candidate, history, url, budget).ConfigureAwait(false);
                return new CrashedTab(url, history, storage);
            }));
            try
            {
                var tab = await budget.WithinAsync(entry.Value).ConfigureAwait(false);
                if (tab.History is null)
                {
                    _crashedTabs.Remove(page);
                }

                return tab;
            }
            catch
            {
                if (entry.Value.IsFaulted || entry.Value.IsCanceled)
                {
                    _crashedTabs.Remove(page);
                }

                throw;
            }
        }

        /// <summary>
        /// .NET-only: reads the session storage of a crashed tab, per origin of its history, which upstream's CDP page keeps with
        /// the tab. A crashed renderer answers no read, so the tab is brought back first: each origin gets an empty stand-in
        /// document at one of its history entries, answered by the engine, so the app gets no request and no entry is added. The
        /// context's init scripts run in each stand-in. The page is only closed after this, so it keeps answering its own requests
        /// and stays out of the network events and the app log. It takes at most half of <paramref name="budget"/>; the origins
        /// not read by then start empty, and an origin the history no longer holds is read at the tab's url or frame's url
        /// when one has it.
        /// </summary>
        [SlopwatchSuppress(
            "SW003",
            "A tab whose storage cannot be read is recovered all the same, with what was read before"
        )]
        private async Task<Dictionary<string, string>> TabSessionStorageAsync(
            IPage page,
            TabHistory history,
            string url,
            OperationBudget budget
        )
        {
            var storage = new Dictionary<string, string>(StringComparer.Ordinal);
            var reading = budget.WithTimeout(TimeSpan.FromTicks(budget.Left.Ticks / 2));
            Network.Silence(page);
            try
            {
                var session = await HistorySessionAsync(page, reading).ConfigureAwait(false);
                var entries = (
                    await reading.WithinAsync(session.SendAsync("Page.getNavigationHistory")).ConfigureAwait(false)
                )!.Value.GetProperty("entries");
                session.Event("Fetch.requestPaused").OnEvent += (_, request) =>
                    AnswerWithStandIn(session, request!.Value);
                await reading.WithinAsync((Task)session.SendAsync("Fetch.enable")).ConfigureAwait(false);

                // The shown entry first: a reload brings the renderer back without moving in the history.
                await reading
                    .WithinAsync(
                        (Task)
                            session.SendAsync("Page.reload", new Dictionary<string, object> { ["ignoreCache"] = true })
                    )
                    .ConfigureAwait(false);
                await ReadOriginAsync(session, history.Urls[history.Index], storage, reading).ConfigureAwait(false);

                // Only a live renderer takes these.
                await reading.WithinAsync((Task)session.SendAsync("Network.enable")).ConfigureAwait(false);
                await BypassServiceWorkerAsync(session, true, reading).ConfigureAwait(false);
                for (var index = 0; index < history.Urls.Count; index++)
                {
                    var origin = StorageOrigin(history.Urls[index]);
                    if (origin is null || storage.ContainsKey(origin))
                    {
                        continue;
                    }

                    await MoveToEntryAsync(session, entries[index], reading).ConfigureAwait(false);
                    await ReadOriginAsync(session, history.Urls[index], storage, reading).ConfigureAwait(false);
                }

                // Origins that no history entry holds: the tab's url and the frames' urls.
                foreach (var extra in ExtraUrls(page, url, history))
                {
                    var origin = StorageOrigin(extra);
                    if (origin is null || storage.ContainsKey(origin))
                    {
                        continue;
                    }

                    await MoveToUrlAsync(session, extra, reading).ConfigureAwait(false);
                    await ReadOriginAsync(session, extra, storage, reading).ConfigureAwait(false);
                }

                await MoveToEntryAsync(session, entries[history.Index], reading).ConfigureAwait(false);
            }
            catch (Exception ex)
                when (ex is PlaywrightException or System.TimeoutException
                    || ex is EngineException { Code: EngineErrorCodes.OperationTimeout }
                )
            {
                // The tab is recovered all the same.
            }

            return storage;
        }

        private static void AnswerWithStandIn(ICDPSession session, JsonElement request) =>
            _ = session
                .SendAsync(
                    "Fetch.fulfillRequest",
                    new Dictionary<string, object>
                    {
                        ["requestId"] = request.GetProperty("requestId").GetString()!,
                        ["responseCode"] = 200,
                        ["responseHeaders"] = new[]
                        {
                            new { name = "content-type", value = "text/html" },
                            new { name = "cache-control", value = "no-store" },
                        },
                        ["body"] = Convert.ToBase64String("<!doctype html>"u8),
                    }
                )
                .ContinueWith(static task => task.Exception, TaskScheduler.Default);

        // The origin of a URL that has a session storage and whose document the engine can answer, as location.origin says it.
        private static string? StorageOrigin(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                ? uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)
                : null;

        private static Task MoveToEntryAsync(ICDPSession session, JsonElement entry, OperationBudget budget) =>
            budget.WithinAsync(
                (Task)
                    session.SendAsync(
                        "Page.navigateToHistoryEntry",
                        new Dictionary<string, object> { ["entryId"] = entry.GetProperty("id").GetInt32() }
                    )
            );

        // Navigates the session's target to url, so a stand-in document of the url's origin is shown.
        private static Task MoveToUrlAsync(ICDPSession session, string url, OperationBudget budget) =>
            budget.WithinAsync(
                (Task)session.SendAsync("Page.navigate", new Dictionary<string, object> { ["url"] = url })
            );

        // The urls whose origins no history entry holds: the tab's url, and the frames' urls.
        private static List<string> ExtraUrls(IPage page, string url, TabHistory history)
        {
            var urls = new List<string>();
            void Add(string? candidate)
            {
                if (
                    candidate is null
                    || candidate.Length == 0
                    || history.Urls.Contains(candidate)
                    || urls.Contains(candidate)
                )
                {
                    return;
                }

                urls.Add(candidate);
            }

            Add(url);
            foreach (var frame in page.Frames)
            {
                Add(frame.Url);
            }

            return urls;
        }

        // Waits up to a second for the document of url's origin, then reads its storage. JSON keeps a lone surrogate, escaped.
        [SlopwatchSuppress("SW003", "A document that is not there yet fails the read, which is tried again")]
        private static async Task ReadOriginAsync(
            ICDPSession session,
            string url,
            Dictionary<string, string> storage,
            OperationBudget budget
        )
        {
            if (StorageOrigin(url) is not { } origin)
            {
                return;
            }

            var parameters = new Dictionary<string, object>
            {
                ["expression"] = "[location.origin, JSON.stringify(Object.entries(sessionStorage))]",
                ["returnByValue"] = true,
            };
            var started = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(1))
            {
                try
                {
                    var answer = await budget
                        .WithinAsync(session.SendAsync("Runtime.evaluate", parameters))
                        .ConfigureAwait(false);
                    if (
                        answer!.Value.GetProperty("result").TryGetProperty("value", out var read)
                        && read[0].GetString() == origin
                    )
                    {
                        storage[origin] = read[1].GetString()!;
                        return;
                    }
                }
                catch (PlaywrightException)
                {
                    // The document is being replaced.
                }

                await budget.WithinAsync(Task.Delay(10, budget.CancellationToken)).ConfigureAwait(false);
            }
        }

        // Gives the document the page shows its origin's session storage, over what its init scripts stored.
        private static async Task WriteSessionStorageAsync(
            IPage page,
            Dictionary<string, string> storage,
            OperationBudget budget
        )
        {
            if (StorageOrigin(page.Url) is { } origin && storage.TryGetValue(origin, out var entries))
            {
                await budget
                    .WithinAsync(
                        page.EvaluateAsync(
                            "json => { sessionStorage.clear(); for (const [key, value] of JSON.parse(json)) sessionStorage.setItem(key, value); }",
                            entries
                        )
                    )
                    .ConfigureAwait(false);
            }
        }

        /// <summary>
        /// .NET-only: gives a new page the history of the crashed one it replaces, so back and forward go where the tab's would
        /// (upstream's CDP page keeps its own). Each entry is visited with an empty stand-in document answered by the engine, past
        /// any service worker, so the app gets no request and its documents run no script; the context's init scripts run in each.
        /// An entry loads when a move lands on it. The stand-ins' requests are left out of the tab's network events. An entry added
        /// by <c>pushState</c> comes back as a document of its own, without its state. Each origin's stand-in gets its
        /// <paramref name="storage"/> (<see cref="TabSessionStorageAsync"/>). It takes at most half of
        /// <paramref name="budget"/>; a history that does not come back in that time is dropped, so the navigation still recovers
        /// the tab.
        /// </summary>
        [SlopwatchSuppress(
            "SW003",
            "A rewind step onto an entry that cannot load still moves to it, so there is nothing to handle"
        )]
        private async Task RestoreHistoryAsync(
            IPage page,
            TabHistory history,
            Dictionary<string, string> storage,
            OperationBudget budget
        )
        {
            static Task StandIn(IRoute route) =>
                route.FulfillAsync(
                    new RouteFulfillOptions
                    {
                        ContentType = "text/html",
                        // Not cached, so a move to the entry asks the app.
                        Headers = new Dictionary<string, string> { ["cache-control"] = "no-store" },
                        Body = $"<!doctype html><html {StandInAttribute}></html>",
                    }
                );

            var restoring = budget.WithTimeout(TimeSpan.FromTicks(budget.Left.Ticks / 2));
            ICDPSession? session = null;
            Network.Silence(page);
            try
            {
                await restoring.WithinAsync(page.RouteAsync("**/*", StandIn)).ConfigureAwait(false);
                session = await HistorySessionAsync(page, restoring).ConfigureAwait(false);
                await restoring.WithinAsync(session.SendAsync("Network.enable")).ConfigureAwait(false);
                await BypassServiceWorkerAsync(session, true, restoring).ConfigureAwait(false);
                for (var index = 0; index < history.Urls.Count; index++)
                {
                    var url = history.Urls[index];

                    // A new page starts on an about:blank entry, which is the first entry of a tab the attempt opened.
                    if (index == 0 && url == "about:blank")
                    {
                        continue;
                    }

                    if (index > 0 && url == history.Urls[index - 1])
                    {
                        // A navigation to the shown URL replaces its entry.
                        await restoring
                            .WithinAsync(page.EvaluateAsync("() => history.pushState(null, '')"))
                            .ConfigureAwait(false);
                        continue;
                    }

                    await AddHistoryEntryAsync(page, url, index, restoring).ConfigureAwait(false);
                    await WriteSessionStorageAsync(page, storage, restoring).ConfigureAwait(false);

                    // A tab the app opened has no about:blank entry: drop the new page's.
                    if (index == 0)
                    {
                        await restoring
                            .WithinAsync(session.SendAsync("Page.resetNavigationHistory"))
                            .ConfigureAwait(false);
                    }
                }

                for (var index = history.Urls.Count - 1; index > history.Index; index--)
                {
                    try
                    {
                        await restoring
                            .WithinAsync(
                                page.GoBackAsync(new PageGoBackOptions { Timeout = restoring.FullPlaywrightTimeout })
                            )
                            .ConfigureAwait(false);
                        await WriteSessionStorageAsync(page, storage, restoring).ConfigureAwait(false);
                    }
                    catch (PlaywrightException)
                    {
                        // An entry whose document cannot load: the move to it still happened.
                    }
                }
            }
            catch (Exception ex)
                when (ex is PlaywrightException or System.TimeoutException
                    || ex is EngineException { Code: EngineErrorCodes.OperationTimeout }
                )
            {
                // A history that is only partly back would send a move to the wrong page: keep the shown entry alone.
                if (session is not null)
                {
                    await budget
                        .WithinAsync((Task)session.SendAsync("Page.resetNavigationHistory"))
                        .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
            }
            finally
            {
                if (session is not null)
                {
                    await BypassServiceWorkerAsync(session, false, budget)
                        .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }

                await page.UnrouteAsync("**/*", StandIn).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                Network.Unsilence(page);
            }
        }

        // A service worker answers its page's requests before a route sees them.
        private static Task BypassServiceWorkerAsync(ICDPSession session, bool bypass, OperationBudget budget) =>
            budget.WithinAsync(
                session.SendAsync(
                    "Network.setBypassServiceWorker",
                    new Dictionary<string, object> { ["bypass"] = bypass }
                )
            );

        // One entry for url, so the entries after it keep their places.
        private async Task AddHistoryEntryAsync(IPage page, string url, int index, OperationBudget budget)
        {
            var errorPages = ErrorDocumentsOf(page);
            var before = errorPages.Count;
            try
            {
                await budget
                    .WithinAsync(page.GotoAsync(url, new PageGotoOptions { Timeout = budget.FullPlaywrightTimeout }))
                    .ConfigureAwait(false);
            }
            catch (PlaywrightException)
            {
                // A URL that fails to load commits an error page, which is the entry; a download commits nothing.
                var started = Stopwatch.GetTimestamp();
                while (errorPages.Count == before && Stopwatch.GetElapsedTime(started) < TimeSpan.FromMilliseconds(500))
                {
                    await budget.WithinAsync(Task.Delay(10, budget.CancellationToken)).ConfigureAwait(false);
                }

                if (errorPages.Count == before)
                {
                    await budget
                        .WithinAsync(
                            page.GotoAsync(
                                "about:blank#" + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                new PageGotoOptions { Timeout = budget.FullPlaywrightTimeout }
                            )
                        )
                        .ConfigureAwait(false);
                }
            }
        }

        /// <summary>
        /// Loads the entry a restored tab shows when it is still its stand-in: a move between entries of one document, such as two
        /// fragments of a URL, requests nothing.
        /// </summary>
        private static async Task LoadStandInAsync(IPage page, WaitUntilState waitUntil, OperationBudget budget)
        {
            if (
                await budget
                    .WithinAsync(
                        page.EvaluateAsync<bool>(
                            "name => document.documentElement.hasAttribute(name)",
                            StandInAttribute
                        )
                    )
                    .ConfigureAwait(false)
            )
            {
                await budget
                    .WithinAsync(
                        NavigationError.RaiseAsync(
                            page.ReloadAsync(
                                new PageReloadOptions { WaitUntil = waitUntil, Timeout = budget.FullPlaywrightTimeout }
                            ),
                            page.Url,
                            budget
                        )
                    )
                    .ConfigureAwait(false);
            }
        }

        /// <summary>
        /// .NET-only: Playwright cannot navigate a crashed page again, where upstream's CDP page navigates the same target, so the tab gets
        /// a new page of the same context before a navigation, a reload or a history move. The new page gets the crashed one's history
        /// (<see cref="RestoreHistoryAsync"/>) and session storage (<see cref="TabSessionStorageAsync"/>). Returns the URL a reload has to load: the one the tab showed when it crashed, while no navigation has committed since;
        /// else null. The caller then takes a new <see cref="TabTarget"/> for the tab.
        /// </summary>
        private async Task<string?> ReplaceCrashedPageAsync(OperationBudget budget, CancellationToken cancellationToken)
        {
            var tab = _scope.Value?.Tab ?? ShownTab();
            if (tab is null || !Crashed(tab.Page))
            {
                return tab?.CrashedUrl;
            }

            var crashed = tab.Page;
            var context = RequireContext();
            var generation = Token();
            var (url, history, storage) = await CrashedTabAsync(crashed, tab.CrashedUrl ?? crashed.Url, budget)
                .ConfigureAwait(false);
            var page = await CreatePageAsync(context).ConfigureAwait(false);
            var shown = false;
            var replaced = false;
            try
            {
                page.SetDefaultTimeout(ActionMs);
                if (_viewport is { } viewport)
                {
                    await SetViewportAsync(page, viewport.Width, viewport.Height).ConfigureAwait(false);
                }

                await (_emulated.TryGetValue(page, out var emulated) ? emulated : ApplyMediaAsync(page)).ConfigureAwait(
                    false
                );
                if (history is not null)
                {
                    await RestoreHistoryAsync(page, history, storage, budget).ConfigureAwait(false);
                }

                var target = _persistent is null ? null : await TargetIdentityAsync(page).ConfigureAwait(false);
                Check(generation);
                cancellationToken.ThrowIfCancellationRequested();
                lock (_tabsLock)
                {
                    // A caller already told its navigation timed out leaves the tab as it was.
                    budget.ThrowIfExpired();
                    if (!ReferenceEquals(_context, context) || _disposed || !_tabs.Has(tab))
                    {
                        throw new EngineException(
                            EngineErrorCodes.NodeStale,
                            "the tab changed while its page was replaced",
                            retryable: true
                        );
                    }

                    // Another navigation of the tab may have replaced the crashed page meanwhile.
                    if (ReferenceEquals(tab.Page, crashed))
                    {
                        replaced = true;
                        shown = ReferenceEquals(_page, crashed);
                        _pageLogs.Assign(page, new PageScreen(_tabs.IdOf(tab), _tabs.IsFirst(tab)));
                        tab.Page = page;
                        tab.Target = target;
                        tab.CrashedUrl = url;
                        tab.Refs.Clear();
                        WatchTab(tab);
                        page.FrameNavigated += (_, frame) => Restored(tab, page, frame);
                        if (shown)
                        {
                            _page = page;
                            _target = target ?? _target;
                        }
                    }
                }
            }
            catch
            {
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            if (!replaced)
            {
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return tab.CrashedUrl;
            }

            if (shown)
            {
                await VideoPageClosingAsync().ConfigureAwait(false);
            }

            await crashed.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (shown)
            {
                await VideoPageOpenedAsync(page).ConfigureAwait(false);
            }

            return url;
        }

        // A document of the app on the new page: the tab's crash is behind it. An error page leaves the URL to load again.
        private static void Restored(AttemptTab tab, IPage page, IFrame frame)
        {
            if (
                ReferenceEquals(frame, page.MainFrame)
                && !frame.Url.StartsWith("chrome-error://", StringComparison.Ordinal)
                && !string.Equals(frame.Url, "about:blank", StringComparison.Ordinal)
            )
            {
                tab.CrashedUrl = null;
            }
        }
    }
}
