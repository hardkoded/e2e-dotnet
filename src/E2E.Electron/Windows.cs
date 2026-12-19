// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>One open window of the app: its page and the serial its node ids carry. Upstream's <c>AppWindow</c>.</summary>
public sealed record AppWindow(PageTarget Page, int Serial);

/// <summary>Reads the OS window's title of a window's page; null for a view with no window of its own. Upstream's <c>WindowTitle</c>.</summary>
public delegate Task<string?> WindowTitle(PageTarget page);

/// <summary>
/// Where a call goes among the app's windows: the shown one for a call that names no screen, else the one its screen names. <see cref="None"/> is an
/// app with no open window, which leaves no first one to have closed: the next to open is both. <see cref="Closed"/> is a window a call names that is
/// no longer open, which no other stands in for. What either fails with is the caller's to say. Upstream's <c>CallWindow</c>.
/// </summary>
public abstract record CallWindow
{
    private CallWindow() { }

    /// <summary>The open window the call goes to.</summary>
    public sealed record Found(AppWindow Window) : CallWindow;

    /// <summary>The app has no open window.</summary>
    public sealed record None : CallWindow;

    /// <summary>The window the call names is no longer open.</summary>
    public sealed record Closed(string Screen) : CallWindow;
}

/// <summary>
/// The running app's windows: the registry of the pages it opened, which one is shown (the one a call that names no window goes to, as the agent's
/// do), which one is first (the one a test's <c>screen</c> stays on), and the node refs that name a node in one. Port of upstream's <c>windows.ts</c>. The registry is read by operations and written by page events from other threads, so
/// each member holds a lock; upstream runs on one thread.
/// </summary>
public sealed partial class Windows
{
    /// <summary>The observation root's id: one surface, one root, whichever window it reads. Upstream's <c>ROOT_ID</c>.</summary>
    public const string RootId = "window";

    /// <summary>How long a window gets to say its document's title.</summary>
    private static readonly TimeSpan TitleTime = TimeSpan.FromSeconds(1);

    /// <summary>The least a lookup gives each title read, within the operation's end: one near its deadline still names the windows its miss lists.</summary>
    private static readonly TimeSpan TitleFloor = TimeSpan.FromMilliseconds(100);

    private readonly object _gate = new();
    private readonly Dictionary<PageTarget, AppWindow> _byPage = [];
    private readonly HashSet<PageTarget> _crashed = [];
    private AppWindow? _shownWindow;

    /// <summary>The windows shown before the current one, oldest first: closing the shown window goes back to the latest still open, unless the window that opened it is.</summary>
    private List<AppWindow> _history = [];

    private int _nextSerial = 1;

    /// <summary>
    /// The serial of the window <see cref="OperationContext.FirstScreen"/> names, open or closed: replaced only by a launch, or by a window that
    /// opens while none is open. The serial, not the window, is kept, so a closed window can be collected.
    /// </summary>
    private int? _firstSerial;

    /// <summary>Told each time another window, or none, becomes the shown one.</summary>
    public Action<AppWindow?>? OnShown { get; set; }

    private AppWindow? Shown
    {
        get => _shownWindow;
        set
        {
            if (value == _shownWindow)
            {
                return;
            }

            _shownWindow = value;
            OnShown?.Invoke(value);
        }
    }

    /// <summary>
    /// The node id a window's node carries: the window's serial, which of its documents the node was read in, and the id the reader stamped on its
    /// element. <paramref name="generation"/> is the page's when the read began, not when the id is made: a navigation may have landed in between.
    /// Upstream's <c>nodeId</c>.
    /// </summary>
    public static string NodeId(AppWindow window, int generation, string id)
    {
        ArgumentNullException.ThrowIfNull(window);
        return string.Create(CultureInfo.InvariantCulture, $"{window.Serial}.{generation}.{id}");
    }

