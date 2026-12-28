// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// What this engine adds to each <c>screen</c> of a <c>context</c>: the window's own URL and a wait for it, a CSS locator in it, code run in its
/// page, its reload, and its mouse. Its keys are <see cref="ElectronKeyboard"/>, its <c>screen.Keyboard</c>. The harness makes one per screen, with a
/// step builder whose calls name that window. Upstream's <c>ElectronScreenMembers</c> (<c>screen-members.ts</c>). Upstream's harness copies these
/// onto the core screen; C# objects take no members at run time, so a test reads them as <c>screen.Members&lt;ElectronScreenMembers&gt;()</c>
/// (<see cref="Screen.Members{T}"/>).
/// </summary>
public sealed class ElectronScreenMembers
{
    private readonly EngineFixtureContext _context;
    private readonly Func<CancellationToken, Task<string>> _url;
    private readonly Func<TextMatch, TimeSpan?, CancellationToken, Task> _waitForUrl;
    private readonly Func<string, object?, CancellationToken, Task<object?>> _evaluate;
    private readonly Func<ActionOptions?, CancellationToken, Task> _reload;

    private ElectronScreenMembers(ElectronSurface surface, Screen screen, EngineStepFactory step)
    {
        _context = new EngineFixtureContext(screen);
        var conditions = new WindowConditions(surface, screen);
        Mouse = ElectronMouse.Create(surface, step);
        _url = Url(surface, step);
        _waitForUrl = conditions.WaitForUrl(step);
        _evaluate = Evaluating(surface, step);
        _reload = Reloading(surface, step);
    }

    /// <summary>The members of one screen, whose calls name its own window. Upstream's <c>createScreenMembers</c>.</summary>
    internal static ElectronScreenMembers Create(ElectronSurface surface, Screen screen, EngineStepFactory step)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(step);
        return new ElectronScreenMembers(surface, screen, step);
    }

    /// <summary>Pointer input to this window, in viewport CSS pixels. Upstream's <c>mouse</c>.</summary>
    public ElectronMouse Mouse { get; }

    /// <summary>The window's page's current URL. Rejects with <c>ACTION_FAILED</c> once the window has closed, and on <c>screen</c> while the app has no open window; an app that is not running is <c>APP_NOT_OPEN</c>. Upstream's <c>url()</c>.</summary>
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) => _url(cancellationToken);

    /// <summary>
    /// Waits for this window's URL to match: a string is an absolute URL, never a glob or a path; a <see cref="System.Text.RegularExpressions.Regex"/>
    /// is tested against it. Rejects with <c>ASSERTION_FAILED</c> after <paramref name="timeout"/>, or else the remaining test timeout. Upstream's
    /// <c>waitForURL</c>.
    /// </summary>
    public Task WaitForUrlAsync(TextMatch url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        return _waitForUrl(url, timeout, cancellationToken);
    }

    /// <summary>A locator for a CSS selector in this window, for an element no role, label, text, or test id names. It matches in the window's document and in each shadow root (an open one, or a closed one a script attached), one root at a time, and never enters a frame. Upstream's <c>locator()</c>.</summary>
    public Locator Locator(string selector) => FixtureArguments.SelectorLocator(_context, selector, "screen.locator()");

    /// <summary>
    /// Runs <paramref name="function"/> in the window's page, with the app's own globals, and returns what it returns as plain data: JSON, or null
    /// when it returns nothing. <paramref name="function"/> is the source of a function expression, <c>(arg) =&gt; ...</c>: it cannot close over the
    /// test's variables, so pass them as <paramref name="arg"/>. Rejects with <c>ACTION_FAILED</c> in the states <see cref="UrlAsync"/> does.
    /// Upstream's <c>evaluate(fn, arg)</c>, whose <c>fn</c> is sent as source text too; C# cannot print a function's source, so the source is the parameter.
    /// </summary>
    public Task<object?> EvaluateAsync(
        string function,
        object? arg = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(function);
        return _evaluate(function, arg, cancellationToken);
    }

    /// <summary>Reloads the window's document and resolves once it has loaded again. Rejects with <c>ACTION_FAILED</c> in the states <see cref="UrlAsync"/> does. Upstream's <c>reload()</c>.</summary>
    public Task ReloadAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        _reload(options, cancellationToken);

    private static Func<CancellationToken, Task<string>> Url(ElectronSurface surface, EngineStepFactory step)
    {
        var run = step.Step<CancellationToken, string>(new EngineStepOptions { Name = "screen.url" }, (call, token) =>
            ElectronExtension.RunAsync(call, token, async operation =>
            {
                operation.Signal.ThrowIfCancellationRequested();
                try
                {
                    return await surface.ScreenUrlAsync(operation.Screen, operation).ConfigureAwait(false);
                }
                catch (EngineException ex) when (ex.Retryable)
                {
                    // Upstream's windowMembers.read: a retryable screen read is an ACTION_FAILED and says why it was waiting.
                    throw new TestException("ACTION_FAILED", ex.Message, ex);
                }
            })
        );
        return cancellationToken => run(cancellationToken);
    }

    private static Func<string, object?, CancellationToken, Task<object?>> Evaluating(
        ElectronSurface surface,
        EngineStepFactory step
    )
    {
        var run = step.Step<string, (object? Arg, CancellationToken Token), object?>(
            new EngineStepOptions { Name = "screen.evaluate" },
            (call, function, bound) => ElectronExtension.RunAsync(call, bound.Token, operation =>
                {
                    if (FixtureArguments.HoldsSecret(bound.Arg))
                    {
                        throw new ConfigurationException(
                            "POLICY_DENIED",
                            "screen.evaluate cannot take a secret as its argument: fill it into a field with locator.fill"
                        );
                    }

                    return surface.EvaluateInWindowAsync(
                        surface.ScreenWindow(operation.Screen),
                        function,
                        bound.Arg,
                        operation,
                        "screen.evaluate"
                    );
                })
        );
        return (function, arg, cancellationToken) => run(function, (arg, cancellationToken));
    }

    private static Func<ActionOptions?, CancellationToken, Task> Reloading(
        ElectronSurface surface,
        EngineStepFactory step
    )
    {
        var run = step.Step<ActionOptions?, CancellationToken, bool>(
            new EngineStepOptions
            {
                Name = "screen.reload",
                Timeout = args =>
                    (args[0] as ActionOptions)?.Timeout is { } timeout
                        ? EngineStepBudget.Of(timeout)
                        : EngineStepBudget.Navigation,
            },
            (call, _, token) => ElectronExtension.RunAsync(call, token, async operation =>
                {
                    await surface
                        .ReloadWindowAsync(surface.ScreenWindow(operation.Screen), operation, "screen.reload")
                        .ConfigureAwait(false);
                    return true;
                })
        );
        return (options, cancellationToken) =>
        {
            Keyboard.CheckOptions("screen.reload", options);
            return run(options, cancellationToken);
        };
    }
}
