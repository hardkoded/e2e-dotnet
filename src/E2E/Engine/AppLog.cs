// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>Where the app log tells where the page went, and what it asks the engine to tell its navigations from the app's (upstream's <c>NavigationLog</c>).</summary>
/// <param name="Navigated">Takes one line saying where the page went.</param>
/// <param name="OwnNavigation">Whether the engine is navigating the tab the page is open in, shown or not: the step that asked for it already tells it.</param>
/// <param name="TestPage">The tab the attempt shows; every other page is a tab in the background.</param>
/// <param name="LeftOut">Whether what a page logs is left out: a tab a persistent browser had open beside its own, or its own tab until the attempt takes it.</param>
/// <param name="WithScreen">Hands <c>deliver</c> the screen of the tab <paramref name="Navigated"/>'s page is or was, which its console message or error of <c>kind</c> names, once known; never for a page that is no part of the attempt.</param>
internal sealed record NavigationLog(
    Action<string> Navigated,
    Func<IPage, bool> OwnNavigation,
    Func<IPage?> TestPage,
    Func<IPage, bool> LeftOut,
    Action<IPage, PageLogKind, long, Action<PageScreen?>> WithScreen
);

/// <summary>The screen a page's console messages and errors belong to: its tab's id, and whether <see cref="OperationContext.FirstScreen"/> names that tab (upstream's <c>PageScreen</c>).</summary>
/// <param name="Id">The tab's id as a screen of the engine contract.</param>
/// <param name="First">Whether <see cref="OperationContext.FirstScreen"/> names that tab.</param>
internal sealed record PageScreen(string Id, bool First);

/// <summary>What a page logs, in the groups <c>app.Logs</c> and <c>app.Errors</c> keep apart (upstream's <c>PageLogKind</c>): an error nothing caught, a console error or warning, and any other console line.</summary>
internal enum PageLogKind
{
    /// <summary>An error nothing caught.</summary>
    PageError,

    /// <summary>A console error or warning.</summary>
    ErrorOrWarning,

    /// <summary>Any other console line.</summary>
    InfoOrDebug,
}

/// <summary>
/// Which screen each page's console messages and errors name (upstream's <c>PageLogTracker</c>, <c>web/src/app-log.ts</c>). What a page logs
/// before it joins the tabs waits until it joins, is known not to, or closes. A tab a persistent browser had open beside its own is no part of the
/// attempt, and what it logs is dropped; so is what the browser's own tab logs until the attempt takes it for its first page.
/// </summary>
internal sealed class PageLogTracker(Func<IPage, bool> unclaimed)
{
    /// <summary>Entries of each kind that a page that may yet join the tabs holds, the oldest of each dropped first, so chatter never pushes an error out (upstream's <c>HELD_LOG_LIMIT</c>).</summary>
    internal const int HeldLogLimit = 500;

    /// <summary>
    /// Characters the entries of each kind that such a page holds may add up to, the oldest dropped first but the newest always kept (upstream's
    /// <c>HELD_LOG_CHARS</c>). Core cuts each field only once it has the entry, after redaction, so a held entry is as long as the page logged it.
    /// </summary>
    internal const long HeldLogChars = 1_048_576;

    /// <summary>One entry a held page logged: its kind, its length, and who hands it on with the page's screen.</summary>
    private sealed record Held(PageLogKind Kind, long Chars, Action<PageScreen?> Deliver);

    private readonly Lock _gate = new();

    /// <summary>The screen of each page that was one of the attempt's tabs, kept after the tab closes.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, PageScreen> _screens = new();

    /// <summary>What each held page logged, until it joins, is known not to, or closes.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, List<Held>> _held = new();

    /// <summary>Tabs a persistent browser had open beside its own, and its pages that closed before the attempt could tell.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, object> _foreign = new();

    /// <summary>The targets of those tabs, which a reconnect finds them by.</summary>
    private readonly HashSet<string> _foreignTargets = new(StringComparer.Ordinal);

    /// <summary>A persistent browser's own tab while it still shows its document from before the attempt.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, object> _earlier = new();

