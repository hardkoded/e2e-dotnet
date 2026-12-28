// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// What <c>context</c> and every <c>screen</c> share: <c>goto</c>, <c>url</c>, and <c>evaluate</c>, on the tab a call names
/// (<see cref="OperationContext.Screen"/>), else the tab shown. Upstream's <c>PageMembers</c> (<c>web/src/page-members.ts</c>). The harness reads
/// <c>Engine.Members</c> as <see cref="Context.Members{T}"/> and <see cref="Screen.Members{T}"/>; the web engine declares its typed members, <see cref="PageMembers"/> and <see cref="WebScreenMembers"/>.
/// </summary>
internal interface IPageMembers
{
    /// <summary>The app's base URL, which a relative <c>goto</c> resolves against; null when the target declares none.</summary>
    string? BaseUrl { get; }

    /// <summary>Navigates the tab to <paramref name="url"/>, which the harness resolved; opens the attempt's page when none is open.</summary>
    Task GotoAsync(
        string url,
        GotoWaitUntil waitUntil,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    );

    /// <summary>Reloads the tab's document.</summary>
    Task ReloadAsync(OperationContext context, CancellationToken cancellationToken);

    /// <summary>Moves the tab's history forward once.</summary>
    Task ForwardAsync(OperationContext context, CancellationToken cancellationToken);

    /// <summary>Moves the tab's pointer.</summary>
    Task TabMouseMoveAsync(float x, float y, OperationContext context, CancellationToken cancellationToken);

    /// <summary>Scrolls the tab's pointer wheel.</summary>
    Task TabMouseWheelAsync(float deltaX, float deltaY, OperationContext context, CancellationToken cancellationToken);

    /// <summary>Presses the primary button on the tab.</summary>
    Task TabMouseDownAsync(OperationContext context, CancellationToken cancellationToken);

    /// <summary>Releases the primary button on the tab.</summary>
    Task TabMouseUpAsync(OperationContext context, CancellationToken cancellationToken);

    /// <summary>The tab's URL.</summary>
    Task<string> GetUrlAsync(OperationContext context, CancellationToken cancellationToken);

    /// <summary>The tab's title.</summary>
    Task<string> GetTitleAsync(OperationContext context, CancellationToken cancellationToken);

    /// <summary>Evaluates an expression or a function in the tab.</summary>
    Task<JsonElement?> EvaluateAsync(
        string expression,
        object? arg,
        bool hasArg,
        OperationContext context,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Runs one turn of <c>screen.webMcp</c> on the tab the operation names, within its budget (upstream's <c>WebMcpHost.run</c>): <paramref name="work"/>
    /// asks the tab's page, and a failure of it is read by <paramref name="translate"/>.
    /// </summary>
    Task<T> RunWebMcpAsync<T>(
        string label,
        Func<IWebMcpTab, OperationBudget, Task<T>> work,
        Func<Exception, string, Exception> translate,
        OperationContext context,
        CancellationToken cancellationToken
    );
}

/// <summary>
/// What <c>context</c> shares with every <c>screen</c> of a web target: <c>goto</c>, <c>url</c>, and <c>evaluate</c>, on the tab the owner names. The
/// <c>context</c>'s name no screen, so they go to the tab shown; a screen's name that screen's tab. Read as <c>context.Members&lt;PageMembers&gt;()</c>.
/// Upstream's <c>PageMembers</c> (<c>web/src/page-members.ts</c>), whose <c>pageMembers</c> builds them.
/// </summary>
public class PageMembers
{
    private readonly IPageMembers _engine;
    private readonly EngineFixtureContext _context;
    private readonly string _owner;
    private readonly EngineStepFactory? _step;

    internal PageMembers(
        IPageMembers engine,
        EngineFixtureContext context,
        string owner,
        EngineStepFactory? step = null
    )
    {
        _engine = engine;
        _context = context;
        _owner = owner;
        _step = step;
    }

    /// <summary>
    /// Navigates the tab to <paramref name="url"/>, relative to the app's URL, and waits for <see cref="GotoOptions.WaitUntil"/> within
    /// <see cref="GotoOptions.Timeout"/>; the test timeout bounds it when none is given. Opens the attempt's page when none is open. Upstream's <c>goto</c>.
    /// </summary>
    public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        return RunAsync("goto", url, cancellationToken, async (operation, token) =>
        {
            var timeout = options?.Timeout is { } given
                ? Time.StepBudget(given, _owner + ".goto", E2EDefaults.ActionTimeout, null, TimeProvider.System)
                : Time.Unbounded;
            await _engine
                .GotoAsync(
                    Urls.ResolveNavigationUrl(url, Urls.BaseOf(_engine.BaseUrl)),
                    options?.WaitUntil ?? GotoWaitUntil.Load,
                    timeout,
                    operation,
                    token
                )
                .ConfigureAwait(false);
            return 0;
        });
    }

    /// <summary>The tab's current URL. Upstream's <c>url</c>.</summary>
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) =>
        RunAsync("url", "", cancellationToken, (operation, token) => _engine.GetUrlAsync(operation, token));

