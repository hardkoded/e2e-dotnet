// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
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
/// console output, exceptions nothing caught, requests (see <see cref="Network"/>); apart from it, where the
/// page went (a navigation, a new tab, a frame loading). These are the first things to read when a step fails because the app
/// broke rather than the test.
/// </summary>
internal static class AppLog
{
    /// <summary>Documents that are no place the app went: a fresh tab, an inline frame.</summary>
    private static readonly HashSet<string> NoPlace = new(StringComparer.Ordinal) { "about:blank", "about:srcdoc" };

    /// <summary>How long a Chromium page's error or console call waits for what Chromium says it was before it is reported as it came.</summary>
    private static readonly TimeSpan ThrownValueWait = TimeSpan.FromSeconds(1);

    /// <summary>Errors, and apart from them console calls, a Chromium page holds at most while they wait; past it, the oldest is reported as it came.</summary>
    private const int MaxHeld = 500;

    /// <summary>The latest console messages of a page whose argument handles are kept, as many as Playwright keeps of its messages.</summary>
    private const int KeptConsoleMessages = 200;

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

        public System.Collections.Concurrent.ConcurrentDictionary<ThrownValueTarget, IPage> Sessions { get; } = new();

        /// <summary>Reports what the context's pages hold, once their targets answer.</summary>
        public Func<Task>? Flush { get; set; }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        IBrowserContext,
        ThrownValueSessions
    > ContextSessions = new();

    /// <summary>The record of <paramref name="context"/>'s offline state and app log sessions, made on first use (upstream's <c>sessionsOf</c>).</summary>
    private static ThrownValueSessions SessionsOf(IBrowserContext context) =>
        ContextSessions.GetValue(context, static _ => new ThrownValueSessions());

    /// <summary>A Chromium page's error or console call, as Playwright gave it, waiting for what Chromium says it was.</summary>
    private sealed class Held(AppLogEntry asGiven, string? call = null)
    {
        public AppLogEntry AsGiven { get; } = asGiven;

        /// <summary>A console call's type and location (<see cref="ConsoleCall"/>); null for an error.</summary>
        public string? Call { get; } = call;

        public System.Threading.Timer? Timer { get; set; }

        /// <summary>Whether the wait is over, so it is reported once every entry before it is.</summary>
        public bool Resolved { get; set; }

        public AppLogEntry? Told { get; set; }
    }

    /// <summary>What a Chromium page holds: its errors and console calls, in order, and whether its targets are being asked to answer.</summary>
    private sealed class HeldEntries
    {
        public List<Held> List { get; } = [];

        public bool Asking { get; set; }
    }

    /// <summary>A console call's type and where it was made, as Playwright's message has them: <c>URL:line:column</c>, counted from 0.</summary>
    private static string ConsoleCall(JsonElement call)
    {
        var url = "";
        var line = 0;
        var column = 0;
        if (
            call.TryGetProperty("stackTrace", out var trace)
            && trace.GetProperty("callFrames") is { ValueKind: JsonValueKind.Array } frames
            && frames.GetArrayLength() > 0
        )
        {
            var frame = frames[0];
            url = frame.GetProperty("url").GetString() ?? "";
            line = frame.GetProperty("lineNumber").GetInt32();
            column = frame.GetProperty("columnNumber").GetInt32();
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{call.GetProperty("type").GetString()} {url}:{line}:{column}"
        );
    }

    /// <summary>
    /// Whether every object and array among a console call's arguments came with the preview it is printed from; <c>Runtime.enable</c> tells
    /// an earlier call without them.
    /// </summary>
    private static bool Previewed(JsonElement args) =>
        args.EnumerateArray()
            .All(static arg =>
                arg.TryGetProperty("preview", out _)
                || arg.GetProperty("type").GetString() != "object"
                || (
                    arg.TryGetProperty("subtype", out var subtype)
                        ? subtype.GetString() != "array"
                        : !arg.TryGetProperty("className", out var className) || className.GetString() != "Object"
                )
            );

