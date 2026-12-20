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

    /// <summary>The tab's URL.</summary>
    Task<string> GetUrlAsync(OperationContext context, CancellationToken cancellationToken);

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

    internal PageMembers(IPageMembers engine, EngineFixtureContext context, string owner)
    {
        _engine = engine;
        _context = context;
        _owner = owner;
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

    /// <summary>Evaluates trusted test code in the tab: an expression, or a function source that is called. The result is plain JSON, deserialized to <typeparamref name="T"/>. Upstream's <c>evaluate</c>.</summary>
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
            return element.Deserialize<T>(Evaluation.ResultOptions);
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

    /// <summary>Runs one member as a recorded <c>resource</c> step of the attempt; the caller's token and the harness's both end it.</summary>
    internal Task<T> RunAsync<T>(
        string member,
        string label,
        CancellationToken cancellationToken,
        Func<OperationContext, CancellationToken, Task<T>> body,
        bool verifies = false
    ) =>
        _context.RunOperationAsync(
            StepKind.Resource,
            $"{_owner}.{member}",
            label,
            async () =>
            {
                var inherited = _context.Operation();
                using var linked =
                    inherited.Signal.CanBeCanceled && cancellationToken.CanBeCanceled
                        ? CancellationTokenSource.CreateLinkedTokenSource(inherited.Signal, cancellationToken)
                        : null;
                var signal = linked?.Token ?? (cancellationToken.CanBeCanceled ? cancellationToken : inherited.Signal);
                var operation = inherited with
                {
                    Timeout = inherited.Timeout ?? E2EDefaults.ActionTimeout,
                    Signal = signal,
                };
                return await AppNotOpen.GuardAsync(() => body(operation, signal)).ConfigureAwait(false);
            },
            verifies ? true : null,
            EngineStepBudget.None
        );
}

/// <summary>
/// What each <c>screen</c> of a web target adds to <see cref="PageMembers"/>: <see cref="WaitForURLAsync(string, TimeSpan?, CancellationToken)"/>,
/// the engine's own queries on it, <see cref="Locator"/> and <see cref="FrameLocator"/>. Read as <c>screen.Members&lt;WebScreenMembers&gt;()</c>.
/// Upstream's <c>WebScreenMembers</c> (<c>fixtures.ts</c>), whose <c>screenMembers</c> (<c>page-members.ts</c>) builds them.
/// </summary>
public sealed class WebScreenMembers : PageMembers
{
    private readonly IPageMembers _pageEngine;
    private readonly EngineFixtureContext _fixture;

    internal WebScreenMembers(IPageMembers engine, EngineFixtureContext context)
        : base(engine, context, "screen")
    {
        _pageEngine = engine;
        _fixture = context;
        WebMcp = new WebMcp(engine, this);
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
            (operation, signal) => WaitForUrlCoreAsync(expected, timeout, operation, signal),
            verifies: true
        );

    private async Task<bool> WaitForUrlCoreAsync(
        object expected,
        TimeSpan? timeout,
        OperationContext operation,
        CancellationToken signal
    )
    {
        var root = _fixture.Root;
        var baseUrl = _pageEngine.BaseUrl;
        var compiled = UrlGlob.UrlPattern(expected, () =>
            string.IsNullOrWhiteSpace(baseUrl)
                ? throw new TestException("APP_URL_REQUIRED", "this target has no app.url")
                : baseUrl
        );
        var clock = root.Clock;
        var fallback = root.BudgetDeadline is null ? root.ActionTimeout : Time.Unbounded;
        var deadline = Time.StepDeadline(timeout, "screen.waitForURL", fallback, root.BudgetDeadline, clock);
        string? observed = null;
        try
        {
            await Time.PollConditionAsync(
                    new PollConditionOptions
                    {
                        Deadline = deadline,
                        Clock = clock,
                        Token = signal,
                        Negated = false,
                        Evaluate = async () =>
                        {
                            var left = deadline.Remaining(clock.GetUtcNow());
                            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(signal);
                            bounded.CancelAfter(
                                left > Time.Unbounded ? Time.Unbounded
                                : left > Time.PollInterval ? left
                                : Time.PollInterval
                            );
                            try
                            {
                                var read = operation with
                                {
                                    Timeout = Time.Between(
                                        deadline.Remaining(clock.GetUtcNow()),
                                        TimeSpan.FromMilliseconds(1),
                                        Time.Unbounded
                                    ),
                                };
                                var current = await _pageEngine.GetUrlAsync(read, bounded.Token).ConfigureAwait(false);
                                observed = "URL " + current;
                                return compiled.Matches(current);
                            }
                            catch (Exception ex)
                                when (bounded.IsCancellationRequested
                                    && !signal.IsCancellationRequested
                                    && ex
                                        is OperationCanceledException
                                            or EngineException
                                            {
                                                Code: EngineErrorCodes.Cancelled or EngineErrorCodes.OperationTimeout
                                            }
                                )
                            {
                                throw new EngineException(
                                    EngineErrorCodes.OperationTimeout,
                                    "screen.waitForURL read timed out",
                                    retryable: false,
                                    ex
                                );
                            }
                        },
                        OnTimeout = cause =>
                            ErrorRedaction.Failure(
                                "ASSERTION_FAILED",
                                "screen.waitForURL failed\nexpected: URL "
                                    + compiled.Label
                                    + "\nobserved: "
                                    + (observed ?? "nothing"),
                                cause,
                                root.Redact
                            ),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (signal.IsCancellationRequested)
        {
            throw new TestException(EngineErrorCodes.Cancelled, "operation cancelled", ex);
        }

        return true;
    }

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

/// <summary>Upstream's <c>typeText</c> of <c>web/src/page-members.ts</c>.</summary>
internal static class PageTyping
{
    /// <summary>
    /// Types <paramref name="text"/>, a character at a time when paced, so a call whose token is cancelled stops between characters instead of
    /// typing the rest. Playwright's own paced <c>type</c> cannot be cancelled once it starts. Upstream's <c>typeText</c>.
    /// </summary>
    public static async Task TypeTextAsync(
        IKeyboard keyboard,
        string text,
        int delay,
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
            await keyboard.TypeAsync(rune.ToString(), new KeyboardTypeOptions { Delay = delay }).ConfigureAwait(false);
        }
    }
}
