// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;
using E2E.Bidi.Launch;
using E2E.Engine;
using E2E.Reports;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Session;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace E2E.Bidi;

/// <summary>
/// The worker scope of the BiDi engine: one browser, launched in <see cref="StartAsync"/> and shared by every handle <see cref="OpenSurfaceAsync"/>
/// makes, each a user context of its own with no cookies, storage, or tabs of another. The browser reports every user context's events on its
/// one connection; the worker routes each to the handle whose user context or tab it names. Port of upstream's <c>BidiWorker</c> in
/// <c>packages/bidi/src/worker.ts</c>.
/// </summary>
internal sealed class BidiWorker
{
    /// <summary>How long launching the browser and opening its session may take. Upstream's <c>LAUNCH_TIMEOUT_MS</c>.</summary>
    private static readonly TimeSpan s_launchTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The events the worker follows, for every user context. Upstream's <c>EVENTS</c>.</summary>
    private static readonly string[] s_events =
    [
        "browsingContext.contextCreated",
        "browsingContext.contextDestroyed",
        "browsingContext.userPromptOpened",
        "browsingContext.navigationStarted",
        "browsingContext.load",
    ];

    /// <summary>
    /// The events that tell the worker what a page logged: <c>log.entryAdded</c> on Firefox, and on Chromium the DevTools events the mapper
    /// forwards (<see cref="FollowCdpLogs"/>). Upstream's <c>LOG_EVENTS</c>.
    /// </summary>
    private static readonly string[] s_firefoxLogEvents = ["log.entryAdded"];

    private static readonly string[] s_chromiumLogEvents =
    [
        "goog:cdp.Runtime.consoleAPICalled",
        "goog:cdp.Runtime.exceptionThrown",
        "goog:cdp.Runtime.executionContextCreated",
        "goog:cdp.Runtime.executionContextDestroyed",
        "goog:cdp.Runtime.executionContextsCleared",
        "goog:cdp.Target.attachedToTarget",
        "goog:cdp.Target.detachedFromTarget",
    ];

    /// <summary>What a browser may lack; each is subscribed on its own, and one it refuses leaves its feature out. Upstream's <c>OPTIONAL_EVENTS</c>.</summary>
    private static readonly string[][] s_optionalEvents =
    [
        // A file chooser a control opens, which `setInputFiles` waits for.
        ["input.fileDialogOpened"],
        // A request that failed or was answered with an error status, for the handle's log.
        ["network.fetchError", "network.responseCompleted"],
    ];

    /// <summary>Extra width reserved for Firefox's window chrome so a viewport fits inside the client window. Upstream's <c>FIREFOX_CHROME_WIDTH</c>.</summary>
    private const int FirefoxChromeWidth = 40;

    /// <summary>Extra height reserved for Firefox's window chrome so a viewport fits inside the client window. Upstream's <c>FIREFOX_CHROME_HEIGHT</c>.</summary>
    private const int FirefoxChromeHeight = 160;

    private readonly Func<CancellationToken, Task<LaunchedBrowser>> _launch;
    private readonly Lock _gate = new();
    private readonly HashSet<BidiSurface> _handles = [];

    /// <summary>User contexts asked to go that the browser has not confirmed gone: their tabs may still run, so every teardown asks again. Upstream's <c>unremoved</c>.</summary>
    private readonly HashSet<string> _unremoved = new(StringComparer.Ordinal);

    /// <summary>Aborted by dispose, so a relaunch under way stops rather than outlive the worker. Upstream's <c>closing</c>.</summary>
    private readonly CancellationTokenSource _closing = new();

    private LaunchedBrowser? _browser;

    /// <summary>Largest Firefox client-window size confirmed so far; reset on relaunch. Upstream's <c>windowSize</c>.</summary>
    private WindowSize? _windowSize;

    /// <summary>Serializes Firefox client-window queries and resizes so concurrent handles never undo a larger enlargement. Upstream's <c>windowResize</c>.</summary>
    private Task _windowResize = Task.CompletedTask;

    private Task? _relaunching;
    private List<Action> _stopListening = [];
    private bool _disposed;

    private sealed record WindowSize(long Width, long Height);

