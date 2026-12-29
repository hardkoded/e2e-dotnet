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
        var owner = _handle;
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

            await ScrollAsync(Binding(target, where), rootSwipe, operation).ConfigureAwait(false);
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
                await RunPointerAsync(
                        async () =>
                        {
                            await DrainPendingHeldAsync(operation).ConfigureAwait(false);
                            EnsureNoHeldButtons("secondaryTap");
                            await RefCommandAsync("rightClick", binding, operation).ConfigureAwait(false);
                        },
                        operation,
                        "secondaryTap"
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.DoubleTap:
                // A double click needs the real pointer; declared with `physicalInput` alone. A node with no ref (a plain view, text) takes it at its center.
                if (binding.Ref is null)
                {
                    await PointAtNodeAsync(binding, "doubleTap", where, operation).ConfigureAwait(false);
                    return;
                }

                await PointerRefCommandAsync("doubleTap", "doubleClick", binding, operation).ConfigureAwait(false);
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

                await PointerRefCommandAsync("hover", "hover", binding, operation).ConfigureAwait(false);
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
                                TimeoutSignal = operation.TimeoutSignal,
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

                    // Focusing can hand focus on (a dialog it opens): the driver sends the key only while the control's own element still holds it.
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
                await ScrollAsync(binding, swipe, operation).ConfigureAwait(false);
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

    /// <summary>A ref command that moves the real pointer: on its turn of the pointer queue, with no button held.</summary>
    private Task PointerRefCommandAsync(string what, string action, NodeBinding binding, DesktopOperation operation) =>
        RunPointerAsync(
            async () =>
            {
                await DrainPendingHeldAsync(operation).ConfigureAwait(false);
                EnsureNoHeldButtons(what);
                InvalidatePointerPosition();
                await RefCommandAsync(action, binding, operation).ConfigureAwait(false);
            },
            operation,
            what
        );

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
                    TimeoutSignal = operation.TimeoutSignal,
                    TimeoutMs = operation.TimeoutMs,
                    OnCutOff = () => _driver?.CancelInput(inputId),
                }
            )
            .ConfigureAwait(false);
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

    /// <summary>Scrolls by <paramref name="action"/>'s distance of the target area, matching the web engine. Ignores the duration because desktop scrolls have no drag.</summary>
    private Task ScrollAsync(NodeBinding binding, LocatorAction.Swipe action, DesktopOperation operation) =>
        RefCommandAsync(
            "scroll",
            binding,
            operation,
            new ActExtras { Direction = DirectionName(action.Direction), Pages = action.Distance }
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
    private Task PointerAtAsync(Point point, string kind, DesktopOperation context, bool content)
    {
        var operation = context.WithDeadline();
        return RunPointerAsync(
            async () =>
            {
                await DrainPendingHeldAsync(operation).ConfigureAwait(false);
                EnsureNoHeldButtons(kind);
                await SendPointerAtAsync(point, kind, operation, content).ConfigureAwait(false);
            },
            operation,
            kind
        );
    }

    /// <summary>The body of <see cref="PointerAtAsync"/>, on its turn of the pointer queue.</summary>
    private async Task SendPointerAtAsync(Point point, string kind, DesktopOperation operation, bool content)
    {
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
        if (SheetChange(sheetThen, sheetNow) is { } change)
        {
            throw NotActionable(
                $"{change} since the point was taken, and the click could land on something else; observe again"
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
        InvalidatePointerPosition();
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
                        TimeoutSignal = operation.TimeoutSignal,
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
        var owner = _handle;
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
            // The app may move focus on select all, and the delete's handler on from an emptied field: the driver sends the
            // delete, and then types, only while the field's own element still holds the app's focus, and never focuses it back.
            await AfterChangeAsync("delete the selection", () =>
                    SendKeyAsync("backspace", window, "delete the selection", operation, owner, focused.Ref)
                )
                .ConfigureAwait(false);
            await AfterChangeAsync("type", Type).ConfigureAwait(false);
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
        var owner = _handle;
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
                        TimeoutSignal = operation.TimeoutSignal,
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
        if (!ReferenceEquals(_handle, owner))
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
                        TimeoutSignal = operation.TimeoutSignal,
                        TimeoutMs = operation.TimeoutMs,
                        OnCutOff = () => _driver?.CancelInput(inputId),
                    }
                )
                .ConfigureAwait(false);
            if (pressed.Copied is not null && ReferenceEquals(_handle, owner))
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

    // --- the mouse ---

    /// <summary>Where the last <c>screen.mouse.move</c> left the pointer: the window, the point in it and on screen, and the sheet then.</summary>
    private sealed record PointerPosition(
        string WindowId,
        double X,
        double Y,
        double ScreenX,
        double ScreenY,
        string? Sheet
    );

    /// <summary>The window a held button was pressed in and the one it was last dragged to, and whether each call named the first screen.</summary>
    private sealed record ButtonOwner(
        string PressedWindowId,
        bool PressedFirstScreen,
        string CurrentWindowId,
        bool CurrentFirstScreen
    );

    /// <summary>A window a mouse call goes to, with the point on screen and what the driver must still find there.</summary>
    private sealed record MouseTarget(
        string WindowId,
        Point Point,
        double ScreenX,
        double ScreenY,
        string? Sheet,
        PointerTarget Takes
    );

    /// <summary>The point a mouse call takes in the window it resolved, and the sheet it expects there (when <paramref name="ExpectsSheet"/>).</summary>
    private sealed record MousePoint(Point Point, bool ExpectsSheet = false, string? ExpectedSheet = null);

    /// <summary>
    /// Runs <paramref name="body"/> on its turn of the pointer queue. A call cancelled while it waits fails at once and never runs; one
    /// that started is waited for. Upstream's <c>runPointer</c>.
    /// </summary>
    private async Task RunPointerAsync(Func<Task> body, DesktopOperation operation, string label)
    {
        var signal = operation.Signal;
        EngineException Aborted() => DesktopDriverCalls.AbortError(signal, operation.TimeoutSignal, label);
        if (signal.IsCancellationRequested)
        {
            throw Aborted();
        }

        // 0 waiting, 1 started, 2 given up while waiting.
        var turn = 0;
        var givenUp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = _pointerQueue.RunAsync(async () =>
        {
            if (Interlocked.CompareExchange(ref turn, 1, 0) != 0)
            {
                return;
            }

            if (signal.IsCancellationRequested)
            {
                throw Aborted();
            }

            await body().ConfigureAwait(false);
        });
        using var registration = signal.Register(() =>
        {
            if (Interlocked.CompareExchange(ref turn, 2, 0) == 0)
            {
                givenUp.TrySetResult();
            }
        });
        if (await Task.WhenAny(run, givenUp.Task).ConfigureAwait(false) != run)
        {
            throw Aborted();
        }

        await run.ConfigureAwait(false);
    }

    /// <summary>Releases what an earlier holder may still have down, before more input. Upstream's <c>drainPendingHeld</c>.</summary>
    private async Task DrainPendingHeldAsync(DesktopOperation operation)
    {
        const string label = "release held mouse buttons";
        if (_pendingHeldHolders.Count == 0 || _driver is not { } driver)
        {
            return;
        }

        void ThrowIfAborted()
        {
            if (operation.Signal.IsCancellationRequested)
            {
                throw DesktopDriverCalls.AbortError(operation.Signal, operation.TimeoutSignal, label);
            }
        }

        ThrowIfAborted();
        var timeoutMs = operation.TimeoutMs;
        if (timeoutMs <= 0)
        {
            throw new EngineException("OPERATION_TIMEOUT", $"{label} timed out", retryable: false);
        }

        var deadline = Environment.TickCount64 + Math.Min(timeoutMs, 5_000);
        foreach (var id in _pendingHeldHolders.ToList())
        {
            ThrowIfAborted();
            var remaining = (int)(deadline - Environment.TickCount64);
            if (remaining <= 0)
            {
                break;
            }

            try
            {
                await ReleaseHolderAsync(driver, id, operation.Signal, operation.TimeoutSignal, remaining)
                    .ConfigureAwait(false);
                _pendingHeldHolders.Remove(id);
            }
            catch (Exception cause)
                when (cause is not OperationCanceledException
                    && cause is not EngineException { Code: "CANCELLED" or "OPERATION_TIMEOUT" }
                )
            {
                // Kept for the next attempt; reported below.
            }
        }

        ThrowIfAborted();
        if (_pendingHeldHolders.Count > 0)
        {
            throw NotActionable(
                "a previously held mouse button could not be released yet; retry screen.mouse.up() or check desktop input permissions"
            );
        }
    }

    private static Task<ReleasedPointer> ReleaseHolderAsync(
        IDesktopDriver driver,
        uint holder,
        CancellationToken signal,
        CancellationToken timeoutSignal,
        int timeoutMs
    ) =>
        DesktopDriverCalls.CallAsync(
            () => driver.ReleasePointerAsync(holder),
            new DriverCall
            {
                Label = "release held mouse buttons",
                Input = false,
                Signal = signal,
                TimeoutSignal = timeoutSignal,
                TimeoutMs = timeoutMs,
            }
        );

    /// <summary>
    /// Releases every button the session still holds, so the host's mouse button never stays stuck down. A failure is logged and never
    /// fails the cleanup. Upstream's <c>releasePointer</c>.
    /// </summary>
    private async Task ReleasePointerAsync(
        CancellationToken signal,
        int timeoutMs,
        CancellationToken timeoutSignal = default
    )
    {
        try
        {
            await RunPointerAsync(
                    async () =>
                    {
                        var driver = _driver;
                        var holder = _pointerHolder;
                        var hasHeld = _heldButtons.Count > 0 || _uncertainButtons.Count > 0;
                        var hasIdle = !hasHeld && _pointerUsed;
                        _pointerPosition = null;
                        _heldButtons.Clear();
                        _uncertainButtons.Clear();
                        _pointerUsed = false;
                        if (driver is null)
                        {
                            _pendingHeldHolders.Clear();
                            _pendingIdleHolders.Clear();
                            return;
                        }

                        if (holder is { } current && (hasHeld || hasIdle))
                        {
                            (hasHeld ? _pendingHeldHolders : _pendingIdleHolders).Add(current);
                            _pointerHolder = driver.InputId();
                        }

                        if (_pendingHeldHolders.Count == 0 && _pendingIdleHolders.Count == 0)
                        {
                            return;
                        }

                        var deadline = Environment.TickCount64 + Math.Min(timeoutMs / 2, 5_000);
                        async Task DrainAsync(List<uint> queue, int maxAttempts)
                        {
                            foreach (var id in queue.ToList())
                            {
                                Exception? lastError = null;
                                for (var attempt = 0; attempt < maxAttempts; attempt++)
                                {
                                    var remaining = (int)(deadline - Environment.TickCount64);
                                    if (remaining <= 0 || signal.IsCancellationRequested)
                                    {
                                        break;
                                    }

                                    try
                                    {
                                        await ReleaseHolderAsync(driver, id, signal, timeoutSignal, remaining)
                                            .ConfigureAwait(false);
                                        queue.Remove(id);
                                        lastError = null;
                                        break;
                                    }
                                    catch (Exception cause) when (cause is not OperationCanceledException)
                                    {
                                        lastError = cause;
                                        if (
                                            attempt + 1 < maxAttempts
                                            && deadline - Environment.TickCount64 > 50
                                            && !signal.IsCancellationRequested
                                        )
                                        {
                                            try
                                            {
                                                await LaunchOwnership.SleepAsync(50, signal).ConfigureAwait(false);
                                            }
                                            catch (Exception) when (signal.IsCancellationRequested)
                                            {
                                                // The next turn of the loop stops on the signal.
                                            }
                                        }
                                    }
                                }

                                if (lastError is not null)
                                {
                                    _log($"held mouse buttons could not be released: {lastError.Message}");
                                }
                            }
                        }

                        await DrainAsync(_pendingHeldHolders, 3).ConfigureAwait(false);
                        await DrainAsync(_pendingIdleHolders, 1).ConfigureAwait(false);
                    },
                    new DesktopOperation(OperationOrigin.Test, timeoutMs, signal, null, timeoutSignal),
                    "release held mouse buttons"
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            _log($"held mouse buttons could not be released: {cause.Message}");
        }
    }

    /// <summary>Gives up the pointer's position, and the holder whose idle state the driver keeps. Upstream's <c>invalidatePointerPosition</c>.</summary>
    private void InvalidatePointerPosition()
    {
        _pointerPosition = null;
        if (_pointerUsed && _pointerHolder is { } holder && _driver is { } driver)
        {
            _pendingIdleHolders.Add(holder);
            _pointerHolder = driver.InputId();
            _pointerUsed = false;
        }
    }

    private void RequirePhysicalMouse(string method)
    {
        if (!Options.PhysicalInput)
        {
            throw Unsupported(
                $"screen.mouse.{method}() requires desktop({{ physicalInput: true }}), which brings the app forward and uses the real pointer"
            );
        }
    }

    private void EnsureNoHeldButtons(string what)
    {
        if (_heldButtons.Count > 0 || _uncertainButtons.Count > 0)
        {
            throw NotActionable(
                $"cannot {what} while a mouse button is held down; release it with screen.mouse.up() first"
            );
        }
    }

    private uint RequirePointerHolder()
    {
        var driver = RequireDriver();
        return _pointerHolder ??= driver.InputId();
    }

    private bool OwnsHeldButton(ButtonOwner? owner, string? screen)
    {
        if (owner is null)
        {
            return false;
        }

        if (screen is null)
        {
            return true;
        }

        if (screen == OperationContext.FirstScreen)
        {
            var first = _openWindows.FirstId;
            return owner.PressedFirstScreen
                || owner.CurrentFirstScreen
                || (first is not null && (first == owner.PressedWindowId || first == owner.CurrentWindowId));
        }

        return screen == owner.PressedWindowId || screen == owner.CurrentWindowId;
    }

    /// <summary>
    /// The window a mouse call goes to, brought forward unless a drag is on, with the point checked against it and its sheet.
    /// Upstream's <c>prepareMouseTarget</c>.
    /// </summary>
    private async Task<MouseTarget> PrepareMouseTargetAsync(
        Func<RawWindow, MousePoint> pointIn,
        bool dragging,
        DesktopOperation operation,
        string what
    )
    {
        var windows = await OwnWindowsAsync(operation, WindowListing.AppMustRun).ConfigureAwait(false);
        var where = Named(operation.Screen, windows);
        var observed = _points.Observed(where);
        var measured = where is CallWindow.NamedWindow named ? named.Id : observed?.Id;
        var target =
            where is CallWindow.ActiveWindow && measured is null
                ? ActiveWindow(windows)
                : windows.FirstOrDefault(candidate => candidate.Id == measured);
        if (target is null || target.Bounds is not { } window)
        {
            throw NotActionable("the window is no longer on screen; observe again");
        }

        var resolved = pointIn(target);
        var (x, y) = (resolved.Point.X, resolved.Point.Y);
        string Outside(Rect bounds) =>
            $"({Number(x)}, {Number(y)}) is outside the {Number(bounds.Width)}x{Number(bounds.Height)} window; {what} there would land on another app";
        if (x < 0 || y < 0 || x >= window.Width || y >= window.Height)
        {
            throw NotActionable(Outside(window));
        }

        var pid = _appProcess.Pid ?? throw InvalidState("the app is not running; open it with app.open()");
        var bounds = window;
        var sheetNow = SheetKey(target);
        if (!dragging)
        {
            await RaiseAsync(pid, target.Id, operation).ConfigureAwait(false);
            var forward = (
                await OwnWindowsAsync(operation, WindowListing.AppMustRun).ConfigureAwait(false)
            ).FirstOrDefault(candidate => candidate.Id == target.Id);
            if (forward?.Bounds is not { } focused)
            {
                throw NotActionable("the window closed as it was brought forward; observe again");
            }

            if (forward.IsFocused != true)
            {
                throw NotActionable("another window took focus as the window was brought forward; observe again");
            }

            var observedSheet = observed is null ? SheetKey(target) : observed.Sheet;
            var sheetThen = resolved.ExpectsSheet ? resolved.ExpectedSheet : observedSheet;
            sheetNow = SheetKey(forward);
            if (SheetChange(sheetThen, sheetNow) is { } change)
            {
                throw NotActionable($"{change} since the point was taken; observe again");
            }

            if (x >= focused.Width || y >= focused.Height)
            {
                throw NotActionable(Outside(focused));
            }

            bounds = focused;
        }
        else if (resolved.ExpectsSheet && SheetChange(resolved.ExpectedSheet, sheetNow) is { } change)
        {
            throw NotActionable($"{change} since the point was taken; observe again");
        }

        var takes = new PointerTarget(
            pid,
            target.Id,
            sheetNow is not null,
            sheetNow is null || sheetNow == DesktopWindows.UnknownSheet ? null : sheetNow
        );
        return new MouseTarget(target.Id, resolved.Point, bounds.X + x, bounds.Y + y, sheetNow, takes);
    }

    /// <summary>One mouse input of the driver, its failure left untranslated; <paramref name="sent"/> says the driver was called.</summary>
    private async Task MouseInputAsync(
        string label,
        DesktopOperation operation,
        Action sent,
        Func<IDesktopDriver, uint, int, Task<Envelope<Nothing>>> start
    )
    {
        var inputId = RequireDriver().InputId();
        await InputAsync(
                (driver, timeoutMs) =>
                {
                    sent();
                    return start(driver, inputId, timeoutMs);
                },
                new DriverCall
                {
                    Label = label,
                    Input = true,
                    Signal = operation.Signal,
                    TimeoutSignal = operation.TimeoutSignal,
                    TimeoutMs = operation.TimeoutMs,
                    OnCutOff = () => _driver?.CancelInput(inputId),
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary><c>screen.mouse.move</c>. Upstream's <c>mouseMove</c>.</summary>
    public async Task MouseMoveAsync(double x, double y, int? steps, DesktopOperation context)
    {
        RequirePhysicalMouse("move");
        var operation = context.WithDeadline();
        await RunPointerAsync(
                async () =>
                {
                    ThrowIfClosingApp();
                    RequireApp();
                    await DrainPendingHeldAsync(operation).ConfigureAwait(false);
                    var dragging = _heldButtons.Count > 0 || _uncertainButtons.Count > 0;
                    var target = await PrepareMouseTargetAsync(
                            _ => new MousePoint(new Point(x, y)),
                            dragging,
                            operation,
                            "moving the pointer"
                        )
                        .ConfigureAwait(false);
                    if (!dragging && _pointerPosition?.WindowId != target.WindowId)
                    {
                        InvalidatePointerPosition();
                    }

                    var holder = RequirePointerHolder();
                    var sent = false;
                    try
                    {
                        await MouseInputAsync(
                                "mouse.move",
                                operation,
                                () => sent = true,
                                (driver, inputId, timeoutMs) =>
                                    driver.MouseMoveAsync(
                                        new MouseMoveRequest
                                        {
                                            X = target.ScreenX,
                                            Y = target.ScreenY,
                                            Steps = steps,
                                            PointerHolder = holder,
                                            InputId = inputId,
                                            TimeoutMs = timeoutMs,
                                            Target = target.Takes,
                                        }
                                    )
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause) when (cause is not OperationCanceledException)
                    {
                        if (sent && cause is not DriverFailure { NotDelivered: true })
                        {
                            _pointerUsed = true;
                            _pointerPosition = null;
                        }

                        throw DesktopDriverCalls.Translate(cause, "mouse.move", true);
                    }

                    _pointerUsed = true;
                    _pointerPosition = new PointerPosition(
                        target.WindowId,
                        x,
                        y,
                        target.ScreenX,
                        target.ScreenY,
                        target.Sheet
                    );
                    if (dragging)
                    {
                        var currentFirst = operation.Screen == OperationContext.FirstScreen;
                        foreach (var buttons in new[] { _heldButtons, _uncertainButtons })
                        {
                            foreach (var (button, owner) in buttons.ToList())
                            {
                                buttons[button] = owner with
                                {
                                    CurrentWindowId = target.WindowId,
                                    CurrentFirstScreen = currentFirst,
                                };
                            }
                        }
                    }
                },
                operation,
                "mouse.move"
            )
            .ConfigureAwait(false);
    }

    /// <summary><c>screen.mouse.down</c>. Upstream's <c>mouseDown</c>.</summary>
    public async Task MouseDownAsync(DesktopMouseButton button, DesktopOperation context)
    {
        RequirePhysicalMouse("down");
        var operation = context.WithDeadline();
        await RunPointerAsync(
                async () =>
                {
                    ThrowIfClosingApp();
                    RequireApp();
                    await DrainPendingHeldAsync(operation).ConfigureAwait(false);
                    if (_heldButtons.ContainsKey(button))
                    {
                        throw NotActionable(
                            $"the {ButtonName(button)} mouse button is already held down; release it with screen.mouse.up() first"
                        );
                    }

                    var dragging = _heldButtons.Count > 0 || _uncertainButtons.Count > 0;
                    var expected = _pointerPosition;
                    const string moved =
                        "the window moved since screen.mouse.move(); call screen.mouse.move(x, y) again before screen.mouse.down()";
                    var target = await PrepareMouseTargetAsync(
                            window =>
                            {
                                if (expected is null || expected.WindowId != window.Id)
                                {
                                    throw NotActionable(
                                        "screen.mouse.down() needs a pointer position in this window first; call screen.mouse.move(x, y) before screen.mouse.down()"
                                    );
                                }

                                if (
                                    window.Bounds is { } bounds
                                    && (
                                        bounds.X + expected.X != expected.ScreenX
                                        || bounds.Y + expected.Y != expected.ScreenY
                                    )
                                )
                                {
                                    _pointerPosition = null;
                                    throw NotActionable(moved);
                                }

                                return new MousePoint(new Point(expected.X, expected.Y), true, expected.Sheet);
                            },
                            dragging,
                            operation,
                            "pressing the mouse button"
                        )
                        .ConfigureAwait(false);
                    if (
                        expected is not null
                        && (target.ScreenX != expected.ScreenX || target.ScreenY != expected.ScreenY)
                    )
                    {
                        _pointerPosition = null;
                        throw NotActionable(moved);
                    }

                    var first = operation.Screen == OperationContext.FirstScreen;
                    var owner = new ButtonOwner(target.WindowId, first, target.WindowId, first);
                    var holder = RequirePointerHolder();
                    var sent = false;
                    try
                    {
                        await MouseInputAsync(
                                "mouse.down",
                                operation,
                                () => sent = true,
                                (driver, inputId, timeoutMs) =>
                                    driver.MouseDownAsync(
                                        new MouseDownRequest
                                        {
                                            X = target.ScreenX,
                                            Y = target.ScreenY,
                                            Button = ButtonName(button),
                                            PointerHolder = holder,
                                            InputId = inputId,
                                            TimeoutMs = timeoutMs,
                                            Target = target.Takes,
                                        }
                                    )
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause) when (cause is not OperationCanceledException)
                    {
                        if (sent && cause is not DriverFailure { NotDelivered: true })
                        {
                            _pointerUsed = true;
                            _pointerPosition = null;
                            _uncertainButtons[button] = owner;
                        }

                        throw DesktopDriverCalls.Translate(cause, "mouse.down", true);
                    }

                    _pointerUsed = true;
                    _heldButtons[button] = owner;
                    _uncertainButtons.Remove(button);
                    _pointerPosition = new PointerPosition(
                        target.WindowId,
                        target.Point.X,
                        target.Point.Y,
                        target.ScreenX,
                        target.ScreenY,
                        target.Sheet
                    );
                },
                operation,
                "mouse.down"
            )
            .ConfigureAwait(false);
    }

    /// <summary><c>screen.mouse.up</c>. Upstream's <c>mouseUp</c>.</summary>
    public async Task MouseUpAsync(DesktopMouseButton button, DesktopOperation context)
    {
        RequirePhysicalMouse("up");
        var operation = context.WithDeadline();
        await RunPointerAsync(
                async () =>
                {
                    var recovered = _pendingHeldHolders.Count > 0;
                    await DrainPendingHeldAsync(operation).ConfigureAwait(false);
                    var heldOwner = _heldButtons.GetValueOrDefault(button)
                        ?? _uncertainButtons.GetValueOrDefault(button);
                    if (!OwnsHeldButton(heldOwner, operation.Screen))
                    {
                        if (recovered && _appProcess.Pid is null)
                        {
                            return;
                        }

                        RequireApp();
                        var windows = await OwnWindowsAsync(operation, WindowListing.AppMustRun).ConfigureAwait(false);
                        _ = Named(operation.Screen, windows);
                        return;
                    }

                    var holder = RequirePointerHolder();
                    try
                    {
                        await MouseInputAsync(
                                "mouse.up",
                                operation,
                                static () => { },
                                (driver, inputId, timeoutMs) =>
                                    driver.MouseUpAsync(
                                        new MouseUpRequest
                                        {
                                            Button = ButtonName(button),
                                            PointerHolder = holder,
                                            InputId = inputId,
                                            TimeoutMs = timeoutMs,
                                        }
                                    )
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause) when (cause is not OperationCanceledException)
                    {
                        if (cause is not DriverFailure { NotDelivered: true })
                        {
                            _heldButtons.Remove(button);
                            _uncertainButtons[button] = heldOwner!;
                        }

                        throw DesktopDriverCalls.Translate(cause, "mouse.up", true);
                    }

                    _heldButtons.Remove(button);
                    _uncertainButtons.Remove(button);
                },
                operation,
                "mouse.up"
            )
            .ConfigureAwait(false);
    }

    private void ThrowIfClosingApp()
    {
        if (Volatile.Read(ref _closingApp) > 0)
        {
            throw InvalidState("the app is closing or restarting; wait for app.open() or app.close() to finish");
        }
    }

    private static string ButtonName(DesktopMouseButton button) =>
        button switch
        {
            DesktopMouseButton.Left => "left",
            DesktopMouseButton.Right => "right",
            _ => "middle",
        };

    // --- pixels ---

    /// <summary>Upstream's <c>screenshot</c>: the redacted screenshot, as a PNG <see cref="Blob"/> the session writes.</summary>
    public async Task<Blob> ScreenshotAsync(DesktopOperation context, BoundingBox? clip = null, bool fullPage = false)
    {
        RequireApp();
        if (fullPage)
        {
            throw new EngineException("UNSUPPORTED_CAPABILITY", FullPageRefusal);
        }

        var operation = context.WithDeadline();
        // .NET-only: the port's surface also refuses a capture with no open handle.
        _ = _handle ?? throw InvalidState("screenshot outside a context");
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
                            TimeoutSignal = operation.TimeoutSignal,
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
            var raw = await File.ReadAllBytesAsync(file, CancellationToken.None).ConfigureAwait(false);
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

            // Masking runs off the event loop; a capture cancelled meanwhile is not returned.
            if (operation.Signal.IsCancellationRequested)
            {
                throw DesktopDriverCalls.AbortError(operation.Signal, operation.TimeoutSignal, "screenshot");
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
            // Only the driver's own failure is unnamed: an engine error already says which command it is.
            var message = cause is DriverFailure ? $"{label}: {cause.Message}" : cause.Message;
            throw new EngineException(
                "ACTION_MAY_HAVE_COMMITTED",
                $"{message} (an earlier command of this step changed the app)",
                retryable: false,
                cause
            );
        }
    }
}