    /// <summary>Evaluates trusted test code in the tab: an expression, or a function source that is called. The result is plain JSON, deserialized to <typeparamref name="T"/>. A result that nests deeper than 512 levels is read without a depth limit when the target is a <c>JsonElement</c>, <c>object</c>, or <c>JsonNode</c>; a typed target is bounded at 512 levels, so a result nested deeper fails with <c>EVALUATE_FAILED</c>. Upstream's <c>evaluate</c>.</summary>
    public Task<T?> EvaluateAsync<T>(string expression, CancellationToken cancellationToken = default) =>
        EvaluateCoreAsync<T>(expression, null, hasArg: false, cancellationToken);

    /// <summary>Evaluates a function source in the tab with one JSON-safe argument. Upstream's <c>evaluate(fn, arg)</c>.</summary>
    public Task<T?> EvaluateAsync<T>(string expression, object? arg, CancellationToken cancellationToken = default) =>
        EvaluateCoreAsync<T>(expression, arg, hasArg: true, cancellationToken);

    private Task<T?> EvaluateCoreAsync<T>(
        string expression,
        object? arg,
        bool hasArg,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        return ReadEvaluationAsync<T>(expression, arg, hasArg, cancellationToken);
    }

    private async Task<T?> ReadEvaluationAsync<T>(
        string expression,
        object? arg,
        bool hasArg,
        CancellationToken cancellationToken
    )
    {
        var result = await RunAsync("evaluate", "", cancellationToken, (operation, token) =>
                _engine.EvaluateAsync(expression, arg, hasArg, operation, token)
            )
            .ConfigureAwait(false);
        if (result is not { } element || element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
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

    /// <summary>
    /// Runs one member as a recorded <c>resource</c> step of the attempt; the caller's token and the harness's both end it. The step is
    /// recorded through the <see cref="EngineStepFactory"/> when <see cref="EngineSessionHandle.Extend"/> built the member.
    /// </summary>
    internal Task<T> RunAsync<T>(
        string member,
        string label,
        CancellationToken cancellationToken,
        Func<OperationContext, CancellationToken, Task<T>> body,
        bool verifies = false,
        EngineStepBudget? budget = null
    )
    {
        var api = $"{_owner}.{member}";
        // The engine's work is bounded by `budget`, which the operation carries; a member without one keeps the operation's own. The step owns no
        // deadline, so the engine's ends the call, and says of an input that it may have reached the page.
        var limit = budget is null ? null : _context.ResolvedBudget(budget);
        OperationContext Bounded(OperationContext operation) =>
            limit is { } timeout ? operation with { Timeout = timeout } : operation;
        if (_step is null)
        {
            return _context.RunOperationAsync(
                StepKind.Resource,
                api,
                label,
                () => InOperationAsync(Bounded(_context.Operation()), cancellationToken, body),
                verifies ? true : null,
                EngineStepBudget.None
            );
        }

        var step = _step.Step(
            new EngineStepOptions
            {
                Name = api,
                Label = _ => label,
                Timeout = _ => EngineStepBudget.None,
                Verifies = verifies,
            },
            call =>
                InOperationAsync(
                    // Not `WithSignal`: the step's signal has no registered timeout signal, so the call's own says which cut was a timeout.
                    Bounded(_context.Operation()) with
                    {
                        Signal = call.Signal,
                        TimeoutSignal = call.TimeoutSignal,
                    },
                    cancellationToken,
                    body
                )
        );
        return step();
    }

    private static async Task<T> InOperationAsync<T>(
        OperationContext inherited,
        CancellationToken cancellationToken,
        Func<OperationContext, CancellationToken, Task<T>> body
    )
    {
        using var linked =
            inherited.Signal.CanBeCanceled && cancellationToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(inherited.Signal, cancellationToken)
                : null;
        var signal = linked?.Token ?? (cancellationToken.CanBeCanceled ? cancellationToken : inherited.Signal);
        var operation = inherited with { Timeout = inherited.Timeout ?? E2EDefaults.ActionTimeout, Signal = signal };
        return await AppNotOpen.GuardAsync(() => body(operation, signal)).ConfigureAwait(false);
    }
}

/// <summary>
/// What each <c>screen</c> of a web target adds to <see cref="PageMembers"/>: <see cref="WaitForURLAsync(string, TimeSpan?, CancellationToken)"/>,
/// the tab's history, <see cref="ReloadAsync(ActionOptions?, CancellationToken)"/> and <see cref="ForwardAsync(ActionOptions?, CancellationToken)"/>,
/// its <see cref="Mouse"/>, and the engine's own queries on it, <see cref="Locator"/> and <see cref="FrameLocator"/>. Read as <c>screen.Members&lt;WebScreenMembers&gt;()</c>.
/// Upstream's <c>WebScreenMembers</c> (<c>fixtures.ts</c>), whose <c>screenMembers</c> (<c>page-members.ts</c>) builds them.
/// </summary>
public sealed class WebScreenMembers : PageMembers
{
    private readonly IPageMembers _pageEngine;
    private readonly EngineFixtureContext _fixture;

    internal WebScreenMembers(IPageMembers engine, EngineFixtureContext context, EngineStepFactory? step = null)
        : base(engine, context, "screen", step)
    {
        _pageEngine = engine;
        _fixture = context;
        WebMcp = new WebMcp(engine, this);
        Mouse = new WebMouse(engine, this);
    }

    /// <summary>
    /// Direct pointer input on this tab, independent of agent observations, whether or not it is the active one. Upstream's <c>screen.mouse</c>.
    /// </summary>
    public WebMouse Mouse { get; }

    /// <summary>Reloads this tab's document and waits for its <c>load</c> event. The default timeout is the navigation timeout. Upstream's <c>screen.reload</c>.</summary>
    /// <param name="options">The options of the call: <see cref="ActionOptions.Timeout"/> bounds it.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    public Task ReloadAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        HistoryStepAsync("reload", _pageEngine.ReloadAsync, options, cancellationToken);

    /// <inheritdoc cref="ReloadAsync(ActionOptions?, CancellationToken)"/>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Task ReloadAsync(CancellationToken cancellationToken = default) => ReloadAsync(null, cancellationToken);

    /// <summary>
    /// Navigates this tab's history forward once. The default timeout is the navigation timeout. A tab with no page to go forward to fails.
    /// Upstream's <c>screen.forward</c>.
    /// </summary>
    /// <param name="options">The options of the call: <see cref="ActionOptions.Timeout"/> bounds it.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    public Task ForwardAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        HistoryStepAsync("forward", _pageEngine.ForwardAsync, options, cancellationToken);

    /// <inheritdoc cref="ForwardAsync(ActionOptions?, CancellationToken)"/>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Task ForwardAsync(CancellationToken cancellationToken = default) => ForwardAsync(null, cancellationToken);

    // Upstream's `historyStep`: the call's timeout, else the navigation timeout.
    private Task HistoryStepAsync(
        string member,
        Func<OperationContext, CancellationToken, Task> run,
        ActionOptions? options,
        CancellationToken cancellationToken
    )
    {
        if (options is not null)
        {
            Time.CheckStepTimeout(options.Timeout, $"screen.{member} option");
        }

        return RunAsync(
            member,
            "",
            cancellationToken,
            async (operation, token) =>
            {
                await run(operation, token).ConfigureAwait(false);
                return true;
            },
            budget: options?.Timeout is { } timeout ? EngineStepBudget.Of(timeout) : EngineStepBudget.Navigation
        );
    }

    /// <summary>The tools this tab's page registers through WebMCP, listed and called from test code, even when the tab is in the background. Needs a browser with WebMCP: <see cref="WebEngineOptions.WebMcp"/>. Upstream's <c>webMcp</c>.</summary>
    public WebMcp WebMcp { get; }

    /// <summary>
    /// Waits until this screen's tab URL matches <paramref name="url"/>, read as a URL glob: <c>*</c> matches within one path segment,
    /// <c>**</c> crosses <c>/</c>, <c>{a,b}</c> matches either, <c>\</c> escapes the next character, and <c>?</c> is a literal. A relative
    /// glob resolves against the base URL, a string with no wildcard matches the one URL it resolves to, and the empty string matches any
    /// URL. The default timeout is the test timeout, or the action timeout in a session with no deadline; zero waits for the test timeout.
    /// Upstream's <c>screen.waitForURL</c>.
    /// </summary>
    /// <param name="url">The path or URL glob to wait for.</param>
    /// <param name="timeout">The wait's own timeout, or null for the test timeout.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <exception cref="TestException"><c>APP_NOT_OPEN</c>: no app page is open. <c>APP_URL_REQUIRED</c>: a relative pattern with no app URL. <c>INVALID_ARGUMENT</c>: a negative timeout or a malformed URL glob. <c>ASSERTION_FAILED</c>: the URL never matched.</exception>
    public Task WaitForURLAsync(string url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        return WaitForUrlAsync(url, timeout, cancellationToken);
    }

    /// <summary>Waits until this screen's tab URL matches <paramref name="pattern"/>, tested against the complete URL. See <see cref="WaitForURLAsync(string, TimeSpan?, CancellationToken)"/>. Upstream's <c>screen.waitForURL</c>.</summary>
    /// <param name="pattern">The pattern to wait for.</param>
    /// <param name="timeout">The wait's own timeout, or null for the test timeout.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    public Task WaitForURLAsync(Regex pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return WaitForUrlAsync(pattern, timeout, cancellationToken);
    }

    private Task WaitForUrlAsync(object expected, TimeSpan? timeout, CancellationToken cancellationToken) =>
        RunAsync(
            "waitForURL",
            Routes.PatternLabel(expected),
            cancellationToken,
            async (operation, signal) =>
            {
                await PageReads
                    .WaitForUrlAsync(_pageEngine, _fixture.Root, expected, timeout, operation, signal)
                    .ConfigureAwait(false);
                return true;
            },
            verifies: true
        );

    /// <summary>
    /// A locator for a CSS or XPath selector in this screen's tab, for a control no role, label, text, or test id names. With
    /// <see cref="BrowserLocatorOptions.Within"/> the selector runs from each element that locator matches. Upstream's <c>locator(selector, { within })</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: <paramref name="selector"/> is empty, or <see cref="BrowserLocatorOptions.Within"/> belongs to another screen.</exception>
    public Locator Locator(string selector, BrowserLocatorOptions? options = null)
    {
        var chosen = FrameScreen.RequireSelector("screen.locator", selector);
        var within = options?.Within;
        return _fixture.Locator(
            WebLocators.SelectorNode(
                chosen,
                within is null ? null : _fixture.ExpressionOf("screen.locator({ within })", within)
            )
        );
    }

    /// <summary>A screen query scope inside the iframe <paramref name="selector"/> names, on this screen's tab. Upstream's <c>frameLocator</c>.</summary>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: <paramref name="selector"/> is empty.</exception>
    public FrameScreen FrameLocator(string selector) =>
        new(_fixture.Root, [FrameScreen.RequireSelector("screen.frameLocator", selector)]);
}

/// <summary>
/// Pointer input on one tab, in CSS pixels, whether or not it is the active one. Read as <c>screen.Members&lt;WebScreenMembers&gt;().Mouse</c>.
/// A call the page does not answer within the action timeout fails with <c>ACTION_FAILED</c>, and the input may still have reached the page.
/// Upstream's <c>WebMouse</c> (<c>web/fixtures.ts</c>), built by <c>tabMouse</c> of <c>web/page-members.ts</c>.
/// </summary>
public sealed class WebMouse
{
    private readonly IPageMembers _engine;
    private readonly PageMembers _owner;