    /// <summary>That tab's target, which a reconnect finds it by, until the attempt takes it.</summary>
    private string? _earlierTarget;

    /// <summary>Whether a page is a persistent browser's page that the attempt has not opened or taken as one the app opened (upstream's <c>unclaimed</c>).</summary>
    private readonly Func<IPage, bool> _unclaimed = unclaimed;

    /// <summary>
    /// Hands <paramref name="deliver"/> the screen of the tab <paramref name="page"/> is or was: at once for a tab, and for a held page once it joins,
    /// is known not to, or closes. Null for a page that never joined; never called for a foreign tab. <paramref name="chars"/> is the length of the
    /// entry's text, which a held page counts.
    /// </summary>
    public void WithScreen(IPage page, PageLogKind kind, long chars, Action<PageScreen?> deliver)
    {
        PageScreen? known = null;
        var deliverNow = false;
        lock (_gate)
        {
            if (_earlier.TryGetValue(page, out _))
            {
                return;
            }

            if (_held.TryGetValue(page, out var held))
            {
                held.Add(new Held(kind, chars, deliver));
                var same = held.FindAll(each => each.Kind == kind);
                var count = same.Count;
                long total = 0;
                foreach (var each in same)
                {
                    total += each.Chars;
                }

                foreach (var oldest in same)
                {
                    if (count == 1 || (count <= HeldLogLimit && total <= HeldLogChars))
                    {
                        break;
                    }

                    held.Remove(oldest);
                    count--;
                    total -= oldest.Chars;
                }

                return;
            }

            if (!_foreign.TryGetValue(page, out _))
            {
                deliverNow = true;
                known = _screens.TryGetValue(page, out var screen) ? screen : null;
            }
        }

        if (deliverNow)
        {
            deliver(known);
        }
    }

    /// <summary>Holds what <paramref name="page"/> logs until it joins the tabs, is known not to, or closes.</summary>
    public void Hold(IPage page)
    {
        lock (_gate)
        {
            if (
                _held.TryGetValue(page, out _)
                || _screens.TryGetValue(page, out _)
                || _foreign.TryGetValue(page, out _)
            )
            {
                return;
            }

            _held.AddOrUpdate(page, []);
        }

        EventHandler<IPage>? closed = null;
        closed = (_, _) =>
        {
            page.Close -= closed;
            // A persistent browser's page may be a tab another client opened, and closing before the attempt takes it leaves no way to tell: what
            // it held is dropped, and what it still hands on after closing, as Chromium's thrown values do, so no foreign tab's entry reaches app.logs.
            if (_unclaimed(page))
            {
                lock (_gate)
                {
                    _foreign.AddOrUpdate(page, new object());
                    _held.Remove(page);
                }

                return;
            }

            Release(page);
        };
        page.Close += closed;
    }

    /// <summary><paramref name="page"/> joined the tabs as <paramref name="screen"/>: what it held, and what it logs from now on, names it.</summary>
    public void Assign(IPage page, PageScreen screen)
    {
        lock (_gate)
        {
            _screens.AddOrUpdate(page, screen);
        }

        Release(page);
    }

    /// <summary>Hands on what <paramref name="page"/> logged while it was held, with its screen when it joined the tabs.</summary>
    public void Release(IPage page)
    {
        List<Held>? held;
        PageScreen? screen = null;
        lock (_gate)
        {
            if (!_held.TryGetValue(page, out held))
            {
                return;
            }

            _held.Remove(page);
            screen = _screens.TryGetValue(page, out var known) ? known : null;
        }

        foreach (var each in held)
        {
            each.Deliver(screen);
        }
    }

    /// <summary>Marks <paramref name="page"/>, of the target <paramref name="targetId"/>, as a tab a persistent browser had open beside its own.</summary>
    public void Ignore(IPage page, string targetId)
    {
        lock (_gate)
        {
            _foreign.AddOrUpdate(page, new object());
            _held.Remove(page);
            _foreignTargets.Add(targetId);
        }
    }

