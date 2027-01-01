// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Engine;

/// <summary>
/// One tab of the attempt as an engine session hands it out (upstream's <c>AttemptTab</c>). A session reads and acts on it through <see cref="IBrowserSession"/>.
/// </summary>
public interface IAttemptTab
{
    /// <summary>Whether the tab has closed.</summary>
    bool IsClosed { get; }
}

/// <summary>
/// The browser-shaped surface an engine session can add on top of
/// <see cref="IEngineSession"/>. The <see cref="Browser"/> fixture uses it, and
/// fails with <c>UNSUPPORTED_CAPABILITY</c> when the session does not implement it.
/// The harness has already validated every argument.
/// </summary>
public interface IBrowserSession : IEngineSession
{
    /// <summary>
    /// Navigates to <paramref name="url"/>, already resolved and checked, and waits
    /// for <paramref name="waitUntil"/> within <paramref name="timeout"/>. A session
    /// that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task GotoAsync(string url, GotoWaitUntil waitUntil, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.goto is not supported by this engine.")
        );

    Task ReloadAsync(CancellationToken cancellationToken);

    Task ForwardAsync(CancellationToken cancellationToken);

    Task<string> GetUrlAsync(CancellationToken cancellationToken);

    Task<string> GetTitleAsync(CancellationToken cancellationToken);

    /// <summary>Evaluates trusted test code in the page. <paramref name="hasArg"/> says whether <paramref name="arg"/> is passed.</summary>
    Task<JsonElement?> EvaluateAsync(string expression, object? arg, bool hasArg, CancellationToken cancellationToken);

    /// <summary>
    /// Waits up to <paramref name="timeout"/> for a response <paramref name="matches"/> accepts, in any tab (the wait may
    /// start before any page exists). <paramref name="matches"/> runs per response until it returns
    /// <c>true</c>; what it throws fails the wait with that error, untranslated. The timeout bounds the match only: the body
    /// read starts once the response is known and goes on in <see cref="BrowserResponse.Body"/>. A session that does not
    /// override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task<BrowserResponse> WaitForResponseAsync(
        Func<BrowserResponse, Task<bool>> matches,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) =>
        Task.FromException<BrowserResponse>(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.waitForResponse is not supported by this engine.")
        );

    /// <summary>
    /// Waits up to <paramref name="timeout"/> for a request <paramref name="matches"/> accepts, as
    /// <see cref="WaitForResponseAsync"/> does for a response: it resolves when the page sends the request, before any
    /// response arrives. A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task<WebRequest> WaitForRequestAsync(
        Func<WebRequest, Task<bool>> matches,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) =>
        Task.FromException<WebRequest>(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.waitForRequest is not supported by this engine.")
        );

    /// <summary>
    /// Adds a network route for the rest of the attempt, every context it opens
    /// included. The route registered last runs first. When <paramref name="handler"/>
    /// throws, the session reports the error as an <c>error</c> event (<see cref="EngineEvent.Failure"/>), which core throws from the next step, and
    /// aborts the request if the handler took no decision. A session that does not
    /// override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task RouteAsync(
        Func<string, bool> matches,
        Func<IBrowserRoute, Task> handler,
        CancellationToken cancellationToken
    ) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.route is not supported by this engine.")
        );

    /// <summary>Removes the route <see cref="RouteAsync"/> added with <paramref name="handler"/>. A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.</summary>
    Task UnrouteAsync(Func<IBrowserRoute, Task> handler, CancellationToken cancellationToken) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.unroute is not supported by this engine.")
        );

    /// <summary>
    /// Registers a handler for native dialogs (the newest wins) and returns its unsubscribe, which is idempotent. A dialog with no
    /// handler fails the next step, and is dismissed. A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task<Action> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken) =>
        Task.FromException<Action>(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.onDialog is not supported by this engine.")
        );

    /// <summary>
    /// Runs <paramref name="trigger"/> and waits up to <paramref name="timeout"/> for the download it starts, saved as a file of the test's own,
    /// kept until the session closes. A trigger that throws fails the call with its own error. A session that does not override it
    /// fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task<BrowserDownload> WaitForDownloadAsync(
        Func<Task> trigger,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) =>
        Task.FromException<BrowserDownload>(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.waitForDownload is not supported by this engine.")
        );

    /// <summary>
    /// Runs <paramref name="trigger"/> once and waits up to <paramref name="timeout"/> for the first <paramref name="count"/> downloads it
    /// starts, saved as files of the test's own, kept until the session closes, in start order. One budget bounds the start, completion and
    /// save of every file. A trigger that throws fails the call with its own error. A session that does not override it fails with
    /// <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task<IReadOnlyList<BrowserDownload>> WaitForDownloadsAsync(
        Func<Task> trigger,
        int count,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) =>
        Task.FromException<IReadOnlyList<BrowserDownload>>(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.waitForDownloads is not supported by this engine.")
        );

    /// <summary>
    /// Reads the engine and version of the browser the attempt is connected to, both asked of the driver (upstream's <c>browserIdentity</c>):
    /// a browser attached over CDP is always <see cref="BrowserName.Chromium"/>, and its version is the one its endpoint reports. The reader
    /// belongs to this session; once the session is disposed, or <paramref name="ended"/> is cancelled, it fails with <c>INVALID_STATE</c>.
    /// A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Func<(BrowserName Name, string Version)> BrowserIdentity(Func<CancellationToken> ended) =>
        throw new EngineException("UNSUPPORTED_CAPABILITY", "context.name is not supported by this engine.");

    /// <summary>The open tabs, in the order they opened (upstream's <c>tabs</c>). A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.</summary>
    IReadOnlyList<IAttemptTab> Tabs() =>
        throw new EngineException("UNSUPPORTED_CAPABILITY", "context.tabs is not supported by this engine.");

    /// <summary>Whether <paramref name="tab"/> is the tab the session shows (<c>BrowserTab.IsActive</c>).</summary>
    bool IsActiveTab(IAttemptTab tab) => false;

    /// <summary>The URL of a tab (<c>BrowserTab.UrlAsync</c>).</summary>
    Task<string> TabUrlAsync(IAttemptTab tab, CancellationToken cancellationToken) =>
        Task.FromException<string>(
            new EngineException("UNSUPPORTED_CAPABILITY", "tab.url is not supported by this engine.")
        );

    /// <summary>The title of a tab (<c>BrowserTab.TitleAsync</c>).</summary>
    Task<string> TabTitleAsync(IAttemptTab tab, CancellationToken cancellationToken) =>
        Task.FromException<string>(
            new EngineException("UNSUPPORTED_CAPABILITY", "tab.title is not supported by this engine.")
        );

    /// <summary>Makes <paramref name="tab"/> the tab the session shows (<c>BrowserTab.ActivateAsync</c>). A closed tab fails with <c>ACTION_FAILED</c>.</summary>
    Task ActivateTabAsync(IAttemptTab tab, CancellationToken cancellationToken) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", "tab.activate is not supported by this engine.")
        );

    /// <summary>
    /// Closes <paramref name="tab"/> (<c>BrowserTab.CloseAsync</c>). When it was the tab shown, the tab that opened it is shown, else the open tab
    /// shown most recently, before this resolves.
    /// </summary>
    Task CloseTabAsync(IAttemptTab tab, CancellationToken cancellationToken) =>
        Task.FromException(new EngineException("UNSUPPORTED_CAPABILITY", "tab.close is not supported by this engine."));

    /// <summary>Opens a blank tab in the same browser context, sharing its cookies and storage, and shows it (<c>browser.newTab</c>).</summary>
    Task<IAttemptTab> NewTabAsync(CancellationToken cancellationToken) =>
        Task.FromException<IAttemptTab>(
            new EngineException("UNSUPPORTED_CAPABILITY", "browser.newTab is not supported by this engine.")
        );

    /// <summary>
    /// Runs <paramref name="trigger"/> and waits up to <paramref name="timeout"/> for the tab the app opens, which is shown when this resolves.
    /// The wait takes the first tab the app opens after it starts. A trigger that throws fails the call with its own error; no tab in time is
    /// <c>ACTION_FAILED</c>. A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task<IAttemptTab> WaitForPopupAsync(Func<Task> trigger, TimeSpan timeout, CancellationToken cancellationToken) =>
        Task.FromException<IAttemptTab>(
            new EngineException("UNSUPPORTED_CAPABILITY", "browser.waitForPopup is not supported by this engine.")
        );

    /// <summary>Returns every cookie of the browser, or with <paramref name="urls"/> only those a request to one of them would carry; an empty list returns none.</summary>
    Task<IReadOnlyList<BrowserCookie>> GetCookiesAsync(
        IReadOnlyList<string>? urls,
        CancellationToken cancellationToken
    );

    Task SetCookiesAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken);

    /// <summary>Removes the cookies matching every filter in <paramref name="options"/>; with none it removes every cookie. Other storage stays.</summary>
    Task ClearCookiesAsync(CookieFilter? options, CancellationToken cancellationToken);

    /// <summary>Sizes the open page, and every page the session opens later in the attempt.</summary>
    Task SetViewportAsync(int width, int height, CancellationToken cancellationToken);

    /// <summary>
    /// Adds page source every document runs before its own, from now on, in
    /// this context and each one that replaces it. A session that does not
    /// override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task AddInitScriptAsync(string source, CancellationToken cancellationToken) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.addInitScript is not supported by this engine.")
        );

    /// <summary>
    /// Runs one <c>browser.clock</c> call on the attempt's context, for every tab and frame, and logs it for a context that replaces
    /// this one. A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task ClockAsync(ClockCall call, CancellationToken cancellationToken) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.clock is not supported by this engine.")
        );

    /// <summary>
    /// Runs <paramref name="work"/> as one guarded operation (upstream's <c>surface.guard</c>): every call inside shares the operation's budget. A session with no guard runs the work as it is.
    /// </summary>
    Task GuardAsync(string label, CancellationToken cancellationToken, Func<Task> work) => work();

    /// <summary>
    /// The latest time a page clock of the attempt's context reads, across every frame, or null when none has one yet (upstream's
    /// <c>surface.clockNow</c>), called inside <see cref="GuardAsync"/>. A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task<double?> ClockNowAsync(CancellationToken cancellationToken) =>
        Task.FromException<double?>(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.clock is not supported by this engine.")
        );

    /// <summary>
    /// Emulates media features on every open tab and every tab opened after them, for the rest of the attempt;
    /// a feature <paramref name="media"/> leaves out keeps its value. A session that does not override it fails
    /// with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task EmulateMediaAsync(WebMedia media, CancellationToken cancellationToken) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.emulateMedia is not supported by this engine.")
        );

    /// <summary>
    /// Takes the attempt's browser offline or back online, for the rest of the attempt: every tab, every tab opened after,
    /// and the page's service workers. A session that does not override it fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    Task SetOfflineAsync(bool offline, CancellationToken cancellationToken) =>
        Task.FromException(
            new EngineException("UNSUPPORTED_CAPABILITY", "context.setNetwork is not supported by this engine.")
        );

    Task KeyboardTypeAsync(string text, CancellationToken cancellationToken);

    /// <summary>
    /// Sends one key as direct test input. Unlike <see cref="IEngineSession.PressAsync(string, CancellationToken)"/>,
    /// it never needs a fresh observation.
    /// </summary>
    Task KeyboardPressAsync(string key, CancellationToken cancellationToken) => PressAsync(key, cancellationToken);

    /// <summary>Holds one key as direct test input; a repeated down sends a repeat event.</summary>
    Task KeyboardDownAsync(string key, CancellationToken cancellationToken);

    /// <summary>Releases a key held by <see cref="KeyboardDownAsync"/>.</summary>
    Task KeyboardUpAsync(string key, CancellationToken cancellationToken);

    Task MouseMoveAsync(float x, float y, CancellationToken cancellationToken);

    Task MouseWheelAsync(float deltaX, float deltaY, CancellationToken cancellationToken);

    Task MouseDownAsync(CancellationToken cancellationToken);

    Task MouseUpAsync(CancellationToken cancellationToken);
}