    private BidiWorker(
        ResolvedBidiOptions options,
        EngineAppInfo app,
        string projectRoot,
        bool headed,
        Func<CancellationToken, Task<LaunchedBrowser>> launch
    )
    {
        Options = options;
        App = app;
        ProjectRoot = projectRoot;
        _launch = launch;
        Foreground = new Foreground(options.Browser == BrowserName.Firefox, headed);
    }

    /// <summary>The engine's options. Upstream's <c>options</c>.</summary>
    public ResolvedBidiOptions Options { get; }

    /// <summary>The app the worker was started for. Upstream's <c>app</c>.</summary>
    public EngineAppInfo App { get; }

    /// <summary>The directory relative paths resolve against. Upstream's <c>projectRoot</c>.</summary>
    public string ProjectRoot { get; }

    /// <summary>
    /// The front of the browser's window, one for every handle: the tabs of all user contexts share it, so a gesture on one handle's tab and a
    /// call that shows another's take turns across handles. Upstream's <c>foreground</c>.
    /// </summary>
    public Foreground Foreground { get; }

    /// <summary>
    /// Launches the worker's browser: the pinned build, installed first when <c>prepare</c> did not run here, or <c>executablePath</c>.
    /// Upstream's <c>BidiWorker.start</c>. <paramref name="launch"/> is .NET-only: the seam upstream's tests reach by mocking
    /// <c>launchBrowser</c>.
    /// </summary>
    public static async Task<BidiWorker> StartAsync(
        ResolvedBidiOptions options,
        EngineStartOptions<object?> start,
        Func<E2E.Bidi.Launch.LaunchOptions, CancellationToken, Task<LaunchedBrowser>>? launch = null
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(start);
        var projectRoot = start.ProjectRoot ?? Directory.GetCurrentDirectory();
        var env = ProcessEnvironment();
        var executable = options.ExecutablePath is not null
            ? Path.GetFullPath(options.ExecutablePath, projectRoot)
            : BrowserInstall.InstalledExecutable(options.Browser, start.Headed, env)
                ?? await BrowserInstall
                    .EnsureBrowserAsync(
                        options.Browser,
                        start.Headed,
                        new InstallOptions(env, message => start.OnNotice(message)),
                        start.Signal
                    )
                    .ConfigureAwait(false);
        var launcher = launch ?? ((launchOptions, signal) => BrowserLauncher.LaunchBrowserAsync(launchOptions, signal));
        Task<LaunchedBrowser> Launch(CancellationToken signal) =>
            launcher(
                new E2E.Bidi.Launch.LaunchOptions(
                    options.Browser,
                    executable,
                    start.Headed,
                    options.Args,
                    env,
                    s_launchTimeout
                ),
                signal
            );
        var worker = new BidiWorker(options, start.App ?? new EngineAppInfo(), projectRoot, start.Headed, Launch);
        var browser = await worker.RunAsync(Launch, start.Signal).ConfigureAwait(false);
        if (
            options.ExecutablePath is null
            && !browser.Version.StartsWith(
                BrowserInstall.PinnedVersion(options.Browser).Split('.')[0],
                StringComparison.Ordinal
            )
        )
        {
            start.OnNotice(
                $"{(options.Browser == BrowserName.Chromium ? "chromium" : "firefox")} reports version {browser.Version}"
            );
        }

        return worker;
    }

