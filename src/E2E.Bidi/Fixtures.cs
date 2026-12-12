// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Bidi.Install;
using E2E.Engine;
using BrowserName = E2E.Bidi.Install.BrowserName;
using Cookie = E2E.Engine.BrowserCookie;

namespace E2E.Bidi;

/// <summary>
/// What <c>context.metadata</c> reads on a bidi target. Upstream's <c>BidiMetadata</c> in <c>packages/bidi/src/fixtures.ts</c>.
/// </summary>
/// <param name="Browser">The browser the engine launched: the <c>bidi({ browser })</c> value.</param>
/// <param name="Version">The version the running browser reports.</param>
public sealed record BidiMetadata(BrowserName Browser, string Version);

/// <summary>The options of an <c>expect(context)</c> matcher: how long it polls. Upstream's inline <c>{ timeout }</c> option bag.</summary>
public record BidiExpectOptions
{
    /// <summary>How long to poll, instead of the assertion timeout.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>The options of <c>toHaveURL</c>. Upstream's inline <c>{ ignoreCase, timeout }</c> option bag.</summary>
public sealed record BidiUrlExpectOptions : BidiExpectOptions
{
    /// <summary>Compares a string case-insensitively and adds the <c>i</c> flag to a regular expression; <c>false</c> removes it.</summary>
    public bool? IgnoreCase { get; init; }
}

/// <summary>
/// The <c>expect(context)</c> matchers. Upstream's <c>BidiBrowserExpectation</c> in <c>fixtures.ts</c>; the C# name takes the interface prefix.
/// </summary>
public interface IBidiBrowserExpectation
{
    /// <summary>Inverts the matcher.</summary>
    IBidiBrowserExpectation Not { get; }

    /// <summary>Waits for the current URL to match.</summary>
    Task ToHaveUrlAsync(TextMatch expected, BidiUrlExpectOptions? options = null);

    /// <summary>Waits for the current title to match.</summary>
    Task ToHaveTitleAsync(TextMatch expected, BidiExpectOptions? options = null);

    /// <summary>Waits for the target's <c>class</c> attribute to match: a string is the whole normalized class list, a regular expression is tested against it.</summary>
    Task ToHaveClassAsync(Locator target, TextMatch expected, BidiExpectOptions? options = null);
}

/// <summary>
/// <c>context</c> on a bidi target: the context's tabs, each a screen of its own, and what the browser does, flat on it:
/// <c>context.GotoAsync()</c>, <c>context.CookiesAsync()</c>, <c>context.Expect.ToHaveUrlAsync()</c>. The tab calls are left out, since
/// <c>ScreensAsync</c>, <c>WaitForScreenAsync</c> and <c>NewScreenAsync</c> replace them, and so is <c>Locator</c>: <c>screen.Members&lt;BidiScreenMembers&gt;().Locator()</c>
/// queries one tab. Each call is a <c>context.&lt;method&gt;</c> step. Upstream's <c>BidiContext</c> (<c>fixtures.ts</c>).
/// </summary>
public sealed class BidiContext : WindowContext
{
    internal BidiContext(ContextInit init)
        : base(init) { }

    /// <summary>The engine's <see cref="EngineMembersSpec.ContextFactory"/>: what the harness builds a bidi target's context with.</summary>
    internal static Context Create(ContextInit init) => new BidiContext(init);

    /// <summary>The browser the engine launched and the version it reports. Read on each access.</summary>
    public override BidiMetadata Metadata => Browser.Metadata;

    internal BidiBrowser Browser => Members<BidiBrowser>();

    /// <summary>The matchers of <c>expect(context)</c>.</summary>
    public IBidiBrowserExpectation Expect => Browser.Expect;

    /// <summary>Viewport-level keyboard, for whatever has focus.</summary>
    public BidiKeyboard Keyboard => Browser.Keyboard;

    /// <summary>Pointer input from test code, in viewport CSS pixels.</summary>
    public BidiMouse Mouse => Browser.Mouse;

    /// <summary>Navigates to an allowed URL; completes once the page loaded, or once its DOM is parsed with <see cref="GotoWaitUntil.DomContentLoaded"/>.</summary>
    public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default) =>
        Browser.GotoAsync(url, options, cancellationToken);

    /// <summary>Reloads the current document.</summary>
    public Task ReloadAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        Browser.ReloadAsync(timeout, cancellationToken);

    /// <summary>Navigates browser history back once.</summary>
    public Task BackAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        Browser.BackAsync(timeout, cancellationToken);

    /// <summary>Navigates browser history forward once.</summary>
    public Task ForwardAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        Browser.ForwardAsync(timeout, cancellationToken);

    /// <summary>Returns the current URL.</summary>
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) => Browser.UrlAsync(cancellationToken);

    /// <summary>Returns the current title.</summary>
    public Task<string> TitleAsync(CancellationToken cancellationToken = default) =>
        Browser.TitleAsync(cancellationToken);

    /// <summary>Waits for the current URL to match: a string is a URL glob, resolved against the base URL.</summary>
    public Task WaitForUrlAsync(
        TextMatch url,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => Browser.WaitForUrlAsync(url, timeout, cancellationToken);

    /// <summary>
    /// Evaluates trusted test code in the page: a string expression whose value is returned, called first if it is a function, with an optional
    /// JSON-safe argument. Never a secret.
    /// </summary>
    public Task<JsonElement?> EvaluateAsync(
        string function,
        object? arg = null,
        CancellationToken cancellationToken = default
    ) => Browser.EvaluateAsync(function, arg, cancellationToken);

    /// <summary>Returns every cookie of the context.</summary>
    public Task<IReadOnlyList<Cookie>> CookiesAsync(CancellationToken cancellationToken = default) =>
        Browser.CookiesAsync(null, cancellationToken);

    /// <summary>Returns the cookies a request to <paramref name="urls"/> would carry. A relative URL resolves against the base URL.</summary>
    public Task<IReadOnlyList<Cookie>> CookiesAsync(
        IReadOnlyList<string> urls,
        CancellationToken cancellationToken = default
    ) => Browser.CookiesAsync(urls, cancellationToken);

    /// <summary>Sets cookies after URL validation.</summary>
    public Task SetCookiesAsync(IReadOnlyList<Cookie> cookies, CancellationToken cancellationToken = default) =>
        Browser.SetCookiesAsync(cookies, cancellationToken);

    /// <summary>Removes matching cookies only; without filters removes every cookie, preserving other storage.</summary>
    public Task ClearCookiesAsync(CookieFilter? options = null, CancellationToken cancellationToken = default) =>
        Browser.ClearCookiesAsync(options, cancellationToken);

    /// <summary>Sets the viewport size of every tab of the context.</summary>
    public Task SetViewportAsync(int width, int height, CancellationToken cancellationToken = default) =>
        Browser.SetViewportAsync(width, height, cancellationToken);

    /// <summary>Registers a context-scoped dialog handler and returns an unsubscribe function.</summary>
    public Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default) =>
        Browser.OnDialogAsync(handler, cancellationToken);
}