    /// <summary>Drops what <paramref name="page"/>, the browser's own tab of the target <paramref name="targetId"/>, logs until the attempt takes it (<see cref="Take"/>).</summary>
    public void LeaveOutUntilTaken(IPage page, string targetId)
    {
        lock (_gate)
        {
            _earlier.AddOrUpdate(page, new object());
            _earlierTarget = targetId;
        }
    }

    /// <summary>Whether the target <paramref name="targetId"/> is a foreign tab's.</summary>
    public bool IsForeignTarget(string targetId)
    {
        lock (_gate)
        {
            return _foreignTargets.Contains(targetId);
        }
    }

    /// <summary>Whether what <paramref name="page"/> logs is dropped: a foreign tab, or the browser's own tab the attempt has not taken yet.</summary>
    public bool IsLeftOut(IPage page)
    {
        lock (_gate)
        {
            return _foreign.TryGetValue(page, out _) || _earlier.TryGetValue(page, out _);
        }
    }

    /// <summary>Whether the target <paramref name="targetId"/> is the browser's own tab's, which the attempt has not taken yet.</summary>
    public bool IsEarlierTarget(string targetId)
    {
        lock (_gate)
        {
            return targetId == _earlierTarget;
        }
    }

    /// <summary>Whether <paramref name="page"/> is the browser's own tab the attempt has not taken yet.</summary>
    public bool IsLeftOutUntilTaken(IPage page)
    {
        lock (_gate)
        {
            return _earlier.TryGetValue(page, out _);
        }
    }

    /// <summary>The attempt took <paramref name="page"/>, off its earlier document, for its first page: what it logs from now on waits until it joins the tabs.</summary>
    public void Take(IPage page)
    {
        lock (_gate)
        {
            _earlier.Remove(page);
            _earlierTarget = null;
        }

        Hold(page);
    }

    /// <summary>After a reconnect, <paramref name="to"/> is the page of the tab that was on <paramref name="from"/>.</summary>
    public void Remap(IPage from, IPage to)
    {
        lock (_gate)
        {
            if (_screens.TryGetValue(from, out var screen))
            {
                _screens.AddOrUpdate(to, screen);
            }
        }
    }

    /// <summary>
    /// After a reconnect has remapped the tabs: hands on what <paramref name="page"/> held, or drops it for a foreign tab and for the browser's own
    /// tab not taken yet, which the browser replays its earlier document's entries to. An <paramref name="unowned"/> page is a tab another client
    /// opened while the connection was down: it is foreign from now on.
    /// </summary>
    public void Reconnected(IPage page, string targetId, bool unowned)
    {
        var release = false;
        lock (_gate)
        {
            if (_foreignTargets.Contains(targetId))
            {
                _foreign.AddOrUpdate(page, new object());
            }
            else if (targetId == _earlierTarget)
            {
                _earlier.AddOrUpdate(page, new object());
            }
            else if (unowned)
            {
                _foreign.AddOrUpdate(page, new object());
                _foreignTargets.Add(targetId);
            }
            else
            {
                release = true;
            }
        }

        if (release)
        {
            Release(page);
            return;
        }

        lock (_gate)
        {
            _held.Remove(page);
        }
    }
}

/// <summary>
/// What the page did on its own during an attempt, for the harness's app log (upstream's <c>installAppLog</c>, <c>web/src/app-log.ts</c>):
/// console output, exceptions nothing caught, requests that failed, and responses with an error status; apart from it, where the
/// page went (a navigation, a new tab, a frame loading). These are the first things to read when a step fails because the app
/// broke rather than the test.
/// </summary>
internal static class AppLog
{
    /// <summary>Documents that are no place the app went: a fresh tab, an inline frame.</summary>
    private static readonly HashSet<string> NoPlace = new(StringComparer.Ordinal) { "about:blank", "about:srcdoc" };

    /// <summary>How long Chromium's error with no stack, as for a thrown value that is no <c>Error</c>, waits for the value's own text before it is reported as it came.</summary>
    private static readonly TimeSpan ThrownValueWait = TimeSpan.FromSeconds(1);