    private static Dictionary<string, string?> ProcessEnvironment()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            env[(string)entry.Key] = (string?)entry.Value;
        }

        return env;
    }

    /// <summary>The browser's name and version. Upstream's <c>identity</c>.</summary>
    public (string Name, string Version) Identity()
    {
        var browser = _browser ?? throw BidiErrors.InvalidState("the browser is not running");
        return (browser.Name == BrowserName.Chromium ? "chromium" : "firefox", browser.Version);
    }

    /// <summary>The browser's connection, while it runs. Upstream's <c>connection</c>.</summary>
    public BiDiDriver Connection()
    {
        var browser = _browser ?? throw BidiErrors.InvalidState("the browser is not running");
        if (!browser.Running)
        {
            throw new EngineException(
                EngineErrorCodes.InvalidState,
                $"the browser is no longer running{(browser.LostReason is null ? "" : $": {browser.LostReason}")}",
                false
            );
        }

        return browser.Connection;
    }

    /// <summary>
    /// Opens one surface: a fresh user context with its first tab. A browser that went away (it crashed, or its connection closed) is launched
    /// again first; the handles it took down stay failed. Upstream's <c>openSurface</c>.
    /// </summary>
    public async Task<BidiSurface> OpenSurfaceAsync(SurfaceOpenOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_disposed)
        {
            throw BidiErrors.InvalidState("the worker has closed");
        }

        if (options.BasicAuth is not null)
        {
            throw BidiErrors.Unsupported("a bidi() target sends no HTTP Basic credentials yet: remove app.basicAuth");
        }

        await Timing
            .RaceAbortAsync(EnsureRunningAsync, options.Signal, "relaunching the browser")
            .ConfigureAwait(false);
        if (_disposed)
        {
            throw BidiErrors.InvalidState("the worker has closed");
        }

        var surface = new BidiSurface(this, options);
        lock (_gate)
        {
            _handles.Add(surface);
        }

        try
        {
            await Timing
                .RaceAbortAsync(surface.OpenAsync, options.Signal, "opening a browser context")
                .ConfigureAwait(false);

            // A dispose that ran while this opened has closed the browser under it: nothing to hand out.
            if (_disposed)
            {
                throw BidiErrors.InvalidState("the worker has closed");
            }
        }
        catch
        {
            // Bumps the handle's generation, so an open still under way removes what it made.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await surface.DisposeAsync(new EngineDisposeOptions { Signal = timeout.Token }).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Upstream's catch takes any failure: the open's own failure is the one reported.
            catch (Exception)
#pragma warning restore CA1031
            {
                // Dropped.
            }

            throw;
        }

        return surface;
    }

    /// <summary>Closes every handle still open, then the browser. Upstream's <c>dispose</c>.</summary>
    public async Task DisposeAsync(EngineDisposeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _disposed = true;
        await _closing.CancelAsync().ConfigureAwait(false);

        // A relaunch that launched anyway closes its own browser (`Run`); this waits for that, within the dispose's signal.
        var relaunching = _relaunching;
        if (relaunching is not null)
        {
            try
            {
                await Timing
                    .RaceAbortAsync(() => relaunching, options.Signal, "stopping a browser relaunch")
                    .ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Upstream's catch takes any failure: the relaunch's own failure is the opener's.
            catch (Exception)
#pragma warning restore CA1031
            {
                // Dropped.
            }
        }

        BidiSurface[] handles;
        lock (_gate)
        {
            handles = [.. _handles];
        }

        await Task.WhenAll(handles.Select(handle => SettledAsync(handle.DisposeAsync(options)))).ConfigureAwait(false);
        StopFollowing();
        var browser = _browser;
        _browser = null;
        if (browser is not null)
        {
            await browser.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether a gesture must bring its tab to the front first: on Firefox, which sends pointer input to the tab in front, once the worker's
    /// handles hold more than one tab between them. Upstream's <c>sharesFront</c>.
    /// </summary>
    public bool SharesFront()
    {
        if (Options.Browser != BrowserName.Firefox)
        {
            return false;
        }

        BidiSurface[] handles;
        lock (_gate)
        {
            handles = [.. _handles];
        }

        var tabs = 0;
        foreach (var handle in handles)
        {
            tabs += handle.OpenTabs().Count;
            if (tabs > 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Ensures Firefox's client window is large enough to hold <paramref name="viewport"/> plus its browser chrome. Firefox headless opens a
    /// 1366x768 window whose chrome leaves ~683px of content height; <c>browsingContext.setViewport</c> does not grow the window, so Fission
    /// drops pointer events in cross-origin iframes below the window's bottom edge. Only grows, so concurrent handles never lose room.
    /// Upstream's <c>ensureWindowFits</c>.
    /// </summary>
    public async Task EnsureWindowFitsAsync(ViewportSize viewport, Budget? budget = null)
    {
        if (Options.Browser != BrowserName.Firefox || (budget is not null && !budget.Live()))
        {
            return;
        }

        long needWidth = viewport.Width + FirefoxChromeWidth;
        long needHeight = viewport.Height + FirefoxChromeHeight;
        bool Fits() => _windowSize is { } size && size.Width >= needWidth && size.Height >= needHeight;
        if (Fits())
        {
            return;
        }

        async Task Resize()
        {
            if ((budget is not null && !budget.Live()) || Fits())
            {
                return;
            }

            var browser = _browser;
            if (browser is null || !browser.Running)
            {
                return;
            }

            var driver = browser.Connection;
            IList<WebDriverBiDi.Browser.ClientWindowInfo> clientWindows;
            try
            {
                clientWindows = (
                    await driver
                        .Browser.GetClientWindowsAsync(new WebDriverBiDi.Browser.GetClientWindowsCommandParameters())
                        .ConfigureAwait(false)
                ).ClientWindows;
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                // Window growth is best effort, as upstream's `.catch(() => undefined)` has it.
                return;
            }

            if (_browser != browser || (budget is not null && !budget.Live()))
            {
                return;
            }

            var win = clientWindows.FirstOrDefault(each => each.IsActive) ?? clientWindows.FirstOrDefault();
            if (win is null)
            {
                return;
            }

            var width = Math.Max(Math.Max((long)win.Width, _windowSize?.Width ?? 0), needWidth);
            var height = Math.Max(Math.Max((long)win.Height, _windowSize?.Height ?? 0), needHeight);
            if (width > (long)win.Width || height > (long)win.Height)
            {
                WebDriverBiDi.Browser.SetClientWindowStateCommandResult state;
                try
                {
                    state = await driver
                        .Browser.SetClientWindowStateAsync(
                            new WebDriverBiDi.Browser.SetClientWindowStateCommandParameters(win.ClientWindowId)
                            {
                                State = WebDriverBiDi.Browser.ClientWindowState.Normal,
                                Width = (ulong)width,
                                Height = (ulong)height,
                            }
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    return;
                }

                if (_browser != browser)
                {
                    return;
                }

                _windowSize = new WindowSize((long)state.Width, (long)state.Height);
                return;
            }

            _windowSize = new WindowSize((long)win.Width, (long)win.Height);
        }

        Task run;
        lock (_gate)
        {
            run = _windowResize
                .ContinueWith(
                    _ => Resize(),
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                )
                .Unwrap();
            _windowResize = QuietlyAsync(run);
        }

        await run.ConfigureAwait(false);
    }

    /// <summary>Waits for <paramref name="task"/> to end, whatever way: the queue only orders the resizes, and each caller sees its own failure.</summary>
    private static Task QuietlyAsync(Task task) => Task.WhenAny(task);

    /// <summary>Forgets a handle that closed. Upstream's <c>release</c>.</summary>
    public void Release(BidiSurface handle)
    {
        lock (_gate)
        {
            _handles.Remove(handle);
        }
    }

    /// <summary>Makes a user context. Upstream's <c>createUserContext</c>.</summary>
    public async Task<string> CreateUserContextAsync(CancellationToken cancellationToken = default)
    {
        var created = await Connection()
            .Browser.CreateUserContextAsync(
                new WebDriverBiDi.Browser.CreateUserContextCommandParameters(),
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        return created.UserContextId;
    }

    /// <summary>
    /// Removes a user context with its tabs. It stays in <c>unremoved</c> until the browser confirms, so a removal that failed or timed out is
    /// asked again at the next teardown instead of leaving its tabs running unseen. Upstream's <c>removeUserContext</c>.
    /// </summary>
    public async Task RemoveUserContextAsync(string userContext)
    {
        lock (_gate)
        {
            _unremoved.Add(userContext);
        }

        try
        {
            await Connection()
                .Browser.RemoveUserContextAsync(
                    new WebDriverBiDi.Browser.RemoveUserContextCommandParameters(userContext),
                    null,
                    CancellationToken.None
                )
                .ConfigureAwait(false);
        }
        catch (WebDriverBiDiErrorResponseException cause) when (cause.ErrorCode == ErrorCode.NoSuchUserContext)
        {
            // Already gone.
        }

        lock (_gate)
        {
            _unremoved.Remove(userContext);
        }
    }

    /// <summary>Asks again for every user context an earlier removal left, and for <paramref name="userContext"/>, within <paramref name="signal"/>. Upstream's <c>removeUserContexts</c>.</summary>
    public async Task RemoveUserContextsAsync(string? userContext, CancellationToken signal)
    {
        string[] pending;
        lock (_gate)
        {
            if (userContext is not null)
            {
                _unremoved.Add(userContext);
            }

            if (_unremoved.Count == 0 || _browser?.Running != true)
            {
                return;
            }

            pending = [.. _unremoved];
        }

        // One after another, in the order they were asked for: the browser sees them as upstream's synchronous sends order them.
        var removals = Task.Run(async () =>
        {
            foreach (var each in pending)
            {
                await SettledAsync(RemoveUserContextAsync(each)).ConfigureAwait(false);
            }
        });
        try
        {
            await Timing.RaceAbortAsync(() => removals, signal, "removing the user context").ConfigureAwait(false);
        }
        catch (EngineException)
        {
            // Upstream's catch takes the abort: what is left is asked again at the next teardown.
        }
    }

    /// <summary>Launches a browser and follows its events within <paramref name="signal"/>; a browser whose session cannot be initialized is closed again. Upstream's <c>run</c>.</summary>
    private async Task<LaunchedBrowser> RunAsync(
        Func<CancellationToken, Task<LaunchedBrowser>> launch,
        CancellationToken signal
    )
    {
        var browser = await launch(signal).ConfigureAwait(false);

        // A launch or relaunch that finished after the worker was disposed: its browser is no one's to close but this.
        if (_disposed)
        {
            await browser.CloseAsync().ConfigureAwait(false);
            throw BidiErrors.InvalidState("the worker has closed");
        }

        _browser = browser;
        Foreground.ResetPointer();
        _windowSize = null;
        try
        {
            await Timing
                .RaceAbortAsync(() => FollowAsync(browser), signal, "initializing the browser session")
                .ConfigureAwait(false);
            if (_disposed)
            {
                throw BidiErrors.InvalidState("the worker has closed");
            }
        }
        catch
        {
            StopFollowing();
            await browser.CloseAsync().ConfigureAwait(false);
            _browser = null;
            throw;
        }

        return browser;
    }

    /// <summary>
    /// Launches the browser again when it went away, once for every caller that finds it gone. A relaunch under way is awaited before the
    /// browser is read: it runs as soon as it is launched, before its events are followed, and a handle opened then would miss its first tab's.
    /// Upstream's <c>ensureRunning</c>.
    /// </summary>
    private async Task EnsureRunningAsync()
    {
        Task relaunching;
        lock (_gate)
        {
            if (_relaunching is { } underway)
            {
                relaunching = underway;
            }
            else if (_browser?.Running == true)
            {
                return;
            }
            else
            {
                relaunching = _relaunching = Relaunch();
            }
        }

        await relaunching.ConfigureAwait(false);
        // A caller that found a relaunch under way also checks the browser it left.
        if (_browser?.Running != true)
        {
            await EnsureRunningAsync().ConfigureAwait(false);
        }
    }

    private async Task Relaunch()
    {
        try
        {
            await Task.Yield();
            var gone = _browser;
            StopFollowing();
            if (gone is not null)
            {
                await gone.CloseAsync().ConfigureAwait(false);
            }

            _browser = null;

            // The user contexts of the browser that went away went with it.
            lock (_gate)
            {
                _unremoved.Clear();
            }

            // The launch has its own timeout, and this bounds it as a whole.
            using var timeout = new CancellationTokenSource(s_launchTimeout * 2);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token, timeout.Token);
            await RunAsync(_launch, linked.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _relaunching = null;
            }
        }
    }

    private void StopFollowing()
    {
        List<Action> stops;
        lock (_gate)
        {
            stops = _stopListening;
            _stopListening = [];
        }

        foreach (var stop in stops)
        {
            stop();
        }
    }

    /// <summary>The open handle a browsing context belongs to: a tab of its own, or a frame in one. Upstream's <c>owner</c>.</summary>
    private BidiSurface? Owner(string? context)
    {
        if (context is null)
        {
            return null;
        }

        BidiSurface[] handles;
        lock (_gate)
        {
            handles = [.. _handles];
        }

        return handles.FirstOrDefault(handle => handle.Holds(context));
    }

    private BidiSurface[] Handles()
    {
        lock (_gate)
        {
            return [.. _handles];
        }
    }

    /// <summary>Subscribes to one optional event group; a browser without the event leaves its feature out. Part of upstream's <c>follow</c>.</summary>
    private static async Task SubscribeOptionalAsync(WebDriverBiDi.BiDiDriver driver, IReadOnlyList<string> events)
    {
        try
        {
            await driver.Session.SubscribeAsync(new SubscribeCommandParameters([.. events])).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is WebDriverBiDi.WebDriverBiDiException)
        {
            // A browser without the event leaves its feature out.
            return;
        }
    }

    /// <summary>Subscribes to the events the worker follows and routes each to the handle it concerns. Upstream's <c>follow</c>.</summary>
    private async Task FollowAsync(LaunchedBrowser browser)
    {
        var driver = browser.Connection;

        // Start Firefox client window growth alongside session setup without blocking the worker launch budget;
        // the first handle's open awaits this queued resize through the window resize queue (upstream's open passes it no budget either).
        _ = QuietlyAsync(EnsureWindowFitsAsync(Options.Viewport));
        await Task.WhenAll(
                driver.Session.SubscribeAsync(
                    new SubscribeCommandParameters([
                        .. s_events,
                        .. Options.Browser == BrowserName.Chromium ? s_chromiumLogEvents : s_firefoxLogEvents,
                    ])
                ),
                Task.WhenAll(s_optionalEvents.Select(events => SubscribeOptionalAsync(driver, events))),
                PageLib.InstallPreloadScriptsAsync(driver)
            )
            .ConfigureAwait(false);
        var stops = new List<Action>(
            Options.Browser == BrowserName.Chromium
                ? FollowCdpLogs(driver, browser.Cdp)
                :
                [
                    driver
                        .Log.OnEntryAdded.AddObserver(entry =>
                            Owner(entry.Source.BrowsingContextId)
                                ?.Logged(entry.Type, entry.Level.ToString().ToLowerInvariant(), entry.Text ?? "")
                        )
                        .Unobserve,
                ]
        )
        {
            driver
                .BrowsingContext.OnContextCreated.AddObserver(info =>
                {
                    if (info.Parent is { } parent)
                    {
                        Owner(parent)?.FrameCreated(parent, info.BrowsingContextId);
                        return;
                    }

                    var created = new CreatedTab(info.BrowsingContextId, info.Url, info.UserContextId);
                    foreach (var handle in Handles())
                    {
                        handle.TabCreated(created);
                    }
                })
                .Unobserve,
            driver
                .BrowsingContext.OnContextDestroyed.AddObserver(info =>
                {
                    foreach (var handle in Handles())
                    {
                        handle.ContextDestroyed(info.BrowsingContextId);
                    }
                })
                .Unobserve,
            driver
                .BrowsingContext.OnUserPromptOpened.AddObserver(info =>
                {
                    Owner(info.BrowsingContextId)
                        ?.PromptOpened(
                            new OpenedDialog(
                                DialogKind(info.PromptType),
                                info.Message,
                                info.DefaultValue ?? "",
                                async (accept, text) =>
                                {
                                    await driver
                                        .BrowsingContext.HandleUserPromptAsync(
                                            new HandleUserPromptCommandParameters(info.BrowsingContextId)
                                            {
                                                Accept = accept,
                                                UserText = text,
                                            }
                                        )
                                        .ConfigureAwait(false);
                                }
                            )
                        );
                })
                .Unobserve,
            driver
                .BrowsingContext.OnNavigationStarted.AddObserver(info =>
                    Owner(info.BrowsingContextId)?.NavigationStarted(info.BrowsingContextId, info.NavigationId)
                )
                .Unobserve,
            driver
                .BrowsingContext.OnLoad.AddObserver(info =>
                    Owner(info.BrowsingContextId)?.Loaded(info.BrowsingContextId, info.NavigationId, info.Url)
                )
                .Unobserve,
            driver
                .Network.OnFetchError.AddObserver(@event =>
                    Owner(@event.BrowsingContextId)
                        ?.Emit(
                            new EngineEvent.Network(@event.Request.Method, @event.Request.Url, Error: @event.ErrorText)
                        )
                )
                .Unobserve,
            driver
                .Network.OnResponseCompleted.AddObserver(@event =>
                {
                    if (@event.Response.Status < 400)
                    {
                        return;
                    }

                    Owner(@event.BrowsingContextId)
                        ?.Emit(
                            new EngineEvent.Network(
                                @event.Request.Method,
                                @event.Request.Url,
                                (int)@event.Response.Status
                            )
                        );
                })
                .Unobserve,
            driver
                .OnConnectionLost.AddObserver(args =>
                {
                    foreach (var handle in Handles())
                    {
                        handle.BrowserLost(args.Exception.Message);
                    }
                })
                .Unobserve,
        };
        lock (_gate)
        {
            _stopListening.AddRange(stops);
        }
    }

    /// <summary>
    /// FIXME (as upstream): follows what Chromium's pages log through the DevTools events the mapper forwards, never <c>log.entryAdded</c>: the
    /// mapper builds that event's text only once a client subscribes to it, and its formatter throws on valid console calls, which ends the mapper
    /// and the browser with it. It keeps the last 100 calls of each context unbuilt, so a subscription to <c>log</c> or <c>log.entryAdded</c> made
    /// later builds those and fails the same way: nothing may subscribe to either on Chromium. An event names its DevTools session and execution
    /// context. A frame's context, in its tab's session or an out-of-process frame's own, names the frame as it is created. A dedicated worker's
    /// session logs for the frame that started it, and a service worker's, attached under each page it serves, for a frame of the first such page,
    /// as on <c>log.entryAdded</c>. The mapper follows a service worker under that first page only, so its lines stop once that page closes. A
    /// service worker's uncaught errors are dropped, since <c>web()</c> reports none. A worker another worker started logs nothing, here or on
    /// <c>log.entryAdded</c>, and a shared worker belongs to no frame, so its lines are dropped. Each entry goes with the context, session, or
    /// frame it names, and with the tab or frame that holds that frame, since the frames of a closed tab are destroyed with no event of their own.
    /// Upstream's <c>followCdpLogs</c>.
    /// </summary>
    private List<Action> FollowCdpLogs(BiDiDriver driver, CdpEvents cdp)
    {
        var gate = new object();
        var frames = new Dictionary<string, OrderedDictionary<int, string>>(StringComparer.Ordinal);
        var workers = new Dictionary<string, (string Frame, string Type)>(StringComparer.Ordinal);
        var parents = new Dictionary<string, string>(StringComparer.Ordinal);

        bool Within(string? frame, string context)
        {
            while (frame is not null)
            {
                if (frame == context)
                {
                    return true;
                }

                frame = parents.GetValueOrDefault(frame);
            }

            return false;
        }

        string? FrameOf(string? session, int? executionContextId)
        {
            if (session is null)
            {
                return null;
            }

            if (
                executionContextId is { } id
                && frames.TryGetValue(session, out var contexts)
                && contexts.TryGetValue(id, out var frame)
            )
            {
                return frame;
            }

            return workers.TryGetValue(session, out var worker) ? worker.Frame : null;
        }

        var stops = new List<Action>();
        stops.Add(
            driver
                .BrowsingContext.OnContextCreated.AddObserver(info =>
                {
                    if (info.Parent is { } parent)
                    {
                        lock (gate)
                        {
                            parents[info.BrowsingContextId] = parent;
                        }
                    }
                })
                .Unobserve
        );
        stops.Add(
            driver
                .BrowsingContext.OnContextDestroyed.AddObserver(info =>
                {
                    lock (gate)
                    {
                        foreach (var (session, contexts) in frames.ToArray())
                        {
                            foreach (
                                var id in contexts
                                    .Where(each => Within(each.Value, info.BrowsingContextId))
                                    .Select(each => each.Key)
                                    .ToArray()
                            )
                            {
                                _ = contexts.Remove(id);
                            }

                            if (contexts.Count == 0)
                            {
                                _ = frames.Remove(session);
                            }
                        }

                        foreach (
                            var frame in parents.Keys.Where(frame => Within(frame, info.BrowsingContextId)).ToArray()
                        )
                        {
                            _ = parents.Remove(frame);
                        }
                    }
                })
                .Unobserve
        );

        void ExecutionContextCreated(CdpEvent<ExecutionContextCreatedEvent> e)
        {
            if (e.Session is not { } session || e.Params?.Context.FrameId is not { } frame)
            {
                return;
            }

            lock (gate)
            {
                if (!frames.TryGetValue(session, out var contexts))
                {
                    frames[session] = contexts = [];
                }

                contexts[e.Params.Context.Id] = frame;
            }
        }

        void ExecutionContextDestroyed(CdpEvent<ExecutionContextDestroyedEvent> e)
        {
            if (e.Session is { } session && e.Params is { } destroyed)
            {
                lock (gate)
                {
                    if (frames.TryGetValue(session, out var contexts))
                    {
                        _ = contexts.Remove(destroyed.ExecutionContextId);
                    }
                }
            }
        }

        void ExecutionContextsCleared(CdpEvent<ExecutionContextsClearedEvent> e)
        {
            if (e.Session is { } session)
            {
                lock (gate)
                {
                    _ = frames.Remove(session);
                }
            }
        }

        void AttachedToTarget(CdpEvent<AttachedToTargetEvent> e)
        {
            if (e.Params is not { } attached)
            {
                return;
            }

            var (type, parentFrameId) = (attached.TargetInfo.Type, attached.TargetInfo.ParentFrameId);
            lock (gate)
            {
                // A service worker is also attached under a session of no page, which has no frames here.
                var frame = type switch
                {
                    "worker" => parentFrameId,
                    "service_worker"
                        when e.Session is { } session
                            && frames.TryGetValue(session, out var contexts)
                            && contexts.Count > 0 => contexts.GetAt(0).Value,
                    _ => null,
                };
                if (frame is not null)
                {
                    workers[attached.SessionId] = (frame, type);
                }
            }
        }

        void DetachedFromTarget(CdpEvent<DetachedFromTargetEvent> e)
        {
            if (e.Params is { } detached)
            {
                lock (gate)
                {
                    _ = frames.Remove(detached.SessionId);
                    _ = workers.Remove(detached.SessionId);
                }
            }
        }

        void ConsoleApiCalled(CdpEvent<ConsoleApiCalledEvent> e)
        {
            if (e.Params is not { } call)
            {
                return;
            }

            string? frame;
            lock (gate)
            {
                frame = FrameOf(e.Session, call.ExecutionContextId);
            }

            Owner(frame)?.Logged("console", ConsoleTexts.ConsoleLevel(call.Type), ConsoleTexts.ConsoleText(call));
        }

        void ExceptionThrown(CdpEvent<ExceptionThrownEvent> e)
        {
            if (e.Params is not { } thrown)
            {
                return;
            }

            string? frame;
            lock (gate)
            {
                if (
                    e.Session is { } session
                    && workers.TryGetValue(session, out var worker)
                    && worker.Type == "service_worker"
                )
                {
                    return;
                }

                frame = FrameOf(e.Session, thrown.ExceptionDetails.ExecutionContextId);
            }

            Owner(frame)?.Logged("javascript", "error", ConsoleTexts.ExceptionText(thrown.ExceptionDetails));
        }

        cdp.ExecutionContextCreated += ExecutionContextCreated;
        cdp.ExecutionContextDestroyed += ExecutionContextDestroyed;
        cdp.ExecutionContextsCleared += ExecutionContextsCleared;
        cdp.AttachedToTarget += AttachedToTarget;
        cdp.DetachedFromTarget += DetachedFromTarget;
        cdp.ConsoleApiCalled += ConsoleApiCalled;
        cdp.ExceptionThrown += ExceptionThrown;
        stops.Add(() =>
        {
            cdp.ExecutionContextCreated -= ExecutionContextCreated;
            cdp.ExecutionContextDestroyed -= ExecutionContextDestroyed;
            cdp.ExecutionContextsCleared -= ExecutionContextsCleared;
            cdp.AttachedToTarget -= AttachedToTarget;
            cdp.DetachedFromTarget -= DetachedFromTarget;
            cdp.ConsoleApiCalled -= ConsoleApiCalled;
            cdp.ExceptionThrown -= ExceptionThrown;
        });
        return stops;
    }

    private static DialogType DialogKind(UserPromptType type) =>
        type switch
        {
            UserPromptType.Alert => DialogType.Alert,
            UserPromptType.Confirm => DialogType.Confirm,
            UserPromptType.Prompt => DialogType.Prompt,
            _ => DialogType.BeforeUnload,
        };

    private static async Task SettledAsync(Task work)
    {
        try
        {
            await work.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's `Promise.allSettled`: one handle's failure never skips another's.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Dropped.
        }
    }
}
