// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;

namespace E2E.Desktop;

/// <summary>
/// Physical pointer input to one window, in window points (from its top-left corner). Requires <see cref="DesktopOptions.PhysicalInput"/>.
/// Each call is a <c>screen.mouse.&lt;method&gt;</c> step. Upstream's <c>DesktopMouse</c> (<c>fixtures.ts</c>), built by
/// <c>createDesktopMouse</c> of <c>mouse.ts</c>.
/// </summary>
public sealed class DesktopMouse
{
    private readonly Func<double, double, DesktopMouseMoveOptions?, CancellationToken, Task> _move;
    private readonly Func<DesktopMouseButtonOptions?, CancellationToken, Task> _down;
    private readonly Func<DesktopMouseButtonOptions?, CancellationToken, Task> _up;

    private DesktopMouse(Func<DesktopSurface> surface, EngineStepFactory step)
    {
        _move = Moving(surface, step);
        _down = Pressing(surface, step, "down", static (desktop, button, operation) =>
            desktop.MouseDownAsync(button, operation)
        );
        _up = Pressing(surface, step, "up", static (desktop, button, operation) =>
            desktop.MouseUpAsync(button, operation)
        );
    }

    /// <summary>The mouse of one screen. Upstream's <c>createDesktopMouse</c>.</summary>
    internal static DesktopMouse Create(Func<DesktopSurface> surface, EngineStepFactory step)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(step);
        return new DesktopMouse(surface, step);
    }

    /// <summary>
    /// Moves the real pointer to a point of this window. While a button is held down it sends drag events, so the app gets continuous drag
    /// updates and stays paused in the drag until <see cref="UpAsync"/>. Upstream's <c>move</c>.
    /// </summary>
    public Task MoveAsync(
        double x,
        double y,
        DesktopMouseMoveOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        Keyboard.CheckOptions("screen.mouse.move", options);
        return _move(x, y, options, cancellationToken);
    }

    /// <summary>
    /// Presses a button where the pointer is in this window, without releasing it; call <see cref="MoveAsync"/> first. The left button by
    /// default. Upstream's <c>down</c>.
    /// </summary>
    public Task DownAsync(DesktopMouseButtonOptions? options = null, CancellationToken cancellationToken = default)
    {
        Keyboard.CheckOptions("screen.mouse.down", options);
        return _down(options, cancellationToken);
    }

    /// <summary>
    /// Releases a button held on this screen (the screen that pressed it or last dragged it); the left button by default. A button that is
    /// not held on this screen does nothing. Upstream's <c>up</c>.
    /// </summary>
    public Task UpAsync(DesktopMouseButtonOptions? options = null, CancellationToken cancellationToken = default)
    {
        Keyboard.CheckOptions("screen.mouse.up", options);
        return _up(options, cancellationToken);
    }

    private static Func<double, double, DesktopMouseMoveOptions?, CancellationToken, Task> Moving(
        Func<DesktopSurface> surface,
        EngineStepFactory step
    )
    {
        var run = step.Step<MoveArguments, CancellationToken, bool>(
            new EngineStepOptions
            {
                Name = "screen.mouse.move",
                Label = args => PointLabel((MoveArguments)args[0]!),
                Timeout = args => Budgeted(((MoveArguments)args[0]!).Options),
            },
            async (call, given, token) =>
            {
                if (!double.IsFinite(given.X) || !double.IsFinite(given.Y))
                {
                    throw new TestException("INVALID_ARGUMENT", "screen.mouse.move(x, y) takes two finite numbers");
                }

                if (given.Options?.Steps is < 1 or > Mouse.MaxSteps)
                {
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        $"screen.mouse.move({{ steps }}) takes a whole number from 1 to {Mouse.MaxSteps}"
                    );
                }

                await RunAsync(call, token, operation =>
                        surface().MouseMoveAsync(given.X, given.Y, given.Options?.Steps, operation)
                    )
                    .ConfigureAwait(false);
                return true;
            }
        );
        return (x, y, options, cancellationToken) => run(new MoveArguments(x, y, options), cancellationToken);
    }

    private static Func<DesktopMouseButtonOptions?, CancellationToken, Task> Pressing(
        Func<DesktopSurface> surface,
        EngineStepFactory step,
        string method,
        Func<DesktopSurface, DesktopMouseButton, DesktopOperation, Task> send
    )
    {
        var run = step.Step<DesktopMouseButtonOptions?, CancellationToken, bool>(
            new EngineStepOptions
            {
                Name = "screen.mouse." + method,
                Label = args => ButtonLabel(args[0] as DesktopMouseButtonOptions),
                Timeout = args => Budgeted(args[0] as DesktopMouseButtonOptions),
            },
            async (call, options, token) =>
            {
                var button = options?.Button ?? DesktopMouseButton.Left;
                if (!Enum.IsDefined(button))
                {
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        $"screen.mouse.{method} takes {{ button: 'left' | 'right' | 'middle' }}"
                    );
                }

                await RunAsync(call, token, operation => send(surface(), button, operation)).ConfigureAwait(false);
                return true;
            }
        );
        return (options, cancellationToken) => run(options, cancellationToken);
    }

    /// <summary>The surface operation of one step: its budget and screen, ended by the step's signal or the caller's token.</summary>
    private static async Task RunAsync(
        EngineCall call,
        CancellationToken cancellationToken,
        Func<DesktopOperation, Task> body
    )
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(call.Signal, cancellationToken);
        var timeout = call.Timeout > TimeSpan.Zero ? call.Timeout : E2EDefaults.ActionTimeout;
        await body(
                new DesktopOperation(
                    call.Origin,
                    (int)Math.Min(timeout.TotalMilliseconds, int.MaxValue),
                    linked.Token,
                    call.ScreenId,
                    call.TimeoutSignal
                )
            )
            .ConfigureAwait(false);
    }

    private static EngineStepBudget Budgeted(ActionOptions? options) =>
        options?.Timeout is { } timeout ? EngineStepBudget.Of(timeout) : EngineStepBudget.Action;

    /// <summary>Upstream's <c>pointLabel</c>.</summary>
    private static string PointLabel(MoveArguments given) =>
        double.IsFinite(given.X) && double.IsFinite(given.Y)
            ? string.Create(CultureInfo.InvariantCulture, $"({given.X}, {given.Y})")
            : "";

    /// <summary>Upstream's <c>buttonLabel</c>.</summary>
    private static string ButtonLabel(DesktopMouseButtonOptions? options) =>
        options?.Button switch
        {
            DesktopMouseButton.Right => "right",
            DesktopMouseButton.Middle => "middle",
            _ => "",
        };

    private sealed record MoveArguments(double X, double Y, DesktopMouseMoveOptions? Options);
}