/// <summary>The network state <c>context.setNetwork</c> puts the browser in: online, or offline with requests that reach the network failing as with no connection (upstream's <c>'online' | 'offline'</c>).</summary>
public enum WebNetworkState
{
    /// <summary>Online: every request reaches the network.</summary>
    Online,

    /// <summary>Offline: a request that reaches the network fails, and <c>navigator.onLine</c> is <c>false</c>.</summary>
    Offline,
}

/// <summary>
/// A browser cookie. When setting one, give either <see cref="Url"/>, or
/// <see cref="Domain"/> with an optional <see cref="Path"/>, never both.
/// </summary>
public sealed record BrowserCookie
{
    public required string Name { get; init; }

    public required string Value { get; init; }

    public string? Url { get; init; }

    public string? Domain { get; init; }

    public string? Path { get; init; }

    /// <summary>Unix timestamp in whole seconds. Null is a session cookie.</summary>
    public long? Expires { get; init; }

    public bool? HttpOnly { get; init; }

    public bool? Secure { get; init; }

    /// <summary>
    /// <c>Strict</c>, <c>Lax</c>, or <c>None</c>. A cookie read on Chromium with no <c>SameSite</c> attribute has null.
    /// </summary>
    public string? SameSite { get; init; }
}

/// <summary>
/// Cookie filters are combined; a string matches the field exactly, a regular expression matches its text.
/// </summary>
public sealed record CookieFilter
{
    /// <summary>Matches the cookie name; a string exactly, a regular expression its text.</summary>
    public TextMatch? Name { get; init; }

