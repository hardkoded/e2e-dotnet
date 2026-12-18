// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using E2E.Bidi.InPage;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Script;
using Cookie = E2E.Bidi.BrowserCookie;

namespace E2E.Bidi;

/// <summary>A top-level browsing context the browser reported created. .NET-only name for upstream's inline <c>CreatedTab</c> interface.</summary>
/// <param name="Context">The browsing context.</param>
/// <param name="Url">Where it is.</param>
/// <param name="UserContext">The user context it opened in.</param>
internal sealed record CreatedTab(string Context, string Url, string? UserContext);

/// <summary>
/// The BiDi surface of one handle: one user context on the worker's browser, made in <c>open</c> and removed in <c>dispose</c>, so every handle
/// starts with no cookies, storage, or tabs of another and runs beside the others. Its tabs are the user context's top-level browsing contexts,
/// in the order they opened. A call reads and acts on the one it names (<see cref="OperationContext.Screen"/>), else on the one shown.
/// Everything goes through the engine contract and WebDriver BiDi itself: the engine starts the browser and speaks the protocol with no
/// automation library between. Port of upstream's <c>BidiSurface</c> in <c>packages/bidi/src/surface.ts</c>.
/// </summary>
internal sealed class BidiSurface
{
    /// <summary>How long the read that hands the trace an action's screen may take. Upstream's <c>TRACE_READ_MS</c>.</summary>
    private static readonly TimeSpan s_traceRead = TimeSpan.FromSeconds(1);

    /// <summary>How long a tab gets to say its document's title, as a window of <c>@e2e-dev/electron</c> does. Upstream's <c>TITLE_MS</c>.</summary>
    private static readonly TimeSpan s_title = TimeSpan.FromSeconds(1);

    private readonly BidiWorker _worker;
    private readonly SurfaceOpenOptions _listeners;
    private readonly TabSet _tabs = new();
    private readonly DialogRouter _dialogs;

    /// <summary>Tabs the engine opened for itself (a restore's storage seeding): never the handle's. Upstream's <c>ownContexts</c>.</summary>
    private readonly HashSet<string> _ownContexts = new(StringComparer.Ordinal);

    private readonly Lock _gate = new();
    private string? _userContext;

    /// <summary>Created user context whose initial <c>setViewport</c> is still in flight; tracked for teardown without exposing an unsized context to <see cref="RequireUserContext"/>.</summary>
    private string? _pendingUserContext;

    /// <summary>User-context replacement currently in flight (<c>context.storage.clear</c> / <c>context.storage.set</c>), so <see cref="ResizeAsync"/> waits for the new context instead of failing mid-swap.</summary>
    private Task? _replacing;

    /// <summary>
    /// How many tabs the engine is creating itself. The created event can come before <c>browsingContext.create</c> answers, so while one is
    /// pending the events wait in <c>heldCreations</c> and are judged once it answered.
    /// </summary>
    private int _creating;

    private List<CreatedTab> _heldCreations = [];

    /// <summary>The tab being opened for a navigation that had none to go to, shared by the calls that wait for it.</summary>
    private Task<Tab>? _pendingTab;

    private long _nextId = 1;
    private ViewportSize _viewport;

    /// <summary>
    /// Bumped whenever the handle's user context changes hands: its close and every replacement. Work that outlived its budget sees a newer
    /// count and changes nothing of the surface's.
    /// </summary>
    private int _generation;

    private bool _closed;

    /// <summary>Why the browser went away under this handle, once it did: every call after fails with it.</summary>
    private string? _lostReason;

    /// <summary>Creates the surface of one handle on <paramref name="worker"/>.</summary>
    public BidiSurface(BidiWorker worker, SurfaceOpenOptions listeners)
    {
        _worker = worker;
        _listeners = listeners;
        _viewport = worker.Options.Viewport;
        _dialogs = new DialogRouter(error => Emit(new EngineEvent.Failure(error)));
    }

    /// <summary>The app the worker was started for. Upstream's <c>app</c>.</summary>
    public EngineAppInfo App => _worker.App;

    // --- the handle's lifecycle ---

    /// <summary>Opens the handle's user context and its first tab. Upstream's <c>open</c>.</summary>
    public async Task OpenAsync() =>
        await OpenUserContextAsync(_generation, CancellationToken.None).ConfigureAwait(false);

    /// <summary>Removes the handle's user context with its tabs, and asks again for every one an earlier removal left. Upstream's <c>dispose</c>.</summary>
    public async Task DisposeAsync(EngineDisposeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        string? userContext;
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            _generation += 1;
            userContext = _userContext ?? _pendingUserContext;
            _userContext = null;
            _pendingUserContext = null;
            _tabs.EndAttempt();
            _ownContexts.Clear();
        }

