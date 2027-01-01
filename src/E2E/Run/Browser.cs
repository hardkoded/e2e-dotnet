// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The browser the attempt drives, showing one active tab. Navigation, reads, <see cref="Locator(string, BrowserLocatorOptions)"/>, <see cref="FrameLocator(string)"/>,
/// <see cref="EvaluateAsync{T}(string, CancellationToken)"/>,
/// the keyboard and mouse, <c>Expect(browser)</c>, and the screen act on the active tab. <see cref="WaitForResponseAsync(string, TimeSpan?, CancellationToken)"/>,
/// <see cref="WaitForRequestAsync(string, TimeSpan?, CancellationToken)"/>, <see cref="WaitForDownloadAsync"/>, cookies, routes,
/// and dialog handlers cover the whole browser, every tab included. A tab the app opens (a <c>target="_blank"</c> link,
/// <c>window.open</c>) joins the context's screens but does not become active on its own. When the active tab closes, the tab that opened it is active again.
/// It needs an engine
/// session that implements <see cref="IBrowserSession"/>, such as
/// <see cref="WebEngineAdapter"/>; on any other engine each member fails with
/// <c>UNSUPPORTED_CAPABILITY</c>.
/// </summary>
internal sealed class Browser
{
    // An init script argument is page source, so a Secret anywhere in it is refused.
    // Names and nulls are kept as written, as JSON.stringify and EvaluateAsync keep them.
    private static readonly JsonSerializerOptions InitScriptArgumentOptions = new()
    {
        Encoder = LoneSurrogateJavaScriptEncoder.Escaping,
        Converters =
        {
            new SecretRefusal(),
            new LoneSurrogateJsonElementConverter(),
            new LoneSurrogateJsonNodeConverter(),
        },
    };

    private readonly IBrowserSession? _session;
    private readonly string _platform;
    private readonly string? _baseUrl;
    private readonly string _projectRoot;
    private TimeSpan _actionTimeout;
    private TimeSpan _assertionTimeout;
    private TimeSpan? _lifecycleTimeout;
    private readonly Func<CancellationToken> _token;
    private Func<(BrowserName Name, string Version)>? _identity;
    private readonly Action _verified;
    private readonly List<(NormalizedRoutePattern Pattern, Func<IBrowserRoute, Task> Handler)> _routes = [];

    /// <summary>The engine's session this runs over, which <see cref="WebEngineAdapter.SurfaceOf(object)"/> reads.</summary>
    internal IBrowserSession? Session => _session;

    internal Browser(
        IBrowserSession? session,
        string platform,
        string? baseUrl,
        string projectRoot,
        TimeSpan actionTimeout,
        TimeSpan assertionTimeout,
        Func<CancellationToken> token,
        Action verified,
        SoftFailures softFailures
    )
    {
        _session = session;
        _platform = platform;
        _baseUrl = baseUrl;
        _projectRoot = projectRoot;
        _actionTimeout = actionTimeout;
        _assertionTimeout = assertionTimeout;
        _token = token;
        _verified = verified;
        SoftFailures = softFailures;
        Keyboard = new BrowserKeyboard(this);
        Mouse = new BrowserMouse(this);
        Clock = new BrowserClock(this);
    }

    /// <summary>One handle per tab, so the same tab is the same object for the attempt.</summary>
    /// <summary>
    /// The browser the attempt drives, as the driver names it: the <c>WebEngineOptions.BrowserName</c> value, and
    /// <see cref="BrowserName.Chromium"/> for every browser the engine attaches to over CDP (<c>Connect</c>, a provider), whatever it is.
    /// It touches no page and takes no timeout. A browser kept past its attempt fails with <c>INVALID_STATE</c>.
    /// </summary>
    public BrowserName Name => Identity().Name;

    /// <summary>
    /// The version the running browser reports, such as <c>159.0.8154.6</c>: for an attached or hosted one, what its CDP endpoint reports.
    /// The target's <c>UserAgent</c> does not change it. A browser kept past its attempt fails with <c>INVALID_STATE</c>.
    /// </summary>
    public string Version => Identity().Version;

    /// <summary>Viewport-level keyboard, for whatever has focus.</summary>
    public BrowserKeyboard Keyboard { get; }

    /// <summary>Direct pointer input from test code, independent of agent observations.</summary>
    public BrowserMouse Mouse { get; }

    /// <summary>
    /// Controls time in the attempt's pages, as Playwright's <c>page.clock</c> does: <c>Date</c>, timers, and <c>requestAnimationFrame</c>
    /// in every tab and frame, the ones the app opens included. It covers the whole browser, survives navigation, <c>App.RestartAsync</c>,
    /// and <c>Context.Storage.ClearAsync</c>, and ends with the attempt.
    /// </summary>
    public BrowserClock Clock { get; }

    internal SoftFailures SoftFailures { get; }

    /// <summary>Replaces the secrets the attempt knows in text a failure quotes from the page; the text as it is for a browser outside a session.</summary>
    internal Func<string, string> Redact { get; set; } = static text => text;

    internal TimeSpan AssertionTimeout => _assertionTimeout;

    /// <summary>Moves the default timeouts of the operations that start from now on (upstream's <c>fixtureContext</c> timeouts, read as getters).</summary>
    internal void SetDefaultTimeouts(TimeSpan action, TimeSpan assertion, TimeSpan lifecycle)
    {
        _actionTimeout = action;
        _assertionTimeout = assertion;
        _lifecycleTimeout = lifecycle;
    }

    /// <summary>The default timeout of an app open, restart, or link open, when a program set one; null in a run.</summary>
    internal TimeSpan? LifecycleTimeout => _lifecycleTimeout;

    /// <summary>The test's timeout, which bounds an app open, restart, or link open until a program sets a default timeout (upstream's <c>config.timeout</c>).</summary>
    internal TimeSpan DefaultLifecycleTimeout { get; set; } = E2EDefaults.TestTimeout;

    /// <summary>What bounds an app open, restart, or link open (upstream's <c>lifecycleMs</c>).</summary>
    internal TimeSpan LifecycleBudget() => _lifecycleTimeout ?? DefaultLifecycleTimeout;

    /// <summary>The deadline of the running phase, which a call with <c>Timeout = TimeSpan.Zero</c> waits for; null when nothing bounds the test.</summary>
    internal Deadline? BudgetDeadline { get; set; }

    /// <summary>The budget of a call on its own <paramref name="timeout"/>, the action timeout by default (upstream's <c>context.operation(stepTimeout(timeout, api))</c>); zero is what is left of the test.</summary>
    private TimeSpan StepBudget(TimeSpan? timeout, string api) =>
        Time.StepBudget(timeout, api, _actionTimeout, BudgetDeadline, TimeProvider.System);

    /// <summary>The budget an app call on <paramref name="api"/> has when no timeout is given: the action timeout, bounded by what is left of the test (upstream's <c>context.operation(stepTimeout(undefined, api))</c>).</summary>
    internal TimeSpan OperationBudget(string api) => StepBudget(null, api);

    internal string? BaseUrl => _baseUrl;

    /// <summary>The base URL a relative pattern resolves against, read only when a pattern needs one (upstream's <c>baseHref</c>).</summary>
    /// <exception cref="TestException"><c>APP_URL_REQUIRED</c>: the test declares no base URL.</exception>
    internal string BaseHref() =>
        string.IsNullOrWhiteSpace(_baseUrl)
            ? throw new TestException("APP_URL_REQUIRED", "this target has no app.url")
            : _baseUrl;

    internal void NotifyVerified() => _verified();

    /// <summary>The attempt's step timeline; null for a browser outside a session, whose calls then run unrecorded.</summary>
    internal StepRecorder? Steps { get; set; }

    /// <summary>
    /// The engine step builder the calls record through, on a contract-v2 web handle (upstream's <c>createChromiumBrowser(surface, step)</c>);
    /// null on the in-tree engine, whose calls record through <see cref="Steps"/>.
    /// </summary>
    internal EngineStepFactory? StepFactory { get; set; }

    /// <summary>The scale a <c>context.setViewport</c> step records its viewport with, on a contract-v2 web handle.</summary>
    internal double DeviceScaleFactor { get; set; } = 1;

    /// <summary>
    /// The failures the engine reported as <c>error</c> events that no step threw yet. Null for a browser outside a session. Upstream wraps
    /// every extend step in the session's pending tracker (<c>pendingFirst</c>, <c>withScreenSteps</c>); the port's browser steps do not run in
    /// core yet (#3655), so each throws them here.
    /// </summary>
    internal PendingErrors? Pending { get; set; }

    /// <summary>
    /// Runs one call that touches the app as a recorded step of the attempt. The step maps the engine error the call throws (upstream's
    /// fixture runtime); a browser outside a session runs the call as it is, like the bare surface upstream's engine tests call.
    /// </summary>
    internal Task RunStepAsync(
        StepKind kind,
        string api,
        string label,
        Func<Task> body,
        bool verifies = false,
        EngineStepViewport? viewport = null
    ) =>
        Steps is null
            ? body()
            : RunStepAsync(
                kind,
                api,
                label,
                async () =>
                {
                    await body().ConfigureAwait(false);
                    return true;
                },
                verifies,
                viewport
            );

    /// <summary>Runs one call that touches the app and returns a value as a recorded step of the attempt, or as it is without a timeline.</summary>
    internal Task<T> RunStepAsync<T>(
        StepKind kind,
        string api,
        string label,
        Func<Task<T>> body,
        bool verifies = false,
        EngineStepViewport? viewport = null
    )
    {
        if (Steps is null)
        {
            return body();
        }

        if (StepFactory is not { } factory)
        {
            return Steps.RunAsync(
                kind,
                api,
                label,
                () => FixtureRecording.Translated(api, label, () => PendingFirstAsync(body, verifies)),
                new StepRunOptions { Verifies = verifies }
            );
        }

        // No budget of the step's own: each call keeps the bounds it has without the factory.
        var options = new EngineStepOptions
        {
            Name = api,
            Assertion = kind == StepKind.Assertion,
            Label = _ => label,
            Viewport = _ => viewport,
            Timeout = _ => EngineStepBudget.None,
            Verifies = verifies,
        };
        return factory.Step(options, _ => PendingFirstAsync(body, verifies))();
    }