    /// <summary>Matches the cookie domain; a string exactly, a regular expression its text.</summary>
    public TextMatch? Domain { get; init; }

    /// <summary>Matches the cookie path; a string exactly, a regular expression its text.</summary>
    public TextMatch? Path { get; init; }
}

/// <summary>
/// A download the browser saved: the test's own file, kept until the test's context closes (upstream's <c>waitForDownload</c> result,
/// <c>{ path, suggestedFilename }</c>). The report keeps a redacted copy as a <c>download</c> artifact.
/// </summary>
public sealed record BrowserDownload
{
    /// <summary>The saved file's absolute path, where the file is on this machine.</summary>
    public required string Path { get; init; }

    /// <summary>The filename the page or the server suggested, as the browser saw it.</summary>
    public required string SuggestedFilename { get; init; }
}

/// <summary>A response an engine observed, with its body still being read.</summary>
public sealed record BrowserResponse
{
    public required string Url { get; init; }

    public required int Status { get; init; }

    /// <summary>The status text the server sent, or an empty string if it sent none.</summary>
    public string StatusText { get; init; } = "";

    /// <summary>The request this response answers. Set on a response <see cref="IBrowserSession.WaitForResponseAsync"/> reports.</summary>
    public WebRequest? Request { get; init; }

    /// <summary>
    /// Starts the body read of a response whose read waits for a first reader, so a wait predicate that never reads the
    /// body does not pay for it. Null when the read is already running.
    /// </summary>
    internal Action? StartBody { get; init; }

