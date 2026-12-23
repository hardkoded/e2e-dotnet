// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E;

/// <summary>
/// What <see cref="WebContext.Metadata"/> names about the browser a web context runs on. Upstream's <c>WebMetadata</c> (<c>web/browser.ts</c>).
/// </summary>
/// <param name="Browser">The browser the attempt drives, as <see cref="E2E.Browser.Name"/> reports it.</param>
/// <param name="Version">The version the running browser reports, as <see cref="E2E.Browser.Version"/> reports it.</param>
public sealed record WebMetadata(BrowserName Browser, string Version);

/// <summary>
/// The context of a web target: one browser context, its tabs as screens, and what the browser does, flat on it: <see cref="GotoAsync"/>,
/// <see cref="CookiesAsync(CancellationToken)"/>, <c>Expect.That(context).ToHaveURLAsync(...)</c>. <see cref="Metadata"/> names the browser and its
/// version. Upstream's <c>WebContext</c> (<c>web/fixtures.ts</c>).
/// </summary>
public sealed class WebContext : WindowContext
{
    private readonly Browser _browser;

    internal WebContext(
        string name,
        string target,
        App app,
        WindowScreen screen,
        LocatorEngine engine,
        Func<Agent> agent,
        Browser browser,
        EngineMembers? members = null,
        Func<Screen, EngineScreen, EngineMembers?>? screenMembers = null
    )
        : base(name, target, app, screen, engine, agent, members, screenMembers) => _browser = browser;

    /// <summary>The browser and its version. Reads the running browser, and fails with <c>INVALID_STATE</c> once the attempt has ended.</summary>
    public override WebMetadata Metadata => new(_browser.Name, _browser.Version);

    internal Browser Browser => _browser;

    /// <summary>Viewport-level keyboard, for whatever has focus.</summary>
    public BrowserKeyboard Keyboard => _browser.Keyboard;

    /// <summary>Direct pointer input from test code, independent of agent observations.</summary>
    public BrowserMouse Mouse => _browser.Mouse;

    /// <summary>Controls time in the attempt's pages. See <see cref="E2E.Browser.Clock"/>.</summary>
    public BrowserClock Clock => _browser.Clock;