    /// <summary>
    /// Whether <paramref name="text"/>, Playwright's, can be of the call with <paramref name="args"/>: it holds its strings and numbers, in order,
    /// each as a whole argument between spaces.
    /// Calls made on one line are told apart by them, since Chromium tells a session nothing of the calls of a document that is gone.
    /// </summary>
    private static bool Fits(JsonElement args, string text)
    {
        var from = 0;
        foreach (var arg in args.EnumerateArray())
        {
            if (
                arg.GetProperty("type").GetString() is not ("string" or "number")
                || !arg.TryGetProperty("value", out var value)
            )
            {
                continue;
            }

            var printed = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
            var at = text.IndexOf(printed, from, StringComparison.Ordinal);
            while (
                at >= 0
                && !(
                    (at == 0 || text[at - 1] == ' ')
                    && (at + printed.Length == text.Length || text[at + printed.Length] == ' ')
                )
            )
            {
                at = text.IndexOf(printed, at + 1, StringComparison.Ordinal);
            }

            if (at < 0)
            {
                return false;
            }

            from = at + printed.Length;
        }

        return true;
    }

    /// <summary>
    /// Disposes the argument handles of <paramref name="message"/>'s page's oldest console messages, keeping those Playwright keeps the messages
    /// of. Each handle keeps what was logged from being collected, which upstream releases as it reads it; a listener of the caller's may still
    /// be reading the latest ones.
    /// </summary>
    private static void DisposeOldArguments(Queue<IReadOnlyList<IJSHandle>> kept, IConsoleMessage message)
    {
        IReadOnlyList<IJSHandle> oldest;
        lock (kept)
        {
            kept.Enqueue(message.Args);
            if (kept.Count <= KeptConsoleMessages)
            {
                return;
            }

            oldest = kept.Dequeue();
        }

        foreach (var arg in oldest)
        {
            // A page that closed meanwhile holds nothing more.
            _ = arg.DisposeAsync()
                .AsTask()
                .ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
        }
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

    /// <summary>
    /// The text Playwright reports for the exception of a protocol <c>Runtime.ExceptionDetails</c> (its <c>exceptionToError</c>), which finds
    /// the held error that the details are of: the stack when it has frames, else <c>name: message</c>, with the name the preview gives first.
    /// </summary>
    private static string PlaywrightText(JsonElement details)
    {
        string text;
        string? own = null;
        var fromException = false;
        if (details.TryGetProperty("exception", out var exception))
        {
            fromException = true;
            text =
                exception.TryGetProperty("description", out var description)
                && description.GetString() is { Length: > 0 } described
                    ? described
                : !exception.TryGetProperty("value", out var value) ? "undefined"
                : value.ValueKind == JsonValueKind.Null ? "null"
                : value.ValueKind is JsonValueKind.True ? "true"
                : value.ValueKind is JsonValueKind.False ? "false"
                : value.ToString();
            if (
                exception.TryGetProperty("preview", out var preview)
                && preview.TryGetProperty("properties", out var properties)
            )
            {
                foreach (var property in properties.EnumerateArray())
                {
                    if (property.GetProperty("name").GetString() == "name")
                    {
                        own = property.TryGetProperty("value", out var named) ? named.GetString() : "Error";
                        break;
                    }
                }
            }
        }
        else
        {
            text = details.GetProperty("text").GetString() ?? "";
            if (details.TryGetProperty("stackTrace", out var trace))
            {
                foreach (var frame in trace.GetProperty("callFrames").EnumerateArray())
                {
                    var functionName = frame.GetProperty("functionName").GetString();
                    text += string.Create(
                        CultureInfo.InvariantCulture,
                        $"\n    at {(string.IsNullOrEmpty(functionName) ? "<anonymous>" : functionName)} ({frame.GetProperty("url").GetString()}:{frame.GetProperty("lineNumber").GetInt32() + 1}:{frame.GetProperty("columnNumber").GetInt32() + 1})"
                    );
                }
            }
        }

        var lines = text.Split('\n');
        var frames = Array.FindIndex(lines, static line => line.StartsWith("    at", StringComparison.Ordinal));
        if (frames != -1)
        {
            return text;
        }

        // A thrown value that is no Error is given whole, even one that reads like an error's `name: message`.
        if (!fromException)
        {
            return text;
        }

        var (name, message) = PlaywrightSplit(text);
        return $"{own ?? name}: {message}";
    }

    /// <summary>Whether <paramref name="details"/> are a thrown object's with no preview, as <c>Runtime.enable</c> tells an earlier one.</summary>
    private static bool HasNoPreview(JsonElement details) =>
        details.TryGetProperty("exception", out var exception)
        && exception.TryGetProperty("objectId", out _)
        && !exception.TryGetProperty("preview", out _);

    /// <summary>Whether <paramref name="details"/> are an <c>Error</c>'s with no preview, as <c>Runtime.enable</c> tells an earlier one.</summary>
    private static bool IsErrorWithoutPreview(JsonElement details) =>
        details.TryGetProperty("exception", out var exception)
        && exception.TryGetProperty("subtype", out var subtype)
        && subtype.GetString() == "error"
        && !exception.TryGetProperty("preview", out _);

    /// <summary>
    /// The entry of the exception of <paramref name="details"/>. One with no exception object whose frames are all of no script is read without
    /// them (upstream's <c>Runtime.exceptionThrown</c> handler in <c>installCdpAppLog</c>).
    /// </summary>
    private static AppLogEntry ThrownEntry(JsonElement details)
    {
        var anonymous =
            !details.TryGetProperty("exception", out _)
            && details.TryGetProperty("stackTrace", out var trace)
            && trace
                .GetProperty("callFrames")
                .EnumerateArray()
                .All(static frame => string.IsNullOrEmpty(frame.GetProperty("url").GetString()));
        if (!anonymous)
        {
            return ConsoleTexts.ExceptionEvent(details);
        }

        var rest = details
            .EnumerateObject()
            .Where(static property => property.Name != "stackTrace")
            .ToDictionary(static property => property.Name, static property => property.Value);
        return ConsoleTexts.ExceptionEvent(JsonSerializer.SerializeToElement(rest));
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
    /// Has <paramref name="target"/> cut or restore its page's network, which a page that closed meanwhile needs no longer
    /// (upstream's <c>emulateNetwork</c>).
    /// </summary>
    [SlopwatchSuppress("SW003", "The page closed first, so the session has nothing left to tell, as upstream ignores")]
    private static async Task EmulateNetworkAsync(ThrownValueTarget target, IPage page, bool offline)
    {
        try
        {
            await target.EmulateNetworkAsync(offline).ConfigureAwait(false);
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

    /// <summary>
    /// Reports what the pages of <paramref name="context"/> still hold, so what an attempt logged last is in its log before it ends. A page
    /// whose session is not open yet keeps what it holds.
    /// </summary>
    public static Task FlushAsync(IBrowserContext context) => SessionsOf(context).Flush?.Invoke() ?? Task.CompletedTask;

    /// <summary>Reports the context's console output, uncaught exceptions, failed requests, and navigations to <paramref name="log"/>, from now on.</summary>
    [SlopwatchSuppress("SW003", "The harness's sinks never fail a page event, so what they throw is dropped")]
    public static NetworkTraceHandle Install(
        IBrowserContext context,
        Action<AppLogEntry> log,
        NavigationLog navigation,
        Action<EngineEvent.Network> network,
        Func<bool> traced,
        BrowserName browserName
    )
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

        void ReportNetwork(EngineEvent.Network request)
        {
            try
            {
                network(request);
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

        // Chromium pages whose errors and console calls are read from Chromium itself, and what each holds until Chromium tells what it was.
        var waiting = new System.Collections.Concurrent.ConcurrentDictionary<IPage, HeldEntries>();
        var valueSessions = new System.Collections.Concurrent.ConcurrentDictionary<IPage, ThrownValueTarget>();

        static AppLogEntry ErrorEntry(ErrorParts parts) =>
            new(AppLogSource.Error, AppLogLevel.Error, global::E2E.AppLogRoute.ErrorLine(parts), Error: parts);

        // Ends the wait of `held`, to be reported as `told` has it, or as Playwright gave it. Targets tell of their errors in no order among
        // them, so it is reported once every entry before it is, and they keep their order.
        void Release(IPage page, HeldEntries entries, Held held, AppLogEntry? told)
        {
            var list = entries.List;
            lock (entries)
            {
                if (held.Resolved || !list.Contains(held))
                {
                    return;
                }

                held.Resolved = true;
                held.Told = told;
                held.Timer?.Dispose();
                while (list.Count > 0 && list[0].Resolved)
                {
                    var due = list[0];
                    list.RemoveAt(0);
                    var entry = due.Told ?? due.AsGiven;
                    // A console call that printed nothing is no line, as upstream has it.
                    if (!string.IsNullOrWhiteSpace(entry.Text))
                    {
                        ReportFrom(page, entry);
                    }
                }
            }
        }

        // A target's thread tells its session an error or console call before it answers a command sent after Playwright told of it, so what is
        // not told by then never comes. One ask covers what the page holds as it is made; the wait still ends an entry while a target is too
        // busy to answer.
        void Ask(IPage page, HeldEntries entries)
        {
            Held[] asked;
            ThrownValueTarget? target;
            lock (entries)
            {
                if (entries.Asking || entries.List.Count == 0 || !valueSessions.TryGetValue(page, out target))
                {
                    return;
                }

                entries.Asking = true;
                asked = [.. entries.List];
            }

            _ = target
                .AnswerAsync()
                .ContinueWith(
                    answered =>
                    {
                        // A target that refused to answer is gone, so what it did not tell never comes either.
                        _ = answered.Exception;
                        foreach (var each in asked)
                        {
                            Release(page, entries, each, null);
                        }

                        lock (entries)
                        {
                            entries.Asking = false;
                        }

                        Ask(page, entries);
                    },
                    TaskScheduler.Default
                );
        }

        void Hold(IPage page, HeldEntries entries, Held held)
        {
            lock (entries)
            {
                // Counted apart, so console chatter never ends an error's wait.
                var same = entries.List.FindAll(each => !each.Resolved && each.Call is null == held.Call is null);
                if (same.Count >= MaxHeld)
                {
                    Release(page, entries, same[0], null);
                }

                entries.List.Add(held);
                held.Timer = new System.Threading.Timer(
                    _ => Release(page, entries, held, null),
                    null,
                    ThrownValueWait,
                    Timeout.InfiniteTimeSpan
                );
            }

            Ask(page, entries);
        }

        // Gives the console call the page holds of the same type and place the text upstream prints of it.
        void Printed(IPage page, HeldEntries entries, JsonElement call)
        {
            var args = call.GetProperty("args");
            var made = ConsoleCall(call);
            Held? match;
            lock (entries)
            {
                match = entries.List.Find(each => !each.Resolved && each.Call == made && Fits(args, each.AsGiven.Text));
            }

            if (match is null)
            {
                return;
            }

            // Of a call told with no preview of its objects, what Playwright gave, with them, is the better of the two.
            var told = Previewed(args)
                ? match.AsGiven with
                {
                    Text = ConsoleTexts.ConsoleText(args.EnumerateArray()),
                }
                : null;
            Release(page, entries, match, told);
        }

        var shared = new Queue<IReadOnlyList<IJSHandle>>();
        var keptArguments = new System.Runtime.CompilerServices.ConditionalWeakTable<
            IPage,
            Queue<IReadOnlyList<IJSHandle>>
        >();

        context.Console += (_, message) =>
        {
            var page = message.Page;
            DisposeOldArguments(page is null ? shared : keptArguments.GetValue(page, static _ => new()), message);

            // The browser logs its echo of a failed load with no arguments, where an app's own console.error("Failed to load resource: ...") has one.
            if (message.Text.StartsWith(LoadEcho, StringComparison.Ordinal) && message.Args.Count == 0)
            {
                return;
            }

            var entry = new AppLogEntry(
                AppLogSource.Console,
                ConsoleLevel(message.Type),
                message.Text,
                Location: ConsoleLocation(message)
            );
            // One with no arguments is the browser's own, which no console call tells of.
            if (page is null || message.Args.Count == 0 || !waiting.TryGetValue(page, out var entries))
            {
                if (!string.IsNullOrWhiteSpace(message.Text))
                {
                    ReportFrom(page, entry);
                }

                return;
            }

            // Checked now as well as when it is reported: a persistent tab that leaves its earlier document meanwhile would let one that
            // waited through it in.
            if (navigation.LeftOut(page))
            {
                return;
            }

            Hold(page, entries, new Held(entry, message.Type + " " + message.Location));
        };

        // Reads what a Chromium page throws or rejects with. Playwright for .NET hands an error as one string, which has lost the name an Error
        // gave itself, and it splits the text of a thrown value that is no Error at its first colon and drops the character after it
        // (`pw:hunter2` reads as `pw` and `unter2`), so no redaction finds the secret whole.
        async Task ReadThrownValuesAsync(IPage page)
        {
            // Held from now, not once the session is open: a page throws and logs while its first document loads, and Chromium tells a
            // session what was thrown and logged before it opened once it enables Runtime.
            var entries = new HeldEntries();
            waiting[page] = entries;

            void StopHolding()
            {
                waiting.TryRemove(page, out _);
                valueSessions.TryRemove(page, out _);
                lock (entries)
                {
                    foreach (var each in entries.List.ToArray())
                    {
                        Release(page, entries, each, null);
                    }
                }
            }

            page.Close += (_, _) => StopHolding();
            var record = SessionsOf(context);

            async Task<Action> ThrownAsync(ThrownValueTarget from, JsonElement exceptionDetails)
            {
                // One thrown before its session opened is told again with no preview, which its name is read from. Half the wait a held
                // error has, so those told after it are still in time.
                var details = HasNoPreview(exceptionDetails)
                    ? await from.WithPreviewAsync(exceptionDetails, ThrownValueWait / 2).ConfigureAwait(false)
                    : exceptionDetails;
                return () =>
                {
                    var parts = ErrorParts(PlaywrightText(details));
                    lock (entries)
                    {
                        if (
                            entries.List.Find(each =>
                                !each.Resolved && each.Call is null && each.AsGiven.Error == parts
                            ) is
                            { } match
                        )
                        {
                            // Of an Error still with no preview, what Playwright gave, with the preview, is the better of the two.
                            Release(page, entries, match, IsErrorWithoutPreview(details) ? null : ThrownEntry(details));
                        }
                    }
                };
            }

            ThrownValueTarget? target = null;
            try
            {
                var session = await context.NewCDPSessionAsync(page).ConfigureAwait(false);
                target = ThrownValueTarget.Page(
                    session,
                    ThrownAsync,
                    call => Printed(page, entries, call),
                    () => record.Offline
                );
                await target.SendAsync("Runtime.enable").ConfigureAwait(false);
                target.Follow(page);
                if (waiting.ContainsKey(page))
                {
                    valueSessions[page] = target;
                    Ask(page, entries);
                }
            }
            catch (Exception)
            {
                // A tab that closed first throws nothing more, and one Chromium refused a session reports its errors as they come.
                target = null;
                StopHolding();
            }

            if (target is null)
            {
                return;
            }

            var opening = target;
            page.Close += (_, _) => opening.Detached();
            page.Crash += (_, _) => opening.Detached();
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
                    // Keep the session recorded on failure so a later toggle retries it.
                    await EmulateNetworkAsync(opening, page, true).ConfigureAwait(false);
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

            var entry = ErrorEntry(ErrorParts(webError.Error));
            if (page is null || !waiting.TryGetValue(page, out var entries))
            {
                ReportFrom(page, entry);
                return;
            }

            // Right after this event Chromium tells the app log's session on the target that threw what was thrown, so each error waits for it.
            // One that never comes is reported as Playwright gave it once every session of the page answers, or the wait ends.
            Hold(page, entries, new Held(entry));
        };
        async Task FlushPageAsync(IPage page, ThrownValueTarget target)
        {
            if (!waiting.TryGetValue(page, out var entries))
            {
                return;
            }

            Held[] asked;
            lock (entries)
            {
                asked = [.. entries.List];
            }

            if (asked.Length == 0)
            {
                return;
            }

            // A target too busy to answer holds the attempt no longer than an entry waits. What it was asked about is released either way.
            var answered = target.AnswerAsync();
            await Task.WhenAny(answered, Task.Delay(ThrownValueWait)).ConfigureAwait(false);
            _ = answered.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            foreach (var each in asked)
            {
                Release(page, entries, each, null);
            }
        }

        SessionsOf(context).Flush = () =>
            Task.WhenAll(valueSessions.ToArray().Select(pair => FlushPageAsync(pair.Key, pair.Value)));
        var networkTrace = Network.InstallNetworkTrace(context, ReportNetwork, traced, browserName);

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

                // The engine's own navigations of a page, which restore a crashed tab.
                if (Network.Silences(page))
                {
                    return;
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
        return networkTrace;
    }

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
            // Upstream's locationOf: a call from no script, as one screen.evaluate makes, has no location.
            return location.Length == 0 || line == 0 ? null : new LogLocation(location);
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
}
