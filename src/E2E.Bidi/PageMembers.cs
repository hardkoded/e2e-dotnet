// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using WebDriverBiDi.BrowsingContext;

namespace E2E.Bidi;

/// <summary>Which timeout a call falls back to when its own and the harness's are unset. Upstream's steps pick the action, the assertion, or the test timeout.</summary>
internal enum BidiDefault
{
    /// <summary>The action timeout.</summary>
    Action,

    /// <summary>The assertion timeout.</summary>
    Assertion,

    /// <summary>The test timeout.</summary>
    Test,
}

/// <summary>
/// The step helpers the members of <c>context</c> and of each screen are built with: each call is one recorded step of the attempt, bounded by
/// the action timeout, or by the call's own. Upstream's <c>EngineStepFactory</c> (<c>engine/index.ts</c>), which the port's fixtures call
/// themselves: the factory the harness hands <c>extend</c> has no counterpart in the port's legacy engine contract.
/// </summary>
internal sealed class BidiSteps(Func<EngineFixtureContext?> context, TimeSpan actionTimeout)
{
    /// <summary>The attempt's engine fixture context, which mints this engine's locators; null outside a harness.</summary>
    internal EngineFixtureContext? Context => context();

    /// <summary>
    /// Runs one call as a recorded step of the attempt, or as it is for a session no test harness started. <paramref name="ownsTimeout"/> is
    /// for a call that sets the budget of its own (upstream's <c>timeout: false</c> operations); <paramref name="verifies"/> is upstream's
    /// <c>verifies: true</c>: a pass verifies the previous <c>agent.act</c>.
    /// </summary>
    internal Task<T> RunAsync<T>(
        string api,
        string label,
        TimeSpan? timeout,
        BidiDefault fallback,
        CancellationToken cancellationToken,
        Func<OperationContext, Task<T>> body,
        bool ownsTimeout = false,
        bool verifies = false,
        StepKind kind = StepKind.Resource
    )
    {
        Time.CheckStepTimeout(timeout, api);
        var fixture = context();

        async Task<T> Run()
        {
            var inherited = fixture?.Operation() ?? OperationContext.Test;

            // The harness's signal and the caller's both end the call; the linked source lives as long as the call does.
            using var linked =
                inherited.Signal.CanBeCanceled
                && cancellationToken.CanBeCanceled
                && inherited.Signal != cancellationToken
                    ? CancellationTokenSource.CreateLinkedTokenSource(inherited.Signal, cancellationToken)
                    : null;
            return await body(Operation(inherited, timeout, fallback, cancellationToken, ownsTimeout, linked))
                .ConfigureAwait(false);
        }

        return fixture is null
            ? Run()
            : fixture.RunOperationAsync(kind, api, label, Run, verifies, EngineStepBudget.None);
    }

    /// <summary>The operation of one call: the call's own timeout (0 is none), else the harness's, else the fallback of the call.</summary>
    internal OperationContext Operation(
        OperationContext inherited,
        TimeSpan? timeout,
        BidiDefault fallback,
        CancellationToken cancellationToken,
        bool ownsTimeout = false,
        CancellationTokenSource? linked = null
    )
    {
        var signal = linked?.Token
            ?? (
                inherited.Signal.CanBeCanceled && !cancellationToken.CanBeCanceled
                    ? inherited.Signal
                    : cancellationToken
            );
        var defaulted = fallback switch
        {
            BidiDefault.Assertion => E2EDefaults.AssertionTimeout,
            BidiDefault.Test => E2EDefaults.TestTimeout,
            _ => actionTimeout,
        };

        // A call that owns its timeout (a navigation, a wait) takes the harness's only for the action default, as upstream's `context.operation()` does.
        var inheritedTimeout = ownsTimeout || fallback != BidiDefault.Action ? null : inherited.Timeout;
        var budget = timeout is { } own ? (own == TimeSpan.Zero ? Time.Unbounded : own) : inheritedTimeout ?? defaulted;
        // The budget's reason travels only with the harness's own signal: a caller's token of its own is a cancel.
        var timeoutSignal = signal == inherited.Signal || linked is not null ? inherited.TimeoutSignal : default;
        return inherited with { Timeout = budget, Signal = signal, TimeoutSignal = timeoutSignal };
    }
}

/// <summary>
/// What <c>context</c> and every <c>screen</c> of a bidi target share: <c>url</c>, <c>goto</c>, and <c>evaluate</c>, on the tab a call names. The
/// browser's calls name no screen, so they go to the shown tab; a screen's name that screen's tab. Upstream's <c>PageMembers</c> and
/// <c>pageMembers</c> in <c>page-members.ts</c>, with the step helpers both build their members with.
/// </summary>
internal sealed class PageMembers
{
    private readonly BidiSurface _surface;
    private readonly BidiSteps _steps;
    private readonly Func<string, string> _resolveUrl;
    private readonly string _owner;

    /// <summary>The page members of <paramref name="owner"/> (<c>context</c>, or <c>screen</c>), which names them in their failures and steps.</summary>
    public PageMembers(BidiSurface surface, BidiSteps steps, Func<string, string> resolveUrl, string owner)
    {
        _surface = surface;
        _steps = steps;
        _resolveUrl = resolveUrl;
        _owner = owner;
    }

    /// <summary>Resolves a URL a test wrote against the app's: relative to <c>app.url</c> on the run's port, refused for a scheme the harness refuses. Upstream's <c>urlResolver</c>.</summary>
    public static Func<string, string> UrlResolver(EngineAppInfo app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return url => Urls.ResolveNavigationUrl(url, app.Base);
    }