    /// <inheritdoc cref="E2E.Browser.GotoAsync" />
    public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default) =>
        _browser.GotoAsync(url, options, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.ReloadAsync" />
    public Task ReloadAsync(CancellationToken cancellationToken = default) => _browser.ReloadAsync(cancellationToken);

    /// <inheritdoc cref="E2E.Browser.BackAsync" />
    public Task BackAsync(CancellationToken cancellationToken = default) => _browser.BackAsync(cancellationToken);

    /// <inheritdoc cref="E2E.Browser.ForwardAsync" />
    public Task ForwardAsync(CancellationToken cancellationToken = default) => _browser.ForwardAsync(cancellationToken);

    /// <inheritdoc cref="E2E.Browser.UrlAsync" />
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) => _browser.UrlAsync(cancellationToken);

    /// <inheritdoc cref="E2E.Browser.TitleAsync" />
    public Task<string> TitleAsync(CancellationToken cancellationToken = default) =>
        _browser.TitleAsync(cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForURLAsync(string, TimeSpan?, CancellationToken)" />
    public Task WaitForURLAsync(string url, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        _browser.WaitForURLAsync(url, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForURLAsync(Regex, TimeSpan?, CancellationToken)" />
    public Task WaitForURLAsync(
        Regex pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForURLAsync(pattern, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.Locator" />
    public Locator Locator(string selector, BrowserLocatorOptions? options = null) =>
        _browser.Locator(selector, options);

    /// <inheritdoc cref="E2E.Browser.FrameLocator" />
    public FrameScreen FrameLocator(string selector) => _browser.FrameLocator(selector);

    /// <inheritdoc cref="E2E.Browser.EvaluateAsync{T}(string, CancellationToken)" />
    public Task<T?> EvaluateAsync<T>(string expression, CancellationToken cancellationToken = default) =>
        _browser.EvaluateAsync<T>(expression, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.EvaluateAsync{T}(string, object?, CancellationToken)" />
    public Task<T?> EvaluateAsync<T>(string expression, object? arg, CancellationToken cancellationToken = default) =>
        _browser.EvaluateAsync<T>(expression, arg, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForResponseAsync(string, TimeSpan?, CancellationToken)" />
    public Task<PageResponse> WaitForResponseAsync(
        string pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForResponseAsync(pattern, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForResponseAsync(Regex, TimeSpan?, CancellationToken)" />
    public Task<PageResponse> WaitForResponseAsync(
        Regex pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForResponseAsync(pattern, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForResponseAsync(RouteMatcher, TimeSpan?, CancellationToken)" />
    public Task<PageResponse> WaitForResponseAsync(
        RouteMatcher pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForResponseAsync(pattern, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForResponseAsync(Func{PageResponse, bool}, TimeSpan?, CancellationToken)" />
    public Task<PageResponse> WaitForResponseAsync(
        Func<PageResponse, bool> predicate,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForResponseAsync(predicate, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForResponseAsync(Func{PageResponse, Task{bool}}, TimeSpan?, CancellationToken)" />
    public Task<PageResponse> WaitForResponseAsync(
        Func<PageResponse, Task<bool>> predicate,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForResponseAsync(predicate, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForRequestAsync(string, TimeSpan?, CancellationToken)" />
    public Task<WebRequest> WaitForRequestAsync(
        string pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForRequestAsync(pattern, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForRequestAsync(Regex, TimeSpan?, CancellationToken)" />
    public Task<WebRequest> WaitForRequestAsync(
        Regex pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForRequestAsync(pattern, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForRequestAsync(RouteMatcher, TimeSpan?, CancellationToken)" />
    public Task<WebRequest> WaitForRequestAsync(
        RouteMatcher pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForRequestAsync(pattern, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForRequestAsync(Func{WebRequest, bool}, TimeSpan?, CancellationToken)" />
    public Task<WebRequest> WaitForRequestAsync(
        Func<WebRequest, bool> predicate,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForRequestAsync(predicate, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.WaitForRequestAsync(Func{WebRequest, Task{bool}}, TimeSpan?, CancellationToken)" />
    public Task<WebRequest> WaitForRequestAsync(
        Func<WebRequest, Task<bool>> predicate,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForRequestAsync(predicate, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.RouteAsync(string, Func{WebRoute, Task}, CancellationToken)" />
    public Task RouteAsync(
        string pattern,
        Func<WebRoute, Task> handler,
        CancellationToken cancellationToken = default
    ) => _browser.RouteAsync(pattern, handler, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)" />
    public Task RouteAsync(
        string pattern,
        Func<WebRoute, Task> handler,
        RouteOptions? options,
        CancellationToken cancellationToken = default
    ) => _browser.RouteAsync(pattern, handler, options, cancellationToken);

    /// <inheritdoc cref="RouteAsync(string, Func{WebRoute, Task}, CancellationToken)" />
    public Task RouteAsync(
        Regex pattern,
        Func<WebRoute, Task> handler,
        CancellationToken cancellationToken = default
    ) => _browser.RouteAsync(pattern, handler, cancellationToken);

    /// <inheritdoc cref="RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)" />
    public Task RouteAsync(
        Regex pattern,
        Func<WebRoute, Task> handler,
        RouteOptions? options,
        CancellationToken cancellationToken = default
    ) => _browser.RouteAsync(pattern, handler, options, cancellationToken);

    /// <inheritdoc cref="RouteAsync(string, Func{WebRoute, Task}, CancellationToken)" />
    public Task RouteAsync(
        RouteMatcher pattern,
        Func<WebRoute, Task> handler,
        CancellationToken cancellationToken = default
    ) => _browser.RouteAsync(pattern, handler, cancellationToken);

    /// <inheritdoc cref="RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)" />
    public Task RouteAsync(
        RouteMatcher pattern,
        Func<WebRoute, Task> handler,
        RouteOptions? options,
        CancellationToken cancellationToken = default
    ) => _browser.RouteAsync(pattern, handler, options, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.UnrouteAsync(string, CancellationToken)" />
    public Task UnrouteAsync(string pattern, CancellationToken cancellationToken = default) =>
        _browser.UnrouteAsync(pattern, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.UnrouteAsync(Regex, CancellationToken)" />
    public Task UnrouteAsync(Regex pattern, CancellationToken cancellationToken = default) =>
        _browser.UnrouteAsync(pattern, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.UnrouteAsync(RouteMatcher, CancellationToken)" />
    public Task UnrouteAsync(RouteMatcher pattern, CancellationToken cancellationToken = default) =>
        _browser.UnrouteAsync(pattern, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.UnrouteAllAsync" />
    public Task UnrouteAllAsync(CancellationToken cancellationToken = default) =>
        _browser.UnrouteAllAsync(cancellationToken);

    /// <inheritdoc cref="E2E.Browser.TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)" />
    public Task<RequestTracker> TrackRequestsAsync(
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _browser.TrackRequestsAsync(options, cancellationToken);

    /// <inheritdoc cref="TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)" />
    public Task<RequestTracker> TrackRequestsAsync(
        string pattern,
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _browser.TrackRequestsAsync(pattern, options, cancellationToken);

    /// <inheritdoc cref="TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)" />
    public Task<RequestTracker> TrackRequestsAsync(
        Regex pattern,
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _browser.TrackRequestsAsync(pattern, options, cancellationToken);

    /// <inheritdoc cref="TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)" />
    public Task<RequestTracker> TrackRequestsAsync(
        RouteMatcher pattern,
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _browser.TrackRequestsAsync(pattern, options, cancellationToken);

    /// <inheritdoc cref="TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)" />
    public Task<RequestTracker> TrackRequestsAsync(
        Func<WebRequest, bool> filter,
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _browser.TrackRequestsAsync(filter, options, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.AddInitScriptAsync(string, CancellationToken)" />
    public Task AddInitScriptAsync(string script, CancellationToken cancellationToken = default) =>
        _browser.AddInitScriptAsync(script, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.AddInitScriptAsync(WebInitScript, CancellationToken)" />
    public Task AddInitScriptAsync(WebInitScript script, CancellationToken cancellationToken = default) =>
        _browser.AddInitScriptAsync(script, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.AddInitScriptAsync(WebInitScript, object?, CancellationToken)" />
    public Task AddInitScriptAsync(WebInitScript script, object? arg, CancellationToken cancellationToken = default) =>
        _browser.AddInitScriptAsync(script, arg, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.CookiesAsync(CancellationToken)" />
    public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(CancellationToken cancellationToken = default) =>
        _browser.CookiesAsync(cancellationToken);

    /// <inheritdoc cref="E2E.Browser.CookiesAsync(string, CancellationToken)" />
    public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(string url, CancellationToken cancellationToken = default) =>
        _browser.CookiesAsync(url, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.CookiesAsync(IReadOnlyList{string}?, CancellationToken)" />
    public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(
        IReadOnlyList<string>? urls,
        CancellationToken cancellationToken = default
    ) => _browser.CookiesAsync(urls, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.SetCookiesAsync" />
    public Task SetCookiesAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken = default) =>
        _browser.SetCookiesAsync(cookies, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.ClearCookiesAsync" />
    public Task ClearCookiesAsync(CookieFilter? options = null, CancellationToken cancellationToken = default) =>
        _browser.ClearCookiesAsync(options, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.SetViewportAsync" />
    public Task SetViewportAsync(int width, int height, CancellationToken cancellationToken = default) =>
        _browser.SetViewportAsync(width, height, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.EmulateMediaAsync" />
    public Task EmulateMediaAsync(WebMedia media, CancellationToken cancellationToken = default) =>
        _browser.EmulateMediaAsync(media, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.SetNetworkAsync" />
    public Task SetNetworkAsync(WebNetworkState state, CancellationToken cancellationToken = default) =>
        _browser.SetNetworkAsync(state, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.OnDialogAsync(DialogHandler, CancellationToken)" />
    public Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default) =>
        _browser.OnDialogAsync(handler, cancellationToken);

    /// <inheritdoc cref="E2E.Browser.OnDialogAsync(Func{Dialog, Task}, CancellationToken)" />
    public Task<Func<Task>> OnDialogAsync(Func<Dialog, Task> handler, CancellationToken cancellationToken = default) =>
        _browser.OnDialogAsync(handler, cancellationToken);

    /// <summary>Runs <paramref name="trigger"/> and resolves with the download it starts. The returned file is the test's own.</summary>
    public Task<BrowserDownload> WaitForDownloadAsync(
        Func<Task> trigger,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForDownloadAsync(trigger, timeout, cancellationToken);

    /// <summary>Runs <paramref name="trigger"/> and resolves with the <paramref name="count"/> downloads it starts.</summary>
    public Task<IReadOnlyList<BrowserDownload>> WaitForDownloadsAsync(
        Func<Task> trigger,
        int count,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _browser.WaitForDownloadsAsync(trigger, count, timeout, cancellationToken);
}
