// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// What this engine adds to each <c>screen</c> of a <c>context</c>: the window's own URL, a CSS locator in it, code run in its page, and its reload.
/// The harness makes one per screen, over a context whose operations name that window. Upstream's <c>ElectronScreenMembers</c>
/// (<c>screen-members.ts</c>), whose <c>createScreenMembers</c> is <see cref="Create"/>. Upstream's harness copies these onto the core screen; C#
/// objects take no members at run time, so a test reads them as <c>screen.Members&lt;ElectronScreenMembers&gt;()</c> (<see cref="WindowScreen.Members{T}"/>).
/// </summary>
public sealed class ElectronScreenMembers
{
    private readonly ElectronSurface _surface;
    private readonly Func<OperationContext> _operation;
    private readonly EngineFixtureContext? _context;

    private ElectronScreenMembers(
        ElectronSurface surface,
        Func<OperationContext> operation,
        EngineFixtureContext? context
    )
    {
        _surface = surface;
        _operation = operation;
        _context = context;
    }

    /// <summary>The members of the screen <paramref name="context"/>'s operations name. Upstream's <c>createScreenMembers</c>.</summary>
    internal static ElectronScreenMembers Create(ElectronSurface surface, EngineFixtureContext context)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(context);
        return new ElectronScreenMembers(surface, context.Operation, context);
    }

    /// <summary>
    /// .NET-only: the members of the screen <paramref name="operation"/> names, with no harness to record their steps and no locators. For a test that drives
    /// the engine's surface the way the harness does.
    /// </summary>
    internal static ElectronScreenMembers Over(
        ElectronSurface surface,
        Func<OperationContext> operation,
        Action<string, EngineStepBudget>? declared = null
    )
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(operation);
        return new ElectronScreenMembers(surface, operation, null) { Declared = declared };
    }

    /// <summary>.NET-only: told each step's name and declared budget as it runs, for a test to assert on (upstream's test wraps the step factory).</summary>
    internal Action<string, EngineStepBudget>? Declared { get; init; }

    // Read per call: the first window is another one after a relaunch.
    private AppWindow Window(OperationContext operation) => _surface.ScreenWindow(operation.Screen);

    /// <summary>The window's page's current URL. Rejects with <c>ACTION_FAILED</c> once the window has closed, and on <c>screen</c> while the app has no open window or is not running, as <c>title()</c> does. Upstream's <c>url()</c>.</summary>
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) =>
        RunAsync("url", cancellationToken, operation =>
        {
            operation.Signal.ThrowIfCancellationRequested();
            return Task.FromResult(Window(operation).Page.Url());
        });

    /// <summary>A locator for a CSS selector in this window, for an element no role, label, text, or test id names. It matches as <c>electron.locator</c> does. Upstream's <c>locator()</c>.</summary>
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
        return RunAsync("evaluate", cancellationToken, operation =>
        {
            if (FixtureArguments.HoldsSecret(arg))
            {
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    "screen.evaluate cannot take a secret as its argument: fill it into a field with locator.fill"
                );
            }

            return _surface.EvaluateInWindowAsync(Window(operation), function, arg, operation, "screen.evaluate");
        });
    }

    /// <summary>Reloads the window's document and resolves once it has loaded again. Rejects with <c>ACTION_FAILED</c> in the states <see cref="UrlAsync"/> does. Upstream's <c>reload()</c>.</summary>
    public Task ReloadAsync(CancellationToken cancellationToken = default) =>
        RunAsync<object?>(
            "reload",
            cancellationToken,
            async operation =>
            {
                await _surface.ReloadWindowAsync(Window(operation), operation, "screen.reload").ConfigureAwait(false);
                return null;
            },
            EngineStepBudget.Navigation
        );

    /// <summary>
    /// Runs one member as a recorded <c>resource</c> step of the attempt, as upstream's <c>resource</c> operations are, or as it is without a harness.
    /// The caller's token and the harness's both end the call; the operation takes the action timeout unless the harness set one.
    /// </summary>
    private async Task<T> RunAsync<T>(
        string member,
        CancellationToken cancellationToken,
        Func<OperationContext, Task<T>> body,
        EngineStepBudget? budget = null
    )
    {
        // Upstream's `timeout` of the step: `screen.reload` declares `navigation`, the others the action timeout.
        Declared?.Invoke($"screen.{member}", budget ?? EngineStepBudget.Action);
        async Task<T> Run()
        {
            var inherited = _operation();
            using var linked =
                inherited.Signal.CanBeCanceled && cancellationToken.CanBeCanceled
                    ? CancellationTokenSource.CreateLinkedTokenSource(inherited.Signal, cancellationToken)
                    : null;
            var operation = inherited with
            {
                Timeout = budget is EngineStepBudget.HarnessBudget { Name: "navigation" }
                    ? _context?.Root.Engine.LifecycleTimeout ?? E2EDefaults.TestTimeout
                    : inherited.Timeout ?? E2EDefaults.ActionTimeout,
                Signal = linked?.Token ?? (cancellationToken.CanBeCanceled ? cancellationToken : inherited.Signal),
            };
            return await body(operation).ConfigureAwait(false);
        }

        return _context is null
            ? await Run().ConfigureAwait(false)
            : await _context
                .RunOperationAsync(
                    StepKind.Resource,
                    $"screen.{member}",
                    "",
                    Run,
                    null,
                    budget ?? EngineStepBudget.None
                )
                .ConfigureAwait(false);
    }
}