    /// <summary>Whether a value is a secret handle or holds one in a list or a dictionary, at any depth. Upstream's <c>holdsSecret</c>.</summary>
    internal static bool HoldsSecret(object? value, HashSet<object>? seen = null)
    {
        if (value is Secret)
        {
            return true;
        }

        if (value is null or string || value.GetType().IsPrimitive)
        {
            return false;
        }

        seen ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (!seen.Add(value))
        {
            return false;
        }

        return value switch
        {
            IDictionary dictionary => dictionary.Values.Cast<object?>().Any(item => HoldsSecret(item, seen)),
            IEnumerable list => list.Cast<object?>().Any(item => HoldsSecret(item, seen)),
            _ => false,
        };
    }

    /// <summary>Navigates to an allowed URL; resolves once the page loaded, or once its DOM is parsed with <see cref="GotoWaitUntil.DomContentLoaded"/>. Upstream's <c>goto</c>.</summary>
    public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        var api = $"{_owner}.goto";
        return _steps.RunAsync(
            api,
            url,
            options?.Timeout,
            BidiDefault.Test,
            cancellationToken,
            async call =>
            {
                var waitUntil = options?.WaitUntil ?? GotoWaitUntil.Load;
                if (waitUntil is not (GotoWaitUntil.Load or GotoWaitUntil.DomContentLoaded))
                {
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        $"{api}({{ waitUntil }}) takes 'load' or 'domcontentloaded' on a bidi() target, not {JsonSerializer.Serialize(waitUntil == GotoWaitUntil.NetworkIdle ? "networkidle" : waitUntil.ToString())}"
                    );
                }

                await _surface
                    .NavigateAsync(
                        _resolveUrl(url),
                        waitUntil == GotoWaitUntil.Load ? ReadinessState.Complete : ReadinessState.Interactive,
                        call,
                        api
                    )
                    .ConfigureAwait(false);
                return true;
            },
            ownsTimeout: true
        );
    }

    /// <summary>Returns the current URL. Upstream's <c>url</c>.</summary>
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) =>
        _steps.RunAsync($"{_owner}.url", "", null, BidiDefault.Action, cancellationToken, call =>
            _surface.CurrentUrlAsync(_surface.TabFor(call), call)
        );

    /// <summary>
    /// Evaluates trusted test code in the page: a string expression whose value is returned, called first if it is a function, with an optional
    /// JSON-safe argument. Upstream's <c>evaluate</c>, whose <c>fn</c> is sent as source text too; C# cannot print a function's source, so the
    /// source is the parameter.
    /// </summary>
    public Task<JsonElement?> EvaluateAsync(
        string function,
        object? arg = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(function);
        var api = $"{_owner}.evaluate";
        return _steps.RunAsync(api, "", null, BidiDefault.Action, cancellationToken, async call =>
        {
            if (HoldsSecret(arg))
            {
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    $"{api} cannot take a secret as its argument: fill it into a field with locator.fill"
                );
            }

            var declaration = Evaluation.EvaluationDeclaration(function, arg is not null);
            var local = Evaluation.LocalValueOf(
                arg is null ? null : JsonSerializer.SerializeToElement(arg, JsonSerializerOptions.Web)
            );
            var report = await _surface
                .EvaluateAsync(_surface.TabFor(call), declaration, local, call, api)
                .ConfigureAwait(false);
            return Evaluation.DecodeEvaluation(report);
        });
    }
}

/// <summary>
/// What a bidi target adds to each screen: <c>url</c>, <c>goto</c>, and <c>evaluate</c> as <c>context</c> has them, on that screen's tab, and
/// selector queries: <c>locator</c> and <c>frameLocator</c>. Upstream's <c>BidiScreenMembers</c> (<c>fixtures.ts</c>), built by
/// <c>screenMembers</c> in <c>page-members.ts</c>. Upstream's harness copies these onto the core screen; C# objects take no members at run
/// time, so a test reads them as <c>screen.Members&lt;BidiScreenMembers&gt;()</c>.
/// </summary>
public sealed class BidiScreenMembers
{
    private readonly PageMembers _page;
    private readonly BidiSteps _steps;

    internal BidiScreenMembers(BidiSurface surface, BidiSteps steps, Func<string, string> resolveUrl)
    {
        _steps = steps;
        _page = new PageMembers(surface, steps, resolveUrl, "screen");
    }

    /// <summary>The page's current URL. Upstream's <c>url()</c>.</summary>
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) => _page.UrlAsync(cancellationToken);

    /// <summary>Navigates this screen's tab to an allowed URL. Upstream's <c>goto()</c>.</summary>
    public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default) =>
        _page.GotoAsync(url, options, cancellationToken);

    /// <summary>Evaluates trusted test code in this screen's page. Upstream's <c>evaluate()</c>.</summary>
    public Task<JsonElement?> EvaluateAsync(
        string function,
        object? arg = null,
        CancellationToken cancellationToken = default
    ) => _page.EvaluateAsync(function, arg, cancellationToken);

    /// <summary>Creates a CSS or XPath locator on this screen. Upstream's <c>locator()</c>.</summary>
    public Locator Locator(string selector)
    {
        var chosen = FrameScreen.RequireSelector("screen.locator", selector);
        var fixture = _steps.Context
            ?? throw new InvalidOperationException(
                "screen.locator reads the attempt's screen: it has no harness here."
            );
        return fixture.Locator(WebLocators.SelectorNode(chosen));
    }

    /// <summary>Creates a screen query scope inside one iframe of this screen. Upstream's <c>frameLocator()</c>.</summary>
    public FrameScreen FrameLocator(string selector)
    {
        var chosen = FrameScreen.RequireSelector("screen.frameLocator", selector);
        var fixture = _steps.Context
            ?? throw new InvalidOperationException(
                "screen.frameLocator reads the attempt's screen: it has no harness here."
            );
        return new FrameScreen(fixture.Root, [chosen]);
    }
}