    /// <summary>
    /// Throws the failure the engine reported before the step starts, in place of the step's own failure (one reported while it ran is its
    /// cause), and, in a step that verifies, in place of a result that matched while the app failed. Upstream's <c>pendingFirst</c>.
    /// </summary>
    private async Task<T> PendingFirstAsync<T>(Func<Task<T>> body, bool verifies)
    {
        if (Pending is not { } pending)
        {
            return await body().ConfigureAwait(false);
        }

        pending.ThrowFirst();
        T result;
        try
        {
            result = await body().ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            pending.ThrowOver(cause, _token());
            throw;
        }

        if (verifies && !_token().IsCancellationRequested)
        {
            pending.ThrowFirst();
        }

        return result;
    }

    /// <summary>Tells the attempt that an assertion failed on the app. Nothing outside a session listens.</summary>
    internal Action Failed { get; set; } = static () => { };

    internal void NotifyFailed() => Failed();

    /// <summary>Keeps a file the fixture wrote as an artifact of the running step (upstream's <c>attachArtifact</c>). Nothing outside a session keeps it.</summary>
    internal Action<string, string> Attach { get; set; } = static (_, _) => { };

    /// <summary>
    /// Navigates to <paramref name="url"/>, resolved against the base URL like <c>App.OpenAsync</c>,
    /// and waits for <see cref="GotoOptions.WaitUntil"/> within <see cref="GotoOptions.Timeout"/>.
    /// </summary>
    public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        return RunStepAsync(StepKind.Resource, "context.goto", url, () =>
        {
            var budget = StepBudget(options?.Timeout, "context.goto");
            var resolved = Routes.Resolve(_baseUrl, url);
            return AppNotOpen.GuardAsync(() =>
                Require("goto")
                    .GotoAsync(resolved, options?.WaitUntil ?? GotoWaitUntil.Load, budget, Token(cancellationToken))
            );
        });
    }

    /// <summary>Reloads the current document.</summary>
    public Task ReloadAsync(CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Resource, "context.reload", "", () =>
            AppNotOpen.GuardAsync(() => Require("reload").ReloadAsync(Token(cancellationToken)))
        );

    /// <summary>Navigates the history back once.</summary>
    public Task BackAsync(CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Resource, "context.back", "", () =>
            AppNotOpen.GuardAsync(() => Require("back").BackAsync(Token(cancellationToken)))
        );

    /// <summary>Navigates the history forward once.</summary>
    public Task ForwardAsync(CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Resource, "context.forward", "", () =>
            AppNotOpen.GuardAsync(() => Require("forward").ForwardAsync(Token(cancellationToken)))
        );

    /// <summary>Returns the current URL.</summary>
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Resource, "context.url", "", () => ReadUrlAsync(cancellationToken));

    /// <summary>The URL read the <c>expect(browser)</c> matchers poll with, which records no step of its own (upstream's <c>currentUrl</c>).</summary>
    internal Task<string> ReadUrlAsync(CancellationToken cancellationToken) =>
        AppNotOpen.GuardAsync(() => Require("url").GetUrlAsync(Token(cancellationToken)));

    /// <summary>The title read the <c>expect(browser)</c> matchers poll with, which records no step of its own (upstream's <c>currentTitle</c>).</summary>
    internal Task<string> ReadTitleAsync(CancellationToken cancellationToken) =>
        AppNotOpen.GuardAsync(() => Require("title").GetTitleAsync(Token(cancellationToken)));

    /// <summary>Returns the current title. A page that does not answer within the action timeout fails with <c>OPERATION_TIMEOUT</c>.</summary>
    public Task<string> TitleAsync(CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Resource, "context.title", "", () => ReadTitleAsync(cancellationToken));

    /// <summary>
    /// Waits until the current URL matches <paramref name="url"/>, read as a URL glob: <c>*</c> matches within one path segment, <c>**</c>
    /// crosses <c>/</c>, <c>{a,b}</c> matches either, <c>\</c> escapes the next character, and <c>?</c> is a literal. A relative glob resolves
    /// against the base URL, a string with no wildcard matches the one URL it resolves to, and the empty string matches any URL.
    /// Unlike <see cref="BrowserExpect.ToHaveURLAsync(string, bool?, TimeSpan?, CancellationToken)"/>, which compares a string exactly.
    /// The default timeout is the assertion timeout; zero waits for the test timeout.
    /// </summary>
    public Task WaitForURLAsync(string url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        return RunStepAsync(
            StepKind.Resource,
            "context.waitForURL",
            Routes.PatternLabel(url),
            () =>
            {
                Require("waitForURL");
                return new BrowserExpect(this, negated: false).WaitForUrlAsync(url, timeout, cancellationToken);
            },
            verifies: true
        );
    }

    /// <summary>Waits until the current URL matches <paramref name="pattern"/>. The default timeout is the assertion timeout; zero waits for the test timeout.</summary>
    public Task WaitForURLAsync(Regex pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return RunStepAsync(
            StepKind.Resource,
            "context.waitForURL",
            Routes.PatternLabel(pattern),
            () =>
            {
                Require("waitForURL");
                return new BrowserExpect(this, negated: false).WaitForUrlAsync(pattern, timeout, cancellationToken);
            },
            verifies: true
        );
    }

    /// <summary>
    /// Creates a web-only locator from a CSS or XPath selector, for a control with no accessible name. Same polling and strictness as any
    /// locator. A selector that captures with <c>*</c> before its last part (<c>*css=article &gt;&gt; text=Hello</c>) is refused with
    /// <c>INVALID_LOCATOR</c> when the locator resolves: narrow with <see cref="Locator.Filter(Locator)"/> instead. Upstream's <c>browser.locator</c>.
    /// </summary>
    /// <remarks>
    /// With <see cref="BrowserLocatorOptions.Within"/> the selector runs from each element that locator matches, like Playwright's
    /// <c>within.locator(selector)</c>, and inside its frame. The locator matches every element it reaches from any of them, each one time,
    /// in Playwright's order: the matches under the first <c>Within</c> match, then the new ones under the next. A position in the selector
    /// (<c>&gt;&gt; nth=0</c>) applies to those combined matches, not to each <c>Within</c> match. A leading <c>//</c>, <c>:scope</c>, and
    /// <c>xpath=..</c> start at that element. Under a <c>Within</c> inside a closed shadow root, a <c>:scope</c> combinator on the
    /// root's direct child matches nothing: use <c>li</c> or <c>xpath=./li</c> there. A <c>GetByDisplayValue</c>
    /// locator as <c>Within</c> is <c>UNSUPPORTED_CAPABILITY</c> when the locator resolves.
    /// </remarks>
    /// <param name="selector">A CSS or XPath selector.</param>
    /// <param name="options">Scopes the selector inside another locator.</param>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: <paramref name="selector"/> is empty, or <see cref="BrowserLocatorOptions.Within"/> belongs to another target's screen or another engine session.</exception>
    public Locator Locator(string selector, BrowserLocatorOptions? options = null)
    {
        var chosen = FrameScreen.RequireSelector("context.locator", selector);
        Require("locator");
        var fixture = Fixture();
        var within = options?.Within;
        return fixture.Locator(
            WebLocators.SelectorNode(
                chosen,
                within is null ? null : fixture.ExpressionOf("context.locator({ within })", within)
            )
        );
    }

    /// <summary>
    /// Creates a screen query scope inside one iframe: every <see cref="Screen"/> query answers from inside the frame. The frame is the
    /// one element <paramref name="selector"/> names; none yet is polled for by an action, and answers no match to a read. Upstream's
    /// <c>browser.frameLocator</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: <paramref name="selector"/> is empty.</exception>
    public FrameScreen FrameLocator(string selector)
    {
        var chosen = FrameScreen.RequireSelector("context.frameLocator", selector);
        Require("frameLocator");
        return new FrameScreen(Fixture().Root, [chosen]);
    }

    /// <summary>The attempt's engine fixture context, which mints this browser's locators. Set once the attempt's screen exists.</summary>
    internal EngineFixtureContext? Context { get; set; }

    private EngineFixtureContext Fixture() =>
        Context
        ?? throw new InvalidOperationException(
            "This browser belongs to no attempt, so it has no screen to resolve locators on."
        );

    /// <summary>
    /// Evaluates trusted test code in the page: an expression, or a function
    /// source that is called. The result must be plain JSON, <c>null</c> when the code returns nothing, and is deserialized to
    /// <typeparamref name="T"/>. A class instance, such as a <c>DOMRect</c> or an element, fails with <c>INVALID_ARGUMENT</c>: return
    /// <c>rect.toJSON()</c> or the fields you need. An object the result reaches more than once deserializes as equal, separate copies.
    /// A result of more than 268,435,456 values fails with <c>INVALID_ARGUMENT</c>, and so does one that holds a shared object and,
    /// written out at each place, takes more than 536,870,912 bytes of JSON or 67,108,864 tokens (values, keys, and closing
    /// brackets). A result that nests deeper than 512 levels is read without a depth limit when the target is a
    /// <c>JsonElement</c>, <c>object</c>, or <c>JsonNode</c>; a typed target is bounded at 512 levels, so a result nested
    /// deeper fails with <c>EVALUATE_FAILED</c>. A throwing script fails with <c>EVALUATE_FAILED</c>, and so does a page that replaced
    /// a JavaScript built-in (such as <c>Map</c>) that the engine's in-page code needs. A script that does not finish within the action
    /// timeout fails with <c>OPERATION_TIMEOUT</c>.
    /// </summary>
    public Task<T?> EvaluateAsync<T>(string expression, CancellationToken cancellationToken = default) =>
        EvaluateCoreAsync<T>(expression, null, hasArg: false, cancellationToken);

    /// <summary>Evaluates a function source in the page with one JSON-safe argument.</summary>
    public Task<T?> EvaluateAsync<T>(string expression, object? arg, CancellationToken cancellationToken = default) =>
        EvaluateCoreAsync<T>(expression, arg, hasArg: true, cancellationToken);

    /// <summary>
    /// Waits for a response whose complete URL matches the glob <paramref name="pattern"/>, in Playwright's URL glob grammar:
    /// <c>*</c> matches within one path segment, <c>**</c> crosses <c>/</c>, <c>{a,b}</c> matches either, and <c>\</c> escapes the
    /// next character. <c>?</c> is a literal, so a query string reads as written, and a string with no wildcard matches that URL
    /// exactly. A relative glob resolves against the base URL, and a character the browser percent-encodes in a URL (non-ASCII text,
    /// a space, <c>"</c>, <c>&lt;</c>, <c>&gt;</c>) matches written as itself. A glob that nests a <c>{</c> or leaves one unmatched is
    /// <c>INVALID_ARGUMENT</c>. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.
    /// </summary>
    public Task<PageResponse> WaitForResponseAsync(
        string pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return WaitForResponseCoreAsync(pattern, timeout, cancellationToken);
    }

    /// <summary>Waits for a response whose URL matches <paramref name="pattern"/>. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.</summary>
    public Task<PageResponse> WaitForResponseAsync(
        Regex pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return WaitForResponseCoreAsync(pattern, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for a response to a request of one HTTP method whose URL matches. The method is case-insensitive, and the URL keeps the glob
    /// or <see cref="Regex"/> grammar of the plain overloads. The timeout bounds the match only, and defaults to the action timeout; zero
    /// waits for the test timeout.
    /// </summary>
    public Task<PageResponse> WaitForResponseAsync(
        RouteMatcher pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return WaitForResponseCoreAsync(pattern, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for a response in any tab that <paramref name="predicate"/> accepts. The predicate runs per response until one
    /// returns <c>true</c>; throwing fails the wait with the predicate's own error. The timeout bounds the match only, and defaults to
    /// the action timeout; zero waits for the test timeout. A body read inside the predicate is bounded by the wait, not by the action
    /// timeout, and a read of a response the wait passed over that is still running when the wait ends fails with <c>CANCELLED</c>.
    /// </summary>
    public Task<PageResponse> WaitForResponseAsync(
        Func<PageResponse, bool> predicate,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return WaitForResponseCoreAsync(predicate, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for a response in any tab that an asynchronous <paramref name="predicate"/> accepts. The predicate runs per response until
    /// one resolves to <c>true</c>; throwing fails the wait with the predicate's own error. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.
    /// </summary>
    public Task<PageResponse> WaitForResponseAsync(
        Func<PageResponse, Task<bool>> predicate,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return WaitForResponseCoreAsync(predicate, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for a request in any tab whose complete URL matches the glob <paramref name="pattern"/>, and resolves when the page
    /// sends it, before any response arrives. The glob grammar is the one of <see cref="WaitForResponseAsync(string, TimeSpan?, CancellationToken)"/>.
    /// The timeout bounds the match, and defaults to the action timeout; zero waits for the test timeout.
    /// </summary>
    public Task<WebRequest> WaitForRequestAsync(
        string pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return WaitForRequestCoreAsync(pattern, timeout, cancellationToken);
    }

    /// <summary>Waits for a request in any tab whose URL matches <paramref name="pattern"/>, before any response arrives. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.</summary>
    public Task<WebRequest> WaitForRequestAsync(
        Regex pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return WaitForRequestCoreAsync(pattern, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for a request in any tab of one HTTP method whose URL matches, before any response arrives. The method is case-insensitive,
    /// and the URL keeps the glob or <see cref="Regex"/> grammar of the plain overloads. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.
    /// </summary>
    public Task<WebRequest> WaitForRequestAsync(
        RouteMatcher pattern,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return WaitForRequestCoreAsync(pattern, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for a request in any tab that <paramref name="predicate"/> accepts, before any response arrives. The predicate runs per
    /// request until one returns <c>true</c>; throwing fails the wait with the predicate's own error. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.
    /// </summary>
    public Task<WebRequest> WaitForRequestAsync(
        Func<WebRequest, bool> predicate,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return WaitForRequestCoreAsync(predicate, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for a request in any tab that an asynchronous <paramref name="predicate"/> accepts, before any response arrives. The
    /// predicate runs per request until one resolves to <c>true</c>; throwing fails the wait with the predicate's own error.
    /// The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.
    /// </summary>
    public Task<WebRequest> WaitForRequestAsync(
        Func<WebRequest, Task<bool>> predicate,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return WaitForRequestCoreAsync(predicate, timeout, cancellationToken);
    }

    /// <summary>
    /// Records every matching request the attempt's pages send from now until the tracker is stopped, so a test can act first and wait
    /// or count afterwards. It covers every tab, and survives navigation, restart, and reset. Service worker fetches are left out.
    /// A tracker records up to 2,000 requests: further matches are counted but not recorded, so a later wait can fail.
    /// <see cref="RequestTracker.Clear"/> starts a new history.
    /// </summary>
    public Task<RequestTracker> TrackRequestsAsync(
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    ) => TrackRequestsCoreAsync(null, options, cancellationToken);

    /// <inheritdoc cref="TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)"/>
    public Task<RequestTracker> TrackRequestsAsync(
        string pattern,
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return TrackRequestsCoreAsync(pattern, options, cancellationToken);
    }

    /// <inheritdoc cref="TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)"/>
    public Task<RequestTracker> TrackRequestsAsync(
        Regex pattern,
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return TrackRequestsCoreAsync(pattern, options, cancellationToken);
    }

    /// <inheritdoc cref="TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)"/>
    public Task<RequestTracker> TrackRequestsAsync(
        RouteMatcher pattern,
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return TrackRequestsCoreAsync(pattern, options, cancellationToken);
    }

    /// <inheritdoc cref="TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)"/>
    public Task<RequestTracker> TrackRequestsAsync(
        Func<WebRequest, bool> filter,
        TrackRequestsOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(filter);
        return TrackRequestsCoreAsync(filter, options, cancellationToken);
    }

    /// <summary>
    /// Adds a network route for the rest of the attempt, matching a complete URL with
    /// the glob <paramref name="pattern"/> that <see cref="WaitForResponseAsync(string, TimeSpan?, CancellationToken)"/>
    /// takes. The route registered last runs first. <paramref name="handler"/> must take
    /// exactly one decision on the <see cref="WebRoute"/>. A handler that takes none,
    /// takes two, or throws fails the next step with that error, and an undecided
    /// request is aborted. A step the handler made fail, such as the <c>GotoAsync</c> whose
    /// request it left aborted, fails with the handler's error. A <c>GotoAsync</c> whose
    /// request a handler aborted on purpose fails with <c>ACTION_FAILED</c>.
    /// </summary>
    public Task RouteAsync(
        string pattern,
        Func<WebRoute, Task> handler,
        CancellationToken cancellationToken = default
    ) => RouteAsync(pattern, handler, null, cancellationToken);

    /// <summary>
    /// Adds a network route limited by <paramref name="options"/>: <see cref="RouteOptions.Times"/> answers only the first requests that
    /// match. See <see cref="RouteAsync(string, Func{WebRoute, Task}, CancellationToken)"/>.
    /// </summary>
    public Task RouteAsync(
        string pattern,
        Func<WebRoute, Task> handler,
        RouteOptions? options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return RouteCoreAsync(pattern, handler, options, cancellationToken);
    }

    /// <summary>Adds a network route for the URLs <paramref name="pattern"/> matches. See <see cref="RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)"/>.</summary>
    public Task RouteAsync(
        Regex pattern,
        Func<WebRoute, Task> handler,
        CancellationToken cancellationToken = default
    ) => RouteAsync(pattern, handler, null, cancellationToken);

    /// <inheritdoc cref="RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)" />
    public Task RouteAsync(
        Regex pattern,
        Func<WebRoute, Task> handler,
        RouteOptions? options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return RouteCoreAsync(pattern, handler, options, cancellationToken);
    }

    /// <summary>
    /// Adds a network route narrowed to one HTTP method. The method is case-insensitive and matches exactly that method: <c>GET</c> does
    /// not answer <c>HEAD</c>. A request of another method steps aside for the routes registered before this one, and then for the
    /// network, as if the URL had not matched. See <see cref="RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)"/>.
    /// </summary>
    public Task RouteAsync(
        RouteMatcher pattern,
        Func<WebRoute, Task> handler,
        CancellationToken cancellationToken = default
    ) => RouteAsync(pattern, handler, null, cancellationToken);

    /// <inheritdoc cref="RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)" />
    public Task RouteAsync(
        RouteMatcher pattern,
        Func<WebRoute, Task> handler,
        RouteOptions? options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return RouteCoreAsync(pattern, handler, options, cancellationToken);
    }

    /// <summary>Removes every route added with the same glob.</summary>
    public Task UnrouteAsync(string pattern, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return UnrouteCoreAsync(pattern, cancellationToken);
    }

    /// <summary>Removes every route added with a regex of the same source and options.</summary>
    public Task UnrouteAsync(Regex pattern, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return UnrouteCoreAsync(pattern, cancellationToken);
    }

    /// <summary>
    /// Removes every route added with the same method (case-insensitive) and the same glob, or the same regex source and options. It does
    /// not URL-match registered routes, so a plain URL pattern leaves a method-narrowed route in place.
    /// </summary>
    public Task UnrouteAsync(RouteMatcher pattern, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return UnrouteCoreAsync(pattern, cancellationToken);
    }

    /// <summary>Removes every route added through this browser. The configured headers stay.</summary>
    public Task UnrouteAllAsync(CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Resource, "context.unrouteAll", "", () =>
            RemoveRoutesAsync("unrouteAll", _ => true, cancellationToken)
        );

    /// <summary>
    /// Adds JavaScript source every document runs before the page's own, in
    /// every tab and frame, from the next navigation on, for the rest of the attempt.
    /// </summary>
    public Task AddInitScriptAsync(string script, CancellationToken cancellationToken = default) =>
        AddInitScriptAsync(WebInitScript.FromSource(script), cancellationToken);

    /// <summary>
    /// Adds an init script: source, a file of it (<see cref="WebInitScript.FromPath"/>),
    /// or a function the page calls with no argument (<see cref="WebInitScript.FromFunction"/>).
    /// </summary>
    public Task AddInitScriptAsync(WebInitScript script, CancellationToken cancellationToken = default) =>
        AddInitScriptCoreAsync(script, null, hasArg: false, cancellationToken);

    /// <summary>
    /// Adds an init script function (<see cref="WebInitScript.FromFunction"/>) the
    /// page calls with one JSON-safe argument. Only a function takes an argument.
    /// </summary>
    public Task AddInitScriptAsync(WebInitScript script, object? arg, CancellationToken cancellationToken = default) =>
        AddInitScriptCoreAsync(script, arg, hasArg: true, cancellationToken);

    /// <summary>Returns every cookie of the browser.</summary>
    public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(CancellationToken cancellationToken = default) =>
        CookiesAsync((IReadOnlyList<string>?)null, cancellationToken);

    /// <summary>
    /// Returns only the cookies a request to <paramref name="url"/> would carry, matched by domain, path, and <c>Secure</c>
    /// (a <c>Secure</c> cookie matches <c>https</c> URLs, and <c>http</c> ones on a loopback host such as <c>localhost</c>).
    /// A relative URL resolves against the base URL, as <see cref="GotoAsync(string, GotoOptions?, CancellationToken)"/> resolves it.
    /// Throws <c>POLICY_DENIED</c> for an unparseable URL or one that is not <c>http(s)</c>, and <c>APP_URL_REQUIRED</c> for a
    /// relative URL when the test declares no base URL.
    /// </summary>
    public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(string url, CancellationToken cancellationToken = default) =>
        CookiesAsync([url], cancellationToken);

    /// <summary>
    /// Returns every cookie of the browser when <paramref name="urls"/> is null, or only the cookies a request to any of the
    /// URLs would carry. An empty list returns no cookies. A null entry is <c>INVALID_ARGUMENT</c>.
    /// The URL rules are those of <see cref="CookiesAsync(string, CancellationToken)"/>.
    /// </summary>
    public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(
        IReadOnlyList<string>? urls,
        CancellationToken cancellationToken = default
    )
    {
        var targets = ResolveCookieUrls(urls);
        return RunStepAsync(StepKind.Resource, "context.cookies", CookieUrlsLabel(urls), () =>
            Require("cookies").GetCookiesAsync(targets, Token(cancellationToken))
        );
    }

    /// <summary>
    /// Sets cookies. Each target URL, or the origin a domain cookie is sent to, must pass the URL rule. A relative url resolves against the base URL.
    /// A cookie URL that does not parse, or uses a scheme other than <c>http:</c> or <c>https:</c> (<c>about:blank</c> included),
    /// is <c>POLICY_DENIED</c>. A malformed cookie, and on Chromium <c>SameSite</c> <c>None</c> without an effective <c>Secure</c>,
    /// is <c>INVALID_ARGUMENT</c>, and then nothing is set.
    /// </summary>
    public Task SetCookiesAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken = default)
    {
        return RunStepAsync(StepKind.Resource, "context.setCookies", "", () =>
            SetCookiesStepAsync(cookies, cancellationToken)
        );
    }

    /// <summary>
    /// Removes the cookies matching every filter in <paramref name="options"/>. A string matches a field exactly and a regular expression
    /// matches its text (as a .NET regular expression on Chromium; on Firefox and WebKit
    /// Playwright hands the source to the browser, which runs it as JavaScript). With no options it removes every cookie, HttpOnly ones included. Local and session storage stay.
    /// </summary>
    public Task ClearCookiesAsync(CookieFilter? options = null, CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Resource, "context.clearCookies", "", () =>
            Require("clearCookies").ClearCookiesAsync(options, Token(cancellationToken))
        );

    /// <summary>Upstream's <c>resolveCookieUrl</c>: resolves a cookie URL under the harness's URL rule; only http(s) holds cookies.</summary>
    private string ResolveCookieUrl(string url)
    {
        var target = Routes.Resolve(_baseUrl, url);
        if (
            !target.StartsWith("http:", StringComparison.Ordinal)
            && !target.StartsWith("https:", StringComparison.Ordinal)
        )
        {
            throw new TestException("POLICY_DENIED", "cookie URL must be http(s): " + target);
        }

        // Uri takes URLs the WHATWG parser refuses (https://example.123/), and drops an IPv6 zone ID, so the URL as written
        // is checked too. Upstream's resolveUrl is that parser.
        if (WhatwgUrl.Parse(url, _baseUrl) is not { } written || !WhatwgUrl.CanParse(target))
        {
            throw new TestException("POLICY_DENIED", "malformed URL: " + url);
        }

        // The WHATWG serialization, as upstream's: Uri decodes /%61pi to /api, which is another cookie path.
        return written.Href;
    }

    /// <summary>Upstream's <c>resolveCookieUrls</c>: the absolute URLs <c>browser.cookies</c> filters by, or null for no filter.</summary>
    private string[]? ResolveCookieUrls(IReadOnlyList<string>? urls) =>
        urls
            ?.Select(url =>
                ResolveCookieUrl(
                    url
                        ?? throw new TestException(
                            "INVALID_ARGUMENT",
                            "context.cookies takes a URL or a list of URLs, got null"
                        )
                )
            )
            .ToArray();

    /// <summary>Upstream's <c>cookieUrlsLabel</c>: the step label of a <c>browser.cookies</c> call, the URLs as the test wrote them.</summary>
    private static string CookieUrlsLabel(IReadOnlyList<string>? urls) =>
        urls is null ? "" : string.Join(", ", urls.Where(url => url is not null));

    private Task SetCookiesStepAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken)
    {
        var session = Require("setCookies");
        Cookies.ValidateCookies(cookies);
        var scheme = _baseUrl is null ? "http" : new Uri(_baseUrl).Scheme;
        var resolved = new List<BrowserCookie>(cookies.Count);
        foreach (var cookie in cookies)
        {
            // A url cookie is set on the URL the rule resolved, so a relative one
            // lands on the base URL the way OpenAsync would. The rule admits
            // about:blank for navigation, which holds no cookie.
            var target = ResolveCookieUrl(cookie.Url ?? scheme + "://" + cookie.Domain!.TrimStart('.'));

            resolved.Add(cookie.Url is null ? cookie : cookie with { Url = target });
        }

        return session.SetCookiesAsync(resolved, Token(cancellationToken));
    }

    /// <summary>
    /// Sets the viewport size for the rest of the attempt. A negative side fails with <c>INVALID_ARGUMENT</c>, and a size the
    /// browser rejects leaves the one before.
    /// </summary>
    public Task SetViewportAsync(int width, int height, CancellationToken cancellationToken = default)
    {
        // The engine refuses a negative size inside the step. A zero leaves that axis to the browser, and records no viewport.
        return RunStepAsync(
            StepKind.Resource,
            "context.setViewport",
            "",
            () => Require("setViewport").SetViewportAsync(width, height, Token(cancellationToken)),
            viewport: StepFactory is null || width <= 0 || height <= 0
                ? null
                : new EngineStepViewport(width, height, DeviceScaleFactor)
        );
    }

    /// <summary>
    /// Emulates CSS media features on every open tab and every tab opened after them, the app's own included,
    /// for the rest of the attempt, through <c>App.RestartAsync</c> and <c>Context.Storage.ClearAsync</c>: the page's
    /// <c>@media</c> rules and <c>matchMedia</c> both read them. A feature left out keeps its value. It works
    /// before the first navigation, so the page loads with them.
    /// </summary>
    public Task EmulateMediaAsync(WebMedia media, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(media);
        return RunStepAsync(StepKind.Resource, "context.emulateMedia", media.Label(), () =>
        {
            if (WebMedia.Problem(name => "context.emulateMedia({ " + name + " })", media) is { } problem)
            {
                throw new TestException("INVALID_ARGUMENT", problem);
            }

            return Require("emulateMedia").EmulateMediaAsync(media, Token(cancellationToken));
        });
    }

    /// <summary>
    /// Takes the browser offline or back online for the rest of the attempt: every tab, every tab opened after, and the
    /// page's service workers. Offline, a request that reaches the network fails as it does with no connection, and
    /// <c>navigator.onLine</c> is <c>false</c>. A service worker can still answer from its cache. Every attempt starts online.
    /// </summary>
    public Task SetNetworkAsync(WebNetworkState state, CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Resource, "context.setNetwork", NetworkLabel(state), () =>
        {
            if (state is not (WebNetworkState.Online or WebNetworkState.Offline))
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "context.setNetwork takes Online or Offline, got "
                        + ((int)state).ToString(System.Globalization.CultureInfo.InvariantCulture)
                );
            }

            return Require("setNetwork").SetOfflineAsync(state == WebNetworkState.Offline, Token(cancellationToken));
        });

    /// <summary>Upstream's <c>String(state)</c> for the step label; a value outside the enum reads as its number.</summary>
    private static string NetworkLabel(WebNetworkState state) =>
        state switch
        {
            WebNetworkState.Online => "online",
            WebNetworkState.Offline => "offline",
            _ => ((int)state).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

    /// <summary>
    /// Registers a handler for native dialogs, of every tab, for the rest of the attempt, and returns its unsubscribe. The newest
    /// registration answers. A dialog with no handler fails the next step and is dismissed; a handler that returns without calling
    /// <see cref="Dialog.AcceptAsync"/> or <see cref="Dialog.DismissAsync"/>, or throws, fails the next step with that error, and its
    /// dialog is dismissed. Pass <see cref="DialogHandler.Accept"/> or <see cref="DialogHandler.Dismiss"/> to answer them all alike.
    /// </summary>
    public async Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Action unsubscribe = static () => { };
        await RunStepAsync(StepKind.Resource, "context.onDialog", "", async () =>
                unsubscribe = await Require("onDialog")
                    .OnDialogAsync(handler, Token(cancellationToken))
                    .ConfigureAwait(false)
            )
            .ConfigureAwait(false);
        return () =>
        {
            unsubscribe();
            return Task.CompletedTask;
        };
    }

    /// <summary>Registers a handler that runs <paramref name="handler"/> for each dialog. See <see cref="OnDialogAsync(DialogHandler, CancellationToken)"/>.</summary>
    public Task<Func<Task>> OnDialogAsync(Func<Dialog, Task> handler, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return OnDialogAsync((DialogHandler)handler, cancellationToken);
    }

    /// <summary>
    /// Runs <paramref name="trigger"/> and waits for the download it starts, within <paramref name="timeout"/> (the action timeout by
    /// default; zero waits for the test timeout). The returned file is the test's own (<see cref="BrowserDownload.Path"/> is its absolute path) and is deleted when the test's context closes; the engine reports the finished download to the attempt, which keeps its own copy as a <c>downloads/NNN.ext</c> artifact of this step. The copy of a text download
    /// (<c>text/*</c> or <c>application/json</c>) is scanned against the session's secrets before it is written when the session holds any, and the report
    /// labels it <c>complete</c>; any other download stays as the app served it, <c>incomplete</c>. A trigger that
    /// throws fails the call with its own error, and one that starts no download fails with <c>ACTION_FAILED</c>, naming the wait and
    /// how long the trigger took.
    /// </summary>
    public async Task<BrowserDownload> WaitForDownloadAsync(
        Func<Task> trigger,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(trigger);
        BrowserDownload? download = null;
        await RunStepAsync(StepKind.Resource, "context.waitForDownload", "", async () =>
            {
                var session = Require("waitForDownload");
                var budget = StepBudget(timeout, "context.waitForDownload");
                download = await AppNotOpen
                    .GuardAsync(() => session.WaitForDownloadAsync(trigger, budget, Token(cancellationToken)))
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);
        return download!;
    }

    /// <summary>
    /// Runs <paramref name="trigger"/> once and waits for the first <paramref name="count"/> downloads it starts, within
    /// <paramref name="timeout"/> (the action timeout by default; zero waits for the test timeout), and returns them in start order. Each returned file is the test's own, deleted when the test's context closes; the report keeps a copy of each as its own
    /// <c>downloads/NNN.ext</c> artifact of this step, and the copy of a text download is scanned against the session's secrets
    /// as <c>WaitForDownloadAsync</c> does. One timeout bounds the start, completion and
    /// save of every file. When fewer start in time the call fails with <c>ACTION_FAILED</c> naming both counts; extra downloads are
    /// ignored. A <paramref name="count"/> below one fails with <c>INVALID_ARGUMENT</c> before the trigger runs. A trigger that throws
    /// fails the call with its own error.
    /// </summary>
    public async Task<IReadOnlyList<BrowserDownload>> WaitForDownloadsAsync(
        Func<Task> trigger,
        int count,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(trigger);
        IReadOnlyList<BrowserDownload> downloads = [];
        await RunStepAsync(StepKind.Resource, "context.waitForDownloads", "", async () =>
            {
                var session = Require("waitForDownloads");
                if (count < 1)
                {
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        "waitForDownloads: count must be a positive safe integer"
                    );
                }

                var budget = StepBudget(timeout, "context.waitForDownloads");
                downloads = await AppNotOpen
                    .GuardAsync(() => session.WaitForDownloadsAsync(trigger, count, budget, Token(cancellationToken)))
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);
        return downloads;
    }

    private (BrowserName Name, string Version) Identity() => (_identity ??= Require("name").BrowserIdentity(_token))();

    internal IBrowserSession Require(string operation)
    {
        return _session
            ?? throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                "context." + operation + " needs a browser engine; the " + _platform + " engine does not provide one."
            );
    }

    internal CancellationToken Token(CancellationToken cancellationToken) => Time.Link(cancellationToken, _token());

    private Task AddInitScriptCoreAsync(
        WebInitScript script,
        object? arg,
        bool hasArg,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(script);
        return RunStepAsync(StepKind.Resource, "context.addInitScript", script.Label(), () =>
            AddInitScriptStepAsync(script, arg, hasArg, cancellationToken)
        );
    }

    private async Task AddInitScriptStepAsync(
        WebInitScript script,
        object? arg,
        bool hasArg,
        CancellationToken cancellationToken
    )
    {
        if (script.Problem() is { } problem)
        {
            throw new TestException("INVALID_ARGUMENT", "context.addInitScript script " + problem);
        }

        if (hasArg && script.Function is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "context.addInitScript takes an argument only with a function script"
            );
        }

        string? argument = null;
        try
        {
            argument = hasArg ? JsonSerializer.Serialize(arg, InitScriptArgumentOptions) : null;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "context.addInitScript argument is not JSON: " + ex.Message,
                ex
            );
        }

        var session = Require("addInitScript");
        var token = Token(cancellationToken);
        var source = await script
            .ReadAsync(
                argument,
                _projectRoot,
                (message, cause) => new TestException("INVALID_ARGUMENT", "context.addInitScript " + message, cause),
                token
            )
            .ConfigureAwait(false);
        await session.AddInitScriptAsync(source, token).ConfigureAwait(false);
    }

    private async Task<T?> EvaluateCoreAsync<T>(
        string expression,
        object? arg,
        bool hasArg,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        var result = await RunStepAsync(StepKind.Resource, "context.evaluate", "", () =>
                AppNotOpen.GuardAsync(() =>
                    Require("evaluate").EvaluateAsync(expression, arg, hasArg, Token(cancellationToken))
                )
            )
            .ConfigureAwait(false);
        if (result is not JsonElement element || element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return default;
        }

        try
        {
            return element.Deserialize<T>(Evaluation.OptionsFor(typeof(T)));
        }
        catch (JsonException ex)
        {
            throw new TestException(
                "EVALUATE_FAILED",
                "evaluate result does not convert to " + typeof(T).Name + ": " + ex.Message,
                ex
            );
        }
    }

    private Task<PageResponse> WaitForResponseCoreAsync(
        object pattern,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    ) => RunStepAsync(StepKind.Resource, "context.waitForResponse", Routes.PatternLabel(pattern), async () =>
        {
            var wanted = Routes.ToWaitPattern("context.waitForResponse", pattern);
            var urlPattern = wanted is NormalizedRoutePattern responsePattern
                ? UrlGlob.UrlPattern(responsePattern.Url, BaseHref)
                : null;
            var session = Require("waitForResponse");
            var budget = StepBudget(timeout, "context.waitForResponse");
            var token = Token(cancellationToken);

            // Ends the body reads of the responses the wait passed over once it settles,
            // so a predicate still reading one stops instead of holding it for the attempt.
            using var waited = new CancellationTokenSource();
            using var reads = CancellationTokenSource.CreateLinkedTokenSource(token, waited.Token);

            // The view a predicate saw is the one the wait returns (upstream's viewOnce).
            var views = new System.Runtime.CompilerServices.ConditionalWeakTable<BrowserResponse, PageResponse>();
            PageResponse ViewOf(BrowserResponse response) =>
                views.GetValue(response, candidate => new PageResponse(candidate, _actionTimeout, _token, reads.Token));

            Func<BrowserResponse, Task<bool>> matches = wanted switch
            {
                Func<PageResponse, bool> sync => candidate => Task.FromResult(sync(ViewOf(candidate))),
                Func<PageResponse, Task<bool>> async => candidate => async(ViewOf(candidate)),
                NormalizedRoutePattern route => candidate =>
                    Task.FromResult(
                        urlPattern!.Matches(candidate.Url) && Routes.MethodMatches(route, candidate.Request!.Method)
                    ),
                _ => throw new InvalidOperationException("unreachable"),
            };
            try
            {
                var response = await session.WaitForResponseAsync(matches, budget, token).ConfigureAwait(false);
                return ViewOf(response).Settle();
            }
            finally
            {
                await waited.CancelAsync().ConfigureAwait(false);
            }
        });

    private Task<WebRequest> WaitForRequestCoreAsync(
        object pattern,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    ) => RunStepAsync(StepKind.Resource, "context.waitForRequest", Routes.PatternLabel(pattern), () =>
        {
            var wanted = Routes.ToWaitPattern("context.waitForRequest", pattern);
            var urlPattern = wanted is NormalizedRoutePattern requestPattern
                ? UrlGlob.UrlPattern(requestPattern.Url, BaseHref)
                : null;
            var session = Require("waitForRequest");
            var budget = StepBudget(timeout, "context.waitForRequest");
            Func<WebRequest, Task<bool>> matches = wanted switch
            {
                Func<WebRequest, bool> sync => candidate => Task.FromResult(sync(candidate)),
                Func<WebRequest, Task<bool>> async => candidate => async(candidate),
                NormalizedRoutePattern route => candidate =>
                    Task.FromResult(
                        urlPattern!.Matches(candidate.Url) && Routes.MethodMatches(route, candidate.Method)
                    ),
                _ => throw new InvalidOperationException("unreachable"),
            };
            return session.WaitForRequestAsync(matches, budget, Token(cancellationToken));
        });

    private Task<RequestTracker> TrackRequestsCoreAsync(
        object? pattern,
        TrackRequestsOptions? options,
        CancellationToken cancellationToken
    ) => RunStepAsync(StepKind.Resource, "context.trackRequests", RequestTracker.TrackPatternLabel(pattern), () =>
        {
            Token(cancellationToken).ThrowIfCancellationRequested();
            var compiled = RequestTracker.CompileTrackPattern(pattern, BaseHref);
            var session =
                Require("trackRequests") as IRequestTrackingSession
                ?? throw new EngineException(
                    "UNSUPPORTED_CAPABILITY",
                    "context.trackRequests is not supported by this engine."
                );
            return Task.FromResult(
                RequestTracker.CreateRequestTracker(
                    session.RequestTrackers,
                    new TrackerSteps(this),
                    compiled,
                    options ?? new TrackRequestsOptions()
                )
            );
        });

    private Task RouteCoreAsync(
        object pattern,
        Func<WebRoute, Task> handler,
        RouteOptions? options,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(handler);
        return RunStepAsync(StepKind.Resource, "context.route", Routes.PatternLabel(pattern), () =>
            RouteStepAsync(pattern, handler, options, cancellationToken)
        );
    }

    private async Task RouteStepAsync(
        object pattern,
        Func<WebRoute, Task> handler,
        RouteOptions? options,
        CancellationToken cancellationToken
    )
    {
        var wirePattern = Routes.ToRoutePattern("context.route", pattern);
        var times = Routes.RouteTimes(options);
        var urlPattern = UrlGlob.UrlPattern(wirePattern.Url, BaseHref);
        var session = Require("route");
        RouteLimit? limit = null;
        Func<IBrowserRoute, Task>? registered = null;

        async Task Decide(IBrowserRoute engineRoute)
        {
            // A route narrowed to another method, or one whose `times` are spent, steps aside for the routes registered
            // before it, exactly as if its URL had not matched: the request still reaches an older route, or the network.
            if (!Routes.MethodMatches(wirePattern, engineRoute.Request.Method) || limit?.Admit() == false)
            {
                await engineRoute.FallbackAsync().ConfigureAwait(false);
                return;
            }

            try
            {
                var route = new WebRoute(
                    engineRoute,
                    url => Routes.Resolve(_baseUrl, url),
                    file => System.IO.Path.GetFullPath(file, _projectRoot),
                    _actionTimeout,
                    _token
                );
                await handler(route).ConfigureAwait(false);
                if (!route.Decided)
                {
                    throw new TestException(
                        "ACTION_FAILED",
                        "route handler returned without calling fulfill, continue, fallback, or abort"
                    );
                }
            }
            finally
            {
                limit?.Settle();
            }
        }

        registered = Decide;
        if (times is { } count)
        {
            limit = new RouteLimit(count, () =>
            {
                lock (_routes)
                {
                    var index = _routes.FindIndex(stored => stored.Handler == registered);
                    if (index != -1)
                    {
                        _routes.RemoveAt(index);
                    }
                }

                _ = DetachRouteAsync(registered);
            });
        }

        // Stored before the engine can hand it a request, so a one-shot route that is spent at once finds its entry to remove.
        lock (_routes)
        {
            _routes.Add((wirePattern, registered));
        }

        try
        {
            await session.RouteAsync(urlPattern.Matches, registered, Token(cancellationToken)).ConfigureAwait(false);
        }
        catch (Exception ex)
            when (ex
                    is not (
                        OperationCanceledException
                        or EngineException { Code: EngineErrorCodes.OperationTimeout or EngineErrorCodes.Cancelled }
                    )
            )
        {
            // A registration that timed out or was cancelled may still be in flight, so it stays listed for an unroute, as
            // upstream's surface keeps it.
            lock (_routes)
            {
                _routes.RemoveAll(stored => stored.Handler == registered);
            }

            throw;
        }
    }

    /// <summary>Unregisters a spent route from the engine. The route no longer takes requests, so a failure here (a closed session) is not an error.</summary>
    [SlopwatchSuppress("SW003", "Best-effort detach of a spent route: the session may already be closed")]
    private async Task DetachRouteAsync(Func<IBrowserRoute, Task> handler)
    {
        try
        {
            if (_session is { } session)
            {
                await session.UnrouteAsync(handler, Token(default)).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // Best effort, like upstream's `void surface.detachRoute`.
        }
    }

    private Task UnrouteCoreAsync(object pattern, CancellationToken cancellationToken) =>
        RunStepAsync(StepKind.Resource, "context.unroute", Routes.PatternLabel(pattern), () =>
        {
            var wirePattern = Routes.ToRoutePattern("context.unroute", pattern);
            UrlGlob.UrlPattern(wirePattern.Url, BaseHref);
            return RemoveRoutesAsync(
                "unroute",
                stored => Routes.PatternsEqual(stored.Pattern, wirePattern),
                cancellationToken
            );
        });

    /// <summary>Unregisters the stored routes <paramref name="match"/> selects, newest first.</summary>
    private Task RemoveRoutesAsync(
        string operation,
        Func<(NormalizedRoutePattern Pattern, Func<IBrowserRoute, Task> Handler), bool> match,
        CancellationToken cancellationToken
    )
    {
        var session = Require(operation);
        // One deadline for every route the call removes, as upstream's one guard around unroute and unrouteAll.
        var budget = new Engine.OperationBudget(
            OperationBudget("context." + operation),
            operation,
            Token(cancellationToken)
        );
        return budget.WithinAsync(RemoveMatchingRoutesAsync(session, match, cancellationToken));
    }

    private async Task RemoveMatchingRoutesAsync(
        IBrowserSession session,
        Func<(NormalizedRoutePattern Pattern, Func<IBrowserRoute, Task> Handler), bool> match,
        CancellationToken cancellationToken
    )
    {
        Engine.WebEngineAdapter.ThrowIfAnyCrashed(session);

        // A route limited by `times` removes itself from a request-handler thread, so work from a snapshot.
        (NormalizedRoutePattern Pattern, Func<IBrowserRoute, Task> Handler)[] snapshot;
        lock (_routes)
        {
            snapshot = [.. _routes];
        }

        for (var i = snapshot.Length - 1; i >= 0; i--)
        {
            if (match(snapshot[i]))
            {
                await session.UnrouteAsync(snapshot[i].Handler, Token(cancellationToken)).ConfigureAwait(false);
                lock (_routes)
                {
                    var index = _routes.FindIndex(stored => stored.Handler == snapshot[i].Handler);
                    if (index != -1)
                    {
                        _routes.RemoveAt(index);
                    }
                }
            }
        }
    }

    /// <summary>The steps a tracker's members record, over this browser's own (upstream's <c>step</c> factory handed to <c>createRequestTracker</c>).</summary>
    private sealed class TrackerSteps(Browser browser) : EngineStepFactory
    {
        public override Func<Task<TResult>> Step<TResult>(
            EngineStepOptions options,
            Func<EngineCall, Task<TResult>> run
        ) => () => RunAsync(options, [], run);

        public override Func<T1, Task<TResult>> Step<T1, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, Task<TResult>> run
        ) => first => RunAsync(options, [first], call => run(call, first));

        public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, T2, Task<TResult>> run
        ) => (first, second) => RunAsync(options, [first, second], call => run(call, first, second));

        private Task<TResult> RunAsync<TResult>(
            EngineStepOptions options,
            object?[] args,
            Func<EngineCall, Task<TResult>> run
        )
        {
            var verifies = options.Verifies ?? options.Assertion;
            return browser.RunStepAsync(
                StepKind.Resource,
                options.Name,
                options.Label?.Invoke(args) ?? "",
                () =>
                {
                    var declared = options.Timeout?.Invoke(args) as EngineStepBudget.FixedBudget;
                    var call = new EngineCall(
                        browser.Token(default),
                        browser.StepBudget(declared?.Timeout, options.Name),
                        OperationOrigin.Test
                    );

                    // A verifying step is handed a failure the engine reports while it runs, which ends its wait at once.
                    return verifies && browser.Pending is { } pending
                        ? pending.StepAsync(call, run, verifies: true)
                        : run(call);
                },
                verifies
            );
        }
    }

    private sealed class SecretRefusal : System.Text.Json.Serialization.JsonConverter<Secret>
    {
        public override Secret Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, Secret value, JsonSerializerOptions options) =>
            throw new TestException("POLICY_DENIED", "addInitScript argument must not contain a Secret");
    }
}

/// <summary>
/// One request a <see cref="Browser.RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)"/>
/// handler intercepted. Take exactly one decision. Each validates its options before
/// it decides, so a rejected option leaves the request undecided, and the request is aborted.
/// </summary>
public sealed class WebRoute
{
    private readonly IBrowserRoute _route;
    private readonly Func<string, string> _resolveUrl;
    private readonly Func<string, string> _resolvePath;
    private readonly TimeSpan _actionTimeout;
    private readonly Func<CancellationToken> _token;

    internal WebRoute(
        IBrowserRoute route,
        Func<string, string> resolveUrl,
        Func<string, string> resolvePath,
        TimeSpan actionTimeout,
        Func<CancellationToken> token
    )
    {
        _route = route;
        _resolveUrl = resolveUrl;
        _resolvePath = resolvePath;
        _actionTimeout = actionTimeout;
        _token = token;
    }

    /// <summary>The intercepted request.</summary>
    public WebRequest Request => _route.Request;

    internal bool Decided { get; private set; }

    /// <summary>
    /// Reads the upstream response without deciding the route or following redirects, under the action
    /// timeout. The site's configured headers are sent. A redirect comes back unfollowed, because
    /// following it could take the request past the navigation rule. Decide the route afterwards
    /// with <see cref="FulfillAsync"/>, <see cref="ContinueAsync"/>, <see cref="FallbackAsync"/>, or <see cref="AbortAsync"/>.
    /// </summary>
    public async Task<WebResponse> FetchAsync()
    {
        var response = await _route.FetchAsync(_actionTimeout, _token()).ConfigureAwait(false);
        return new WebResponse(response, _actionTimeout, _token);
    }

    /// <summary>Answers the request.</summary>
    public async Task FulfillAsync(RouteFulfillResponse response)
    {
        var decision = Internal.RouteOptions.ParseFulfill(response, _resolvePath);
        Decide("fulfill");
        await _route.FulfillAsync(decision).ConfigureAwait(false);
    }

    /// <summary>Sends the request to the network once, skipping every other route.</summary>
    public async Task ContinueAsync(RouteContinueOverrides? overrides = null)
    {
        var decision = Internal.RouteOptions.ParseContinue(overrides, _route.Request.Url, _resolveUrl);
        Decide("continue");
        await _route.ContinueAsync(decision).ConfigureAwait(false);
    }

    /// <summary>Hands the request to the route registered before this one, or the network when none matches.</summary>
    public async Task FallbackAsync()
    {
        Decide("fallback");
        await _route.FallbackAsync().ConfigureAwait(false);
    }

    /// <summary>Aborts the request.</summary>
    public async Task AbortAsync()
    {
        Decide("abort");
        await _route.AbortAsync().ConfigureAwait(false);
    }

    private void Decide(string name)
    {
        if (Decided)
        {
            throw new TestException("ACTION_FAILED", "route handler already decided; " + name + " called twice");
        }

        Decided = true;
    }
}

/// <summary>Options for <see cref="Browser.RouteAsync(string, Func{WebRoute, Task}, RouteOptions, CancellationToken)"/>.</summary>
public sealed record RouteOptions
{
    /// <summary>
    /// How many matching requests the route handles. Later ones go to the routes registered before it, or the network.
    /// It must be at least 1.
    /// </summary>
    public int? Times { get; init; }
}

/// <summary>
/// A URL pattern narrowed to one HTTP method, for <see cref="Browser.RouteAsync(RouteMatcher, Func{WebRoute, Task}, RouteOptions, CancellationToken)"/>,
/// <see cref="Browser.UnrouteAsync(RouteMatcher, CancellationToken)"/> and
/// <see cref="Browser.WaitForResponseAsync(RouteMatcher, TimeSpan?, CancellationToken)"/> and
/// <see cref="Browser.WaitForRequestAsync(RouteMatcher, TimeSpan?, CancellationToken)"/>. Set <see cref="Method"/> and exactly one of
/// <see cref="Url"/> and <see cref="UrlRegex"/>; a missing or invalid part fails with <c>INVALID_ARGUMENT</c>.
/// </summary>
public sealed record RouteMatcher
{
    /// <summary>The HTTP method to match, case-insensitive: <c>"POST"</c> and <c>"post"</c> are the same.</summary>
    public string? Method { get; init; }

    /// <summary>The URL pattern, a string using the same glob grammar as a plain route pattern. <see cref="UrlRegex"/> is the regex form.</summary>
    public string? Url { get; init; }

    /// <summary>The URL pattern as a <see cref="Regex"/>. <c>RouteAsync</c>, <c>WaitForResponseAsync</c> and <c>WaitForRequestAsync</c> match requests against it; <c>UnrouteAsync</c> compares it structurally.</summary>
    public Regex? UrlRegex { get; init; }
}

/// <summary>
/// A response from <see cref="Browser.WaitForResponseAsync(string, TimeSpan?, CancellationToken)"/> or a route's <c>FetchAsync</c>.
/// Its body readers are repeatable and may wait for the body to finish. A body reader fails with <c>ACTION_FAILED</c> if the body
/// cannot be read.
/// </summary>
public class WebResponse
{
    private readonly Task<string> _body;
    private readonly Action? _startBody;
    private readonly Task<byte[]>? _bytes;
    private readonly TimeSpan _actionTimeout;
    private readonly Func<CancellationToken> _token;

    internal WebResponse(BrowserResponse response, TimeSpan actionTimeout, Func<CancellationToken> token)
    {
        Url = response.Url;
        Status = response.Status;
        StatusText = response.StatusText;
        Headers = response.Headers;
        _body = response.Body;
        _bytes = response.BodyBytes;
        _startBody = response.StartBody;
        _actionTimeout = actionTimeout;
        _token = token;
    }

    /// <summary>Response URL.</summary>
    public string Url { get; }

    /// <summary>HTTP status.</summary>
    public int Status { get; }

    /// <summary>
    /// Whether <see cref="Status"/> is 2xx, 200 to 299: the statuses <c>toBeOK</c> passes on.
    /// </summary>
    public bool Ok => HttpStatus.IsOkStatus(Status);

    /// <summary>The status text the server sent, such as <c>Not Found</c>; empty when it sent none, as over HTTP/2.</summary>
    public string StatusText { get; }

    /// <summary>Response headers, with lower-cased names.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; }

    /// <summary>
    /// Returns the body bytes (upstream's <c>body()</c>), a copy on every call. Fails with <c>ACTION_FAILED</c> if the body cannot be
    /// read or does not finish within the action timeout.
    /// </summary>
    public Task<byte[]> BodyAsync(CancellationToken cancellationToken = default) => ReadBytesAsync(cancellationToken);

    /// <summary>What <see cref="BodyAsync"/> reads. .NET-only: a <c>trackRequests</c> response reads its tracker's buffer instead.</summary>
    private protected virtual async Task<byte[]> ReadBytesAsync(CancellationToken cancellationToken) =>
        _bytes is null
            ? System.Text.Encoding.UTF8.GetBytes(await TextAsync(cancellationToken).ConfigureAwait(false))
            : (byte[])(await WaitForAsync(_bytes, cancellationToken).ConfigureAwait(false)).Clone();

    /// <summary>
    /// Decodes the body as UTF-8 text. Fails with <c>ACTION_FAILED</c> if the body cannot be read or does not finish within the action
    /// timeout.
    /// </summary>
    public Task<string> TextAsync(CancellationToken cancellationToken = default) => ReadTextAsync(cancellationToken);

    /// <summary>What <see cref="TextAsync"/> reads, as <see cref="ReadBytesAsync"/>.</summary>
    private protected virtual Task<string> ReadTextAsync(CancellationToken cancellationToken) =>
        WaitForAsync(_body, cancellationToken);

    private protected void StartBody() => _startBody?.Invoke();

    private Task<T> WaitForAsync<T>(Task<T> body, CancellationToken cancellationToken)
    {
        StartBody();
        return WaitForBodyAsync(body, cancellationToken);
    }

    /// <summary>Waits for a body read within the action timeout. <see cref="PageResponse"/> bounds a read inside a wait predicate by the wait instead.</summary>
    private protected virtual async Task<T> WaitForBodyAsync<T>(Task<T> body, CancellationToken cancellationToken)
    {
        try
        {
            return await body.WaitAsync(_actionTimeout, cancellationToken == default ? _token() : cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException) when (!body.IsCompleted)
        {
            var budget = ((long)_actionTimeout.TotalMilliseconds).ToString(
                System.Globalization.CultureInfo.InvariantCulture
            );
            throw new TestException(
                "ACTION_FAILED",
                "waitForResponse: response body did not finish within " + budget + "ms"
            );
        }
    }

    /// <summary>
    /// Parses the body as JSON. Throws <see cref="JsonException"/> (upstream's <c>SyntaxError</c>) if the body is not valid JSON, or
    /// fails with <c>ACTION_FAILED</c> if the body cannot be read, as <see cref="TextAsync"/> does.
    /// </summary>
    public async Task<T?> JsonAsync<T>(CancellationToken cancellationToken = default)
    {
        var text = await TextAsync(cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(text, JsonDefaults.Options);
    }
}

/// <summary>What <see cref="Browser.WaitForResponseAsync(string, TimeSpan?, CancellationToken)"/> returns and its predicate reads: a <see cref="WebResponse"/> and the request it answers.</summary>
public sealed class PageResponse : WebResponse
{
    private readonly CancellationToken _wait;
    private volatile bool _settled;

    internal PageResponse(
        BrowserResponse response,
        TimeSpan actionTimeout,
        Func<CancellationToken> token,
        CancellationToken wait
    )
        : base(response, actionTimeout, token)
    {
        _wait = wait;
        Request = response.Request!;
    }

    /// <summary>The request this response answers.</summary>
    public WebRequest Request { get; }

    /// <summary>
    /// The wait returned this response: a read of it that is still pending goes on under the action timeout, as does any read that
    /// starts later. Starts reading the body at once, while the browser still holds it (upstream's <c>settle</c>).
    /// </summary>
    internal PageResponse Settle()
    {
        _settled = true;
        StartBody();
        return this;
    }

    // While the wait runs, a read is bounded by the wait only, since the wait's own timeout already bounds a predicate that reads
    // it; a read still pending when the wait ends is cancelled with it, unless its response is the one the wait returns. A read
    // that starts after the wait, on any response it saw, waits on the action timeout (upstream's responseView).
    private protected override async Task<T> WaitForBodyAsync<T>(Task<T> body, CancellationToken cancellationToken)
    {
        if (!_settled && !_wait.IsCancellationRequested)
        {
            var read = await Task.WhenAny(body, Task.Delay(Timeout.Infinite, _wait)).ConfigureAwait(false);
            if (read == body)
            {
                return await body.ConfigureAwait(false);
            }

            // The wait returned this response while the read was pending: it goes on as a read of that response.
            if (!_settled)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                throw new EngineException(EngineErrorCodes.Cancelled, "waitForResponse body cancelled", false);
            }
        }

        return await base.WaitForBodyAsync(body, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Keyboard input for whatever holds focus in the active tab, by Playwright's key names: <c>Enter</c>, <c>Digit5</c>,
/// <c>ControlOrMeta+KeyA</c>. An unknown key or modifier throws <c>INVALID_ARGUMENT</c>, without the key in the message. A call the page does not
/// answer within the action timeout fails with <c>ACTION_MAY_HAVE_COMMITTED</c>: the input may have reached the page.
/// </summary>
public sealed class BrowserKeyboard
{
    private readonly Browser _browser;

    internal BrowserKeyboard(Browser browser)
    {
        _browser = browser;
    }

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>: a secret is filled into a field, never typed. Upstream's <c>guardKeyboard</c>.</summary>
    public Task PressAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(Keys.KeyboardRefusesSecret("browser", "press"));

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>, as <see cref="PressAsync(Secret, CancellationToken)"/> does.</summary>
    public Task DownAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(Keys.KeyboardRefusesSecret("browser", "down"));

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>, as <see cref="PressAsync(Secret, CancellationToken)"/> does.</summary>
    public Task UpAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(Keys.KeyboardRefusesSecret("browser", "up"));

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>, as <see cref="PressAsync(Secret, CancellationToken)"/> does.</summary>
    public Task TypeAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(Keys.KeyboardRefusesSecret("browser", "type"));

    /// <summary>Sends one key, such as <c>Enter</c> or <c>Control+A</c>.</summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: a key or modifier Playwright does not know, without the key in the message.</exception>
    public Task PressAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return _browser.RunStepAsync(StepKind.Resource, "context.keyboard.press", Keys.KeyLabel(key), () =>
            AppNotOpen.GuardAsync(() =>
                _browser.Require("keyboard.press").KeyboardPressAsync(key, _browser.Token(cancellationToken))
            )
        );
    }

    /// <summary>Holds one key until <see cref="UpAsync(string, CancellationToken)"/>; a repeated down sends a repeat event.</summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: a key or modifier Playwright does not know, without the key in the message.</exception>
    public Task DownAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return _browser.RunStepAsync(StepKind.Resource, "context.keyboard.down", Keys.KeyLabel(key), () =>
            AppNotOpen.GuardAsync(() =>
                _browser.Require("keyboard.down").KeyboardDownAsync(key, _browser.Token(cancellationToken))
            )
        );
    }

    /// <summary>Releases a held key.</summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: a key or modifier Playwright does not know, without the key in the message.</exception>
    public Task UpAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return _browser.RunStepAsync(StepKind.Resource, "context.keyboard.up", Keys.KeyLabel(key), () =>
            AppNotOpen.GuardAsync(() =>
                _browser.Require("keyboard.up").KeyboardUpAsync(key, _browser.Token(cancellationToken))
            )
        );
    }

    /// <summary>Types plain text.</summary>
    public Task TypeAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _browser.RunStepAsync(
            StepKind.Resource,
            "context.keyboard.type",
            text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " chars",
            () =>
                AppNotOpen.GuardAsync(() =>
                    _browser.Require("keyboard.type").KeyboardTypeAsync(text, _browser.Token(cancellationToken))
                )
        );
    }
}

/// <summary>
/// Pointer input for the active tab, in CSS pixels. A call the page does not answer
/// within the action timeout fails with <c>ACTION_MAY_HAVE_COMMITTED</c>: the input may have reached the page.
/// </summary>
public sealed class BrowserMouse
{
    private readonly Browser _browser;

    internal BrowserMouse(Browser browser)
    {
        _browser = browser;
    }

    public Task MoveAsync(float x, float y, CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.mouse.move", "", () =>
            AppNotOpen.GuardAsync(() =>
                _browser.Require("mouse.move").MouseMoveAsync(x, y, _browser.Token(cancellationToken))
            )
        );

    public Task WheelAsync(float deltaX, float deltaY, CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.mouse.wheel", "", () =>
            AppNotOpen.GuardAsync(() =>
                _browser.Require("mouse.wheel").MouseWheelAsync(deltaX, deltaY, _browser.Token(cancellationToken))
            )
        );

    /// <summary>Presses the primary button.</summary>
    public Task DownAsync(CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.mouse.down", "", () =>
            AppNotOpen.GuardAsync(() =>
                _browser.Require("mouse.down").MouseDownAsync(_browser.Token(cancellationToken))
            )
        );

    /// <summary>Releases the primary button.</summary>
    public Task UpAsync(CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.mouse.up", "", () =>
            AppNotOpen.GuardAsync(() => _browser.Require("mouse.up").MouseUpAsync(_browser.Token(cancellationToken)))
        );
}

/// <summary>
/// The screen scope <see cref="Browser.FrameLocator"/> returns. Every <see cref="Screen"/> query answers from inside the frame, and the
/// web-only escape hatches follow it in: <see cref="Locator(string)"/> for a CSS or XPath selector on a control with no accessible
/// name, and <see cref="FrameLocator(string)"/> for a frame nested inside this one. Upstream's <c>FrameScreen</c>.
/// </summary>
public sealed class FrameScreen : Screen
{
    private readonly IReadOnlyList<string> _frames;
    private readonly Screen _origin;

    internal FrameScreen(Screen screen, IReadOnlyList<string> frames)
        : base(screen, Scope(frames))
    {
        _frames = frames;
        _origin = screen;
    }

    /// <summary>Creates a web-only CSS or XPath locator inside this frame.</summary>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: <paramref name="selector"/> is empty.</exception>
    public Locator Locator(string selector) =>
        new(this, Scope(_frames)(WebLocators.SelectorNode(RequireSelector("locator", selector))));

    /// <summary>Creates a screen query scope inside an iframe nested in this frame.</summary>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: <paramref name="selector"/> is empty.</exception>
    public FrameScreen FrameLocator(string selector) =>
        new(_origin, [.. _frames, RequireSelector("frameLocator", selector)]);

    /// <summary>
    /// The scope for the innermost of <paramref name="frames"/> (outermost first). Every query and both escape hatches compile through
    /// the same <c>frame</c> chain, so a <c>locator</c> inside it resolves against the innermost document.
    /// </summary>
    private static Func<LocatorExpression, LocatorExpression> Scope(IReadOnlyList<string> frames) =>
        expression =>
        {
            for (var i = frames.Count - 1; i >= 0; i--)
            {
                expression = WebLocators.FrameNode(frames[i], expression);
            }

            return expression;
        };

    internal static string RequireSelector(string method, string? selector)
    {
        if (string.IsNullOrEmpty(selector))
        {
            throw new TestException("INVALID_LOCATOR", method + "() requires a nonempty selector");
        }

        return selector;
    }
}

/// <summary>
/// Controls time in the pages of the attempt, as Playwright's <c>page.clock</c> does: <c>Date</c>, <c>performance</c>, timers,
/// <c>requestAnimationFrame</c>, and <c>requestIdleCallback</c> in every tab and frame, the ones the app opens included, from the call on.
/// A navigation keeps the clock; nothing outside the page (the test's own timeouts, the harness's waits) follows it.
/// </summary>
public sealed class BrowserClock
{
    private readonly Browser _browser;

    internal BrowserClock(Browser browser) => _browser = browser;

    /// <summary>
    /// Replaces the page's time functions with fake ones that start at <see cref="BrowserClockInstallOptions.Time"/> (default: now) and run on in real
    /// time until <see cref="PauseAtAsync"/> or <see cref="SetFixedTimeAsync"/>. Every other method installs the clock first if needed, starting
    /// at the Unix epoch, as Playwright's does.
    /// </summary>
    public Task InstallAsync(
        BrowserClockInstallOptions? options = null,
        CancellationToken cancellationToken = default
    ) =>
        _browser.RunStepAsync(StepKind.Resource, "context.clock.install", WebClock.ClockInstallLabel(options), () =>
            RunAsync(
                () =>
                    new ClockCall(
                        ClockMethod.Install,
                        options?.Time is { } time
                            ? WebClock.ClockTimeValue("context.clock.install", time)
                            : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                    ),
                cancellationToken
            )
        );

    /// <summary>Jumps the clock ahead by <paramref name="ticks"/>, firing each due timer at most once, as when a laptop wakes.</summary>
    public Task FastForwardAsync(ClockTicks ticks, CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.clock.fastForward", WebClock.ClockTicksLabel(ticks), () =>
            RunAsync(
                () =>
                    new ClockCall(
                        ClockMethod.FastForward,
                        WebClock.ClockTicksValue("context.clock.fastForward", ticks)
                    ),
                cancellationToken
            )
        );

    /// <summary>Advances the clock by <paramref name="ticks"/>, firing every timer due on the way.</summary>
    public Task RunForAsync(ClockTicks ticks, CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.clock.runFor", WebClock.ClockTicksLabel(ticks), () =>
            RunAsync(
                () => new ClockCall(ClockMethod.RunFor, WebClock.ClockTicksValue("context.clock.runFor", ticks)),
                cancellationToken
            )
        );

    /// <summary>Fast-forwards to <paramref name="time"/> and pauses there, which stops the page's timers: they fire only through <see cref="RunForAsync"/> and <see cref="FastForwardAsync"/>.</summary>
    public Task PauseAtAsync(ClockTime time, CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.clock.pauseAt", WebClock.ClockTimeLabel(time), () =>
            RunAsync(
                () => new ClockCall(ClockMethod.PauseAt, WebClock.ClockTimeValue("context.clock.pauseAt", time)),
                cancellationToken
            )
        );

    /// <summary>Lets a paused clock run on in real time.</summary>
    public Task ResumeAsync(CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.clock.resume", "", () =>
            RunAsync(() => new ClockCall(ClockMethod.Resume), cancellationToken)
        );

    /// <summary>Makes <c>Date.now()</c> and <c>new Date()</c> return <paramref name="time"/> from now on. It fixes only <c>Date</c>: unlike <see cref="PauseAtAsync"/>, it does not pause timers, which keep running.</summary>
    public Task SetFixedTimeAsync(ClockTime time, CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.clock.setFixedTime", WebClock.ClockTimeLabel(time), () =>
            RunAsync(
                () =>
                    new ClockCall(
                        ClockMethod.SetFixedTime,
                        WebClock.ClockTimeValue("context.clock.setFixedTime", time)
                    ),
                cancellationToken
            )
        );

    /// <summary>Sets the wall time to <paramref name="time"/> without firing a timer, as when the system clock changes.</summary>
    public Task SetSystemTimeAsync(ClockTime time, CancellationToken cancellationToken = default) =>
        _browser.RunStepAsync(StepKind.Resource, "context.clock.setSystemTime", WebClock.ClockTimeLabel(time), () =>
            RunAsync(
                () =>
                    new ClockCall(
                        ClockMethod.SetSystemTime,
                        WebClock.ClockTimeValue("context.clock.setSystemTime", time)
                    ),
                cancellationToken
            )
        );

    /// <summary>
    /// Runs one checked clock call as the step's operation (upstream's <c>runClock</c>). Async, so an argument a check refuses rejects like
    /// a failed call.
    /// </summary>
    private async Task RunAsync(Func<ClockCall> call, CancellationToken cancellationToken)
    {
        var checkedCall = call();
        var session = _browser.Require("clock." + checkedCall.Name);
        var label = "context.clock." + checkedCall.Name;
        await session
            .GuardAsync(label, _browser.Token(cancellationToken), async () =>
            {
                var token = _browser.Token(cancellationToken);
                if (
                    checkedCall.Method == ClockMethod.PauseAt
                    && checkedCall.Ms
                        < (await session.ClockNowAsync(token).ConfigureAwait(false) ?? double.NegativeInfinity)
                )
                {
                    throw WebClock.PausedInThePast(label);
                }

                await session.ClockAsync(checkedCall, token).ConfigureAwait(false);
            })
            .ConfigureAwait(false);
    }
}

/// <summary>Options of <see cref="Browser.Locator(string, BrowserLocatorOptions)"/>. Upstream's <c>{ within }</c> options of <c>browser.locator</c>.</summary>
public sealed class BrowserLocatorOptions
{
    /// <summary>
    /// A locator from <see cref="Screen"/> or <see cref="Browser"/>, filtered or not: the selector runs from each element it matches. One
    /// from <see cref="FrameScreen"/> keeps its frame, so the result is inside that frame.
    /// </summary>
    public Locator? Within { get; init; }
}