    /// <summary>Errors a Chromium page holds at most while they wait; past it, the oldest is reported as it came.</summary>
    private const int MaxHeldThrows = 100;

    /// <summary>Whether a context is offline, and the sessions the app log opened on its pages, which must be told too (upstream's <c>ThrownValueSessions</c>).</summary>
    private sealed class ThrownValueSessions
    {
        private volatile bool _offline;

        public bool Offline
        {
            get => _offline;
            set => _offline = value;
        }

        /// <summary>Orders the context's network changes and the emulation of a session attached meanwhile.</summary>
        public System.Threading.SemaphoreSlim Gate { get; } = new(1, 1);

        public System.Collections.Concurrent.ConcurrentDictionary<ICDPSession, IPage> Sessions { get; } = new();
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        IBrowserContext,
        ThrownValueSessions
    > ContextSessions = new();

    /// <summary>The record of <paramref name="context"/>'s offline state and app log sessions, made on first use (upstream's <c>sessionsOf</c>).</summary>
    private static ThrownValueSessions SessionsOf(IBrowserContext context) =>
        ContextSessions.GetValue(context, static _ => new ThrownValueSessions());

    /// <summary>A Chromium error with no stack, as for a thrown value that is no <c>Error</c>, waiting for the value's own text.</summary>
    private sealed class HeldThrow(string name, string message)
    {
        public string Name { get; } = name;

        public string Message { get; } = message;

        public bool Released { get; set; }

        public System.Threading.Timer? Timer { get; set; }
    }

