// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// One tab of the attempt (upstream's <c>AttemptTab</c>, <c>web/src/attempt-session.ts</c>): the attempt's own page, a tab the app opened
/// from one of the attempt's tabs (a <c>target="_blank"</c> link, <c>window.open</c>), or one a test opened. The object outlives a CDP
/// reconnect, which hands it the page of the same target on the new connection.
/// </summary>
internal sealed class AttemptTab(IPage page, AttemptTab? opener, WebEngineAdapter.TargetIdentity? target, RefIds ids)
    : IAttemptTab
{
    /// <summary>The unanswered read of the tab's title, which listings share (upstream's <c>CdpPage.titleRead</c>).</summary>
    public PendingTitle? TitleRead { get; set; }

    /// <summary>The tab's page; a reconnect replaces it with the page of the same target.</summary>
    public IPage Page { get; set; } = page;

    /// <summary>The tab it was opened from; null for the attempt's own page, a tab a test opened, and one whose opener closed before it loaded.</summary>
    public AttemptTab? Opener { get; } = opener;

    /// <summary>The page's CDP target on a persistent browser, which a reconnect finds it by.</summary>
    public WebEngineAdapter.TargetIdentity? Target { get; set; } = target;

    /// <summary>When the tab was last shown, in the attempt's order; 0 for never.</summary>
    public long ShownAt { get; set; }

    /// <summary>A navigation created this tab but has not yet succeeded (upstream's <c>needsNavigation</c>).</summary>
    public bool NeedsNavigation { get; set; }

    /// <summary>The URL the tab showed when it crashed, until a navigation commits on the page that replaced the crashed one.</summary>
    public string? CrashedUrl { get; set; }

    /// <summary>The nodes located and observed on this tab, which a call on another tab never resolves.</summary>
    public RefRegistry Refs { get; } = new(ids);

    /// <summary>Whether the tab was observed since the last CDP recovery.</summary>
    public bool Observed { get; set; } = true;

    /// <summary>Settles when the latest observation of the tab in line has finished; never faults.</summary>
    public Task Observing { get; set; } = Task.CompletedTask;

    /// <inheritdoc />
    public bool IsClosed => Page.IsClosed;
}

/// <summary>A read of the title of <paramref name="Page"/>'s document, begun at <paramref name="StartedAt"/> (<c>Stopwatch.GetTimestamp</c>).</summary>
internal sealed record PendingTitle(IPage Page, Task<string> Read, long StartedAt);

/// <summary>
/// The tab half of the engine (upstream <c>attempt-session.ts</c> tabs, and the surface's <c>switchTab</c>, <c>closeTabAt</c>, <c>tabs</c>,
/// <c>showTab</c>, <c>newTab</c>, <c>closeTab</c>, and <c>nextPopup</c>): the attempt's open tabs in the order they opened, the one shown, and the
/// changes between them.
/// </summary>
public sealed partial class WebEngineAdapter
{
    private sealed partial class WebSession
    {
        /// <summary>How long a page the app opened waits for the tab that opened it to be heard, before it is read as one nobody claimed.</summary>
        private static readonly TimeSpan OrphanTurn = TimeSpan.FromMilliseconds(100);

        private readonly object _tabsLock = new();

        /// <summary>The attempt's open tabs, in the order they opened; the session's page is the one shown.</summary>
        private readonly TabSet _tabs = new();

        /// <summary>The attempt's tabs, their ids, and the first one.</summary>
        internal TabSet TabSet => _tabs;

        /// <summary>How many times a tab was shown, for <see cref="AttemptTab.ShownAt"/>.</summary>
        private long _shownCount;

        /// <summary>
        /// Tab changes in the order they happened: following a tab the app opened, showing another, returning from one that closed. Settles once
        /// the last has finished; never faults. Every operation waits for it first.
        /// </summary>
        private Task _tabWork = Task.CompletedTask;

        /// <summary>Waiting for the next tab the app opens (<c>browser.waitForPopup</c>), each told the tab and the work that shows it.</summary>
        private readonly List<Action<AttemptTab, Task>> _popupWaiters = [];

        /// <summary>Pages the attempt is opening itself (its own page, <c>newTab</c>); every other page of its context is one the app opened.</summary>
        private readonly HashSet<Task<IPage>> _creating = [];

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, object> _ownPages = new();

        /// <summary>Pages the app opened that are already joining the tabs, from their opener's <c>popup</c> or as an orphan.</summary>
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, object> _claimed = new();

        /// <summary>The tab the current call reads or acts on (upstream passes it as a <c>TabTarget</c>; .NET-only: it flows with the call, since the engine's reads take no target parameter).</summary>
        private readonly AsyncLocal<TabTarget?> _scope = new();

        /// <summary>The tab the operation in flight asked for, until its guard resolves it.</summary>
        private readonly AsyncLocal<ScopeRequest?> _request = new();

        /// <summary>The setup of each background tab a call named, and the viewport request it was made for.</summary>
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, PreparedTab> _prepared = new();

        /// <summary>The tab the current call is on; throws when no call is.</summary>
        private TabTarget Scoped =>
            _scope.Value ?? throw new EngineException(EngineErrorCodes.InvalidState, TabSet.NoPageOpen);

        /// <summary>The tab the current call is on, else the one shown.</summary>
        private AttemptTab? CurrentTab() => _scope.Value?.Tab ?? ShownTab();

        // --- ITabHost ---
        object ITabHost.Token() => Token();

        void ITabHost.Check(object token) => Check(token);

        AttemptTab? ITabHost.ShownTab() => ShownTab();

        bool ITabHost.IsOpen(AttemptTab tab) => IsOpen(tab);

        bool ITabHost.TabClosed(IPage page) => TabClosed(page);