    /// <summary>Response headers, with lower-cased names.</summary>
    public required IReadOnlyDictionary<string, string> Headers { get; init; }

    /// <summary>The body as text. Faults with <c>ACTION_FAILED</c> when the browser could not read it.</summary>
    public required Task<string> Body { get; init; }

    /// <summary>
    /// The body as bytes (upstream's <c>body()</c>), faulting like <see cref="Body"/>. .NET-only: <see cref="Body"/> predates it, so an engine
    /// that sets only <see cref="Body"/> still serves <see cref="E2E.WebResponse.BodyAsync"/> with the text encoded as UTF-8.
    /// </summary>
    public Task<byte[]>? BodyBytes { get; init; }
}

/// <summary>
/// One intercepted request, as an engine hands it to a route handler. The harness
/// has already validated each decision and takes at most one.
/// </summary>
public interface IBrowserRoute
{
    WebRequest Request { get; }

    /// <summary>Answers the request. <see cref="RouteFulfillResponse.Status"/> is set, and <see cref="RouteFulfillResponse.Json"/> has become a <see cref="RouteFulfillResponse.Body"/>.</summary>
    Task FulfillAsync(RouteFulfillResponse response);

    /// <summary>Sends the request to the network, skipping every other route. The configured headers are added on top of the request headers.</summary>
    Task ContinueAsync(RouteContinueOverrides overrides);

