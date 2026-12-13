// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using static E2E.Desktop.DesktopWindows;
using static E2E.Desktop.NodeChecks;

namespace E2E.Desktop;

internal sealed partial class DesktopSurface
{
    /// <summary>How far a swipe scrolls, in screens of the scrolled area, by its momentum: the web engine's strides, so a momentum means the same on every engine.</summary>
    private static double SwipePages(Momentum? momentum) =>
        momentum switch
        {
            Momentum.Fast => 1.5,
            Momentum.Slow => 0.75,
            _ => 0.5,
        };

    /// <summary>The names the driver gives a scroll's direction.</summary>
    private static string DirectionName(ScrollDirection direction) =>
        direction switch
        {
            ScrollDirection.Up => "up",
            ScrollDirection.Down => "down",
            ScrollDirection.Left => "left",
            ScrollDirection.Right => "right",
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown direction."),
        };

    // --- acting ---

    private string RefOf(NodeBinding binding, string action) =>
        binding.Ref
        ?? throw NotActionable(
            $"node {binding.Id} ({binding.Role ?? "unknown"}) is not a control the engine can {action}"
        );

    /// <summary>Upstream's <c>perform</c>.</summary>
    public async Task PerformAsync(string refId, LocatorAction action, DesktopOperation context)
    {
        ArgumentNullException.ThrowIfNull(action);
        var operation = context.WithDeadline();
        // Taken before the first wait: a key this call sends belongs to the attempt open when it began.
        var owner = _attempt;
        var kind = EngineActionKinds.Of(action);
        // Only a call that names a window lists them here: one that names none acts on the node's own window, as read.
        var listed = operation.Screen is null
            ? null
            : await OwnWindowsAsync(operation, WindowListing.AppMustRun).ConfigureAwait(false);
        var where = listed is null ? CallWindow.Active : Named(operation.Screen, listed);
        if (refId == DesktopNodes.RootId)
        {
            // The window is in view unless it is minimized: toHaveScreenshot on a window locator scrolls it into view first.
            if (action is LocatorAction.ScrollIntoView)
            {
                var shown = await CaptureAsync(operation).ConfigureAwait(false);
                if (shown is null || shown.Root.States?.Hidden is true)
                {
                    throw NotActionable(
                        "the window is not on screen (minimized, or closed), so it cannot be brought into view"
                    );
                }

                return;
            }

            if (action is not LocatorAction.Swipe rootSwipe)
            {
                throw NotActionable($"the window takes swipe and scrollIntoView only, not {kind}; act on a node");
            }

            // The root is the window as it is now: read it again, since a locate or a restart may have moved on from the last observation.
            var screen = await CaptureAsync(operation).ConfigureAwait(false);
            if (screen is not null)
            {
                Remember(screen);
            }

            var horizontal = rootSwipe.Direction is ScrollDirection.Left or ScrollDirection.Right;
            var target = horizontal ? screen?.ScrollTargets?.Horizontal : screen?.ScrollTargets?.Vertical;
            if (target is null && screen?.CutShort == true)
            {
                throw PartialRead($"what in it scrolls {(horizontal ? "sideways" : "up and down")}");
            }

            if (target is null)
            {
                throw NotActionable($"the window has nothing that scrolls {(horizontal ? "sideways" : "up and down")}");
            }

            await ScrollAsync(Binding(target, where), rootSwipe.Direction, rootSwipe.Momentum, operation)
                .ConfigureAwait(false);
            await SettleAsync(operation).ConfigureAwait(false);
            return;
        }

        var binding = Binding(refId, where);
        switch (action)
        {
            case LocatorAction.Tap:
            {
                var scrolled = await ShownAsync(binding, "tap", operation).ConfigureAwait(false);
                Task Click() => RefCommandAsync("click", binding, operation);
                if (scrolled)
                {
                    await AfterChangeAsync("click", Click).ConfigureAwait(false);
                }
                else
                {
                    await Click().ConfigureAwait(false);
                }

                break;
            }

            case LocatorAction.SecondaryTap:
                // The driver checks the control offers a context menu, live, before it scrolls one out of view into view (or refuses one it cannot
                // reach), and counts a failure after that scroll as delivered: the observed actions may be from a read that stalled, which proves
                // no menu absent.
                await RefCommandAsync("rightClick", binding, operation).ConfigureAwait(false);
                break;
            case LocatorAction.DoubleTap:
                // A double click needs the real pointer; declared with `physicalInput` alone. A node with no ref (a plain view, text) takes it at its center.
                if (binding.Ref is null)
                {
                    await PointAtNodeAsync(binding, "doubleTap", where, operation).ConfigureAwait(false);
                    return;
                }

                await RefCommandAsync("doubleClick", binding, operation).ConfigureAwait(false);
                break;
            case LocatorAction.Focus:
                await RefCommandAsync("focus", binding, operation).ConfigureAwait(false);
                break;
            case LocatorAction.Clear:
                await RefCommandAsync("clear", binding, operation).ConfigureAwait(false);
                break;
            case LocatorAction.Check:
                // The driver reads the live state, so a box already right gets nothing; the observed state may be stale. A box it must press while a
                // scroll area holds it out of view is scrolled into view first, or refused, as a tap is.
                await RefCommandAsync("check", binding, operation).ConfigureAwait(false);
                break;
            case LocatorAction.Uncheck:
                await RefCommandAsync("uncheck", binding, operation).ConfigureAwait(false);
                break;
            case LocatorAction.ScrollIntoView:
                // A node outside the window is read offscreen, as hidden, so one not hidden is in view already. It is scrolled only when it can be (a
                // ref and the driver's ScrollTo): most static text has no ref, and a button need not take the scroll action, which an element
                // screenshot asks for before it captures.
                if (!binding.States.Hidden && (binding.Ref is null || !binding.Actions.Contains("ScrollTo")))
                {
                    break;
                }

                await RefCommandAsync("scrollTo", binding, operation).ConfigureAwait(false);
                break;
            case LocatorAction.Hover:
                if (binding.Ref is null)
                {
                    await PointAtNodeAsync(binding, "hover", where, operation).ConfigureAwait(false);
                    return;
                }

                await RefCommandAsync("hover", binding, operation).ConfigureAwait(false);
                break;
            case LocatorAction.Fill fill:
                await RefCommandAsync("setValue", binding, operation, new ActExtras { Value = fill.Value })
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Press press:
            {
                // A key the engine cannot press is refused before focus moves, and so is one this Mac's keyboard layout cannot type (a digit shortcut on AZERTY).
                var combo = DesktopKeys.ToCombo(press.Key, Platform);
                var window = binding.WindowId
                    ?? throw NotActionable(
                        $"node {binding.Id} belongs to a status item, in no window, and a key goes through a window; fill() sets a field's text there"
                    );
                try
                {
                    await ReadAsync(
                            (driver, _) => driver.CheckComboAsync(combo),
                            new DriverCall
                            {
                                Label = "press",
                                Input = false,
                                Signal = operation.Signal,
                                TimeoutMs = operation.TimeoutMs,
                            }
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    throw DesktopDriverCalls.Translate(cause, "press", false);
                }

                // With `physicalInput` the key goes through the real keyboard to the window in front: the control's window comes forward first, so a control in a
                // window a test made active while another held the keyboard can take focus. The checks below still run before the key.
                if (Options.PhysicalInput && _appProcess.Pid is { } pid)
                {
                    await RaiseAsync(pid, window, operation).ConfigureAwait(false);
                }
                // A call that names the window sends its key there, whichever window holds the keyboard: it is made the key window first.
                else if (listed is not null)
                {
                    await MakeKeyAsync(window, listed, $"press {press.Key}", operation).ConfigureAwait(false);
                }

                await RefCommandAsync("focus", binding, operation).ConfigureAwait(false);
                try
                {
                    // The key goes to the process, which hands it to its key window: with another window that could be it, the control's must be the one
                    // shown focused. A window on another Space, which the window list shows as not visible, is still the control's: with `physicalInput` the press
                    // brings it forward.
                    var windows = await OwnWindowsAsync(operation).ConfigureAwait(false);
                    var home = windows.FirstOrDefault(candidate => candidate.Id == window)
                        ?? throw NotActionable($"the window node {binding.Id} was read in is gone");
                    if (home.Minimized == true)
                    {
                        throw NotActionable(
                            $"the window node {binding.Id} was read in is minimized, so no key reaches it"
                        );
                    }

                    var rivals = windows.Where(candidate =>
                        candidate.Id != window && candidate.Visible != false && candidate.Minimized != true
                    );
                    if (rivals.Any() && home.IsFocused != true)
                    {
                        throw NotActionable(
                            $"node {binding.Id} is in a window that cannot be shown to be the app's key window, so the key could land in another window"
                        );
                    }

                    // Focusing can hand focus on (a dialog it opens): the key goes only when the control still holds it.
                    if (!await HoldsFocusAsync(binding, window, operation).ConfigureAwait(false))
                    {
                        throw NotActionable(
                            $"node {binding.Id} did not keep keyboard focus, so the key would land on another control"
                        );
                    }

                    await SendKeyAsync(combo, window, $"press {press.Key}", operation, owner, binding.Ref)
                        .ConfigureAwait(false);
                }
                catch (EngineException cause) when (cause.Retryable)
                {
                    // The focus already moved: a retry of the whole press would focus the control a second time, which an app's focus handler sees.
                    throw new EngineException(
                        "ACTION_MAY_HAVE_COMMITTED",
                        $"press {press.Key}: {cause.Message} (the control was already focused)",
                        retryable: false,
                        cause
                    );
                }

                break;
            }

            case LocatorAction.Select select:
                await SelectAsync(binding, OptionLabel(select), operation).ConfigureAwait(false);
                break;
            case LocatorAction.Swipe swipe:
                await ScrollAsync(binding, swipe.Direction, swipe.Momentum, operation).ConfigureAwait(false);
                break;
            default:
                // Not declared in `actions` (engine.ts), so the harness never sends them; kept exhaustive.
                throw Unsupported($"the desktop engine cannot perform {kind}");
        }

        await SettleAsync(operation).ConfigureAwait(false);
    }

    /// <summary>The agent reads the screen right after acting, so its actions let the UI settle first; a test's own steps verify with <c>expect</c>.</summary>
    private async Task SettleAsync(DesktopOperation operation)
    {
        if (operation.Origin == OperationOrigin.Agent)
        {
            await LaunchOwnership
                .SleepAsync(Math.Min(Options.SettleMs, operation.TimeoutMs), operation.Signal)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Refuses a tap on a node the read found off screen, which accessibility would press all the same: one a scroll area holds out of view. When
    /// the driver can scroll it into view, it does, and answers only once the element shows: a fresh read could not tell a look-alike node that
    /// moved from its siblings.
    /// </summary>
    private async Task<bool> ShownAsync(NodeBinding binding, string what, DesktopOperation operation)
    {
        if (!binding.States.Hidden)
        {
            return false;
        }

        // Only a node a scroll area holds out of view is scrolled: the driver checks it shows by its frame and the scroll areas around it, which a
        // minimized window or a collapsed control would pass unchanged.
        if (binding.ScrolledOut && binding.Ref is not null && binding.Actions.Contains("ScrollTo"))
        {
            await RefCommandAsync("scrollTo", binding, operation).ConfigureAwait(false);
            return true;
        }

        throw NotActionable(
            $"node {binding.Id} is not on screen, so a {what} would reach a control the user cannot; scroll it into view first"
        );
    }

    /// <summary>The extra arguments of <see cref="IDesktopDriver.ActAsync"/>.</summary>
    private sealed record ActExtras
    {
        public string? Value { get; init; }

        public string? Direction { get; init; }

        public double? Pages { get; init; }

        public bool? Physical { get; init; }
    }

    /// <summary>One action on a node's ref, failures translated.</summary>
    private async Task RefCommandAsync(
        string action,
        NodeBinding binding,
        DesktopOperation operation,
        ActExtras? extra = null
    )
    {
        try
        {
            await TryRefAsync(action, binding, operation, extra).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw DesktopDriverCalls.Translate(cause, action, true);
        }
    }

    /// <summary>One action on a node's ref, a failure left as the driver reported it so a caller can tell what was sent.</summary>
    private async Task TryRefAsync(
        string action,
        NodeBinding binding,
        DesktopOperation operation,
        ActExtras? extra = null
    )
    {
        var reference = RefOf(binding, action);
        // Input still to send once the call is given up is never sent: the app may be another's by then, or the step over.
        var inputId = RequireDriver().InputId();
        _ = await InputAsync(
                (driver, timeoutMs) =>
                    driver.ActAsync(
                        new ActRequest
                        {
                            Ref = reference,
                            Action = action,
                            InputId = inputId,
                            TimeoutMs = timeoutMs,
                            Value = extra?.Value,
                            Direction = extra?.Direction,
                            Pages = extra?.Pages,
                            Physical = extra?.Physical,
                        }
                    ),
                new DriverCall
                {
                    Label = action,
                    Input = true,
                    Signal = operation.Signal,
                    TimeoutMs = operation.TimeoutMs,
                    OnCutOff = () => _driver?.CancelInput(inputId),
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Whether the control a binding names holds keyboard focus in a fresh read of its window. A control with an identity keeps its id; a look-alike
    /// has a new id in every read, so it is found by role, name, developer id, and place, with as many twins around it as before: a twin that went
    /// could have let another take its place.
    /// </summary>
    private async Task<bool> HoldsFocusAsync(NodeBinding binding, string window, DesktopOperation operation)
    {
        // Read as the binding was: a locator's binding comes from a whole read, an observation's from an interactive one.
        var now = await CaptureAsync(
                operation,
                window,
                forMask: false,
                whole: !binding.Interactive,
                offscreenItems: binding.OffscreenItems
            )
            .ConfigureAwait(false);
        // A read that ran out of time gives every control a fresh id, so it cannot tell which one holds focus: that is no lost focus.
        if (now?.CutShort == true)
        {
            throw PartialRead("which control holds focus");
        }

        return (now?.Bindings.Values ?? Enumerable.Empty<NodeBinding>()).Any(candidate =>
            candidate.States.Focused && SameNode(candidate, binding)
        );
    }

    /// <summary>
    /// Chooses an option of a list or dropdown, never by setting the value, which would put a missing option in an editable combo box as free text:
    /// one is refused. For a pop-up button the driver opens its menu, chooses the item, checks the button shows it, and closes the menu again when
    /// the option is missing. A stale ref is <c>NODE_STALE</c>, so the harness locates the list again. A failure after the menu opened stays one
    /// that may have chosen something; a menu the driver could not close is named, since it covers the window for the steps after.
    /// </summary>
    private async Task SelectAsync(NodeBinding binding, string label, DesktopOperation operation)
    {
        // An editable combo box takes any text: a missing option would land in it as free text.
        if (binding.Role == "combobox" && binding.Actions.Contains("SetValue"))
        {
            throw Unsupported(
                $"this combo box is editable and takes any text, so a select of \"{label}\" could not tell a missing option from a chosen one; fill() it and check its value"
            );
        }

        try
        {
            await TryRefAsync("select", binding, operation, new ActExtras { Value = label }).ConfigureAwait(false);
        }
        catch (DriverFailure cause) when (cause is { NotDelivered: true, Code: "ELEMENT_NOT_FOUND" })
        {
            throw NotActionable($"the list has no option \"{label}\"");
        }
        catch (DriverFailure cause) when (!cause.NotDelivered && AppProcess.DetailIs(cause, "menu", "open"))
        {
            throw new EngineException(
                "ACTION_MAY_HAVE_COMMITTED",
                $"select \"{label}\": {cause.Message}. The list's menu is still open",
                retryable: false,
                cause
            );
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw DesktopDriverCalls.Translate(cause, $"select \"{label}\"", true);
        }
    }

    /// <summary>The label a select names: a bare string, or <c>{ label }</c>; a <c>value</c> is a desktop option's label too, since a native list has no other value.</summary>
    private static string OptionLabel(LocatorAction.Select select)
    {
        if (select.Text is { } text)
        {
            return text;
        }

        var option = select.Option;
        if (option?.Label is { } label)
        {
            return label;
        }

        return option?.Value
            ?? throw Unsupported("a desktop list selects an option by its label; select by { index } is not supported");
    }

    private Task ScrollAsync(
        NodeBinding binding,
        ScrollDirection direction,
        Momentum? momentum,
        DesktopOperation operation
    ) =>
        RefCommandAsync(
            "scroll",
            binding,
            operation,
            new ActExtras { Direction = DirectionName(direction), Pages = SwipePages(momentum) }
        );

    /// <summary>
    /// A pointer action at the center of a node the driver gave no ref, through the checks a point action makes: the node's window forward, the
    /// point inside it.
    /// </summary>
    private async Task PointAtNodeAsync(NodeBinding binding, string kind, CallWindow where, DesktopOperation operation)
    {
        var what = kind == "hover" ? "hover" : "double-click";
        if (binding.WindowId is null)
        {
            throw NotActionable($"node {binding.Id} ({binding.Role ?? "unknown"}) has no box on screen to {what}");
        }

        if (binding.States.Hidden)
        {
            throw NotActionable($"node {binding.Id} is not on screen; scroll it into view first");
        }

        // With no ref, the driver cannot check the node is still there: the pointer goes where a fresh read of its window finds it now, or nowhere.
        // The box it was read with could hold what replaced it, and a node with a stable id may have moved.
        var now = await CaptureAsync(
                operation,
                binding.WindowId,
                forMask: false,
                whole: !binding.Interactive,
                offscreenItems: binding.OffscreenItems
            )
            .ConfigureAwait(false);
        if (now?.CutShort == true)
        {
            throw PartialRead($"whether node {binding.Id} is still on screen");
        }

        // A read stopped at the depth limit left out what is below some nodes: a control at the center may be one of them.
        if (kind == "doubleTap" && now?.Truncated == true)
        {
            throw new EngineException(
                "NODE_STALE",
                $"the window was read only in part (it is deeper than the {Options.MaxDepth} levels a snapshot reads, which desktop({{ maxDepth }}) raises, or holds more than the {MaxSnapshotNodes} elements it reads), so what is at the center of node {binding.Id} cannot be told",
                retryable: true
            );
        }

        var fresh = now?.Bindings.Values.FirstOrDefault(candidate => SameNode(candidate, binding))
            ?? throw new EngineException(
                "NODE_STALE",
                $"node {binding.Id} ({binding.Role ?? "unknown"}) is no longer on screen; observe again",
                retryable: true
            );
        if (fresh.States.Hidden)
        {
            throw NotActionable($"node {binding.Id} is not on screen; scroll it into view first");
        }

        if (fresh.Rect is not { } rect || rect.Width <= 0 || rect.Height <= 0)
        {
            throw NotActionable($"node {binding.Id} ({binding.Role ?? "unknown"}) has no box on screen to {what}");
        }

        var center = new Point(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));
        // A point names no element: the driver's check takes any control of the window there. Any other control at this node's center (a button
        // inside it, even one reaching past its box, or one laid over it) would take the double-click, so it is refused here, from the same read.
        // The node's ancestors hold the point by being around it, and only one that takes a press of its own (a button the text is in) takes the
        // click, as the driver judges it. A hover presses nothing.
        if (kind == "doubleTap")
        {
            var around = new HashSet<string>(now is null ? [] : Ancestors(now.Root, fresh.Id), StringComparer.Ordinal);
            var other = now!.Bindings.Values.FirstOrDefault(candidate =>
                candidate.Id != fresh.Id
                && (!around.Contains(candidate.Id) || Pressable(candidate))
                && candidate.Ref is not null
                && !candidate.States.Hidden
                && candidate.Rect is { } candidateRect
                && Holds(candidateRect, center)
            );
            if (other is not null)
            {
                throw NotActionable(
                    $"a {other.Role ?? "control"} is at the center of node {binding.Id}, so a double-click there would press it; act on that control instead"
                );
            }
        }

        _points.Taken(where, new PointWindow(binding.WindowId, now?.Sheet));
        // Coming forward can reveal a control over the node: the driver checks after the move that none is under a double-click.
        await PointerAtAsync(center, kind, operation, content: kind == "doubleTap").ConfigureAwait(false);
    }

    /// <summary>Physical pointer input at a point in the window: only with <c>physicalInput</c>, and only then declared. Upstream's <c>performAt</c>.</summary>
    public Task PerformAtAsync(Point point, PointerAction action, DesktopOperation context)
    {
        ArgumentNullException.ThrowIfNull(action);
        var kind = action switch
        {
            PointerAction.Tap => "tap",
            PointerAction.DoubleTap => "doubleTap",
            PointerAction.SecondaryTap => "secondaryTap",
            PointerAction.Hover => "hover",
            _ => throw Unsupported($"the desktop engine cannot perform {EngineActionKinds.Of(action)} at a point"),
        };
        return PointerAtAsync(point, kind, context, content: false);
    }

    /// <summary>
    /// <see cref="PerformAtAsync"/>, and <paramref name="content"/> when the point is on a node with no ref, which takes no click of its own: the
    /// driver then refuses a control under the pointer after the move, not only another window.
    /// </summary>
    private async Task PointerAtAsync(Point point, string kind, DesktopOperation context, bool content)
    {
        var operation = context.WithDeadline();
        // The point is in the observed window's coordinates: find that window where it is now (it may have moved), or the app's own window before any observation.
        var windows = await OwnWindowsAsync(
                operation,
                operation.Screen is null ? WindowListing.Lenient : WindowListing.AppMustRun
            )
            .ConfigureAwait(false);
        var where = Named(operation.Screen, windows);
        // A call that names a window measures in that one, and from the sheet its last read there saw.
        var observed = _points.Observed(where);
        var measured = where is CallWindow.NamedWindow named ? named.Id : observed?.Id;
        var target =
            where is CallWindow.ActiveWindow && measured is null
                ? ActiveWindow(windows)
                : windows.FirstOrDefault(candidate => candidate.Id == measured);
        if (target is null || target.Bounds is not { } window)
        {
            throw NotActionable("the window the point was taken from is no longer on screen; observe again");
        }

        if (point.X < 0 || point.Y < 0 || point.X >= window.Width || point.Y >= window.Height)
        {
            throw NotActionable(
                $"({Number(point.X)}, {Number(point.Y)}) is outside the {Number(window.Width)}x{Number(window.Height)} window; a click there would land on another app"
            );
        }

        var pid = _appProcess.Pid ?? throw InvalidState("the app is not running; open it with app.open()");
        // Physical input lands on whatever is frontmost at the point: bring the window forward first. Finding the window can wait on the app: a call
        // given up on must not bring it forward later, over what the user or the next step is doing.
        await RaiseAsync(pid, target.Id, operation).ConfigureAwait(false);

        // Coming forward can move the window (onto another space, out from under the menu bar): the click is measured from where it is now.
        var forward = (await OwnWindowsAsync(operation).ConfigureAwait(false)).FirstOrDefault(candidate =>
            candidate.Id == target.Id
        );
        if (forward?.Bounds is not { } focused)
        {
            throw NotActionable("the window the point was taken from closed as it was brought forward; observe again");
        }

        // A click carries no window, only screen coordinates: if another window (a sheet, a panel the app raised) took focus as this one came
        // forward, it could be the one under the point.
        if (forward.IsFocused != true)
        {
            throw NotActionable(
                "another window took focus as the window the point was taken from was brought forward, and could be under the point; observe again"
            );
        }

        // A sheet counts as its window's focus, for keys. The point was taken on the sheet there then (in the observation, or as this action began
        // when none came first): one that opened since could cover it, one that closed uncovered what was under it, and one in its place is another.
        var sheetThen = observed is null ? SheetKey(target) : observed.Sheet;
        var sheetNow = SheetKey(forward);
        if (!SameSheet(sheetNow, sheetThen))
        {
            var what =
                sheetThen is null ? "a sheet opened over the window"
                : sheetNow is null ? "the sheet the point was taken on closed"
                : "another sheet took the place of the one the point was taken on";
            throw NotActionable(
                $"{what} since the point was taken, and the click could land on something else; observe again"
            );
        }

        if (point.X >= focused.Width || point.Y >= focused.Height)
        {
            throw NotActionable(
                $"({Number(point.X)}, {Number(point.Y)}) is outside the {Number(focused.Width)}x{Number(focused.Height)} window; a click there would land on another app"
            );
        }

        // Unrounded: the driver takes fractional points, and rounding could carry a point past the window's edge. As for `TryRefAsync`: pointer
        // input still unsent once the call is given up is never sent.
        var inputId = RequireDriver().InputId();
        // The driver checks the window again after the move, before the click: a sheet or window that opens meanwhile would take it.
        var takes = new PointerTarget(
            pid,
            target.Id,
            sheetNow is not null,
            sheetNow is null || sheetNow == DesktopWindows.UnknownSheet ? null : sheetNow,
            content ? true : null
        );
        try
        {
            await InputAsync(
                    (driver, timeoutMs) =>
                        driver.PointerAsync(focused.X + point.X, focused.Y + point.Y, kind, inputId, timeoutMs, takes),
                    new DriverCall
                    {
                        Label = kind,
                        Input = true,
                        Signal = operation.Signal,
                        TimeoutMs = operation.TimeoutMs,
                        OnCutOff = () => _driver?.CancelInput(inputId),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw DesktopDriverCalls.Translate(cause, kind, true);
        }

        await SettleAsync(operation).ConfigureAwait(false);
    }

    private static string Number(double value) => value.ToString("0.###############", CultureInfo.InvariantCulture);

    /// <summary>The keyboard capability's <c>type</c>: keystrokes into the focused field, which a fresh snapshot names. Upstream's <c>typeText</c>.</summary>
    public async Task TypeTextAsync(string text, bool replace, DesktopOperation context)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Refused before anything is sent: with replace, the select-all and delete would already have emptied the field.
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            throw NotActionable("a NUL character cannot be typed");
        }

        var operation = context.WithDeadline();
        var owner = _attempt;
        // A call that names a window types into that one: it is made the key window before its focused field is read.
        var where = await KeyWindowAsync("type", operation).ConfigureAwait(false);
        if (where is CallWindow.PendingFirstWindow)
        {
            await NoWindowForKeyAsync().ConfigureAwait(false);
        }

        var screen = await CaptureAsync(operation).ConfigureAwait(false);
        if (screen is null && _appProcess.Pid is null)
        {
            throw InvalidState("the app is not running; open it with app.open()");
        }

        var focused = screen?.Bindings.Values.FirstOrDefault(binding =>
            binding.Ref is not null && binding.States.Focused
        );
        // A read that ran out of time may stop short of the focused field: no proof that none has focus.
        if (focused is null && screen?.CutShort == true)
        {
            throw PartialRead("which field has keyboard focus");
        }

        if (focused is null)
        {
            throw NotActionable("no field has keyboard focus; tap or focus the field first");
        }

        // Text goes only into a control that takes it; a list or button with focus would take the select-all and delete as commands.
        if (!focused.Actions.Contains("TypeText"))
        {
            throw NotActionable(
                $"the {focused.Role ?? "control"}{(focused.Name is null ? "" : $" \"{focused.Name}\"")} that has keyboard focus takes no text; tap or focus a text field first"
            );
        }

        if (focused.WindowId is null)
        {
            throw NotActionable(
                "the field that has keyboard focus belongs to a status item, in no window, and typing goes through a window; fill() sets its text"
            );
        }

        // Keystrokes, so the app's key handlers run; with `physicalInput` they go through the real keyboard.
        Task Type() =>
            TryRefAsync("type", focused, operation, new ActExtras { Value = text, Physical = Options.PhysicalInput });
        if (replace)
        {
            // Cleared as on a keyboard, select all and then delete: the app's key handlers see the delete, and a field that takes keys but refuses
            // an accessibility write is cleared too.
            var window = focused.WindowId;
            await SelectAllAsync(focused, window, operation, owner).ConfigureAwait(false);
            // The app may move focus on select all: the delete goes only to the field that still holds it.
            await AfterChangeAsync("delete the selection", async () =>
                {
                    if (!await HoldsFocusAsync(focused, window, operation).ConfigureAwait(false))
                    {
                        throw NotActionable("the field lost keyboard focus after select all, so no delete was sent");
                    }

                    await SendKeyAsync("backspace", window, "delete the selection", operation, owner, focused.Ref)
                        .ConfigureAwait(false);
                })
                .ConfigureAwait(false);
            // The delete's handler may move focus on (an emptied field that advances): the driver would focus the field back to type, taking focus
            // from the app, so the field must still hold it.
            await AfterChangeAsync("type", async () =>
                {
                    if (!await HoldsFocusAsync(focused, window, operation).ConfigureAwait(false))
                    {
                        throw NotActionable("the field lost keyboard focus after the delete, so nothing was typed");
                    }

                    await Type().ConfigureAwait(false);
                })
                .ConfigureAwait(false);
        }
        else
        {
            try
            {
                await Type().ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                throw DesktopDriverCalls.Translate(cause, "type", true);
            }
        }

        await SettleAsync(operation).ConfigureAwait(false);
    }

    /// <summary>
    /// Selects all the text of the focused field. Through accessibility first: Cmd+A sent to an app in the background goes to its menu bar, not the
    /// field, and selects nothing, so the delete after it would remove one character. A field whose selection cannot be set gets the key only with
    /// <c>physicalInput</c>, through the real keyboard; without it, nothing is sent.
    /// </summary>
    private async Task SelectAllAsync(NodeBinding focused, string window, DesktopOperation operation, object? owner)
    {
        try
        {
            await TryRefAsync("selectAll", focused, operation).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            if (cause is not DriverFailure { NotDelivered: true, Code: "ACTION_NOT_SUPPORTED" })
            {
                throw DesktopDriverCalls.Translate(cause, "select all", true);
            }

            if (!Options.PhysicalInput)
            {
                throw NotActionable(
                    "the focused field's text cannot be selected through accessibility, and Select All sent to an app in the background selects nothing; use fill(), or set desktop({ physicalInput: true })"
                );
            }

            await SendKeyAsync(
                    DesktopKeys.ToCombo("ControlOrMeta+a", Platform),
                    window,
                    "select all",
                    operation,
                    owner,
                    focused.Ref
                )
                .ConfigureAwait(false);
        }
    }

    /// <summary>One key to whatever holds focus in the app's window. Upstream's <c>pressKey</c>.</summary>
    public async Task PressKeyAsync(string key, DesktopOperation context)
    {
        var operation = context.WithDeadline();
        var owner = _attempt;
        var combo = DesktopKeys.ToCombo(key, Platform);
        var where = await KeyWindowAsync($"press {key}", operation).ConfigureAwait(false);
        var window = where switch
        {
            CallWindow.NamedWindow named => named.Id,
            CallWindow.ActiveWindow => (await OwnWindowAsync(operation).ConfigureAwait(false))?.Id,
            _ => null,
        };
        if (window is null)
        {
            await NoWindowForKeyAsync().ConfigureAwait(false);
        }
        else
        {
            await SendKeyAsync(combo, window, $"press {key}", operation, owner, null).ConfigureAwait(false);
        }

        // As after every other agent action: the app reacts to the key before the agent reads the screen again.
        await SettleAsync(operation).ConfigureAwait(false);
    }

    /// <summary>Where a call's keys go; a window it names is made the app's key window first. Upstream's <c>keyWindow</c>.</summary>
    private async Task<CallWindow> KeyWindowAsync(string label, DesktopOperation operation)
    {
        if (operation.Screen is null)
        {
            return CallWindow.Active;
        }

        var windows = await OwnWindowsAsync(operation, WindowListing.AppMustRun).ConfigureAwait(false);
        var where = Named(operation.Screen, windows);
        if (where is CallWindow.NamedWindow named)
        {
            await MakeKeyAsync(named.Id, windows, label, operation).ConfigureAwait(false);
        }

        return where;
    }

    /// <summary>Throws for a key with no window to go to: the app is not running, or runs with none open. Upstream's <c>noWindowForKey</c>.</summary>
    private async Task NoWindowForKeyAsync()
    {
        if (_appProcess.Pid is not { } pid || !await _appProcess.RunningAsync(pid).ConfigureAwait(false))
        {
            throw InvalidState("the app is not running; open it with app.open()");
        }

        // Most apps run on with their last window closed: a key goes to a window, so none can be sent. A locked screen lists
        // none of the windows it hides, so it is no proof of that.
        UnlessLocked();
        throw NotActionable(
            $"{_appProcess.AppName ?? "the app"} runs but has no window, so no key can reach it; nothing was sent"
        );
    }

    /// <summary>
    /// Brings a window of the app forward, and the app with it. Finding the window can wait on the app: a call given up on must not bring it
    /// forward later, over what the user or the next step is doing. Upstream's <c>raise</c>.
    /// </summary>
    private async Task RaiseAsync(int pid, string window, DesktopOperation operation)
    {
        var focusId = RequireDriver().InputId();
        try
        {
            await InputAsync(
                    (driver, timeoutMs) => driver.FocusWindowAsync(pid, window, focusId, timeoutMs),
                    new DriverCall
                    {
                        Label = "focus window",
                        Input = true,
                        Signal = operation.Signal,
                        TimeoutMs = operation.TimeoutMs,
                        OnCutOff = () => _driver?.CancelInput(focusId),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw DesktopDriverCalls.Translate(cause, "focus window", true);
        }
    }

    /// <summary>
    /// Makes the window a call named the app's key window before a key goes to it: macOS hands a key to the key window alone, so the window
    /// comes forward first, and the app with it. <paramref name="windows"/> is the listing the window was found in. Nothing is sent unless the
    /// window is then shown to be key. Upstream's <c>makeKey</c>.
    /// </summary>
    private async Task MakeKeyAsync(
        string window,
        IReadOnlyList<RawWindow> windows,
        string label,
        DesktopOperation operation
    )
    {
        if (windows.FirstOrDefault(candidate => candidate.Id == window)?.IsFocused == true)
        {
            return;
        }

        var pid = _appProcess.Pid ?? throw InvalidState("the app is not running; open it with app.open()");
        await RaiseAsync(pid, window, operation).ConfigureAwait(false);
        var forward = (await OwnWindowsAsync(operation, WindowListing.AppMustRun).ConfigureAwait(false)).FirstOrDefault(
            candidate => candidate.Id == window
        );
        if (forward is null)
        {
            throw NotActionable($"{label}: the window closed as it was brought forward; nothing was sent");
        }

        if (forward.IsFocused != true)
        {
            throw NotActionable(
                $"{label}: the window was brought forward but did not become the app's key window (another window, a sheet or a panel of the app, kept the keyboard), so a key would land elsewhere; nothing was sent"
            );
        }
    }

    /// <summary>
    /// Sends one key combo to the launched process's window; with <paramref name="focusedRef"/>, only while that control still holds the app's
    /// focus, checked by the driver right before the key goes. Without <c>physicalInput</c> the key goes into the process's event queue, which hands it to
    /// its key window, so the driver sends it only while the window named is that one. With <c>physicalInput</c>, the driver brings the window forward and
    /// presses the key on the real keyboard.
    /// <para>
    /// On macOS without <c>physicalInput</c>, Select All, Copy, Cut, and Paste into an app in the background are done on its focused text through
    /// accessibility: the text a Copy or Cut takes is kept in <c>_copied</c>, and a Paste inserts it. A Copy or Cut sent as a key first saves the
    /// user's clipboard, which <see cref="ReleaseClipboardAsync"/> puts back.
    /// </para>
    /// <para>
    /// <paramref name="owner"/> is the attempt open when the call began, taken before its first wait: once another attempt took its place, nothing is sent.
    /// </para>
    /// </summary>
    private async Task SendKeyAsync(
        string combo,
        string window,
        string label,
        DesktopOperation operation,
        object? owner,
        string? focusedRef
    )
    {
        var pid = _appProcess.Pid ?? throw InvalidState("the app is not running; open it with app.open()");
        var physical = Options.PhysicalInput;
        // As for `TryRefAsync`: a key still unsent once the call is given up is never sent.
        var inputId = RequireDriver().InputId();
        var holder = _clipboardHolder;
        // The attempt the call began under ended during its reads: its key, and a Paste of its text, must not reach the app the next attempt
        // uses, nor a Copy fill that attempt's buffer.
        if (!ReferenceEquals(_attempt, owner))
        {
            throw InvalidState(
                $"{label}: the context that asked for the key closed before the key went to the driver; nothing was sent"
            );
        }

        var paste = _copied;
        try
        {
            var pressed = await InputAsync(
                    (driver, timeoutMs) =>
                        driver.PressAsync(
                            new PressRequest
                            {
                                Pid = pid,
                                WindowId = window,
                                Combo = combo,
                                Physical = physical,
                                BackgroundEdits = true,
                                Paste = paste,
                                InputId = inputId,
                                ClipboardHolder = holder,
                                TimeoutMs = timeoutMs,
                                FocusedRef = focusedRef,
                            }
                        ),
                    new DriverCall
                    {
                        Label = label,
                        Input = true,
                        Signal = operation.Signal,
                        TimeoutMs = operation.TimeoutMs,
                        OnCutOff = () => _driver?.CancelInput(inputId),
                    }
                )
                .ConfigureAwait(false);
            if (pressed.Copied is not null && ReferenceEquals(_attempt, owner))
            {
                _copied = pressed.Copied;
            }
        }
        catch (DriverFailure cause)
            when (cause.NotDelivered && AppProcess.DetailIs(cause, "cause", "exact_window_focus_unconfirmed"))
        {
            throw NotActionable(
                $"{label}: the window is not the app's key window, so a key sent to the app would land in another; nothing was sent"
            );
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw DesktopDriverCalls.Translate(cause, label, true);
        }
    }

    // --- pixels ---

    /// <summary>Upstream's <c>screenshot</c>: the redacted screenshot, as a PNG <see cref="Blob"/> the session writes.</summary>
    public async Task<Blob> ScreenshotAsync(DesktopOperation context, BoundingBox? clip = null)
    {
        var operation = context.WithDeadline();
        _ = _attempt ?? throw InvalidState("screenshot outside an attempt");
        // `CaptureAsync` already refused an app that quit and a locked screen, so with a launched process, the app runs with no window.
        var screen = await CaptureAsync(operation).ConfigureAwait(false)
            ?? throw (
                _appProcess.Pid is null
                    ? InvalidState("the app has no window to capture; open it with app.open()")
                    : NotActionable($"{_appProcess.AppName ?? "the app"} runs but has no window to capture")
            );
        var (pixels, _) = await PixelsForAsync(screen, operation, clip).ConfigureAwait(false);
        return Blob.FromBytes(pixels.Png, "image/png");
    }

    /// <summary>The masked window capture of the screen now, for <c>toHaveScreenshot</c>. Upstream gets it from <c>observe</c> with pixels.</summary>
    public async Task<EngineScreenshot> CaptureScreenshotAsync(DesktopOperation context)
    {
        var operation = context.WithDeadline();
        var screen = await CaptureAsync(operation).ConfigureAwait(false)
            ?? throw InvalidState("the app has no window to capture; open it with app.open()");
        return (await PixelsForAsync(screen, operation).ConfigureAwait(false)).Pixels;
    }

    /// <summary>
    /// The window's pixels with every secure field painted over. The fields come from the snapshot taken just before, and the window is read again
    /// after the capture: a secure field without bounds, a partial snapshot, or a field that moved in between withholds the image rather than ship
    /// it unproven. That is a refusal of policy, <c>POLICY_DENIED</c>, as on the mobile engine: the image could hold a credential. A window with no
    /// secure field that closed, changed size, or was read in part because the read ran out of time is a capture that failed, and the next one may work.
    /// <paramref name="clip"/>, in the window's points, keeps that part of the masked image.
    /// </summary>
    private async Task<(EngineScreenshot Pixels, int Masked)> PixelsForAsync(
        ProjectedScreen observed,
        DesktopOperation operation,
        BoundingBox? clip = null
    )
    {
        if (observed.WindowId is null)
        {
            throw NotActionable(
                $"{_appProcess.AppName ?? "the app"} has no window to capture: a screenshot is of a window, and its status items are in none"
            );
        }

        ConfigurationException Unmaskable(string reason) =>
            new("POLICY_DENIED", $"{reason}, so the screenshot is withheld", Unmasked);
        // The secure fields come from a whole read of the window, never an interactive one, which can leave a secure node out.
        var screen = Options.InteractiveOnly
            ? await CaptureAsync(operation, observed.WindowId, forMask: true).ConfigureAwait(false)
            : observed.WindowRead ?? observed;
        if (screen?.WindowId is not { } windowId)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                "the window closed before it could be captured",
                retryable: false
            );
        }

        // The image goes out beside the observed tree: a window that changed size since that read would pair it with the wrong viewport and boxes.
        if (screen.ViewportWidth != observed.ViewportWidth || screen.ViewportHeight != observed.ViewportHeight)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                "the window changed size between the read and the capture",
                retryable: false
            );
        }

        var secure = screen.SecureRects ?? throw Unmaskable("a secure field on screen has no bounds to mask");
        // A snapshot cut short can leave out a secure field, which would then go unmasked.
        if (screen.Truncated)
        {
            // One that ran out of time and saw no secure field may read whole next time: a capture that failed, not a refusal.
            if (screen.CutShort && secure.Count == 0)
            {
                throw new EngineException(
                    "ENGINE_FAILURE",
                    "the window was read only in part, as the read ran out of time, so it cannot be shown to hold no secure field",
                    retryable: false
                );
            }

            throw Unmaskable(
                screen.CutShort
                    ? "the snapshot did not read the whole window, so a secure field may be missing from it"
                    : $"the window is deeper than desktop({{ maxDepth }}) reads ({Options.MaxDepth} levels), or holds more than the {MaxSnapshotNodes} elements a snapshot reads, so a secure field may be missing from the read"
            );
        }

        // The capture lands unmasked on disk first: in the worker's private directory, removed below.
        var directory = Directory
            .CreateDirectory(
                Path.Combine(_appProcess.Home ?? Path.GetTempPath(), "shot-" + Guid.NewGuid().ToString("N"))
            )
            .FullName;
        try
        {
            var file = Path.Combine(directory, "window.png");
            ScreenshotResult shot;
            try
            {
                shot = await ReadAsync(
                        (driver, timeoutMs) => driver.ScreenshotAsync(new ScreenshotRequest(windowId, file, timeoutMs)),
                        new DriverCall
                        {
                            Label = "screenshot",
                            Input = false,
                            Signal = operation.Signal,
                            TimeoutMs = operation.TimeoutMs,
                        }
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                throw DesktopDriverCalls.Translate(cause, "screenshot", false);
            }

            // The snapshot and the capture are two calls: read the window again, and withhold the image if a secure field moved, came, or went between them.
            ProjectedScreen? after;
            try
            {
                after = await CaptureAsync(operation, windowId, forMask: true).ConfigureAwait(false);
            }
            catch (EngineException cause) when (cause.Code is "OPERATION_TIMEOUT" or "CANCELLED")
            {
                throw;
            }
            catch (Exception) when (secure.Count > 0)
            {
                // The image holds a secure field the read after it could not place: that is masking not proven, not a capture that failed.
                throw Unmaskable(
                    "the window could not be read again after the capture, so its secure fields cannot be placed"
                );
            }

            if (
                after is null
                || after.WindowId != windowId
                || after.Truncated
                || !SameRects(after.SecureRects, secure)
                || after.ViewportWidth != screen.ViewportWidth
                || after.ViewportHeight != screen.ViewportHeight
            )
            {
                // Only a secure field, seen in either read or possibly below the depth a read stops at, makes this a matter of masking; a read that
                // ran out of time is tried again.
                if (
                    secure.Count > 0
                    || (after is not null && ((after.Truncated && !after.CutShort) || after.SecureRects?.Count != 0))
                )
                {
                    throw Unmaskable("the window changed while it was captured, so its secure fields cannot be placed");
                }

                throw new EngineException(
                    "ENGINE_FAILURE",
                    "the window closed or changed size while it was captured",
                    retryable: false
                );
            }

            var scale = shot.ScaleFactor is > 0 ? shot.ScaleFactor.Value : 1;
            var raw = await File.ReadAllBytesAsync(file, operation.Signal).ConfigureAwait(false);
            var expectedWidth = (int)Math.Round(screen.ViewportWidth * scale, MidpointRounding.AwayFromZero);
            var expectedHeight = (int)Math.Round(screen.ViewportHeight * scale, MidpointRounding.AwayFromZero);
            var rects = secure
                .Select(rect => new Rect(rect.X * scale, rect.Y * scale, rect.Width * scale, rect.Height * scale))
                .ToList();
            var scaledClip = clip is null
                ? (Rect?)null
                : new Rect(clip.X * scale, clip.Y * scale, clip.Width * scale, clip.Height * scale);
            var (kind, data) = DesktopPng.WindowPng(raw, expectedWidth, expectedHeight, rects, scaledClip);
            if (kind == WindowPngKind.Mismatch)
            {
                var mismatch =
                    $"the window capture ({DesktopPng.DescribeCapture(raw)}) does not match the window's {expectedWidth}x{expectedHeight} pixels";
                if (rects.Count > 0)
                {
                    throw Unmaskable($"{mismatch}, so its secure fields cannot be placed");
                }

                throw new EngineException("ENGINE_FAILURE", mismatch, retryable: false);
            }

            if (kind == WindowPngKind.Outside)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"the clip ({clip!.Width}x{clip.Height} at {clip.X}, {clip.Y}) is outside the {screen.ViewportWidth}x{screen.ViewportHeight} window"
                );
            }

            return (new EngineScreenshot(data!, scale, rects.Count), rects.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // --- plumbing ---

    private IDesktopDriver RequireDriver() => _driver ?? throw InvalidState("the desktop engine is not initialized");

    /// <summary>A driver call that reads: refused once the budget is spent, its failure left untranslated for the caller.</summary>
    private Task<T> ReadAsync<T>(Func<IDesktopDriver, int, Task<Envelope<T>>> start, DriverCall options) =>
        DriverCallAsync(start, options);

    /// <summary>A driver call that sends input: refused once the budget is spent, its failure left untranslated for the caller.</summary>
    private Task<T> InputAsync<T>(Func<IDesktopDriver, int, Task<Envelope<T>>> start, DriverCall options) =>
        DriverCallAsync(start, options);

    private async Task<T> DriverCallAsync<T>(Func<IDesktopDriver, int, Task<Envelope<T>>> start, DriverCall options)
    {
        var driver = RequireDriver();
        // Nothing is sent once the operation's budget is spent: a later step of an action never starts past the deadline.
        if (options.TimeoutMs <= 0)
        {
            throw new EngineException(
                "OPERATION_TIMEOUT",
                $"{options.Label}: the operation's budget ran out before it was sent",
                retryable: false,
                AppProcess.NotSent
            );
        }

        // A read the driver stops at its deadline answers with what it read, marked incomplete: it must answer before the call is cut off.
        var driverMs = options.Input
            ? options.TimeoutMs
            : (int)Math.Max(options.TimeoutMs - ReadAnswerMarginMs, options.TimeoutMs / 2.0);
        return await DesktopDriverCalls.CallAsync(() => start(driver, driverMs), options).ConfigureAwait(false);
    }

    // --- errors and small helpers ---

    /// <summary>A read that ran out of time, which proves nothing absent: a retryable <c>NODE_STALE</c> that says what it could not tell.</summary>
    private static EngineException PartialRead(string what) =>
        new(
            "NODE_STALE",
            $"the window was read only in part, as the read ran out of time, so {what} cannot be told",
            retryable: true,
            Unreadable
        );

    private static EngineException NotActionable(string text) => new("NOT_ACTIONABLE", text, retryable: false);

    private static EngineException Unsupported(string text) => new("UNSUPPORTED_CAPABILITY", text, retryable: false);

    private static EngineException InvalidState(string text) => new("INVALID_STATE", text, retryable: false);

    /// <summary>
    /// Runs the input that follows one that already changed the app (a clear before a type): its failure, whatever the driver says it sent, is
    /// <c>ACTION_MAY_HAVE_COMMITTED</c>, so the step is never repeated as if nothing happened.
    /// </summary>
    private static async Task AfterChangeAsync(string label, Func<Task> run)
    {
        try
        {
            await run().ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw new EngineException(
                "ACTION_MAY_HAVE_COMMITTED",
                $"{label}: {cause.Message} (an earlier command of this step changed the app)",
                retryable: false,
                cause
            );
        }
    }
}
