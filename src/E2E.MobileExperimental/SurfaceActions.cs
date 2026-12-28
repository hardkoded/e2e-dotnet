// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using CorePoint = E2E.MobileExperimental.Core.Point;
using EnginePoint = E2E.Engine.Point;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>surface-actions.ts</c>.</summary>
internal sealed class SurfaceActions
{
    private readonly ISurfaceHost _host;
    private readonly Func<NodeRef, NodeBinding> _resolveRef;
    private readonly SurfaceScroll _scroll;

    public SurfaceActions(ISurfaceHost host, Func<NodeRef, NodeBinding> resolveRef)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(resolveRef);
        _host = host;
        _resolveRef = resolveRef;
        _scroll = new SurfaceScroll(host);
    }

    public async Task OnNode(NodeRef nodeRef, LocatorAction action, EngineCall operation, InputBudget input)
    {
        ArgumentNullException.ThrowIfNull(nodeRef);
        ArgumentNullException.ThrowIfNull(action);
        var entry = _resolveRef(nodeRef);
        var kind = EngineActionKinds.Of(action);
        if (action is LocatorAction.Fill or LocatorAction.Clear && !entry.TakesText)
        {
            throw SurfaceNodeAction.RefuseFill(entry, kind);
        }

        if (action is LocatorAction.MultiTap multi && multi.Count > Actions.MaxTapCount)
        {
            throw Support.Unsupported(
                $"a device surface taps at most {Actions.MaxTapCount} times in a row; got a count of {multi.Count}"
            );
        }

        await new NodeAction(_host, _scroll, _resolveRef, entry, action, operation, input)
            .PerformAsync()
            .ConfigureAwait(false);
    }

    public async Task OnScreen(LocatorAction action, EngineCall operation, InputBudget input)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action is not (LocatorAction.Swipe or LocatorAction.ScrollTo))
        {
            throw Support.NotActionable(
                $"the screen root takes swipe and scrollTo only, not {EngineActionKinds.Of(action)}; act on a node"
            );
        }

        if (operation.Origin == OperationOrigin.Test)
        {
            await WaitBeforeScreenAction(action, operation, input).ConfigureAwait(false);
        }

        if (action is LocatorAction.Swipe swipe)
        {
            await SwipeScreen(swipe, operation, input).ConfigureAwait(false);
            return;
        }

        var scrollTo = (LocatorAction.ScrollTo)action;
        var (link, rest) = (_host.Link, _host.Rest);
        var before = rest.Latest;
        try
        {
            await Timing
                .RaceAbortAsync(
                    () => link.Track(_scroll.ToEdge(null, scrollTo.Edge, operation, input)),
                    operation.Signal,
                    "perform scrollTo",
                    operation.TimeoutSignal
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw Errors.StaleOr(cause, "perform scrollTo", link.Where);
        }
        finally
        {
            if (input.HasSent)
            {
                rest.MarkAction(before);
            }
        }
    }

    public async Task AtPoint(EnginePoint point, PointerAction action, EngineCall operation, InputBudget input)
    {
        ArgumentNullException.ThrowIfNull(action);
        var (options, rest) = (_host.Options, _host.Rest);
        if (operation.Origin == OperationOrigin.Test && !rest.WasReadSinceAction)
        {
            await rest.WaitOutTransition(operation, input).ConfigureAwait(false);
        }

        var label = $"{EngineActionKinds.Of(action)} at point";
        var guarded = options.Platform == Platform.Ios && IsGuarded(action);
        var before = guarded ? await _host.CheckKeyboard(operation, input).ConfigureAwait(false) : rest.Latest;
        if (before is not null && (guarded || rest.WasReadSinceAction))
        {
            var shown = Support.ShownViewport(before.Viewport, options.Platform);
            var (width, height) = (shown.Width, shown.Height);
            var screen = new Rect(0, 0, width, height);
            var points = new List<EnginePoint> { point };
            if (action is PointerAction.SwipeTo swipeTo)
            {
                points.Add(swipeTo.Target);
            }

            foreach (var at in points)
            {
                if (!Support.Contains(screen, new CorePoint(at.X, at.Y)))
                {
                    throw Support.NotActionable(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{label} failed: point ({at.X}, {at.Y}) is outside the {width}x{height} screen. Nothing was sent."
                        )
                    );
                }
            }
        }

        if (before is not null && guarded)
        {
            RefuseKeyboard(
                string.Create(CultureInfo.InvariantCulture, $"{label} failed: point ({point.X}, {point.Y})"),
                new CorePoint(point.X, point.Y),
                before
            );
        }

        await Send(label, before, operation, input, async driver =>
            {
                await Actions.PointerInteraction(driver, point, action, input).ConfigureAwait(false);
                if (action is PointerAction.SwipeTo)
                {
                    rest.NoteGesture(operation);
                }
            })
            .ConfigureAwait(false);
    }

    public async Task TypeText(string text, bool replace, EngineCall operation, InputBudget input)
    {
        if (replace)
        {
            throw Support.Unsupported(
                "the focused field cannot be cleared without a node; type into a listed field by id to replace its value"
            );
        }

        await Send(
                "keyboard.type",
                _host.Rest.Latest,
                operation,
                input,
                driver => input.Send(call => driver.TypeText(new TypeParams { Text = text, Sensitive = false }, call)),
                false
            )
            .ConfigureAwait(false);
    }

    public async Task PressFocusedKey(string key, EngineCall operation, InputBudget input)
    {
        var sent = Keyboard.SoftKeyFor(key);
        await Send(
                "keyboard.press",
                _host.Rest.Latest,
                operation,
                input,
                driver => input.Send(call => Keyboard.SendSoftKey(driver, sent, call)),
                false
            )
            .ConfigureAwait(false);
    }

    public Task DismissKeyboard(EngineCall operation, InputBudget input) =>
        Send(
            "keyboard.dismiss",
            _host.Rest.Latest,
            operation,
            input,
            driver => input.Send(call => driver.DismissKeyboard(call)),
            false
        );

    public Task Back(EngineCall operation, InputBudget input) =>
        Send("back", _host.Rest.Latest, operation, input, driver => input.Send(call => driver.Back(call)));

    private async Task WaitBeforeScreenAction(LocatorAction action, EngineCall operation, InputBudget input)
    {
        var (rest, transitionMs) = (_host.Rest, _host.Settings.TransitionMs);
        var continues = action is LocatorAction.Swipe { Continuation: true };
        var interval = continues ? Math.Min(transitionMs, SurfaceSettings.DefaultTransitionMs) : transitionMs;
        await rest.WaitOutTransition(operation, input, interval, rest.BeforeScreenAction(action)).ConfigureAwait(false);
    }

    private async Task SwipeScreen(LocatorAction.Swipe action, EngineCall operation, InputBudget input)
    {
        var (link, rest) = (_host.Link, _host.Rest);
        var screen = await _scroll.FullScreen(operation, input).ConfigureAwait(false);
        var drags = _scroll.ScreenDrags(screen, action);
        try
        {
            await link.Input("swipe", operation, async _ =>
                {
                    await _scroll
                        .Pan(drags, action.Duration.TotalMilliseconds, input, operation.Signal)
                        .ConfigureAwait(false);
                    if (operation.Origin != OperationOrigin.Test)
                    {
                        await rest.SettleScreen(input, operation.Signal).ConfigureAwait(false);
                    }

                    return true;
                })
                .ConfigureAwait(false);
        }
        finally
        {
            if (input.HasSent)
            {
                rest.NoteGesture(operation);
                rest.MarkAction(screen);
            }
        }
    }

    private async Task Send(
        string label,
        Screen? before,
        EngineCall operation,
        InputBudget input,
        Func<IOpenMobileDriver, Task> work,
        bool settles = true
    )
    {
        var (link, rest) = (_host.Link, _host.Rest);
        try
        {
            await link.Input(label, operation, async driver =>
                {
                    await work(driver).ConfigureAwait(false);
                    if (settles && operation.Origin == OperationOrigin.Agent)
                    {
                        await rest.SettleScreen(input, operation.Signal).ConfigureAwait(false);
                    }

                    return true;
                })
                .ConfigureAwait(false);
        }
        finally
        {
            if (input.HasSent)
            {
                rest.MarkAction(before);
            }
        }
    }

    private static bool IsGuarded(PointerAction action) =>
        action is PointerAction.Tap or PointerAction.DoubleTap or PointerAction.LongPress;

    private static void RefuseKeyboard(string what, CorePoint point, Screen screen)
    {
        var raw = screen.Capture.Raw;
        var keyboard = screen.Keyboard;
        var viewport = screen.Viewport;
        var placed = keyboard is { Width: > 0, Height: > 0 };
        if (placed && Support.Contains(keyboard!.Value, point))
        {
            throw Support.NotActionable(Support.UnderKeyboard(what));
        }

        if (raw.Keyboard is KeyboardInfo.Unknown)
        {
            throw Support.NotActionable(
                $"{what} may be under the soft keyboard: the screen was read with nodes left out (the tree was cut), so the keyboard cannot be placed. Act on a listed node instead. Nothing was sent."
            );
        }

        if (!placed)
        {
            if (raw.Keyboard is KeyboardInfo.Visible)
            {
                throw Support.NotActionable(
                    $"{what} may be under the soft keyboard: its position is unknown. Nothing was sent."
                );
            }

            return;
        }

        var box = keyboard!.Value;
        var bottom = box.Y + box.Height;
        var gap = viewport.Height - bottom;
        var width = Math.Min(viewport.Width, box.X + box.Width) - Math.Max(0, box.X);
        var onCompactDock =
            Math.Min(viewport.Width, viewport.Height) < 600
            && width >= viewport.Width * 0.95
            && gap > 0
            && gap <= 60
            && point.Y >= bottom;
        var onAccessory = raw.Nodes.Any(node =>
            node.OnKeyboard
            && !node.Invisible
            && node.Role != "Other"
            && node.Role != "Window"
            && node.Rect.Width > 0
            && node.Rect.Height > 0
            && node.Rect.Height < viewport.Height * 0.4
            && Support.Contains(node.Rect, point)
        );
        if (onCompactDock || onAccessory)
        {
            throw Support.NotActionable(Support.UnderKeyboard(what));
        }
    }
}