        _dialogs.Close();
        _worker.Release(this);
        await _worker.RemoveUserContextsAsync(userContext, options.Signal).ConfigureAwait(false);
    }

    /// <summary>Waits for the dialog handlers still running, within the call's budget: what they fail with goes out as <c>error</c> events. Upstream's <c>flush</c>.</summary>
    public async Task FlushAsync(OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(call);
        await Budgets
            .AnswerWithinAsync(
                Task.Run(async () =>
                {
                    await _dialogs.SettledAsync().ConfigureAwait(false);
                    return true;
                }),
                call.Timeout ?? Time.Unbounded
            )
            .ConfigureAwait(false);
    }

    /// <summary>Facts about the browser, for the trace page. Upstream's <c>info</c>.</summary>
    public IReadOnlyDictionary<string, string> Info()
    {
        var (name, version) = _worker.Identity();
        return new Dictionary<string, string>(StringComparer.Ordinal) { ["browser"] = $"{name} {version}" };
    }

    /// <summary>One event to the handle's listener, which never fails what reported it. Upstream's <c>emit</c>.</summary>
    public void Emit(EngineEvent engineEvent)
    {
        if (_closed)
        {
            return;
        }

        try
        {
            _listeners.OnEvent?.Invoke(engineEvent);
        }
#pragma warning disable CA1031 // The listener is a reader; it never fails the engine.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Dropped.
        }
    }

    private BiDiDriver Connection() =>
        _lostReason is { } lost
            ? throw BidiErrors.InvalidState($"the browser went away under this context: {lost}")
            : _worker.Connection();

    // --- the browser's events, as the worker routes them ---

    /// <summary>Whether a browsing context is one of the handle's tabs or a frame in one. Upstream's <c>holds</c>.</summary>
    public bool Holds(string context) => TopLevelOf(context) is not null;

    /// <summary>The handle's tab a browsing context belongs to, its own or a frame's. Upstream's <c>topLevelOf</c>.</summary>
    private Tab? TopLevelOf(string context) => _tabs.Open.FirstOrDefault(tab => tab.Holds(context));

    /// <summary>A frame was created inside one of the handle's tabs. Upstream's <c>frameCreated</c>.</summary>
    public void FrameCreated(string parent, string context) => TopLevelOf(parent)?.AddFrame(context);

    /// <summary>A top-level context created in some user context: one of this handle's is held while the engine creates its own, else adopted. Upstream's <c>tabCreated</c>.</summary>
    public void TabCreated(CreatedTab info)
    {
        ArgumentNullException.ThrowIfNull(info);
        lock (_gate)
        {
            if (_userContext is null || info.UserContext != _userContext)
            {
                return;
            }

            if (_creating > 0)
            {
                _heldCreations.Add(info);
                return;
            }
        }

        AdoptPopup(info);
    }

    /// <summary>A browsing context went away. Upstream's <c>contextDestroyed</c>.</summary>
    public void ContextDestroyed(string context)
    {
        lock (_gate)
        {
            _heldCreations = [.. _heldCreations.Where(held => held.Context != context)];
            _ownContexts.Remove(context);
        }

        var tab = _tabs.Open.FirstOrDefault(each => each.Context == context);
        if (tab is null)
        {
            TopLevelOf(context)?.DropFrame(context);
            return;
        }

        _tabs.Drop(tab);
    }

    /// <summary>A dialog opened in one of the handle's tabs. Upstream's <c>promptOpened</c>.</summary>
    public void PromptOpened(OpenedDialog dialog) => _dialogs.Dispatch(dialog);

    /// <summary>A navigation started in a tab. Upstream's <c>navigationStarted</c>.</summary>
    public void NavigationStarted(string context, string? navigation) =>
        _tabs.Open.FirstOrDefault(tab => tab.Context == context)?.NavigationStarted(navigation);

    /// <summary>A document loaded in a tab or a frame. Upstream's <c>loaded</c>.</summary>
    public void Loaded(string context, string? navigation, string url)
    {
        var tab = _tabs.Open.FirstOrDefault(each => each.Context == context);
        if (tab is null)
        {
            // A frame's load, as @e2e-dev/web tells it; a blank or data: document is no place.
            if (url != "about:blank" && url != "about:srcdoc" && !url.StartsWith("data:", StringComparison.Ordinal))
            {
                Emit(new EngineEvent.Navigation($"frame loaded {url}"));
            }

            return;
        }

        if (!tab.Loaded(navigation, url))
        {
            return;
        }

        Emit(
            new EngineEvent.Navigation(
                tab == _tabs.Shown ? $"navigated to {url}" : $"a background tab navigated to {url}"
            )
        );
    }

    /// <summary>A log entry of one of the handle's documents: the console's, or an error nothing in the page caught. Upstream's <c>logged</c>.</summary>
    public void Logged(string type, string level, string text)
    {
        if (type == "javascript")
        {
            Emit(new EngineEvent.PageError(text));
            return;
        }

        Emit(
            new EngineEvent.Console(
                level switch
                {
                    "error" => AppLogLevel.Error,
                    "warn" => AppLogLevel.Warning,
                    _ => AppLogLevel.Info,
                },
                text
            )
        );
    }

    /// <summary>The browser's connection closed: every call of the handle fails from now on. Upstream's <c>browserLost</c>.</summary>
    public void BrowserLost(string? reason)
    {
        _lostReason ??= string.IsNullOrEmpty(reason) ? "the BiDi connection closed" : reason;
        Emit(new EngineEvent.System(AppLogLevel.Error, $"the browser went away: {_lostReason}"));
    }

    /// <summary>A top-level context nothing of the engine's created: a tab the app opened (window.open, a link with a target), shown only when asked. Upstream's <c>adoptPopup</c>.</summary>
    private void AdoptPopup(CreatedTab info)
    {
        lock (_gate)
        {
            if (info.UserContext != _userContext || _ownContexts.Contains(info.Context))
            {
                return;
            }
        }

        if (_tabs.Open.Any(tab => tab.Context == info.Context))
        {
            return;
        }

        var tab = new Tab(
            Connection(),
            info.Context,
            atOrigin => _worker.Foreground.NotePointer(atOrigin),
            _worker.Options.Browser == E2E.Bidi.Install.BrowserName.Firefox
        );
        _tabs.Add(tab, TabOrigin.App);
        Emit(
            new EngineEvent.Navigation(
                $"the app opened a new tab{(info.Url is "" or "about:blank" ? "" : $" at {info.Url}")}"
            )
        );
    }

    // --- the user context and its tabs ---

    /// <summary>Creates a top-level context in the handle's user context, holding the created events until it answered so it is not taken for a popup. Upstream's <c>createContext</c>.</summary>
    private async Task<string> CreateContextAsync(
        bool background,
        CancellationToken cancellationToken,
        int? generation = null
    )
    {
        string userContext;
        lock (_gate)
        {
            // The generation a caller chose its context in is checked where the user context is read, so a replacement in between cannot
            // retarget the tab into the new context: the one it was meant for is removed with its tabs.
            if (generation is { } expected && expected != _generation)
            {
                throw BidiErrors.Superseded();
            }

            userContext = _userContext ?? throw BidiErrors.InvalidState("the browser context has closed");
            _creating += 1;
        }

        try
        {
            var created = await Connection()
                .BrowsingContext.CreateAsync(
                    new CreateCommandParameters(CreateType.Tab)
                    {
                        UserContextId = userContext,
                        IsCreatedInBackground = background,
                    },
                    null,
                    cancellationToken
                )
                .ConfigureAwait(false);
            lock (_gate)
            {
                _ownContexts.Add(created.BrowsingContextId);
            }

            return created.BrowsingContextId;
        }
        finally
        {
            List<CreatedTab> held = [];
            lock (_gate)
            {
                _creating -= 1;
                if (_creating == 0)
                {
                    held = _heldCreations;
                    _heldCreations = [];
                }
            }

            foreach (var info in held)
            {
                AdoptPopup(info);
            }
        }
    }

    /// <summary>
    /// Makes the handle's user context and its first tab, for <paramref name="generation"/>: once a newer one took over (the handle closed, or
    /// its state was cleared again), it removes what it made and changes nothing. Upstream's <c>openUserContext</c>.
    /// </summary>
    private async Task OpenUserContextAsync(
        int generation,
        CancellationToken cancellationToken,
        bool openFirstTab = true
    )
    {
        if (generation != _generation || _closed)
        {
            throw BidiErrors.Superseded();
        }

        var userContext = await _worker.CreateUserContextAsync(cancellationToken).ConfigureAwait(false);
        if (generation != _generation || _closed)
        {
            await QuietlyAsync(_worker.RemoveUserContextAsync(userContext)).ConfigureAwait(false);
            throw BidiErrors.Superseded();
        }

        // Tracked for teardown while sizing is in flight, without exposing an unsized context to `RequireUserContext`.
        lock (_gate)
        {
            _pendingUserContext = userContext;
        }

        try
        {
            await SizeUserContextAsync(userContext, _viewport, cancellationToken).ConfigureAwait(false);
            if (generation != _generation || _closed)
            {
                throw BidiErrors.Superseded();
            }
        }
        catch
        {
            var own = false;
            lock (_gate)
            {
                if (_pendingUserContext == userContext)
                {
                    _pendingUserContext = null;
                    own = true;
                }
            }

            if (own)
            {
                await QuietlyAsync(_worker.RemoveUserContextAsync(userContext)).ConfigureAwait(false);
            }

            throw;
        }

        lock (_gate)
        {
            _pendingUserContext = null;
            // From here the context is sized and owned by the surface: whoever takes over removes it.
            _userContext = userContext;
        }

        // A replacement after storage.clear() or storage.set() leaves no tab open: the next navigation opens the first one.
        if (!openFirstTab)
        {
            return;
        }

        var tab = await NewTabAsync(generation, false, null, cancellationToken).ConfigureAwait(false);
        if (generation != _generation)
        {
            throw BidiErrors.Superseded();
        }

        _tabs.StartOver(tab);
    }

    /// <summary>
    /// Opens a blank tab in the handle's user context, while <paramref name="generation"/> holds it; behind the others in the browser when
    /// <paramref name="background"/>. One in front takes the window's front, so it opens in turn with the gestures, as <see cref="ShowTabAsync"/>
    /// does: on Firefox it would take a gesture's input on any handle's tab mid-way. A call whose <paramref name="budget"/> ended while it
    /// waited its turn opens none, and one that ended while the browser opened it closes it and gives the front back before the next turn.
    /// Upstream's <c>newTab</c>.
    /// </summary>
    private async Task<Tab> NewTabAsync(
        int? generation = null,
        bool background = false,
        Budget? budget = null,
        CancellationToken cancellationToken = default
    )
    {
        var tab = await NewTabCoreAsync(generation, background, budget, cancellationToken).ConfigureAwait(false);
        AfterNewTabForTest?.Invoke(tab);
        return tab;
    }

    /// <summary>.NET-only: runs after <c>newTab</c> made its last check, as upstream's tests replace the private <c>newTab</c> with a wrapper that closes the handle after it.</summary>
    internal Action<Tab>? AfterNewTabForTest { get; set; }

    /// <summary>The set of the context ids the engine opened for itself. .NET-only: upstream's test reads the private field <c>ownContexts</c>.</summary>
    internal IReadOnlyCollection<string> OwnContextsForTest
    {
        get
        {
            lock (_gate)
            {
                return [.. _ownContexts];
            }
        }
    }

    private async Task<Tab> NewTabCoreAsync(
        int? generation,
        bool background,
        Budget? budget,
        CancellationToken cancellationToken
    )
    {
        var held = generation ?? _generation;
        if (background)
        {
            return await SetUpTabAsync(held, true, cancellationToken).ConfigureAwait(false);
        }

        return await _worker
            .Foreground.InInputTurnAsync(async () =>
            {
                budget?.Check();
                var tab = await SetUpTabAsync(held, false, cancellationToken).ConfigureAwait(false);
                try
                {
                    budget?.Check();
                }
                catch
                {
                    _tabs.Drop(tab);
                    await QuietlyAsync(CloseContextAsync(tab)).ConfigureAwait(false);
                    var back = _tabs.Shown;
                    if (back is { Closed: false })
                    {
                        await QuietlyAsync(
                                Connection().BrowsingContext.ActivateAsync(new ActivateCommandParameters(back.Context))
                            )
                            .ConfigureAwait(false);
                    }

                    throw;
                }

                return tab;
            })
            .ConfigureAwait(false);
    }

    private async Task<Tab> SetUpTabAsync(int generation, bool background, CancellationToken cancellationToken)
    {
        if (generation != _generation)
        {
            throw BidiErrors.Superseded();
        }

        var context = await CreateContextAsync(background, cancellationToken, generation).ConfigureAwait(false);
        if (generation != _generation)
        {
            throw BidiErrors.Superseded();
        }

        var tab = new Tab(
            Connection(),
            context,
            atOrigin => _worker.Foreground.NotePointer(atOrigin),
            _worker.Options.Browser == E2E.Bidi.Install.BrowserName.Firefox
        );
        // Checked and added under the lock a replacement moves the generation and drops the tabs under: a tab of the old context is never
        // registered after that drop, so no navigation can select it.
        lock (_gate)
        {
            if (generation != _generation)
            {
                throw BidiErrors.Superseded();
            }

            _tabs.Add(tab, background ? TabOrigin.Blank : TabOrigin.Attempt);
        }

        try
        {
            // Firefox shares one window pointer across tabs, so a tab opened after a pointer move sees a hover where the previous tab left it. Chromium isolates each tab's pointer, and Firefox needs no reset while the pointer is still at `(0, 0)`.
            if (!background && _worker.Foreground.NeedsPointerReset())
            {
                await tab.Mouse.MoveAsync(0, 0, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            // A tab that could not be set up is no tab of the handle: left open it would be listed, and could be the first, with nothing shown.
            _tabs.Drop(tab);
            await QuietlyAsync(CloseContextAsync(tab)).ConfigureAwait(false);
            throw;
        }

        // A teardown while the tab was set up closed it; the handle has moved on.
        if (generation != _generation)
        {
            _tabs.Drop(tab);
            throw BidiErrors.Superseded();
        }

        return tab;
    }

    private async Task SizeUserContextAsync(
        string userContext,
        ViewportSize viewport,
        CancellationToken cancellationToken,
        Budget? budget = null
    )
    {
        await _worker.EnsureWindowFitsAsync(viewport, budget).ConfigureAwait(false);
        var parameters = new SetViewportCommandParameters
        {
            Viewport = new Viewport { Width = (ulong)viewport.Width, Height = (ulong)viewport.Height },
        };
        parameters.UserContexts.Add(userContext);
        async Task<bool> Send()
        {
            await Connection()
                .BrowsingContext.SetViewportAsync(parameters, null, cancellationToken)
                .ConfigureAwait(false);
            return true;
        }

        await (budget is not null ? budget.SendAsync(Send) : Send()).ConfigureAwait(false);
    }

    /// <summary>Closes a tab, which stays one of the handle's when the browser refused: a close that did not happen is not reported as one. Upstream's <c>closeContext</c>.</summary>
    private async Task CloseContextAsync(Tab tab)
    {
        try
        {
            await Connection()
                .BrowsingContext.CloseAsync(
                    new CloseCommandParameters(tab.Context) { PromptUnload = false },
                    null,
                    CancellationToken.None
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException && BidiErrors.ClosedTab(cause))
        {
            // Already gone.
        }

        _tabs.Drop(tab);
    }

    /// <summary>Removes the handle's user context with its tabs and opens a fresh one in its place. Upstream's <c>replaceUserContext</c>.</summary>
    private Task ReplaceUserContextAsync()
    {
        int generation;
        string? old;
        Task work;
        lock (_gate)
        {
            // A handle that closed opens nothing again, however long the caller waited before it asked (`setStorage` reads its Blob first).
            if (_closed)
            {
                return Task.FromException(BidiErrors.InvalidState("the browser context has closed"));
            }

            generation = _generation += 1;
            old = _userContext ?? _pendingUserContext;
            _tabs.DropAll();
            _ownContexts.Clear();
            _userContext = null;
            _pendingUserContext = null;
            // A navigation still opening its first tab belongs to the context being replaced: the next one opens its own.
            _pendingTab = null;
            work = Task.Run(async () =>
            {
                // A removal that fails stays in the worker's list, which the next teardown asks again.
                if (old is not null)
                {
                    await QuietlyAsync(_worker.RemoveUserContextAsync(old)).ConfigureAwait(false);
                }

                await OpenUserContextAsync(generation, CancellationToken.None, openFirstTab: false)
                    .ConfigureAwait(false);
            });
            _replacing = work;
        }

        _ = work.ContinueWith(
            _ =>
            {
                lock (_gate)
                {
                    if (_replacing == work)
                    {
                        _replacing = null;
                    }
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default
        );
        return work;
    }

    private string RequireUserContext()
    {
        lock (_gate)
        {
            return _userContext ?? throw BidiErrors.InvalidState("the browser context has closed");
        }
    }

    // --- navigation and the app's lifecycle ---

    /// <summary><c>back</c>: the previous history entry of the call's tab, once it loaded. Upstream's <c>back</c>.</summary>
    public async Task BackAsync(OperationContext call)
    {
        var tab = TabFor(call);
        await Budgets
            .WithBudgetAsync(call, "back", budget => tab.ExclusiveAsync(() =>
                    tab.NavigatingAsync(async () =>
                    {
                        await History.TraverseHistoryAsync(Connection, tab, -1, budget).ConfigureAwait(false);
                        return true;
                    })
                ))
            .ConfigureAwait(false);
    }

    /// <summary><c>restart</c>: closes every tab of the handle and opens a blank one, keeping cookies and storage. Upstream's <c>restart</c>.</summary>
    public async Task RestartAsync(OperationContext call)
    {
        await Budgets
            .WithBudgetAsync(call, "app.restart", async budget =>
            {
                var generation = _generation;
                var old = _tabs.Open;

                // Each command goes through the budget: once the step ended, nothing more reaches the browser.
                var tab = await budget
                    .SendAsync(() => NewTabAsync(generation, false, budget, call.Signal))
                    .ConfigureAwait(false);

                // A teardown can land between the tab's last check and here: then the handle has moved on.
                if (generation != _generation)
                {
                    throw BidiErrors.Superseded();
                }

                try
                {
                    // The step may have ended while the tab opened: then it shows nothing and keeps no tab the step did not finish.
                    budget.Check();
                }
                catch
                {
                    _tabs.Drop(tab);
                    await QuietlyAsync(CloseContextAsync(tab)).ConfigureAwait(false);
                    throw;
                }

                _tabs.StartOver(tab);
                foreach (var each in old)
                {
                    await budget.SendAsync(() => CloseContextAsync(each)).ConfigureAwait(false);
                }

                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>reset</c>: a fresh user context, with nothing of the handle's cookies, storage, or tabs. Upstream's <c>reset</c>.</summary>
    public async Task ResetAsync(OperationContext call)
    {
        await Budgets
            .WithBudgetAsync(call, "context.storage.clear", async _ =>
            {
                await ReplaceUserContextAsync().ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>resize</c>: the viewport of every open tab, and of each one that opens after it. Upstream's <c>resize</c>.</summary>
    public async Task ResizeAsync(ViewportSize size, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(size);
        if (_closed)
        {
            throw BidiErrors.InvalidState("the browser context has closed");
        }

        await Budgets
            .WithBudgetAsync(call, "resize", async budget =>
            {
                while (true)
                {
                    Task? replacing;
                    lock (_gate)
                    {
                        replacing = _replacing;
                    }

                    if (replacing is null)
                    {
                        break;
                    }

                    await QuietlyAsync(replacing).ConfigureAwait(false);
                    budget.Check();
                }

                var userContext = RequireUserContext();
                await SizeUserContextAsync(userContext, size, call.Signal, budget).ConfigureAwait(false);
                budget.Check();
                _viewport = size;
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>goto()</c> and <c>navigate</c>: the call's tab navigates to <paramref name="url"/> and the step named <paramref name="label"/> ends once the page loaded (<c>complete</c>) or its DOM is parsed (<c>interactive</c>). Upstream's <c>navigate</c>.</summary>
    public async Task NavigateAsync(string url, ReadinessState wait, OperationContext call, string label)
    {
        await Budgets
            .WithBudgetAsync(call, label, async budget =>
            {
                var tab = await TabToNavigateAsync(call, budget).ConfigureAwait(false);
                return await tab.ExclusiveAsync(() =>
                        tab.NavigatingAsync(async () =>
                        {
                            try
                            {
                                await budget
                                    .SendAsync(() =>
                                        Connection()
                                            .BrowsingContext.NavigateAsync(
                                                new NavigateCommandParameters(tab.Context, url) { Wait = wait },
                                                null,
                                                call.Signal
                                            )
                                    )
                                    .ConfigureAwait(false);
                            }
                            catch (Exception cause) when (cause is not OperationCanceledException)
                            {
                                throw BidiErrors.Unreachable(cause);
                            }

                            tab.Keyboard.Reset();
                            tab.Mouse.Reset();
                            return true;
                        })
                    )
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>context.reload()</c>: the tab's document loaded again. Upstream's <c>reload</c>.</summary>
    public async Task ReloadAsync(Tab tab, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(tab);
        await Budgets
            .WithBudgetAsync(call, "context.reload", budget => tab.ExclusiveAsync(() =>
                    tab.NavigatingAsync(async () =>
                    {
                        await budget
                            .SendAsync(() =>
                                Connection()
                                    .BrowsingContext.ReloadAsync(
                                        new ReloadCommandParameters(tab.Context) { Wait = ReadinessState.Complete },
                                        null,
                                        call.Signal
                                    )
                            )
                            .ConfigureAwait(false);
                        return true;
                    })
                ))
            .ConfigureAwait(false);
    }

    /// <summary><c>context.back()</c> and <c>context.forward()</c>: the tab's history entry <paramref name="delta"/> away, once it loaded. Upstream's <c>traverse</c>.</summary>
    public async Task TraverseAsync(Tab tab, int delta, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(tab);
        await Budgets
            .WithBudgetAsync(call, delta < 0 ? "context.back" : "context.forward", budget => tab.ExclusiveAsync(() =>
                    tab.NavigatingAsync(async () =>
                    {
                        await History.TraverseHistoryAsync(Connection, tab, delta, budget).ConfigureAwait(false);
                        return true;
                    })
                ))
            .ConfigureAwait(false);
    }

    // --- saved sessions ---

    /// <summary><c>storage.get</c>: the handle's cookies and the storage of the origins its tabs show. Upstream's <c>getStorage</c>.</summary>
    public async Task<EngineStorageData> GetStorageAsync(OperationContext call)
    {
        var userContext = RequireUserContext();
        return await Budgets
            .WithBudgetAsync(call, "state capture", _ =>
                State.CaptureStateAsync(
                    Connection(),
                    userContext,
                    [.. _tabs.Open.Where(tab => !tab.Closed).Select(tab => tab.Context)],
                    call.Signal
                )
            )
            .ConfigureAwait(false);
    }

    /// <summary><c>storage.set</c>: a fresh user context with the snapshot's cookies and storage, replacing everything of the handle's. Upstream's <c>setStorage</c>.</summary>
    public async Task SetStorageAsync(EngineStorageData storage, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(storage);
        var data = State.ReadState(storage.Data);
        await Budgets
            .WithBudgetAsync(call, "state restore", async _ =>
            {
                await ReplaceUserContextAsync().ConfigureAwait(false);
                var generation = _generation;
                var userContext = RequireUserContext();
                await State
                    .RestoreStateAsync(Connection(), userContext, data, new SeedTabs(this, generation), call.Signal)
                    .ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary>The seed tabs of a restore: a restore that outlived its budget opens no seed tab in a context that replaced this one.</summary>
    private sealed class SeedTabs(BidiSurface surface, int generation) : ISeedTabs
    {
        public Task<string> OpenAsync()
        {
            if (generation != surface._generation)
            {
                throw BidiErrors.Superseded();
            }

            return surface.CreateContextAsync(true, CancellationToken.None);
        }

        public async Task CloseAsync(string context)
        {
            await QuietlyAsync(
                    surface
                        .Connection()
                        .BrowsingContext.CloseAsync(
                            new CloseCommandParameters(context) { PromptUnload = false },
                            null,
                            CancellationToken.None
                        )
                )
                .ConfigureAwait(false);
            lock (surface._gate)
            {
                surface._ownContexts.Remove(context);
            }
        }
    }

    // --- reading ---

    private ReadContext ReadContext() =>
        new(
            _worker.Options.TestIdAttribute,
            _worker.App.Site,
            Transfer.PrefersBase64Transfer(
                _worker.Options.Browser == E2E.Bidi.Install.BrowserName.Firefox
                    ? E2E.Engine.BrowserName.Firefox
                    : E2E.Engine.BrowserName.Chromium
            ),
            count =>
            {
                lock (_gate)
                {
                    var first = _nextId;
                    _nextId += count;
                    return first;
                }
            }
        );

    /// <summary>The tab a read goes to: the one its call names, else the shown one, which may be none. Upstream's <c>readTab</c>.</summary>
    private Tab? ReadTab(OperationContext call)
    {
        if (call.Screen is not null)
        {
            return _tabs.Named(call.Screen);
        }

        var shown = _tabs.Shown;
        return shown is { Closed: false } ? shown : null;
    }

    /// <summary>The snapshot with the open tabs, two or more, and the place of the one read, as <see cref="ListScreensAsync"/> orders them: no tab is asked anything. Upstream's <c>withScreens</c>.</summary>
    private EngineSnapshot WithScreens(EngineSnapshot snapshot, Tab tab)
    {
        var open = _tabs.Open.Where(each => !each.Closed).ToList();
        var active = open.IndexOf(tab);
        return open.Count >= 2 && active >= 0 ? snapshot with { Tabs = new EngineTabs(open.Count, active) } : snapshot;
    }

    private static DateTimeOffset EndOf(Budget budget) =>
        budget.Clock.GetUtcNow() + budget.Deadline.Remaining(budget.Clock.GetUtcNow());

    /// <summary>Reads the screen of the call's tab, with its pixels when asked. Upstream's <c>observe</c>.</summary>
    public async Task<EngineSnapshot> ObserveAsync(ObserveOptions? options, OperationContext call)
    {
        return await Budgets
            .WithBudgetAsync(call, "observe", async budget =>
            {
                var tab = ReadTab(call);
                if (tab is null)
                {
                    return new EngineSnapshot(new SemanticNode(new NodeRef(Tab.RootId, ""), "document"), _viewport);
                }

                var snapshot = WithScreens(
                    await Read.ObserveTabAsync(tab, ReadContext(), EndOf(budget), call.Signal).ConfigureAwait(false),
                    tab
                );
                return options?.Pixels == true
                    ? await Capture.WithPixelsAsync(tab, snapshot, options.FullPage, call.Signal).ConfigureAwait(false)
                    : snapshot;
            })
            .ConfigureAwait(false);
    }

    /// <summary>Finds the nodes a locator matches in the call's tab, handing the trace the screen it read. Upstream's <c>locate</c>.</summary>
    public async Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, OperationContext call)
    {
        return await Budgets
            .WithBudgetAsync(call, "locate", async budget =>
            {
                var tab = ReadTab(call);
                if (tab is null)
                {
                    return (IReadOnlyList<SemanticNode>)[];
                }

                var located = await Read.LocateInTabAsync(tab, ReadContext(), expression, EndOf(budget), call.Signal)
                    .ConfigureAwait(false);
                if (_listeners.Traced && located.Screen is { } screen)
                {
                    Emit(new EngineEvent.Snapshot(screen));
                }

                return located.Nodes;
            })
            .ConfigureAwait(false);
    }

    /// <summary>Hands the trace the screen an action left: bounded to a second, and never failing the action. Upstream's <c>traceScreen</c>.</summary>
    private async Task TraceScreenAsync(Tab tab)
    {
        if (!_listeners.Traced || tab.Closed)
        {
            return;
        }

        var snapshot = await Budgets
            .AnswerWithinAsync(
                Read.ObserveTabAsync(tab, ReadContext(), DateTimeOffset.UtcNow + s_traceRead),
                s_traceRead
            )
            .ConfigureAwait(false);
        if (snapshot is not null)
        {
            Emit(new EngineEvent.Snapshot(snapshot));
        }
    }

    // --- acting ---

    private ActionContext ActionContextFor(OperationContext call) =>
        new(_worker.ProjectRoot, reference => Home(reference, call));

    /// <summary>
    /// Where a node lives in the tab the call goes to (<see cref="TabFor"/>); stale when that tab does not have it. A call never acts on a
    /// node of another tab: not one that names a screen, and not one that names none after the shown tab changed, where a node id read earlier
    /// would reach a background tab. Upstream's <c>home</c>.
    /// </summary>
    private NodeHome Home(NodeRef reference, OperationContext call)
    {
        var tab = TabFor(call);
        if (reference.Id != Tab.RootId && !tab.Owns(reference.Id))
        {
            throw BidiErrors.Stale(
                $"node {reference.Id} is not in the tab the call {(call.Screen is null ? "goes to, the shown one" : "names")}"
            );
        }

        return tab.Home(reference.Id);
    }

    /// <summary>The tab a call reads or acts on: the one it names (<see cref="OperationContext.Screen"/>), else the shown one. Naming a tab never shows it. Upstream's <c>tabFor</c>.</summary>
    public Tab TabFor(OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(call);
        if (call.Screen is not null)
        {
            return _tabs.Named(call.Screen);
        }

        return _tabs.Shown ?? throw BidiErrors.InvalidState(TabSet.NoTabOpen);
    }

    /// <summary>
    /// The tab a navigation goes to: <see cref="TabFor"/>, but a call with none to go to (it names no screen and none is shown, or names the
    /// first and none is open) opens a blank one, shown, and the first where <see cref="TabSet.Add"/> says so. Upstream's <c>tabToNavigate</c>.
    /// </summary>
    private async Task<Tab> TabToNavigateAsync(OperationContext call, Budget budget)
    {
        var none = call.Screen is null
            ? _tabs.Shown is null
            : call.Screen == OperationContext.FirstScreen && !_tabs.AnyOpen;
        if (!none)
        {
            return TabFor(call);
        }

        Task<Tab> pending;
        Task<Tab>? self = null;
        lock (_gate)
        {
            if (_pendingTab is { } existing)
            {
                pending = existing;
            }
            else
            {
                // The generation this navigation chose its context in: a replacement before the tab opens supersedes it, whatever runs then.
                var chosen = _generation;
                var work = Task.Run(async () =>
                {
                    var tab = await budget
                        .SendAsync(() => NewTabAsync(chosen, false, budget, call.Signal))
                        .ConfigureAwait(false);
                    _tabs.Show(tab);
                    return tab;
                });
                pending = Settled(work);
                self = pending;
                _pendingTab = pending;
            }
        }

        return await pending.ConfigureAwait(false);

        // The pending tab is cleared before any awaiter of it resumes, as upstream's `pending.then(settled, settled)` runs ahead of
        // theirs: a call that follows a failed opening opens its own tab instead of re-observing the failure. The yield keeps a
        // synchronously faulting opening from running this cleanup before the caller has published the pending tab.
        async Task<Tab> Settled(Task<Tab> work)
        {
            await Task.Yield();
            try
            {
                return await work.ConfigureAwait(false);
            }
            finally
            {
                lock (_gate)
                {
                    if (_pendingTab == self)
                    {
                        _pendingTab = null;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Every action goes through here: its input within the call's budget, one gesture at a time per tab, with the tab in front where the
    /// browser needs it there, then time for the UI to settle when an agent acts, then the screen it left for the trace. Upstream's <c>act</c>.
    /// </summary>
    private async Task ActAsync(OperationContext call, string label, Tab tab, Func<Budget, Task> input)
    {
        await Budgets
            .WithBudgetAsync(call, label, budget => tab.ExclusiveAsync(() =>
                    _worker.Foreground.HoldAsync(
                        tab,
                        _worker.SharesFront,
                        budget,
                        () => _tabs.Shown,
                        async () =>
                        {
                            await input(budget).ConfigureAwait(false);
                            return true;
                        }
                    )
                ))
            .ConfigureAwait(false);
        if (call.Origin == OperationOrigin.Agent && _worker.Options.SettleMs > 0)
        {
            try
            {
                var settle = TimeSpan.FromMilliseconds(_worker.Options.SettleMs);
                var limit = call.Timeout ?? Time.Unbounded;
                await Time.Sleep(settle < limit ? settle : limit, TimeProvider.System, call.Signal)
                    .ConfigureAwait(false);
            }
            catch (EngineException)
            {
                // Upstream's catch takes the cancel: the settle is a courtesy.
            }
        }

        await TraceScreenAsync(tab).ConfigureAwait(false);
    }

    /// <summary>Runs one action on a node, or on the page for its root. Upstream's <c>perform</c>.</summary>
    public async Task PerformAsync(NodeRef reference, LocatorAction action, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(action);
        if (reference.Id == Tab.RootId)
        {
            var tab = TabFor(call);
            switch (action)
            {
                case LocatorAction.ScrollIntoView:
                    return;
                case LocatorAction.Swipe swipe:
                    await ActAsync(call, "swipe", tab, budget => Actions.SwipeTabAsync(tab, swipe, budget))
                        .ConfigureAwait(false);
                    return;
                case LocatorAction.ScrollTo scrollTo:
                    await ActAsync(call, "scrollTo", tab, budget =>
                            Actions.ScrollTabToAsync(tab, scrollTo.Edge, budget)
                        )
                        .ConfigureAwait(false);
                    return;
                default:
                    throw BidiErrors.NotActionable(
                        $"the page takes swipe, scrollTo, and scrollIntoView only, not {ActionKind(action)}; act on a node"
                    );
            }
        }

        var home = Home(reference, call);
        await ActAsync(call, ActionKind(action), home.Tab, budget =>
                Actions.PerformOnNodeAsync(ActionContextFor(call), home, action, budget)
            )
            .ConfigureAwait(false);
    }

    /// <summary>The name of an action kind, as the contract spells it.</summary>
    private static string ActionKind(LocatorAction action) =>
        action.GetType().Name is { } name ? char.ToLowerInvariant(name[0]) + name[1..] : "action";

    /// <summary>Runs one pointer action at a point of the viewport of the call's tab. Upstream's <c>performAt</c>.</summary>
    public async Task PerformAtAsync(Point point, PointerAction action, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(action);
        var tab = TabFor(call);
        await ActAsync(
                call,
                action.GetType().Name is { } name ? char.ToLowerInvariant(name[0]) + name[1..] : "action",
                tab,
                budget => Actions.PerformAtPointAsync(tab, point, action, budget)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Types text into the focused element of the call's tab. Upstream's <c>typeText</c>.</summary>
    public async Task TypeTextAsync(string text, bool replace, OperationContext call)
    {
        var tab = TabFor(call);
        await ActAsync(call, "keyboard.type", tab, budget => Actions.TypeTextAsync(tab, text, replace, budget))
            .ConfigureAwait(false);
    }

    /// <summary>Presses one key chord in the call's tab. Upstream's <c>pressKey</c>.</summary>
    public async Task PressKeyAsync(string key, OperationContext call)
    {
        var tab = TabFor(call);
        await ActAsync(call, "keyboard.press", tab, budget => Actions.PressKeyAsync(tab, key, budget))
            .ConfigureAwait(false);
    }

    /// <summary>The browser's keyboard and mouse: input to the call's tab, taking its turn after the gestures before it. Upstream's <c>input</c>.</summary>
    public async Task InputAsync(string label, Func<Tab, Budget, Task> send, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(send);
        var tab = TabFor(call);
        await ActAsync(call, label, tab, budget => send(tab, budget)).ConfigureAwait(false);
    }

    // --- reads of one node ---

    /// <summary>Measures how much of a node is inside its tab's viewport. Upstream's <c>measureViewportIntersection</c>.</summary>
    public async Task<ViewportIntersection> MeasureViewportIntersectionAsync(NodeRef reference, OperationContext call)
    {
        var home = Home(reference, call);
        return await Budgets
            .WithBudgetAsync(call, "measure viewport intersection", async _ =>
            {
                var measured = await home
                    .Tab.OpAsync<NodeIntersection>(home, NodeOps.ViewportIntersection, [], call.Signal)
                    .ConfigureAwait(false);
                return new ViewportIntersection(measured?.Intersects ?? false, measured?.Ratio);
            })
            .ConfigureAwait(false);
    }

    // --- tabs and screens ---

    /// <summary>The handle's open tabs, in the order they opened. Upstream's <c>openTabs</c>.</summary>
    public IReadOnlyList<Tab> OpenTabs() => _tabs.Open;

    /// <summary>The tab a call that names no screen reads, or null when none is shown. Upstream's <c>shownTab</c>.</summary>
    public Tab? ShownTab() => _tabs.Shown;

    /// <summary>Shows one of the handle's open tabs and brings it to the front. Upstream's <c>showTab</c>.</summary>
    public async Task ShowTabAsync(Tab tab, OperationContext call, string name = "the tab")
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (tab.Closed)
        {
            throw new TestException("ACTION_FAILED", $"{name} has closed");
        }

        // In turn with the gestures: one on a hidden tab gives the front back to the tab shown as it ends, which must not be decided while this is moving both.
        await Budgets
            .WithBudgetAsync(call, "switch tab", budget => _worker.Foreground.InTurnAsync(async () =>
                {
                    budget.Check();

                    // The engine acts on a tab by its context, so one the browser could not bring to the front can still be shown; one that closed cannot.
                    var fronted = await Budgets
                        .AnswerWithinAsync(
                            ActivatedAsync(tab, call.Signal),
                            budget.Deadline.Remaining(budget.Clock.GetUtcNow())
                        )
                        .ConfigureAwait(false);

                    // A tab the browser put in front is the one shown, however late in the step it said so.
                    if (fronted != true)
                    {
                        budget.Check();
                    }

                    if (tab.Closed)
                    {
                        throw new TestException("ACTION_FAILED", $"{name} closed while it was being shown");
                    }

                    _tabs.Show(tab);
                    return true;
                }))
            .ConfigureAwait(false);
    }

    /// <summary>Brings the tab to the front; true once the browser said so, and a failure the caller reads as no answer.</summary>
    private async Task<bool> ActivatedAsync(Tab tab, CancellationToken cancellationToken)
    {
        await Connection()
            .BrowsingContext.ActivateAsync(new ActivateCommandParameters(tab.Context), null, cancellationToken)
            .ConfigureAwait(false);
        return true;
    }

    /// <summary>Opens a blank tab and shows it. Upstream's <c>openTab</c>.</summary>
    public async Task<Tab> OpenTabAsync(OperationContext call)
    {
        return await Budgets
            .WithBudgetAsync(call, "new tab", async budget =>
            {
                var generation = _generation;
                var tab = await NewTabAsync(generation, false, budget, call.Signal).ConfigureAwait(false);

                // As in `restart`: a teardown after the tab's last check leaves nothing to show.
                if (generation != _generation)
                {
                    throw BidiErrors.Superseded();
                }

                _tabs.Show(tab);
                return tab;
            })
            .ConfigureAwait(false);
    }

    /// <summary>Closes one tab, any one: the shown one next is the one before it. Upstream's <c>closeOne</c>.</summary>
    public async Task CloseOneAsync(Tab tab, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (tab.Closed)
        {
            return;
        }

        await Budgets
            .WithBudgetAsync(call, "close tab", async _ =>
            {
                await CloseContextAsync(tab).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary>Runs <paramref name="trigger"/> and waits for a tab the app opens, then shows it. Upstream's <c>waitForPopup</c>.</summary>
    public async Task<Tab> WaitForPopupAsync(Func<Task> trigger, OperationContext call)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        var before = new HashSet<Tab>(_tabs.Open);
        var timeout = call.Timeout ?? Time.Unbounded;
        var deadline = new Deadline(timeout, TimeProvider.System);
        await trigger().ConfigureAwait(false);
        Tab? opened = null;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = deadline,
                    Clock = TimeProvider.System,
                    Token = call.Signal,
                    Negated = false,
                    Evaluate = () =>
                    {
                        opened = _tabs.Open.FirstOrDefault(tab => !before.Contains(tab));
                        return Task.FromResult<bool?>(opened is not null);
                    },
                    OnTimeout = _ => new TestException(
                        "ACTION_FAILED",
                        $"no tab opened within {((long)timeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)}ms"
                    ),
                }
            )
            .ConfigureAwait(false);
        var popup = opened ?? throw BidiErrors.InvalidState("the tab was lost");
        _tabs.Show(popup);
        return popup;
    }

    /// <summary><c>screens.list</c>: the open tabs as screens, in the order they opened. A tab that closes while it is read is left out. Upstream's <c>listScreens</c>.</summary>
    public async Task<IReadOnlyList<EngineScreen>> ListScreensAsync(OperationContext call)
    {
        return await Budgets
            .WithBudgetAsync(call, "screens", async _ =>
            {
                var read = await Task.WhenAll(_tabs.Open.Select(tab => DescribeAsync(tab, call))).ConfigureAwait(false);
                return (IReadOnlyList<EngineScreen>)[.. read.OfType<EngineScreen>()];
            })
            .ConfigureAwait(false);
    }

    /// <summary>One tab as a screen, or null once it closed. A document a navigation is replacing has no title to read yet. Upstream's <c>describe</c>.</summary>
    private async Task<EngineScreen?> DescribeAsync(Tab tab, OperationContext call)
    {
        string id;
        try
        {
            id = _tabs.IdOf(tab);
        }
        catch (TestException)
        {
            return null;
        }

        try
        {
            // A tab whose page is busy does not say its title, and holds back no listing of the others: its title is empty, as a window's of `@e2e-dev/electron` is.
            var said = ReadTitleOrEmptyAsync(tab);
            var location = UrlOfAsync(tab, call.Signal);
            var title = await Budgets
                .AnswerOrAsync(said, Min(s_title, call.Timeout ?? Time.Unbounded), "")
                .ConfigureAwait(false);
            var where = await location.ConfigureAwait(false);
            if (tab.Closed)
            {
                return null;
            }

            return new EngineScreen(id, title, _tabs.Shown == tab, _tabs.IsFirst(tab)) { Location = where };
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            if (tab.Closed || BidiErrors.ClosedTab(cause))
            {
                return null;
            }

            throw;
        }
    }

    private async Task<string> ReadTitleOrEmptyAsync(Tab tab)
    {
        try
        {
            return await ReadTitleAsync(tab, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException && BidiErrors.IsGone(cause))
        {
            return "";
        }
    }

    private static TimeSpan Min(TimeSpan first, TimeSpan second) => first <= second ? first : second;

    /// <summary><c>screens.focus</c>: shows the tab an id names. Upstream's <c>focusScreen</c>.</summary>
    public Task FocusScreenAsync(string id, OperationContext call) =>
        ShowTabAsync(TabFor(call with { Screen = id }), call);

    /// <summary><c>screens.close</c>: closes the tab an id names, the last open one too. Upstream's <c>closeScreen</c>.</summary>
    public Task CloseScreenAsync(string id, OperationContext call) =>
        CloseOneAsync(TabFor(call with { Screen = id }), call);

    /// <summary><c>screens.open</c>: a blank tab behind the others, which no call goes to until one names it. With no tab shown a first, shown tab opens before it, so the new one is never the tab <c>screen</c> stays on. Upstream's <c>openScreen</c>.</summary>
    public async Task<EngineScreen> OpenScreenAsync(OperationContext call)
    {
        return await Budgets
            .WithBudgetAsync(call, "new screen", async budget =>
            {
                if (_tabs.Shown is null)
                {
                    await TabToNavigateAsync(call with { Screen = null }, budget).ConfigureAwait(false);
                }

                var tab = await NewTabAsync(_generation, true, null, call.Signal).ConfigureAwait(false);
                return new EngineScreen(_tabs.IdOf(tab), "", _tabs.Shown == tab, _tabs.IsFirst(tab))
                {
                    Location = "about:blank",
                };
            })
            .ConfigureAwait(false);
    }

    // --- what the browser members ask ---

    /// <summary>The browser's name and version. Upstream's <c>identity</c>.</summary>
    public (string Name, string Version) Identity() => _worker.Identity();

    /// <summary>The URL a tab shows, as the browser reports it. Upstream's <c>urlOf</c>.</summary>
    public async Task<string> UrlOfAsync(Tab tab, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tab);
        var tree = await Connection()
            .BrowsingContext.GetTreeAsync(
                new GetTreeCommandParameters { RootBrowsingContextId = tab.Context, MaxDepth = 0 },
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        return tree.ContextTree.Count > 0 ? tree.ContextTree[0].Url : "";
    }

    /// <summary>The title of the tab's document. Upstream's <c>titleOf</c>.</summary>
    public async Task<string> TitleOfAsync(Tab tab, OperationContext call)
    {
        return await Budgets
            .WithBudgetAsync(call, "title", budget => budget.SendAsync(() => ReadTitleAsync(tab, call.Signal)))
            .ConfigureAwait(false);
    }

    private async Task<string> ReadTitleAsync(Tab tab, CancellationToken cancellationToken)
    {
        var answer = await Connection()
            .Script.EvaluateAsync(
                new EvaluateCommandParameters("document.title", new ContextTarget(tab.Context), false)
                {
                    ResultOwnership = ResultOwnership.None,
                },
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        return answer is EvaluateResultSuccess { Result: StringRemoteValue text } ? text.Value : "";
    }

    /// <summary>The URL the tab shows, within the call's budget. Upstream's <c>currentUrl</c>.</summary>
    public async Task<string> CurrentUrlAsync(Tab tab, OperationContext call)
    {
        return await Budgets.WithBudgetAsync(call, "url", _ => UrlOfAsync(tab, call.Signal)).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs test code in the tab's page behind the boundary of <c>evaluationDeclaration</c> and answers the JSON text it resolved to, which
    /// <c>decodeEvaluation</c> reads. <paramref name="api"/> names the call in its failures. Upstream's <c>evaluate</c>.
    /// </summary>
    public async Task<string> EvaluateAsync(
        Tab tab,
        string declaration,
        LocalValue argument,
        OperationContext call,
        string api
    )
    {
        return await Budgets
            .WithBudgetAsync(call, api, async budget =>
            {
                var parameters = new CallFunctionCommandParameters(declaration, new ContextTarget(tab.Context), true)
                {
                    ResultOwnership = ResultOwnership.None,
                    UserActivation = true,
                };
                parameters.Arguments.Add(argument);
                var answer = await budget
                    .SendAsync(() => Connection().Script.CallFunctionAsync(parameters, null, call.Signal))
                    .ConfigureAwait(false);
                if (answer is EvaluateResultException failed)
                {
                    throw new TestException("EVALUATE_FAILED", $"{api}: {failed.ExceptionDetails.Text}");
                }

                return answer is EvaluateResultSuccess { Result: StringRemoteValue text }
                    ? text.Value
                    : throw new TestException("EVALUATE_FAILED", "page evaluation returned an unreadable result");
            })
            .ConfigureAwait(false);
    }

    /// <summary>The handle's cookies, as the browser stores them for its user context. Upstream's <c>cookies</c>.</summary>
    public async Task<IReadOnlyList<Cookie>> CookiesAsync(OperationContext call)
    {
        var userContext = RequireUserContext();
        return await Budgets
            .WithBudgetAsync(call, "context.cookies", _ =>
                CookieStore.StoredCookiesAsync(Connection(), userContext, _worker.Options.Browser, call.Signal)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Sets cookies in the handle's user context. Upstream's <c>setCookies</c>.</summary>
    public async Task SetCookiesAsync(IReadOnlyList<Cookie> cookies, OperationContext call)
    {
        var userContext = RequireUserContext();
        await Budgets
            .WithBudgetAsync(call, "context.setCookies", async budget =>
            {
                await CookieStore.StoreCookiesAsync(Connection(), userContext, cookies, budget).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary>Deletes cookies of the handle's user context: every one, or those listed. Upstream's <c>clearCookies</c>.</summary>
    public async Task ClearCookiesAsync(IReadOnlyList<Cookie>? only, OperationContext call)
    {
        var userContext = RequireUserContext();
        await Budgets
            .WithBudgetAsync(call, "context.clearCookies", async budget =>
            {
                await CookieStore.DeleteCookiesAsync(Connection(), userContext, only, budget).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>context.onDialog()</c>: answers the page's dialogs from now on, until what it returns is called. Upstream's <c>onDialog</c>.</summary>
    public Action OnDialog(DialogHandler handler) => _dialogs.Add(handler);

    // --- pixels ---

    /// <summary>The screenshot of the call's tab, as a PNG: the viewport, or the page <paramref name="options"/> asks for. Upstream's <c>screenshot</c>.</summary>
    public async Task<byte[]> ScreenshotAsync(EngineScreenshotOptions? options, OperationContext call)
    {
        var tab = TabFor(call);
        // Only a full-page or clipped capture is handed options: the viewport is a null region.
        return await Budgets
            .WithBudgetAsync(call, "screenshot", _ => Capture.ScreenshotPngAsync(tab, options, call.Signal))
            .ConfigureAwait(false);
    }

    /// <summary>Waits for a task and drops its failure: upstream's <c>.catch(() =&gt; undefined)</c>.</summary>
    private static async Task QuietlyAsync(Task work)
    {
        try
        {
            await work.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure: nothing awaits this work's outcome.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Dropped.
        }
    }
}