        /// <summary>Whether <paramref name="tab"/> is one of the attempt's tabs and its page is open (upstream's <c>isOpen</c>).</summary>
        internal bool IsOpen(AttemptTab tab) => _tabs.Has(tab) && !tab.Page.IsClosed;

        /// <summary>Whether <see cref="OperationContext.FirstScreen"/> names <paramref name="tab"/> (upstream's <c>isFirst</c>).</summary>
        internal bool IsFirst(AttemptTab tab) => _tabs.IsFirst(tab);

        /// <summary>Names the tab in <see cref="OperationContext.Screen"/> while it is open; never given to another tab of the attempt (upstream's <c>idOf</c>).</summary>
        internal string IdOf(AttemptTab tab) => _tabs.IdOf(tab);

        /// <summary>
        /// The tab a call reads or acts on: the tab shown when it names no screen, else the tab <paramref name="screen"/> names, which is
        /// not shown for it. A named tab that has closed is <c>ACTION_FAILED</c>, never another tab in its place (upstream's <c>target</c>).
        /// </summary>
        internal TabTarget Target(string? screen)
        {
            if (screen is null)
            {
                var shown = _page;
                var tab = shown is null || shown.IsClosed ? null : ShownTab();
                return tab is null
                    ? throw new EngineException(EngineErrorCodes.InvalidState, TabSet.NoPageOpen)
                    : new TabTarget(this, tab, false);
            }

            var named = _tabs.Named(screen);

            // Its page closed, and the close is not read yet.
            if (TabClosed(named.Page))
            {
                throw TabSet.ClosedScreen(screen);
            }

            return named.Page.IsClosed
                ? throw new EngineException(EngineErrorCodes.InvalidState, TabSet.NoPageOpen)
                : new TabTarget(this, named, true);
        }

        /// <summary>
        /// <see cref="Target"/>, and for a named tab in the background the setup that makes it what a shown one is, which the caller waits
        /// for. <c>Ready</c> is null for the tab shown, which needs none: a call on it runs in its caller's own turn, so calls made together
        /// reach the page in the order they were made (upstream's <c>resolved</c>).
        /// </summary>
        private (TabTarget Target, Task? Ready) Resolved(string? screen)
        {
            var target = Target(screen);
            return (target, screen is null || ReferenceEquals(ShownTab(), target.Tab) ? null : Readied(target.Tab));
        }

        /// <summary>
        /// <see cref="Resolved"/>, once the tab is set up. With <paramref name="openPage"/>, for a navigation, the attempt's page is opened
        /// first when no tab is open and the call names the first screen or none: it is then both (upstream's <c>readyTarget</c>).
        /// </summary>
        private async Task<TabTarget> ReadyTargetAsync(
            string? screen,
            bool openPage = false,
            TimeSpan? timeout = null,
            string label = "tab setup",
            CancellationToken cancellationToken = default
        )
        {
            if (openPage && (screen is null || screen == OperationContext.FirstScreen))
            {
                await EnsurePageAsync(screen == OperationContext.FirstScreen, cancellationToken, needsNavigation: true)
                    .ConfigureAwait(false);
            }

            var (target, ready) = Resolved(screen);
            if (ready is not null)
            {
                // The setup can outlast the call: it fails at the call's own time, and nothing reaches the page once its caller was told so.
                try
                {
                    await ready.WaitAsync(timeout ?? _actionTimeout, cancellationToken).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    throw new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        label + " timed out",
                        retryable: false
                    );
                }
            }

            return target;
        }

        /// <summary>
        /// Names the tab the next <see cref="GuardAsync{T}"/> of <paramref name="work"/> reads or acts on (upstream's <c>targetOf</c> and
        /// <c>onTab</c>): the one the operation names (<see cref="OperationContext.Screen"/>), which stays in the background, else the tab
        /// shown. The guard resolves it, after the tab changes already queued and any reconnect, so the call's reads belong to the connection
        /// it runs on; the setup of a background tab can outlast the operation, and nothing reaches the page once its caller was told it failed.
        /// .NET-only: the tab flows with the call (<see cref="_scope"/>), since the engine's reads take no target parameter.
        /// </summary>
        private async Task<T> OnTabAsync<T>(
            OperationContext operation,
            Func<Task<T>> work,
            bool openPage = false,
            CancellationToken cancellationToken = default,
            bool requireOpenTab = false
        )
        {
            var outer = _request.Value;
            _request.Value = new ScopeRequest(operation.Screen, openPage, operation.Timeout, requireOpenTab);
            try
            {
                return await work().ConfigureAwait(false);
            }
            finally
            {
                _request.Value = outer;
            }
        }

        /// <summary>Resolves the tab <paramref name="request"/> names and runs <paramref name="work"/> on it (the other half of <see cref="OnTabAsync{T}"/>, inside the guard).</summary>
        private async Task<T> RunOnTabAsync<T>(
            ScopeRequest request,
            Func<Task<T>> work,
            CancellationToken cancellationToken
        )
        {
            if (request.RequireOpenTab && !_tabs.AnyOpen)
            {
                throw new EngineException(EngineErrorCodes.InvalidState, TabSet.NoPageOpen);
            }

            var target = await ReadyTargetAsync(
                    request.Screen,
                    request.OpenPage,
                    request.Timeout,
                    "tab setup",
                    cancellationToken
                )
                .ConfigureAwait(false);
            if (request.Screen is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                target.Check();
            }

            request.Target = target;
            var outer = _scope.Value;
            _scope.Value = target;
            try
            {
                return await work().ConfigureAwait(false);
            }
            finally
            {
                _scope.Value = outer;
            }
        }