    internal WebMouse(IPageMembers engine, PageMembers owner)
    {
        _engine = engine;
        _owner = owner;
    }

    /// <summary>Moves the pointer.</summary>
    public Task MoveAsync(float x, float y, CancellationToken cancellationToken = default) =>
        TabInputAsync(
            "mouse.move",
            (operation, token) => _engine.TabMouseMoveAsync(x, y, operation, token),
            cancellationToken
        );

    /// <summary>Scrolls the pointer wheel.</summary>
    public Task WheelAsync(float deltaX, float deltaY, CancellationToken cancellationToken = default) =>
        TabInputAsync(
            "mouse.wheel",
            (operation, token) => _engine.TabMouseWheelAsync(deltaX, deltaY, operation, token),
            cancellationToken
        );

    /// <summary>Presses the primary pointer button.</summary>
    public Task DownAsync(CancellationToken cancellationToken = default) =>
        TabInputAsync("mouse.down", _engine.TabMouseDownAsync, cancellationToken);

    /// <summary>Releases the primary pointer button.</summary>
    public Task UpAsync(CancellationToken cancellationToken = default) =>
        TabInputAsync("mouse.up", _engine.TabMouseUpAsync, cancellationToken);

    private Task TabInputAsync(
        string member,
        Func<OperationContext, CancellationToken, Task> send,
        CancellationToken cancellationToken
    ) =>
        _owner.RunAsync(
            member,
            "",
            cancellationToken,
            async (operation, token) =>
            {
                await send(operation, token).ConfigureAwait(false);
                return true;
            },
            budget: EngineStepBudget.Action
        );
}

/// <summary>Upstream's <c>typeText</c> of <c>web/src/page-members.ts</c>.</summary>
internal static class PageTyping
{
    /// <summary>
    /// Types <paramref name="text"/>, a character at a time when paced, so a call whose token is cancelled stops between characters instead of
    /// typing the rest. Playwright's own paced <c>type</c> cannot be cancelled once it starts. Upstream's <c>typeText</c>.
    /// </summary>
    /// <param name="keyboard">The tab's keyboard.</param>
    /// <param name="text">The text to type.</param>
    /// <param name="delay">Milliseconds between keys; zero types the whole text in one call.</param>
    /// <param name="cancellationToken">Checked between characters when paced.</param>
    public static async Task TypeTextAsync(
        IKeyboard keyboard,
        string text,
        double delay,
        CancellationToken cancellationToken
    )
    {
        if (delay == 0)
        {
            await keyboard.TypeAsync(text).ConfigureAwait(false);
            return;
        }

        foreach (var rune in text.EnumerateRunes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            await keyboard
                .TypeAsync(rune.ToString(), new KeyboardTypeOptions { Delay = (float)delay })
                .ConfigureAwait(false);
        }
    }
}