    /// <summary>
    /// Reads the upstream response without deciding the route or following redirects. The configured headers
    /// are added on top of the request headers. Bounded by <paramref name="timeout"/>.
    /// </summary>
    Task<BrowserResponse> FetchAsync(TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>Hands the request to the route registered before this one, or the network when none matches.</summary>
    Task FallbackAsync();

    Task AbortAsync();
}

/// <summary>A request the page made: what a route handler reads as <see cref="IBrowserRoute.Request"/> and <c>WaitForRequestAsync</c> returns.</summary>
public record WebRequest
{
    private string _url = null!;
    private string _method = null!;
    private IReadOnlyDictionary<string, string> _headers = null!;
    private string? _postData;

    public required string Url
    {
        get => _url;
        init => _url = value;
    }

    public required string Method
    {
        get => _method;
        init => _method = value;
    }

    /// <summary>
    /// Request headers, with lower-cased names. The cookie headers the browser adds on its own are there only when a route
    /// intercepts the request, so always in <see cref="IBrowserRoute.Request"/>.
    /// </summary>
    public required IReadOnlyDictionary<string, string> Headers
    {
        get => _headers;
        init => _headers = value;
    }

    /// <summary>Request body as text; <c>null</c> when the request has none.</summary>
    public string? PostData
    {
        get => _postData;
        init => _postData = value;
    }

    /// <summary>Takes on what <paramref name="sent"/> reads: a <c>waitForRequest</c> result changes to the request <c>route.continue</c> sent.</summary>
    internal void Assign(WebRequest sent) =>
        (_url, _method, _headers, _postData) = (sent.Url, sent.Method, sent.Headers, sent.PostData);
}

/// <summary>
/// How <see cref="E2E.WebRoute.FulfillAsync"/> answers a request. Give at most one of
/// <see cref="Json"/>, <see cref="Body"/>, or <see cref="Path"/>; none is an empty body.
/// </summary>
public sealed record RouteFulfillResponse
{
    /// <summary>HTTP status from 100 to 599. Defaults to 200.</summary>
    public int? Status { get; init; }

    /// <summary>Response headers; <c>set-cookie</c> may join several cookies with <c>\n</c>, as <c>route.fetch()</c> reports them.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>Sets the <c>Content-Type</c> response header.</summary>
    public string? ContentType { get; init; }

    /// <summary>A JSON-safe value, sent serialized as <c>application/json</c> unless <see cref="ContentType"/> says otherwise.</summary>
    public object? Json { get; init; }

    public string? Body { get; init; }

    /// <summary>
    /// A body of bytes, sent unchanged (upstream's <c>body</c> as a <c>Buffer</c> or <c>Uint8Array</c>). .NET-only name: C# has no
    /// string-or-bytes union, so <see cref="Body"/> stays the text and this holds the bytes. Give at most one of the two.
    /// </summary>
    public byte[]? BodyBytes { get; init; }

    /// <summary>A file relative to the project root. Its <c>Content-Type</c> follows its extension unless <see cref="ContentType"/> or a <c>content-type</c> header sets one.</summary>
    public string? Path { get; init; }
}

/// <summary>What <see cref="E2E.WebRoute.ContinueAsync"/> changes about the request before it goes to the network.</summary>
public sealed record RouteContinueOverrides
{
    /// <summary>Resolved against the base URL like <c>app.open</c>; must keep the request's scheme.</summary>
    public string? Url { get; init; }

    public string? Method { get; init; }

    /// <summary>Replaces every request header; the configured headers for an allowed origin are added on top.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>
    /// Names of request headers to send without (upstream sets such a header to <c>undefined</c> in <c>headers</c>). .NET-only name: a
    /// <c>string?</c> value in <see cref="Headers"/> would make every caller that passes a <c>Dictionary&lt;string, string&gt;</c> a nullable
    /// warning. It applies to the request's own headers when <see cref="Headers"/> is unset, and also on a redirect.
    /// </summary>
    public IReadOnlyCollection<string>? DropHeaders { get; init; }

    public string? PostData { get; init; }
}

/// <summary>The browser a web <see cref="EngineSessionHandle"/> drives. .NET-only shape of upstream's <c>WEB_SURFACE</c> (<c>web/browser.ts</c>).</summary>
/// <param name="Session">The attempt's browser session.</param>
/// <param name="DeviceScaleFactor">The scale a <c>context.setViewport</c> step records: upstream's <c>settings.deviceScaleFactor ?? 1</c>.</param>
internal sealed record WebSurface(IBrowserSession Session, double DeviceScaleFactor);