        /// <summary><see cref="OnTabAsync{T}"/> for work with no result.</summary>
        private async Task OnTabAsync(
            OperationContext operation,
            Func<Task> work,
            bool openPage = false,
            CancellationToken cancellationToken = default,
            bool requireOpenTab = false
        ) =>
            await OnTabAsync(
                    operation,
                    async () =>
                    {
                        await work().ConfigureAwait(false);
                        return true;
                    },
                    openPage,
                    cancellationToken,
                    requireOpenTab
                )
                .ConfigureAwait(false);

        /// <summary>Sets a background tab up once for each viewport a test asked for (upstream's <c>readied</c>).</summary>
        private Task Readied(AttemptTab tab)
        {
            var page = tab.Page;
            if (_prepared.TryGetValue(page, out var known) && ReferenceEquals(known.Viewport, _viewport))
            {
                return known.Work;
            }

            var work = PrepareAsync(tab);
            _prepared.AddOrUpdate(page, new PreparedTab(_viewport, work));

            // A setup that failed is made again by the next call, not remembered.
            _ = work.ContinueWith(
                _ =>
                {
                    if (_prepared.TryGetValue(page, out var current) && ReferenceEquals(current.Work, work))
                    {
                        _prepared.Remove(page);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            return work;
        }

        /// <summary>Sets a tab's page up as the attempt's own is: the viewport a test asked for, the media features, its target on a persistent browser (upstream's <c>prepare</c>).</summary>
        private async Task PrepareAsync(AttemptTab tab)
        {
            var page = tab.Page;

            // A crashed page takes no setup; the navigation that recovers the tab sets its new page up.
            if (Crashed(page))
            {
                return;
            }

            if (_viewport is { } size)
            {
                await SetViewportAsync(page, size.Width, size.Height).ConfigureAwait(false);
            }

            await (_emulated.TryGetValue(page, out var emulated) ? emulated : ApplyMediaAsync(page)).ConfigureAwait(
                false
            );
            if (_persistent is not null)
            {
                tab.Target ??= await TargetIdentityAsync(page).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Opens a blank tab in the background (<c>EngineScreens.open</c>): it is neither shown nor the first. With no tab open the attempt's
        /// own page is not opened for it, so no extra blank page ever serves as the first screen: <c>INVALID_STATE</c>, which a test sees as
        /// <c>APP_NOT_OPEN</c> (upstream's <c>openTab</c>).
        /// </summary>
        internal async Task<AttemptTab> OpenTabAsync(CancellationToken cancellationToken = default)
        {
            if (_page is not { IsClosed: false })
            {
                throw new EngineException(EngineErrorCodes.InvalidState, TabSet.NoPageOpen);
            }

            var generation = Token();
            var page = await CreatePageAsync(RequireContext()).ConfigureAwait(false);
            AttemptTab tab;
            try
            {
                // A page returned after close or timeout never joins the session's tabs (upstream's `createTab`).
                Check(generation);
                cancellationToken.ThrowIfCancellationRequested();
                tab = Adopt(page, null, null, TabOrigin.Attempt);
            }
            catch
            {
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            try
            {
                await Readied(tab).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsOpen(tab))
                {
                    throw new EngineException(EngineErrorCodes.InvalidState, TabSet.NoPageOpen);
                }
            }
            catch
            {
                await tab.Page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await TabsSettledAsync().ConfigureAwait(false);
                throw;
            }

            return tab;
        }

        /// <summary>Shows the open tab at <paramref name="index"/>, in opening order, for the agent's <c>switchTab</c> verb, and shows the screen after it (upstream's <c>switchTab</c>).</summary>
        public Task SwitchTabAsync(int index, OperationContext context, CancellationToken cancellationToken) =>
            ActedAsync(cancellationToken, () =>
                GuardAsync("switch tab", cancellationToken, () => ShowTabAtAsync(index))
            );

        /// <summary>Closes the open tab at <paramref name="index"/>, in opening order, for the agent's <c>closeTab</c> verb, and shows the screen after it (upstream's <c>closeTabAt</c>).</summary>
        public Task CloseTabAsync(int index, OperationContext context, CancellationToken cancellationToken) =>
            ActedAsync(cancellationToken, () =>
                GuardAsync("close tab", cancellationToken, () => CloseTabAtAsync(index))
            );

        // --- tabs shared with the browser fixture ---

        /// <summary>The attempt's open tabs, in the order they opened (upstream's <c>tabs</c>).</summary>
        public IReadOnlyList<IAttemptTab> Tabs()
        {
            RequireContext();
            return [.. OpenTabs()];
        }

        public bool IsActiveTab(IAttemptTab tab) => ReferenceEquals(ShownTab(), tab);

        public Task<string> TabUrlAsync(IAttemptTab tab, CancellationToken cancellationToken) =>
            GuardAsync("url", cancellationToken, () => Task.FromResult(((AttemptTab)tab).Page.Url));

        public Task<string> TabTitleAsync(IAttemptTab tab, CancellationToken cancellationToken) =>
            GuardAsync("title", cancellationToken, async () =>
            {
                try
                {
                    return await ((AttemptTab)tab).Page.TitleAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "title");
                }
            });

        /// <summary>Shows one of the attempt's tabs (<c>BrowserTab.ActivateAsync</c>).</summary>
        public Task ActivateTabAsync(IAttemptTab tab, CancellationToken cancellationToken) =>
            GuardAsync("tab", cancellationToken, () => ShowTabAsync((AttemptTab)tab));

        /// <summary>Opens a blank tab in the attempt's context and shows it (<c>browser.newTab</c>).</summary>
        public async Task<IAttemptTab> NewTabAsync(CancellationToken cancellationToken) =>
            await GuardAsync("tab", cancellationToken, () => NewTabCoreAsync(cancellationToken)).ConfigureAwait(false);

        /// <summary>Closes one of the attempt's tabs (<c>BrowserTab.CloseAsync</c>); the tab shown next is shown before it resolves.</summary>
        public Task CloseTabAsync(IAttemptTab tab, CancellationToken cancellationToken) =>
            GuardAsync("tab", cancellationToken, () => CloseTabAsync((AttemptTab)tab));

        /// <summary>
        /// Runs a trigger and waits for the tab it opens to become the active one (upstream's <c>waitForTab</c>, <c>web/src/browser.ts</c>). The
        /// trigger is test code, so its errors keep their classification; the wait for the tab is bounded apart from it. A timeout names the
        /// page a tab was still loading, if any, as such a tab has no page to show yet.
        /// </summary>
        public async Task<IAttemptTab> WaitForPopupAsync(
            Func<Task> trigger,
            TimeSpan timeout,
            CancellationToken cancellationToken
        )
        {
            const string Api = "browser.waitForPopup";
            return await GuardAsync("popup", cancellationToken, async () =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var budget = Budget("popup", cancellationToken, timeout);
                    var waitMs = (long)timeout.TotalMilliseconds;
                    using var scope = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    Exception? triggerFailure = null;
                    long? triggerMs = null;
                    Func<string?> loading = static () => null;

                    TestException TimedOut(Exception inner)
                    {
                        var url = loading();
                        if (url is not null)
                        {
                            return new TestException(
                                "ACTION_FAILED",
                                $"the tab the app opened did not load {url} within {waitMs}ms",
                                inner
                            );
                        }

                        return new TestException(
                            "ACTION_FAILED",
                            triggerMs is null
                                ? $"{Api} exceeded its timeout of {waitMs}ms"
                                : $"no tab opened within {waitMs}ms; the trigger resolved after {triggerMs}ms",
                            inner
                        );
                    }

                    async Task RunTriggerAsync()
                    {
                        var begun = _seams.Clock.GetTimestamp();
                        try
                        {
                            await trigger().ConfigureAwait(false);
                        }
                        catch (Exception cause)
                        {
                            triggerFailure = cause;
                            throw;
                        }

                        triggerMs = (long)_seams.Clock.GetElapsedTime(begun).TotalMilliseconds;
                    }

                    try
                    {
                        var popup = NextPopupCore(scope.Token);
                        loading = popup.Loading;
                        ObserveFault(popup.Opened);
                        var running = RunTriggerAsync();

                        // A trigger abandoned at the deadline that fails later is already reported as the timeout.
                        ObserveFault(running);
                        await budget.WithinAsync(running).ConfigureAwait(false);
                        return (IAttemptTab)await budget.WithinAsync(popup.Opened).ConfigureAwait(false);
                    }
                    catch (Exception cause) when (triggerFailure is not null && ReferenceEquals(cause, triggerFailure))
                    {
                        // The trigger is test code, so its errors keep their original classification.
                        throw;
                    }
                    catch (EngineException ex) when (ex.Code == EngineErrorCodes.OperationTimeout)
                    {
                        throw TimedOut(ex);
                    }
                    catch (Exception cause) when (WebErrors.IsPlaywright(cause))
                    {
                        throw WebErrors.Translate(cause, "popup");
                    }
                    finally
                    {
                        await scope.CancelAsync().ConfigureAwait(false);
                    }
                })
                .ConfigureAwait(false);
        }

        /// <summary>The attempt's open tabs, in the order they opened.</summary>
        internal IReadOnlyList<AttemptTab> OpenTabs()
        {
            return _tabs.Open;
        }

        /// <summary>The tab the attempt shows, if a page is open (upstream's <c>shownTab</c>).</summary>
        internal AttemptTab? ShownTab()
        {
            var page = _page;
            return page is null ? null : _tabs.Find(page);
        }

        /// <summary>Shows one open tab: every read and action from now on is on its page.</summary>
        private async Task ShowTabAsync(AttemptTab tab)
        {
            void Open()
            {
                if (!IsOpen(tab))
                {
                    throw new TestException("ACTION_FAILED", "the tab is closed");
                }
            }

            Open();

            // Checked again in turn: a change queued before this one may be the tab closing.
            await InTurnAsync(
                    async () =>
                    {
                        Open();
                        await ShowAsync(tab).ConfigureAwait(false);
                    },
                    rethrow: true
                )
                .ConfigureAwait(false);
        }

        /// <summary>The tabs the observation reports, when more than one is open (upstream's <c>withTabs</c>); null with one tab, or when no open tab is shown.</summary>
        private EngineTabs? TabsReport()
        {
            var tabs = OpenTabs();
            var shown = ShownTab();
            var active = shown is null ? -1 : tabs.ToList().IndexOf(shown);
            return tabs.Count < 2 || active == -1 ? null : new EngineTabs(tabs.Count, active);
        }

        /// <summary>Shows the open tab at <paramref name="index"/> in opening order, as the agent's <c>switchTab</c> counts them.</summary>
        private Task ShowTabAtAsync(int index) => ShowTabAsync(TabAt(index));

        /// <summary>Closes the open tab at <paramref name="index"/> in opening order, as the agent's <c>closeTab</c> counts them; the last open tab stays.</summary>
        private async Task CloseTabAtAsync(int index)
        {
            var tab = TabAt(index);
            bool LastOpen()
            {
                return _tabs.Open.All(other => ReferenceEquals(other, tab) || other.Page.IsClosed);
            }

            if (LastOpen())
            {
                throw new TestException(
                    "ACTION_FAILED",
                    $"tab {(index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} is the only open tab"
                );
            }

            // Checked again in turn: a change queued before this one may be another tab closing.
            await InTurnAsync(
                    async () =>
                    {
                        if (LastOpen())
                        {
                            throw new TestException(
                                "ACTION_FAILED",
                                $"tab {(index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} is the only open tab"
                            );
                        }

                        if (!tab.Page.IsClosed)
                        {
                            await tab.Page.CloseAsync().ConfigureAwait(false);
                        }
                    },
                    rethrow: true
                )
                .ConfigureAwait(false);
            await TabsSettledAsync().ConfigureAwait(false);
        }

        /// <summary>The open tab at <paramref name="index"/> in opening order, or an <c>ACTION_FAILED</c> the model reads.</summary>
        private AttemptTab TabAt(int index)
        {
            var tabs = _tabs.Open;
            if (index >= 0 && index < tabs.Count)
            {
                return tabs[index];
            }

            var open = tabs.Count;
            throw new TestException(
                "ACTION_FAILED",
                $"there is no tab {(index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}: {open.ToString(System.Globalization.CultureInfo.InvariantCulture)} tab{(open == 1 ? " is" : "s are")} open"
            );
        }

        /// <summary>Reopens the first tab while other tabs are still in the context, and shows it (upstream's <c>openFirstTab</c>).</summary>
        private async Task<AttemptTab> OpenFirstTabAsync(CancellationToken cancellationToken = default)
        {
            var generation = Token();
            var page = await CreatePageAsync(RequireContext()).ConfigureAwait(false);
            AttemptTab tab;
            try
            {
                // A page returned after close or timeout never joins the session's tabs (upstream's `createTab`).
                Check(generation);
                cancellationToken.ThrowIfCancellationRequested();
                tab = Adopt(page, null, null, TabOrigin.First);
                tab.NeedsNavigation = true;
            }
            catch
            {
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            try
            {
                await InTurnAsync(() => ShowAsync(tab, cancellationToken), rethrow: true).ConfigureAwait(false);
            }
            catch
            {
                // An unpublished replacement must disappear even if the browser refuses to close it; a screen already moved to it moves back.
                if (!ReferenceEquals(ShownTab(), tab))
                {
                    _tabs.Drop(tab);
                }

                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await TabsSettledAsync().ConfigureAwait(false);
                throw;
            }

            return tab;
        }

        /// <summary>Opens a new tab in the attempt's context, as a test asks, and shows it.</summary>
        private async Task<AttemptTab> NewTabCoreAsync(CancellationToken cancellationToken = default)
        {
            var context = RequireContext();
            _ = Page;
            var generation = Token();
            var page = await CreatePageAsync(context).ConfigureAwait(false);
            AttemptTab tab;
            try
            {
                // A page returned after close or timeout never joins the session's tabs (upstream's `createTab`).
                Check(generation);
                cancellationToken.ThrowIfCancellationRequested();
                tab = Adopt(page, null, null, TabOrigin.Attempt);
            }
            catch
            {
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            try
            {
                await InTurnAsync(() => ShowAsync(tab), rethrow: true).ConfigureAwait(false);
            }
            catch
            {
                // Closed as a tab, so a screen already moved to it moves back.
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await TabsSettledAsync().ConfigureAwait(false);
                throw;
            }

            return tab;
        }

        /// <summary>Closes a tab; when it was the one shown, waits until the tab shown next is.</summary>
        private async Task CloseTabAsync(AttemptTab tab)
        {
            if (!tab.Page.IsClosed)
            {
                await tab.Page.CloseAsync().ConfigureAwait(false);
            }

            await TabsSettledAsync().ConfigureAwait(false);
        }

        /// <summary>Whether <paramref name="page"/> closed as a tab does, with the browser still connected, rather than with the connection.</summary>
        internal bool TabClosed(IPage page) =>
            page.IsClosed && !_disposed && _context is not null && _browser.IsConnected;

        /// <summary>Settles once every tab change queued so far has finished.</summary>
        internal async Task TabsSettledAsync()
        {
            // .NET-only bound: upstream waits on the queue unbounded; a stuck tab change must not hang a close for good.
            try
            {
                await _tabWork.WaitAsync(_actionTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new EngineException(EngineErrorCodes.OperationTimeout, "tab change timed out", retryable: false);
            }
        }

        /// <summary>
        /// Waits for the next tab the app opens and shows it: <see cref="PopupWait.Opened"/> resolves with the tab once it is shown. <see cref="PopupWait.Loading"/>
        /// names the page a tab is still loading meanwhile, which the browser has not reported as a tab yet, for a wait that times out.
        /// </summary>
        private PopupWait NextPopupCore(CancellationToken cancellationToken)
        {
            var opened = new TaskCompletionSource<AttemptTab>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action<AttemptTab, Task>? waiter = null;
            waiter = (tab, shown) =>
            {
                lock (_tabsLock)
                {
                    _popupWaiters.Remove(waiter!);
                }

                _ = shown.ContinueWith(
                    _ => opened.TrySetResult(tab),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            };
            lock (_tabsLock)
            {
                _popupWaiters.Add(waiter);
            }

            var registered = waiter;

            var loading = new List<IRequest>();
            void Started(object? _, IRequest request)
            {
                if (OpensTab(request))
                {
                    lock (loading)
                    {
                        loading.Add(request);
                    }
                }
            }

            void Ended(object? _, IRequest request)
            {
                lock (loading)
                {
                    loading.Remove(request);
                }
            }

            void Answered(object? _, IResponse response) => Ended(null, response.Request);

            var context = RequireContext();
            context.Request += Started;
            context.Response += Answered;
            context.RequestFailed += Ended;
            var forgotten = 0;
            void Forget()
            {
                if (Interlocked.Exchange(ref forgotten, 1) != 0)
                {
                    return;
                }

                lock (_tabsLock)
                {
                    _popupWaiters.Remove(registered);
                }

                context.Request -= Started;
                context.Response -= Answered;
                context.RequestFailed -= Ended;
            }

            var registration = cancellationToken.Register(Forget);
            var result = opened
                .Task.WaitAsync(cancellationToken)
                .ContinueWith(
                    task =>
                    {
                        Forget();
                        registration.Dispose();
                        return task;
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                )
                .Unwrap();
            return new PopupWait(result, () =>
            {
                lock (loading)
                {
                    return loading.Count == 0 ? null : loading[^1].Url;
                }
            });
        }

        /// <summary>Opens a page of the attempt's own, which never counts as a tab the app opened (upstream's <c>createPage</c>).</summary>
        private Task<IPage> CreatePageAsync(IBrowserContext context)
        {
            async Task<IPage> Create()
            {
                var page = await context.NewPageAsync().ConfigureAwait(false);
                _ownPages.AddOrUpdate(page, new object());
                _pageLogs.Hold(page);
                return page;
            }

            var creating = Create();
            lock (_tabsLock)
            {
                _creating.Add(creating);
            }

            _ = creating.ContinueWith(
                done =>
                {
                    lock (_tabsLock)
                    {
                        _creating.Remove(done);
                    }

                    return done.Exception;
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            return creating;
        }

        /// <summary>Records a page as one of the attempt's tabs and watches it for the tabs it opens and for its own close (upstream's <c>adopt</c>).</summary>
        private AttemptTab Adopt(IPage page, AttemptTab? opener, TargetIdentity? target, TabOrigin origin)
        {
            var tab = new AttemptTab(page, opener, target, _ids);
            page.SetDefaultTimeout(ActionMs);
            _tabs.Add(tab, origin);
            _pageLogs.Assign(page, new PageScreen(_tabs.IdOf(tab), _tabs.IsFirst(tab)));
            WatchTab(tab);
            return tab;
        }

        /// <summary>Listens on the tab's current page; a page a reconnect replaced stops counting for it.</summary>
        private void WatchTab(AttemptTab tab)
        {
            var page = tab.Page;
            WebTouch.SetRemote(page, _options.Connect is not null || _options.Browser is not null);
            page.Popup += (_, popup) => Follow(popup, tab, page);
            page.Close += (_, _) => Closed(tab, page);
            page.Crash += (_, _) => MarkCrashed(page);
            _mainFrameNavigations.GetValue(page, MainFrameNavigation.Watch);
        }

        /// <summary>A tab the app opened from one of the attempt's tabs joins the tabs.</summary>
        private void Follow(IPage popup, AttemptTab opener, IPage from)
        {
            var listed = _tabs.Has(opener);

            if (!ReferenceEquals(opener.Page, from) || !listed)
            {
                return;
            }

            _claimed.AddOrUpdate(popup, new object());
            Join(popup, opener, null);
        }

        /// <summary>
        /// A page of the attempt's context that neither the attempt opened nor a tab heard open: one whose opener closed before Playwright
        /// reported it, such as a window that opens the next one and closes itself. When the browser says a page opened it, it joins the tabs
        /// like any tab the app opens; a page something else opened in the context does not. Read once the attempt's own pages being opened
        /// are known, and a turn after the <c>popup</c> event, which Playwright emits right after the context's <c>page</c> (upstream's <c>orphaned</c>).
        /// </summary>
        private void Orphaned(IPage page)
        {
            bool Unclaimed() => !_ownPages.TryGetValue(page, out _) && !_claimed.TryGetValue(page, out _);

            _ = Task.Run(async () =>
            {
                try
                {
                    Task[] creating;
                    lock (_tabsLock)
                    {
                        creating = [.. _creating];
                    }

                    foreach (var pending in creating)
                    {
                        await pending.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    }

                    await Task.Delay(OrphanTurn, CancellationToken.None).ConfigureAwait(false);
                    if (!Unclaimed() || _disposed)
                    {
                        return;
                    }

                    TargetIdentity target;
                    try
                    {
                        target = await TargetIdentityAsync(page).ConfigureAwait(false);
                    }
                    catch (Exception) when (!page.IsClosed || page.Context.Browser?.BrowserType.Name != "chromium")
                    {
                        // No CDP to ask (Firefox, WebKit): a page the attempt did not open is taken as the app's.
                        if (Unclaimed())
                        {
                            _claimed.AddOrUpdate(page, new object());
                            Join(page, null, null);
                        }

                        return;
                    }

                    if (_recovery is { IsCompleted: false } recovery)
                    {
                        // A reconnect tells which pages another client opened while the connection was down, and this page's
                        // opener may be one: it is told once the reconnect is done.
                        await recovery.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                        if (!Unclaimed() || _disposed)
                        {
                            return;
                        }
                    }

                    if (target.OpenerId is null || _pageLogs.IsForeignTarget(target.OpenerId))
                    {
                        // A tab another client of a persistent browser opened, or one such a tab opened, which a reconnect finds again by its target.
                        if (_persistent is not null)
                        {
                            _pageLogs.Ignore(page, target.TargetId);
                        }
                        else
                        {
                            _pageLogs.Release(page);
                        }

                        return;
                    }

                    _claimed.AddOrUpdate(page, new object());
                    Join(page, null, target);
                }
#pragma warning disable CA1031 // A page that went away while it was read joins nothing: the orphan joins no tab.
                catch (Exception cause)
#pragma warning restore CA1031
                {
                    // A page that went away while it was read joins nothing; only its type is traced, since the message may quote the page.
                    System.Diagnostics.Trace.TraceWarning(
                        "e2e: an orphaned page could not be read: " + cause.GetType().Name
                    );
                }
            });
        }

        /// <summary>
        /// Adds a page the app opened to the tabs once it has a document. It stays in the background, as the attempt's screen stays on its
        /// tab, unless <c>browser.waitForPopup</c> is waiting for it: then it is shown (upstream's <c>join</c>).
        /// </summary>
        private void Join(IPage popup, AttemptTab? opener, TargetIdentity? target)
        {
            if (_recovery is { IsCompleted: false } recovery)
            {
                // A reconnect is publishing the binding the page belongs to: join it then.
                _ = recovery.ContinueWith(
                    _ => Join(popup, opener, target),
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnRanToCompletion,
                    TaskScheduler.Default
                );
                return;
            }

            var known = _tabs.Open.Any(tab => ReferenceEquals(tab.Page, popup));

            if (_context is null || _disposed || popup.IsClosed || known)
            {
                // A page that joins no tab hands on what it held, with no screen, rather than holding it until it closes.
                _pageLogs.Release(popup);
                return;
            }

            if (popup.Url.Length == 0)
            {
                // No document committed yet: a link whose response was a download leaves its tab so, where a person's browser closes it. It
                // joins the tabs only once a document commits.
                EventHandler<IFrame>? committed = null;
                committed = (_, _) =>
                {
                    if (popup.Url.Length == 0)
                    {
                        return;
                    }

                    popup.FrameNavigated -= committed;
                    Join(popup, opener, target);
                };
                popup.FrameNavigated += committed;
                return;
            }

            if (_persistent is not null && target is null)
            {
                // A reconnect finds each tab by its target, a tab in the background too, so a tab joins with it.
                _ = TargetIdentityAsync(popup)
                    .ContinueWith(
                        read =>
                        {
                            if (read.IsFaulted || read.IsCanceled)
                            {
                                _pageLogs.Release(popup);
                                return;
                            }

                            Join(popup, opener, read.Result);
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.None,
                        TaskScheduler.Default
                    );
                return;
            }

            var joined = Adopt(popup, opener, target, TabOrigin.App);
            Action<AttemptTab, Task>[] waiters;
            lock (_tabsLock)
            {
                waiters = [.. _popupWaiters];
            }

            if (waiters.Length == 0)
            {
                return;
            }

            var shown = InTurnAsync(() => ShowAsync(joined));
            foreach (var waiter in waiters)
            {
                waiter(joined, shown);
            }
        }

        /// <summary>
        /// A tab's page closed. When it was the one shown, its opener is shown next, else the open tab shown most recently. A page a dropped
        /// connection closed is no tab closing: the close is read a turn later, once the browser says whether it is still connected, and
        /// recovery keeps the tab (upstream's <c>closed</c>).
        /// </summary>
        private void Closed(AttemptTab tab, IPage page)
        {
            // Queued now, so an operation that starts before the close is read waits for it.
            var turn = InTurnAsync(async () =>
            {
                await Task.Yield();
                await Task.Delay(OrphanTurn / 10, CancellationToken.None).ConfigureAwait(false);
                ApplyClose(tab, page);
            });
            _ = turn;
        }

        private void ApplyClose(AttemptTab tab, IPage page)
        {
            AttemptTab? next;
            lock (_tabsLock)
            {
                if (
                    !ReferenceEquals(tab.Page, page)
                    || !_tabs.Has(tab)
                    || _context is null
                    || _disposed
                    || !_browser.IsConnected
                )
                {
                    return;
                }

                _tabs.Drop(tab);
                if (!ReferenceEquals(_page, page))
                {
                    return;
                }

                next = ReturnTo(tab);
                if (next is null)
                {
                    Invalidate();
                    _page = null;
                }
                else
                {
                    Publish(next);
                }
            }

            _ = InTurnAsync(async () =>
            {
                await VideoPageClosedAsync().ConfigureAwait(false);
                if (next is null || !ReferenceEquals(ShownTab(), next))
                {
                    return;
                }

                if (_viewport is { } size)
                {
                    await SetViewportAsync(next.Page, size.Width, size.Height).ConfigureAwait(false);
                }

                await VideoPageOpenedAsync(next.Page).ConfigureAwait(false);
            });
        }

        /// <summary>The tab shown when <paramref name="closed"/> closes: its nearest open opener, else the open tab shown most recently (upstream's <c>returnTo</c>).</summary>
        private AttemptTab? ReturnTo(AttemptTab closed)
        {
            for (var opener = closed.Opener; opener is not null; opener = opener.Opener)
            {
                if (_tabs.Has(opener))
                {
                    return opener;
                }
            }

            AttemptTab? best = null;
            foreach (var tab in _tabs.Open)
            {
                if (best is null || tab.ShownAt > best.ShownAt)
                {
                    best = tab;
                }
            }

            return best;
        }

        /// <summary>
        /// Shows a tab once its page is set up as the attempt's own is: the viewport a test asked for, the media features, its target on a
        /// persistent browser. Then the recording moves to it (upstream's <c>show</c>).
        /// </summary>
        private async Task ShowAsync(AttemptTab tab, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = RequireContext();
            var page = tab.Page;
            if (ReferenceEquals(_page, page))
            {
                return;
            }

            await PrepareAsync(tab).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            lock (_tabsLock)
            {
                if (!ReferenceEquals(_context, context) || _disposed || !_tabs.Has(tab) || page.IsClosed)
                {
                    return;
                }

                Publish(tab);
            }

            await VideoPageOpenedAsync(page).ConfigureAwait(false);
        }

        /// <summary>Makes <paramref name="tab"/> the session's page. Each tab keeps its references; a read in flight that named no screen fails its own check (upstream's <c>publish</c>).</summary>
        private void Publish(AttemptTab tab)
        {
            _shownEpoch = new object();
            tab.ShownAt = Interlocked.Increment(ref _shownCount);
            _target = tab.Target ?? _target;
            _page = tab.Page;
        }

        /// <summary>
        /// Queues one tab change behind the earlier ones. The queue never faults; <paramref name="rethrow"/> hands this change's own failure
        /// to its caller, and a change nobody awaits fails quietly, as a tab the app opened cannot fail a step (upstream's <c>inTurn</c>).
        /// </summary>
        private Task InTurnAsync(Func<Task> work, bool rethrow = false)
        {
            Task run;
            lock (_tabsLock)
            {
                var before = _tabWork;
                run = Task.Run(
                    async () =>
                    {
                        await before.ConfigureAwait(false);
                        await work().ConfigureAwait(false);
                    },
                    CancellationToken.None
                );
                _tabWork = run.ContinueWith(
                    static _ => { },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }

            return rethrow
                ? run
                : run.ContinueWith(
                    static _ => { },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
        }

        /// <summary>
        /// After a reconnect, finds each tab's page on the new connection by its target and listens there; a tab whose target is gone is closed
        /// (upstream's <c>remapTabs</c>).
        /// </summary>
        private async Task RemapTabsAsync(IBrowserContext context)
        {
            var byTarget = new Dictionary<string, (IPage Page, string? OpenerId)>(StringComparer.Ordinal);
            foreach (var page in context.Pages)
            {
                var identity = await TargetIdentityAsync(page).ConfigureAwait(false);
                byTarget[identity.TargetId] = (page, identity.OpenerId);
            }

            var tabTargets = new HashSet<string>(StringComparer.Ordinal);
            // `Drop` removes from the live list, so walk a copy.
            foreach (var tab in _tabs.Open)
            {
                if (tab.Target is null || !byTarget.TryGetValue(tab.Target.TargetId, out var found))
                {
                    _tabs.Drop(tab);
                    continue;
                }

                tabTargets.Add(tab.Target.TargetId);
                _pageLogs.Remap(tab.Page, found.Page);
                tab.Page = found.Page;
                WatchTab(tab);
            }

            // A page that is no tab, and that no tab of the attempt opened, is a tab another client of a persistent browser opened while the
            // connection was down, or one such a tab opened. Chromium may list a popup before its opener, so each page's openers are followed up
            // to one already known.
            bool IsUnowned(string targetId)
            {
                if (_pageLogs.IsForeignTarget(targetId))
                {
                    return true;
                }

                if (
                    tabTargets.Contains(targetId)
                    || _pageLogs.IsEarlierTarget(targetId)
                    || !byTarget.TryGetValue(targetId, out var located)
                )
                {
                    return false;
                }

                return located.OpenerId is null || IsUnowned(located.OpenerId);
            }

            foreach (var (targetId, found) in byTarget)
            {
                _pageLogs.Reconnected(found.Page, targetId, _persistent is not null && IsUnowned(targetId));
            }
        }

        /// <summary>Forgets every tab, for a context or page set the session closes itself.</summary>
        private void ForgetTabs()
        {
            _tabs.DropAll();
            _pendingErrorPages.Clear();
        }

        /// <summary>
        /// Waits for the tab changes already queued (a tab that closed, one a test showed) before an operation reads or acts on a tab, within
        /// the operation's own time.
        /// </summary>
        private async Task SettleTabsAsync(string label, CancellationToken cancellationToken)
        {
            if (_tabWork.IsCompleted)
            {
                return;
            }

            try
            {
                await _tabWork.WaitAsync(_actionTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new EngineException(EngineErrorCodes.OperationTimeout, label + " timed out", retryable: false);
            }
        }

        /// <summary>
        /// Runs a read of the tab the attempt shows. A tab the app closes under the read makes it stale, as a navigation does: nothing was
        /// dispatched, and the read repeats on the tab shown next (upstream's <c>readingTab</c>).
        /// </summary>
        private async Task<T> ReadingTabAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
        {
            var page = OpenPage();
            try
            {
                return await read().ConfigureAwait(false);
            }
            catch (Exception cause)
                when (page is null
                        ? false
                        : !cancellationToken.IsCancellationRequested
                            && cause is not EngineException { Code: EngineErrorCodes.Cancelled }
                            && TabClosed(page)
                )
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "the tab closed while it was read",
                    retryable: true,
                    cause
                );
            }
        }

        /// <summary>The first request of a tab being opened: a navigation Playwright has no frame for yet, since the page it loads in is not reported (upstream's <c>opensTab</c>).</summary>
        private static bool OpensTab(IRequest request)
        {
            if (
                !request.IsNavigationRequest
                || !(
                    request.Url.StartsWith("http:", StringComparison.Ordinal)
                    || request.Url.StartsWith("https:", StringComparison.Ordinal)
                )
            )
            {
                return false;
            }

            try
            {
                _ = request.Frame;
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }

    /// <summary>The wait for the next tab the app opens (upstream's <c>nextPopup</c> result).</summary>
    /// <param name="Opened">Resolves with the tab once it is shown.</param>
    /// <param name="Loading">Names the page a tab is still loading meanwhile, for a wait that times out; null when none is.</param>
    internal sealed record PopupWait(Task<AttemptTab> Opened, Func<string?> Loading);
}

public sealed partial class WebEngineAdapter
{
    /// <summary>The tab an operation names, taken by the first guard it enters, which sets <see cref="Target"/> once it has resolved it.</summary>
    private sealed class ScopeRequest(string? screen, bool openPage, TimeSpan? timeout, bool requireOpenTab = false)
    {
        private int _taken;

        public string? Screen { get; } = screen;

        public bool OpenPage { get; } = openPage;

        public TimeSpan? Timeout { get; } = timeout;

        public bool RequireOpenTab { get; } = requireOpenTab;

        public TabTarget? Target { get; set; }

        public bool Take() => Interlocked.Exchange(ref _taken, 1) == 0;
    }

    /// <summary>The setup of a background tab and the viewport request it was made for.</summary>
    private sealed record PreparedTab(ViewportSize? Viewport, Task Work);
}