    // A persistent context has no browser of its own to name, and a context double may not say: a browser that refuses the session reports its errors as they come.
    private static bool MaybeChromium(IBrowserContext context)
    {
        try
        {
            return context.Browser is not { } browser || browser.BrowserType.Name == "chromium";
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Playwright's split of the text of a thrown value: at its first colon, dropping the character after it.</summary>
    private static (string Name, string Message) PlaywrightSplit(string text)
    {
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        var name = colon == -1 ? "" : text[..colon];
        var message = colon != -1 && colon + 2 <= text.Length ? text[(colon + 2)..] : text;
        return (name, message);
    }

    /// <summary>Chrome's console echo of a failed load, which the network lines already tell.</summary>
    private const string LoadEcho = "Failed to load resource:";

    /// <summary>The level of each console message type: <c>info</c> is what the rest (<c>log</c>, <c>dir</c>, <c>table</c>, ...) are.</summary>
    private static AppLogLevel ConsoleLevel(string type) =>
        type switch
        {
            "error" or "assert" => AppLogLevel.Error,
            "warning" => AppLogLevel.Warning,
            "debug" or "trace" or "verbose" => AppLogLevel.Debug,
            _ => AppLogLevel.Info,
        };

    /// <summary>
    /// Has <paramref name="session"/> cut or restore its page's network, which a page that closed meanwhile needs no longer
    /// (upstream's <c>emulateNetwork</c>).
    /// </summary>
    [SlopwatchSuppress("SW003", "The page closed first, so the session has nothing left to tell, as upstream ignores")]
    private static async Task EmulateNetworkAsync(ICDPSession session, IPage page, bool offline)
    {
        try
        {
            await session
                .SendAsync(
                    "Network.emulateNetworkConditions",
                    new Dictionary<string, object>
                    {
                        ["offline"] = offline,
                        ["latency"] = 0,
                        ["downloadThroughput"] = -1,
                        ["uploadThroughput"] = -1,
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception) when (page.IsClosed)
        {
            // The page closed first, so the session has nothing left to tell.
        }
    }

    /// <summary>
    /// Takes <paramref name="context"/> offline or back online, on the sessions the app log opened on its pages too
    /// (upstream's <c>setContextOffline</c>).
    /// </summary>
    public static async Task SetContextOfflineAsync(IBrowserContext context, bool offline)
    {
        var record = SessionsOf(context);
        await record.Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            record.Offline = offline;
            await context.SetOfflineAsync(offline).ConfigureAwait(false);
            // FIXME: Chromium keeps a page online for a document a service worker serves while any session attached to the page
            // has not asked for it offline, so each session the app log opened is told as well as Playwright's own.
            await Task.WhenAll(
                    record.Sessions.ToArray().Select(pair => EmulateNetworkAsync(pair.Key, pair.Value, offline))
                )
                .ConfigureAwait(false);
        }
        finally
        {
            record.Gate.Release();
        }
    }

    /// <summary>Reports the context's console output, uncaught exceptions, failed requests, and navigations to <paramref name="log"/>, from now on.</summary>
    public static void Install(IBrowserContext context, Action<AppLogEntry> log, NavigationLog navigation)
    {
        // The harness's sink never fails a page event.
        void Report(AppLogEntry entry)
        {
            try
            {
                log(entry);
            }
            catch (Exception)
            {
                // Dropped.
            }
        }

        void Went(string line)
        {
            try
            {
                navigation.Navigated(line);
            }
            catch (Exception)
            {
                // Dropped.
            }
        }

        // Reports an entry from `page` with its screen's ScreenId and FirstScreen; none for a service worker's, or a page that never joined the tabs.
        void ReportFrom(IPage? page, AppLogEntry entry)
        {
            if (page is null)
            {
                Report(entry);
                return;
            }

            var kind =
                entry.Source == AppLogSource.Error ? PageLogKind.PageError
                : entry.Level is AppLogLevel.Error or AppLogLevel.Warning ? PageLogKind.ErrorOrWarning
                : PageLogKind.InfoOrDebug;
            long chars =
                entry.Source == AppLogSource.Error
                    ? (
                        entry.Error is { } parts
                            ? (long)parts.Name.Length + parts.Message.Length + parts.Stack.Length
                            : entry.Text.Length
                    )
                    : entry.Text.Length + (entry.Location?.Url.Length ?? 0);
            navigation.WithScreen(page, kind, chars, known =>
                Report(known is null ? entry : entry with { ScreenId = known.Id, FirstScreen = known.First })
            );
        }

        context.Console += (_, message) =>
        {
            // The browser logs its echo of a failed load with no arguments, where an app's own console.error("Failed to load resource: ...") has one.
            if (
                string.IsNullOrWhiteSpace(message.Text)
                || (message.Text.StartsWith(LoadEcho, StringComparison.Ordinal) && message.Args.Count == 0)
            )
            {
                return;
            }

            ReportFrom(
                message.Page,
                new AppLogEntry(
                    AppLogSource.Console,
                    ConsoleLevel(message.Type),
                    message.Text,
                    Location: ConsoleLocation(message)
                )
            );
        };
        // Chromium pages whose thrown values are read from Chromium itself, and the errors each holds until its value arrives.
        var thrown = new System.Collections.Concurrent.ConcurrentDictionary<IPage, List<HeldThrow>>();
        var valueSessions = new System.Collections.Concurrent.ConcurrentDictionary<IPage, ICDPSession>();

        void ReportError(IPage? page, ErrorParts parts) =>
            ReportFrom(
                page,
                new AppLogEntry(
                    AppLogSource.Error,
                    AppLogLevel.Error,
                    global::E2E.AppLogRoute.ErrorLine(parts),
                    Error: parts
                )
            );

        // Reports `held`, with the thrown value's whole text as its message when it arrived.
        void Release(IPage page, HeldThrow held, string? text)
        {
            lock (held)
            {
                if (held.Released)
                {
                    return;
                }

                held.Released = true;
            }

            held.Timer?.Dispose();
            if (thrown.TryGetValue(page, out var list))
            {
                lock (list)
                {
                    list.Remove(held);
                }
            }

            ReportError(
                page,
                text is null ? new ErrorParts(held.Name, held.Message, "") : new ErrorParts("", text, "")
            );
        }

        // Reads each value a Chromium page throws or rejects with that is no Error, to give it back whole: Playwright splits the text of such a value
        // at its first colon and drops the character after it (`pw:hunter2` reads as `pw` and `unter2`), so no redaction finds the secret whole.
        async Task ReadThrownValuesAsync(IPage page)
        {
            // Held from now, not once the session is open: a page throws while its first document loads, and Chromium tells a session the
            // values thrown before it opened once it enables Runtime.
            var held = new List<HeldThrow>();
            thrown[page] = held;

            void StopHolding()
            {
                thrown.TryRemove(page, out _);
                valueSessions.TryRemove(page, out _);
                HeldThrow[] rest;
                lock (held)
                {
                    rest = [.. held];
                }

                foreach (var each in rest)
                {
                    Release(page, each, null);
                }
            }

            page.Close += (_, _) => StopHolding();
            ICDPSession? session = null;
            try
            {
                session = await context.NewCDPSessionAsync(page).ConfigureAwait(false);
                session.Event("Runtime.exceptionThrown")!.OnEvent += (_, details) =>
                {
                    if (
                        details is not { } json
                        || !json.TryGetProperty("exceptionDetails", out var exceptionDetails)
                        || !exceptionDetails.TryGetProperty("exception", out var exception)
                    )
                    {
                        return;
                    }

                    // Playwright's own text for the value, split the way Playwright split it.
                    var text =
                        exception.TryGetProperty("description", out var description)
                        && description.ValueKind == System.Text.Json.JsonValueKind.String
                            ? description.GetString()!
                        : exception.TryGetProperty("value", out var value) ? value.ToString()
                        : "undefined";
                    var (name, message) = PlaywrightSplit(text);
                    HeldThrow? match;
                    lock (held)
                    {
                        match = held.Find(each => each.Name == name && each.Message == message);
                    }

                    if (match is not null)
                    {
                        // An Error with no stack frames waits too, though Playwright split its text right.
                        var isError =
                            exception.TryGetProperty("subtype", out var subtype) && subtype.GetString() == "error";
                        Release(page, match, isError ? null : text);
                    }
                };
                await session.SendAsync("Runtime.enable").ConfigureAwait(false);
                if (thrown.ContainsKey(page))
                {
                    valueSessions[page] = session;
                }
            }
            catch (Exception)
            {
                // A tab that closed first throws nothing more, and one Chromium refused a session reports its errors as they come.
                session = null;
                StopHolding();
            }

            if (session is null)
            {
                return;
            }

            var opening = session;
            var record = SessionsOf(context);
            await record.Gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (page.IsClosed)
                {
                    return;
                }

                record.Sessions[opening] = page;
                page.Close += (_, _) => record.Sessions.TryRemove(opening, out _);
                if (record.Offline)
                {
                    try
                    {
                        await EmulateNetworkAsync(opening, page, true).ConfigureAwait(false);
                    }
                    catch
                    {
                        record.Sessions.TryRemove(opening, out _);
                        throw;
                    }
                }
            }
            finally
            {
                record.Gate.Release();
            }
        }

        context.WebError += (_, webError) =>
        {
            var page = webError.Page;
            // Checked now as well as when the error is reported: a persistent tab that leaves its earlier document meanwhile
            // would let one that waited through it in.
            if (page is not null && navigation.LeftOut(page))
            {
                return;
            }

            var parts = ErrorParts(webError.Error);
            // Playwright splits the text of a thrown value that is no Error, which Chromium tells with no stack, and right after this event tells the
            // value itself to the page's own session: each error with no stack waits for it. One that never comes, as from a frame in another
            // process, is reported as Playwright gave it once that session answers, or the wait ends.
            if (page is null || parts.Stack.Length > 0 || !thrown.TryGetValue(page, out var list))
            {
                // Arrival order: an error with a stack never passes one still waiting before it.
                if (page is not null && thrown.TryGetValue(page, out var waiting))
                {
                    HeldThrow[] older;
                    lock (waiting)
                    {
                        older = [.. waiting];
                    }

                    foreach (var each in older)
                    {
                        Release(page, each, null);
                    }
                }

                ReportError(page, parts);
                return;
            }

            var held = new HeldThrow(parts.Name, parts.Message);
            HeldThrow? oldest = null;
            lock (list)
            {
                if (list.Count >= MaxHeldThrows)
                {
                    oldest = list[0];
                }
            }

            if (oldest is not null)
            {
                Release(page, oldest, null);
            }

            lock (list)
            {
                list.Add(held);
            }

            held.Timer = new System.Threading.Timer(
                _ => Release(page, held, null),
                null,
                ThrownValueWait,
                Timeout.InfiniteTimeSpan
            );

            // The page's main thread tells the session the value before it answers a command sent after this event, so a value not told by then
            // never comes, as one a worker or a frame in another process throws. The wait still ends it while the page is too busy to answer.
            if (valueSessions.TryGetValue(page, out var session))
            {
                _ = session
                    .SendAsync("Runtime.getIsolateId")
                    .ContinueWith(_ => Release(page, held, null), TaskScheduler.Default);
            }
        };
        context.RequestFailed += (_, request) =>
        {
            var failure = request.Failure ?? "failed";
            if (!IsCancelled(failure))
            {
                Report(
                    new AppLogEntry(
                        AppLogSource.Network,
                        AppLogLevel.Error,
                        RequestLine(request) + " " + failure,
                        new AppLogRequest(request.Method, request.Url, Error: failure)
                    )
                );
            }
        };
        context.Response += (_, response) =>
        {
            if (response.Status >= 400 && !IsMissingFavicon(response))
            {
                Report(
                    new AppLogEntry(
                        AppLogSource.Network,
                        response.Status >= 500 ? AppLogLevel.Error : AppLogLevel.Warning,
                        ResponseLine(response),
                        new AppLogRequest(response.Request.Method, response.Request.Url, response.Status)
                    )
                );
            }
        };

        // The URL each tab the app opened was told at, which its first navigation commits and need not tell again.
        var announced = new System.Runtime.CompilerServices.ConditionalWeakTable<IPage, string>();

        // Tabs the app opened with no document yet, told once one commits; a download leaves its tab so for good.
        var unannounced = new System.Runtime.CompilerServices.ConditionalWeakTable<IPage, object>();

        void Opened(string url)
        {
            var at = NoPlace.Contains(url) ? "" : " at " + url;
            Went("the app opened a new tab" + at);
        }

        void Watch(IPage page)
        {
            // A persistent context has no browser of its own to name: a browser that refuses the session reports its errors as they come.
            if (MaybeChromium(context))
            {
                _ = ReadThrownValuesAsync(page)
                    .ContinueWith(
                        static task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
            }

            page.FrameNavigated += (_, frame) =>
            {
                if (ReferenceEquals(frame, page.MainFrame) && unannounced.TryGetValue(page, out _))
                {
                    if (page.Url.Length == 0)
                    {
                        return;
                    }

                    unannounced.Remove(page);
                    Opened(page.Url);
                    return;
                }

                if (ReferenceEquals(frame, page.MainFrame) && announced.TryGetValue(page, out var at))
                {
                    announced.Remove(page);
                    if (frame.Url == at)
                    {
                        return;
                    }
                }

                if (NavigationLine(page, frame, !ReferenceEquals(page, navigation.TestPage()), navigation) is { } line)
                {
                    Went(line);
                }
            };

            // A tab the app opened (window.open, a target="_blank" link); the screen stays on its tab.
            page.Popup += (_, tab) =>
            {
                var url = tab.Url;
                if (url.Length == 0)
                {
                    unannounced.AddOrUpdate(tab, new object());
                    return;
                }

                announced.AddOrUpdate(tab, url);
                Opened(url);
            };
        }

        foreach (var page in context.Pages)
        {
            Watch(page);
        }

        context.Page += (_, page) => Watch(page);
    }

    /// <summary>
    /// Whether a failed request is one the browser cancelled because the page moved on, not the app failing: Chromium's and
    /// Firefox's abort codes, and WebKit's text, read the way Playwright reads each browser's cancellation.
    /// </summary>
    private static bool IsCancelled(string errorText) =>
        errorText is "net::ERR_ABORTED" or "NS_BINDING_ABORTED"
        || errorText.Contains("cancelled", StringComparison.Ordinal);

    /// <summary>
    /// <c>navigated to /checkout</c>, <c>a background tab navigated to /help</c>, <c>frame "pay" loaded /embed</c>: one navigation as a
    /// line, or null for one not worth telling.
    /// </summary>
    private static string? NavigationLine(IPage page, IFrame frame, bool background, NavigationLog navigation)
    {
        var url = frame.Url;
        if (NoPlace.Contains(url) || url.StartsWith("data:", StringComparison.Ordinal))
        {
            return null;
        }

        if (ReferenceEquals(frame, page.MainFrame))
        {
            return navigation.OwnNavigation(page) ? null
                : background ? "a background tab navigated to " + url
                : "navigated to " + url;
        }

        var name = frame.Name;
        return "frame" + (name.Length == 0 ? "" : " \"" + name + "\"") + " loaded " + url;
    }

    /// <summary>
    /// The parts of an error the page threw, from the text Playwright reports: the header before the first stack frame, split at its first
    /// <c>: </c> into the error's name and message when the part before it is a name, and the whole text as the stack when it has frames.
    /// </summary>
    internal static ErrorParts ErrorParts(string error)
    {
        var lines = error.Split('\n');
        var frames = lines
            .TakeWhile(static line => !line.TrimStart().StartsWith("at ", StringComparison.Ordinal))
            .Count();
        var stack = frames < lines.Length ? error : "";
        if (stack.Length > 0)
        {
            // The stack's first line, read the way Playwright read the error's text; a thrown value that is no Error is given back whole
            // when Playwright's split dropped the character after its first colon instead of a space.
            var line = lines[0];
            var (name, message) = PlaywrightSplit(line);
            if (
                name.Length > 0
                && line.StartsWith(name + ":", StringComparison.Ordinal)
                && (line.Length <= name.Length + 1 || line[name.Length + 1] != ' ')
                && (name.Length + 2 > line.Length ? "" : line[(name.Length + 2)..]) == message
            )
            {
                return new ErrorParts("", line, stack);
            }

            return new ErrorParts(name, message, stack);
        }

        var header = string.Join('\n', lines.Take(frames)).TrimEnd('\r', '\n');
        var colon = header.IndexOf(": ", StringComparison.Ordinal);
        // With no stack the text is Playwright's own `name: message`.
        if (colon >= 0)
        {
            return new ErrorParts(header[..colon], header[(colon + 2)..], "");
        }

        return new ErrorParts("", header, "");
    }

    /// <summary>Where a console message was logged from, 1-based, when the browser says.</summary>
    private static LogLocation? ConsoleLocation(IConsoleMessage message)
    {
        // The location is URL:line:column, both numbers from zero; an empty one has no URL.
        var location = message.Location;
        var column = location.LastIndexOf(':');
        var line = column > 0 ? location.LastIndexOf(':', column - 1) : -1;
        if (
            line <= 0
            || !int.TryParse(
                location.AsSpan(line + 1, column - line - 1),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var lineNumber
            )
        )
        {
            return location.Length == 0 ? null : new LogLocation(location);
        }

        int? columnNumber = int.TryParse(
            location.AsSpan(column + 1),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var parsed
        )
            ? parsed + 1
            : null;
        return new LogLocation(location[..line], lineNumber + 1, columnNumber);
    }

    /// <summary>A browser's own request for a site icon the app never served: noise on every page of most apps.</summary>
    private static bool IsMissingFavicon(IResponse response) =>
        response.Status == 404
        && Uri.TryCreate(response.Url, UriKind.Absolute, out var url)
        && url.AbsolutePath == "/favicon.ico";

    /// <summary><c>GET https://app.test/api/todos</c>: the request line a network entry starts with.</summary>
    private static string RequestLine(IRequest request) => request.Method + " " + request.Url;

    /// <summary><c>GET https://app.test/api/todos 500 Internal Server Error</c>: the request line and the status it got.</summary>
    private static string ResponseLine(IResponse response)
    {
        var text = response.StatusText;
        return RequestLine(response.Request)
            + " "
            + response.Status.ToString(CultureInfo.InvariantCulture)
            + (text.Length == 0 ? "" : " " + text);
    }
}