    /// <summary>The id a window has as a screen (<see cref="OperationContext.Screen"/>): its serial, which no later window of the worker gets. Upstream's <c>screenId</c>.</summary>
    public static string ScreenId(AppWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return window.Serial.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The failure of a call that names a window no longer open: never a read of another window in its place. Upstream's <c>closedScreen</c>.</summary>
    public static TestException ClosedScreen(string screen) =>
        new(
            "ACTION_FAILED",
            $"{(screen == OperationContext.FirstScreen ? "the first screen, the one `screen` stays on," : "the screen")} has closed; context.screens() lists the open ones"
        );

    /// <summary>Registers a page the app opened, once; null when it is already known or closed. Its node ids get a serial of their own.</summary>
    public AppWindow? Add(PageTarget page)
    {
        ArgumentNullException.ThrowIfNull(page);
        lock (_gate)
        {
            if (_byPage.ContainsKey(page) || page.IsClosed())
            {
                return null;
            }

            var window = new AppWindow(page, _nextSerial++);
            if (Open().Count == 0)
            {
                _firstSerial = window.Serial;
            }

            _byPage[page] = window;
            Shown ??= window;
            page.On(PageEvent.Close, () => Discard(page));
            return window;
        }
    }

    /// <summary>
    /// Forgets a window that closed. A read can fail on a closed window before its close event arrives; it discards the window itself and
    /// reads again.
    /// </summary>
    public void Discard(PageTarget page)
    {
        lock (_gate)
        {
            _byPage.Remove(page, out var window);
            if (window is not null && Shown == window)
            {
                Shown = Fallback(window);
            }
        }
    }

    /// <summary>Marks a window whose renderer crashed, until it loads a page again.</summary>
    public void MarkCrashed(PageTarget page)
    {
        lock (_gate)
        {
            _crashed.Add(page);
        }
    }

    /// <summary>Marks a window that loaded a page again.</summary>
    public void MarkLoaded(PageTarget page)
    {
        lock (_gate)
        {
            _crashed.Remove(page);
        }
    }

    /// <summary>Whether the window's renderer crashed and has not loaded a page since.</summary>
    public bool IsCrashed(AppWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        lock (_gate)
        {
            return _crashed.Contains(window.Page);
        }
    }

    /// <summary>Forgets every window: the app quit. The first one's serial is kept, so what it logs as it closes still names it, until a launch replaces it.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _crashed.Clear();
            _byPage.Clear();
            Shown = null;
            _history = [];
        }
    }

    /// <summary>Whether a page is registered as a window.</summary>
    public bool Has(PageTarget page)
    {
        lock (_gate)
        {
            return _byPage.ContainsKey(page);
        }
    }

    /// <summary>Whether a page is the shown window's.</summary>
    public bool IsShownPage(PageTarget page)
    {
        lock (_gate)
        {
            return Shown?.Page == page;
        }
    }

    /// <summary>
    /// The open windows, in the order they were registered: each once it has a renderer, after it started loading its first page. A
    /// <c>WebContentsView</c> is a page of its own and counts as a window.
    /// </summary>
    public IReadOnlyList<AppWindow> Open()
    {
        lock (_gate)
        {
            return [.. _byPage.Values.Where(IsOpen).OrderBy(window => window.Serial)];
        }
    }

    /// <summary>
    /// The shown window, which the agent and the <c>electron</c> fixture read: the one chosen, else the first the app opened. Once that one closes, the window that
    /// opened it, else the one shown before it that is still open, else the newest.
    /// </summary>
    public AppWindow? Current()
    {
        lock (_gate)
        {
            if (Shown is not null && IsOpen(Shown))
            {
                return Shown;
            }

            Shown = Fallback(Shown);
            return Shown;
        }
    }

    /// <summary>The current window, or why there is none.</summary>
    public AppWindow Require() => Current() ?? throw ElectronErrors.InvalidState("the app has no open window");

    /// <summary>The window a launch ended on: the one <see cref="OperationContext.FirstScreen"/> names, though a splash or a blank window was registered before it. Upstream's <c>startOn</c>.</summary>
    public void StartOn(AppWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        lock (_gate)
        {
            _firstSerial = window.Serial;
        }
    }

    /// <summary>Whether <paramref name="window"/> is the one <see cref="OperationContext.FirstScreen"/> names, open or closed. Upstream's <c>isFirst</c>.</summary>
    public bool IsFirst(AppWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        lock (_gate)
        {
            return _firstSerial == window.Serial;
        }
    }

    /// <summary>The window <see cref="OperationContext.FirstScreen"/> names, while it is open. Upstream's <c>first</c>.</summary>
    public AppWindow? First()
    {
        lock (_gate)
        {
            return Open().FirstOrDefault(window => window.Serial == _firstSerial);
        }
    }

    /// <summary>Whether <paramref name="window"/> is one of the open windows. Upstream's <c>includes</c>.</summary>
    public bool Includes(AppWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        lock (_gate)
        {
            return _byPage.TryGetValue(window.Page, out var known) && known == window && IsOpen(window);
        }
    }

    /// <summary>
    /// <c>screens.list</c>: the open windows in the order they opened, each with the id that names it in an operation. The titles are read at
    /// once, so a busy window's, which is waited for, holds no other window's back; a window that closed during the wait is left out, and which
    /// is shown and first is read after it. Upstream's <c>screens</c>.
    /// </summary>
    public async Task<IReadOnlyList<EngineScreen>> ScreensAsync(Func<AppWindow, Task<string>> title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var titled = await Task.WhenAll(
                Open().Select(async window => (Window: window, Title: await title(window).ConfigureAwait(false)))
            )
            .ConfigureAwait(false);
        var shown = Current();
        var first = First();
        return
        [
            .. titled
                .Where(each => Includes(each.Window))
                .Select(each => new EngineScreen(
                    ScreenId(each.Window),
                    each.Title,
                    each.Window == shown,
                    each.Window == first
                )
                {
                    Location = each.Window.Page.Url(),
                }),
        ];
    }

    /// <summary>Where a call goes, by its <see cref="OperationContext.Screen"/>. Never throws: every caller maps <c>None</c> and <c>Closed</c> to its own failure. Upstream's <c>resolve</c>.</summary>
    public CallWindow Resolve(string? screen)
    {
        // One snapshot: a window closing between the reads must not give a mixed answer. The lock is reentrant.
        lock (_gate)
        {
            var open = Open();
            var window =
                screen is null ? Current()
                : screen == OperationContext.FirstScreen ? First()
                : open.FirstOrDefault(each => ScreenId(each) == screen);
            if (window is not null)
            {
                return new CallWindow.Found(window);
            }

            return screen is null || (screen == OperationContext.FirstScreen && open.Count == 0)
                ? new CallWindow.None()
                : new CallWindow.Closed(screen);
        }
    }

    /// <summary>
    /// The window and the node id (the one the reader stamped, <c>e</c> and a number) a ref names, in the window <paramref name="screen"/> names or else the shown one; a stale error when the node is gone
    /// or from another window, and <c>ACTION_FAILED</c> when the window the call names has closed.
    /// </summary>
    public (AppWindow Window, string Node) Bind(NodeRef nodeRef, string? screen = null)
    {
        ArgumentNullException.ThrowIfNull(nodeRef);
        var match = NodeIdPattern().Match(nodeRef.Id);
        if (
            !match.Success
            || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var serial)
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var generation)
        )
        {
            throw ElectronErrors.Stale($"node {nodeRef.Id} is not a node of this app");
        }

        var where = Resolve(screen);
        if (where is CallWindow.Closed closed)
        {
            throw ClosedScreen(closed.Screen);
        }

        if (where is not CallWindow.Found { Window: var window } || window.Serial != serial)
        {
            throw ElectronErrors.Stale(
                screen is null
                    ? $"node {nodeRef.Id} is in a window that is not shown now"
                    : $"node {nodeRef.Id} is in another window than the one the call names"
            );
        }

        if (window.Page.Generation != generation)
        {
            throw ElectronErrors.Stale($"node {nodeRef.Id} is in a document the window no longer shows");
        }

        return (window, match.Groups[3].Value);
    }

    /// <summary>Shows the open window at <paramref name="index"/>.</summary>
    public AppWindow Show(int index)
    {
        lock (_gate)
        {
            var open = Open();
            var window = At(open, index);
            ShowWindow(window);
            return window;
        }
    }

    /// <summary>The open window at <paramref name="index"/>, which closing leaves another open.</summary>
    public AppWindow Closable(int index)
    {
        var open = Open();
        var window = At(open, index);
        // The contract keeps the last tab open; for most apps the last window closing quits the app.
        if (open.Count == 1)
        {
            throw ElectronErrors.NotActionable("this is the app's only window; closing it would end the app");
        }

        return window;
    }

    /// <summary>Makes an open window the shown one.</summary>
    public void Activate(AppWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        lock (_gate)
        {
            if (!Open().Contains(window))
            {
                throw new TestException("ACTION_FAILED", "the window has closed");
            }

            ShowWindow(window);
        }
    }

    /// <summary>
    /// The first open window <paramref name="which"/> matches, waiting for it to open until a little before the operation's deadline. It is not
    /// shown: the caller activates it.
    /// </summary>
    /// <param name="which">The matcher.</param>
    /// <param name="windowTitle">Reads the OS window's title of a page.</param>
    /// <param name="operation">The operation: its timeout bounds the wait.</param>
    /// <param name="clock">.NET-only: the clock the lookup reads, so a test can drive it. Default: the system's.</param>
    internal async Task<AppWindow> FindAsync(
        WindowMatcher which,
        WindowTitle windowTitle,
        OperationContext operation,
        TimeProvider? clock = null
    )
    {
        ArgumentNullException.ThrowIfNull(which);
        ArgumentNullException.ThrowIfNull(windowTitle);
        IReadOnlyList<Described> described = [];
        AppWindow? found = null;
        using var budget = new Budget(operation, "electron.window", clock);
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = budget.Waits,
                    Clock = budget.Clock,
                    Token = operation.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        // Titles are read only when the matcher names one, and only of the windows at a URL it takes: a busy renderer
                        // elsewhere answers late, and its title decides nothing.
                        var candidates = Open().Where(window => Matches(which.Url, window.Page.Url())).ToArray();
                        var reads = which.Title is null
                            ? candidates
                                .Select(window => Task.FromResult(new Described(window, "", null, window.Page.Url())))
                                .ToArray()
                            : Describe(windowTitle, candidates, TitleRead(budget), budget.Clock);
                        List<Described> read = [];
                        found = null;
                        // In the windows' order: the first open window that matches wins, without waiting on a busy one after it.
                        foreach (var pending in reads)
                        {
                            var each = await pending.ConfigureAwait(false);
                            read.Add(each);
                            // A match that closed while the titles were read is no match; the next read looks again.
                            if (MatchesWindow(each, which) && Open().Contains(each.Window))
                            {
                                found = each.Window;
                                break;
                            }
                        }

                        described = read;
                        return found is not null;
                    },
                    OnTimeout = _ =>
                    {
                        // The titles of the windows at a URL the matcher takes; with no title asked for, or no window at such a URL, the URLs say why.
                        var open =
                            which.Title is null || described.Count == 0
                                ? Open().Select(window => window.Page.Url()).ToArray()
                                : described.Select(each => each.Title).ToArray();
                        return ElectronErrors.NotActionable(
                            $"no window matches {DescribeMatcher(which)}; open: {(open.Length == 0 ? "none" : string.Join(", ", open.Select(JsonQuote.Of)))}"
                        );
                    },
                }
            )
            .ConfigureAwait(false);
        return found ?? throw ElectronErrors.NotActionable($"no window matches {DescribeMatcher(which)}");
    }

    /// <summary>
    /// How long one title read of a lookup gets: what is left of its wait, at least <see cref="TitleFloor"/> so a read near the wait's end
    /// still names the windows, and never past the operation's own end, which the wait leaves a margin before. Upstream's <c>titleReadMs</c>.
    /// </summary>
    private static TimeSpan TitleRead(Budget budget)
    {
        var now = budget.Clock.GetUtcNow();
        var wait = budget.Waits.Remaining(now);
        var most = wait > TitleFloor ? wait : TitleFloor;
        var read = TitleTime < most ? TitleTime : most;
        var end = budget.Deadline.Remaining(now);
        return read < end ? read : end;
    }

    private static string WindowCount(int count) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} window{(count == 1 ? "" : "s")}");

    private static AppWindow At(IReadOnlyList<AppWindow> open, int index) =>
        index >= 0 && index < open.Count
            ? open[index]
            : throw ElectronErrors.NotActionable($"no such window: the app has {WindowCount(open.Count)} open");

    /// <summary>Whether a window is one the app shows its user: open, and not an inspector the app's own DevTools opened.</summary>
    private static bool IsOpen(AppWindow window) =>
        !window.Page.IsClosed() && !window.Page.Url().StartsWith("devtools://", StringComparison.Ordinal);

    /// <summary>Whether a matcher's pattern takes a value: equal to a string, or matched by a pattern; no pattern takes any value.</summary>
    private static bool Matches(TextMatch? pattern, string value) =>
        pattern is null || (pattern.Pattern is { } regex ? regex.IsMatch(value) : value == pattern.Text);

    private static bool MatchesWindow(Described window, WindowMatcher which) =>
        (
            Matches(which.Title, window.Title)
            || (window.WindowTitle is not null && Matches(which.Title, window.WindowTitle))
        ) && Matches(which.Url, window.Url);

    private static string DescribeMatcher(WindowMatcher which)
    {
        List<string> parts = [];
        if (which.Title is not null)
        {
            parts.Add($"title {DescribeText(which.Title)}");
        }

        if (which.Url is not null)
        {
            parts.Add($"url {DescribeText(which.Url)}");
        }

        return parts.Count == 0 ? "any window" : string.Join(" and ", parts);
    }

    /// <summary>JavaScript's <c>String(pattern)</c>: a string as it is, a regular expression as <c>/source/flags</c>.</summary>
    private static string DescribeText(TextMatch match) => match.Pattern is null ? match.Text ?? "" : match.ToString();

    /// <summary>
    /// What a matcher reads of each window, read at once and answered in the windows' order, so a window that closes while the titles are
    /// read cannot shift a match onto another. Never faults.
    /// </summary>
    private static Task<Described>[] Describe(
        WindowTitle windowTitle,
        IReadOnlyList<AppWindow> windows,
        TimeSpan within,
        TimeProvider clock
    ) =>
        [
            .. windows.Select(async window =>
            {
                // A window whose renderer crashed, or is busy, never answers: it is listed without a title rather than not at all,
                // and by the lookup's own time, so a busy window before a match never holds the match past it.
                var title = Budgets.AnswerWithinAsync(window.Page.TitleAsync(), within, clock);
                var own = Budgets.AnswerWithinAsync(windowTitle(window.Page), within, clock);
                var read = await title.ConfigureAwait(false) ?? "";
                var windowOwn = await own.ConfigureAwait(false);
                return new Described(
                    window,
                    read,
                    windowOwn is null || windowOwn == read ? null : windowOwn,
                    window.Page.Url()
                );
            }),
        ];

    /// <summary>Makes <paramref name="window"/> the shown one, remembering the one before it.</summary>
    private void ShowWindow(AppWindow window)
    {
        if (Shown is not null && Shown != window)
        {
            var before = Shown;
            _history = [.. _history.Where(each => each != before && each != window), before];
        }

        Shown = window;
    }

    /// <summary>The window to show once <paramref name="closed"/> is gone: the one that opened it, else the one shown before it that is still open, else the newest.</summary>
    private AppWindow? Fallback(AppWindow? closed)
    {
        var open = Open();
        var opener = closed?.Page.Opener is null
            ? null
            : open.FirstOrDefault(window => window.Page == closed.Page.Opener);
        _history = [.. _history.Where(window => open.Contains(window) && window != opener)];
        if (opener is not null)
        {
            return opener;
        }

        if (_history.Count > 0)
        {
            var last = _history[^1];
            _history.RemoveAt(_history.Count - 1);
            return last;
        }

        return open.Count > 0 ? open[^1] : null;
    }

    [GeneratedRegex(@"^([0-9]+)\.([0-9]+)\.(e[0-9]+)\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NodeIdPattern();

    /// <summary>One open window as a matcher reads it.</summary>
    private sealed record Described(AppWindow Window, string Title, string? WindowTitle, string Url);
}
