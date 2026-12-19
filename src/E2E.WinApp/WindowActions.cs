// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.WinApp;

/// <summary>
/// What a <see cref="WindowSession"/> does for each action of the contract: the translation of a node and an action into driver
/// calls. A pattern action (invoke, toggle, select, expand, set value) goes through UI Automation and needs no foreground window. Without
/// <see cref="WinAppOptions.PhysicalInput"/> a key is posted to the app's window, which it handles in the background, and an action that needs
/// the real pointer is refused; with it, keys and the pointer go through input injection into the window brought forward. Each is followed by
/// the settle wait.
/// The mobile engine's <c>DeviceActions</c>, for Windows.
/// </summary>
public sealed class WindowActions : IWindowActions
{
    /// <summary>How long a long press holds when the caller names no duration: long enough for a WinUI <c>Holding</c> gesture.</summary>
    public static readonly TimeSpan DefaultLongPress = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The action kinds a window honors without <see cref="WinAppOptions.PhysicalInput"/>, declared so the harness offers exactly these: UI
    /// Automation, and keys posted to the app's window, which it handles while it stays in the background. Upstream's <c>ACTIONS</c>
    /// (<c>desktop/src/engine.ts</c>).
    /// </summary>
    public static IReadOnlyList<string> NodeActionKinds { get; } =
    [
        "tap",
        "secondaryTap",
        "fill",
        "clear",
        "press",
        "selectOption",
        "check",
        "uncheck",
        "focus",
        "scrollIntoView",
        "swipe",
    ];

    /// <summary>
    /// What <see cref="WinAppOptions.PhysicalInput"/> adds: a double click, the pointer over a control, a press held on it, and a drag, which
    /// need the real pointer. Upstream's <c>PHYSICAL_ACTIONS</c>; <c>longPress</c> and <c>dragTo</c> are the port's own.
    /// </summary>
    public static IReadOnlyList<string> PhysicalNodeActionKinds { get; } =
    [.. NodeActionKinds, "doubleTap", "hover", "longPress", "dragTo"];

    /// <summary>The action kinds an engine with <paramref name="options"/> declares.</summary>
    public static IReadOnlyList<string> ActionKindsOf(WinAppOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.PhysicalInput ? PhysicalNodeActionKinds : NodeActionKinds;
    }

    /// <summary>How many wheel notches one viewport swipe turns: about three quarters of a screen at the usual three lines a notch.</summary>
    private const int SwipeNotches = 6;

    /// <summary>How often a disabled control is read again while an action waits for it to be enabled.</summary>
    private static readonly TimeSpan EnabledPoll = TimeSpan.FromMilliseconds(50);

    /// <summary>How long an action waits for a disabled control when the operation names no timeout.</summary>
    internal static readonly TimeSpan DefaultEnabledWait = TimeSpan.FromSeconds(5);

    public Task PerformAsync(
        WindowSession session,
        SemanticNode node,
        LocatorAction action,
        CancellationToken cancellationToken
    ) => PerformAsync(session, node, action, OperationContext.Test, cancellationToken);

    /// <summary>
    /// Performs <paramref name="action"/>. The engine owns actionability, as upstream's engines do: an action that needs an enabled control
    /// waits for it within the operation's timeout and then refuses with the engine's own reason, <c>it is disabled</c>.
    /// </summary>
    public async Task PerformAsync(
        WindowSession session,
        SemanticNode node,
        LocatorAction action,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(action);

        // The observation root is the screen: a swipe on it scrolls the whole viewport, which is the one action a screen takes.
        if (node.Ref.Id == UiaProjection.RootId)
        {
            if (action is not LocatorAction.Swipe screenSwipe)
            {
                throw WinAppSupport.NotActionable(
                    $"the screen root takes swipe only, not {KindOf(action)}; act on a node"
                );
            }

            await SwipeAsync(session, screenSwipe, cancellationToken).ConfigureAwait(false);
            return;
        }

        // An action that needs the real pointer is refused before anything is read or sent.
        if (action is LocatorAction.DoubleTap or LocatorAction.Hover or LocatorAction.LongPress or LocatorAction.DragTo)
        {
            RequirePhysicalInput(session, KindOf(action));
        }

        var entry = session.Resolve(node);
        // A toggle already in the wanted state sends nothing, as the newest observation saw it, and waits for nothing: not even for a
        // window a dialog has disabled (upstream's `check` in `win/actions/mod.rs`). One this session toggled since is read again.
        if (
            action is LocatorAction.Check or LocatorAction.Uncheck
            && !session.Toggled(entry.Id)
            && (entry.Node.States?.Checked ?? false) == (action is LocatorAction.Check)
        )
        {
            return;
        }

        if (action is not (LocatorAction.ScrollIntoView or LocatorAction.Focus or LocatorAction.Hover))
        {
            await WaitEnabledAsync(session, entry, context.Timeout ?? DefaultEnabledWait, cancellationToken)
                .ConfigureAwait(false);
        }

        try
        {
            await session
                .CommandAsync(
                    $"perform {KindOf(action)}",
                    (driver, token) => RunAsync(session, driver, entry, action, token),
                    cancellationToken
                )
                .ConfigureAwait(false);
            if (action is LocatorAction.Check or LocatorAction.Uncheck)
            {
                session.MarkToggled(entry.Id);
            }
        }
        catch (EngineException cause) when (action is LocatorAction.Fill { Sensitive: true, Value.Length: > 0 } fill)
        {
            // The message can quote the value in any spelling or cut short. The cause is dropped: it holds the text unredacted.
            throw new EngineException(
                cause.Code,
                Redactor.ForValue(fill.Value).RedactFragments(cause.Message),
                cause.Retryable
            );
        }
    }

    /// <summary>
    /// Waits until the control is enabled, as the tree reads it now, for at most <paramref name="timeout"/>, then refuses it with <c>it is
    /// disabled</c> (upstream's Electron engine, <c>waitReady</c>), or, when the control's window is what takes no input, with the reason
    /// upstream's Windows guard gives (<c>Guard::go</c> in <c>win/actions/mod.rs</c>). A control the fresh tree no longer holds is left to the action.
    /// </summary>
    private static async Task WaitEnabledAsync(
        WindowSession session,
        NodeBinding entry,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        if (entry.Raw.IsEnabled)
        {
            return;
        }

        var stamp = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            RawElement? fresh;
            try
            {
                fresh = Find(
                    await session
                        .CommandAsync(
                            "perform",
                            (driver, token) => driver.InspectAsync(entry.WindowHandle, token),
                            cancellationToken
                        )
                        .ConfigureAwait(false),
                    entry.Handle
                );
            }
            catch (EngineException unread)
                when (unread.Code == EngineErrorCodes.EngineFailure
                    && System.Diagnostics.Stopwatch.GetElapsedTime(stamp) < timeout
                )
            {
                // UI Automation fails a read of a tree that changes under it, as the form's does while a dialog over it closes: the
                // next poll reads it again, and a read that keeps failing past the wait is the action's failure.
                await session.Delay(EnabledPoll, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (fresh is null || fresh.IsEnabled)
            {
                return;
            }

            var left = timeout - System.Diagnostics.Stopwatch.GetElapsedTime(stamp);
            if (left <= TimeSpan.Zero)
            {
                throw WinAppSupport.NotActionable(
                    !fresh.TakesInput
                        ? "the window is disabled, as it is while a dialog is open over it"
                        : "it is disabled"
                );
            }

            await session.Delay(left < EnabledPoll ? left : EnabledPoll, cancellationToken).ConfigureAwait(false);
        }
    }

    private static RawElement? Find(RawElement root, string handle)
    {
        if (root.Handle == handle)
        {
            return root;
        }

        foreach (var child in root.Children)
        {
            if (Find(child, handle) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    public async Task PressAsync(
        WindowSession session,
        string key,
        CancellationToken cancellationToken,
        TimeSpan? timeout = null
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(key);
        var keys = WindowKeys.ToWinApp(key, posted: !session.Options.PhysicalInput);
        RefuseHeldCombo(session, key);
        // A key with no node goes to the active window, so a dialog the test activated takes an Escape its parent could not.
        var window = await session.ActiveWindowAsync(cancellationToken).ConfigureAwait(false);
        await WaitTakesInputAsync(session, window, timeout ?? DefaultEnabledWait, cancellationToken)
            .ConfigureAwait(false);
        await session
            .CommandAsync(
                $"press {key}",
                (driver, token) => SendKeysAsync(session, driver, window, keys, token),
                cancellationToken
            )
            .ConfigureAwait(false);
        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Turns the wheel, and answers false when the desktop takes no input (<c>NOT_ACTIONABLE</c>), so the caller scrolls by pattern instead.
    /// </summary>
    private static async Task<bool> TryWheelAsync(
        WindowSession session,
        long window,
        Point at,
        ScrollDirection direction,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await WheelAsync(session, window, at, direction, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (EngineException cause) when (cause.Code == EngineErrorCodes.NotActionable)
        {
            return false;
        }
    }

    /// <summary>
    /// Waits until <paramref name="window"/> takes input, for at most <paramref name="timeout"/>, then refuses the key. Windows gives no
    /// input to a window a dialog has disabled, though the controls in it read as enabled (upstream's <c>Guard::needs_input</c>, <c>takes_input</c>
    /// in <c>win/actions/mod.rs</c>). The window's own state is its root's <see cref="RawElement.IsEnabled"/>.
    /// </summary>
    internal static async Task WaitTakesInputAsync(
        WindowSession session,
        long window,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        var stamp = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            var root = await session
                .CommandAsync("press", (driver, token) => driver.InspectAsync(window, token), cancellationToken)
                .ConfigureAwait(false);
            if (root.IsEnabled)
            {
                return;
            }

            var left = timeout - System.Diagnostics.Stopwatch.GetElapsedTime(stamp);
            if (left <= TimeSpan.Zero)
            {
                throw WinAppSupport.NotActionable("a dialog keeps the window disabled past the timeout");
            }

            await session.Delay(left < EnabledPoll ? left : EnabledPoll, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Keys into a window. With <see cref="WinAppOptions.PhysicalInput"/> they go through the real keyboard, which reaches the foreground
    /// window only, so the window is brought forward first; without it they are posted to the control that holds the window's focus, and
    /// the app handles them in the background. Upstream's two routes of <c>press</c> and <c>type_into</c> (<c>win/actions/mod.rs</c>).
    /// </summary>
    internal static async Task SendKeysAsync(
        WindowSession session,
        IWindowDriver driver,
        long window,
        WinAppKeys keys,
        CancellationToken cancellationToken
    )
    {
        if (session.Options.PhysicalInput)
        {
            await driver.ForegroundAsync(window, cancellationToken).ConfigureAwait(false);
            await driver.SendKeysAsync(window, keys.Text, keys.Verbatim, cancellationToken).ConfigureAwait(false);
            return;
        }

        await driver.PostKeysAsync(window, keys.Text, keys.Verbatim, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Refuses an action that needs the real pointer without <see cref="WinAppOptions.PhysicalInput"/>, before anything is sent. The harness
    /// refuses an undeclared kind first; this guards the session's own pointer methods. .NET-only: upstream's driver has no such method.
    /// </summary>
    private static void RequirePhysicalInput(WindowSession session, string kind)
    {
        if (!session.Options.PhysicalInput)
        {
            throw WinAppSupport.Unsupported(
                $"{kind} needs the real pointer, which only physicalInput uses (WinAppOptions.PhysicalInput)"
            );
        }
    }

    /// <summary>
    /// Scrolls the viewport: the largest element of the last observation that scrolls along <paramref name="swipe"/>'s direction, by the
    /// wheel (up and down) or its scroll pattern, else the wheel over the middle of the main window.
    /// </summary>
    public async Task SwipeAsync(WindowSession session, LocatorAction.Swipe swipe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var direction = swipe.Direction;
        var window = session.MainWindow;
        var scrollable = session
            .Latest.Where(entry =>
                entry.WindowHandle == window
                && UiaProjection.Scrolls(entry.Raw.ScrollDir, direction)
                && !entry.Raw.IsOffscreen
                && entry.Raw.Bounds is { Width: > 0, Height: > 0 }
            )
            .OrderByDescending(entry => entry.Raw.Bounds!.Value.Width * entry.Raw.Bounds!.Value.Height)
            .FirstOrDefault();
        if (scrollable is not null)
        {
            // The wheel moves a list about a screen at a time; the scroll pattern steps by a share of the whole extent, which a long
            // virtualized list can make too coarse to ever land a row in view. Without a usable desktop, or without physical input, the
            // pattern scrolls.
            if (session.Options.PhysicalInput && direction is ScrollDirection.Up or ScrollDirection.Down)
            {
                if (
                    await TryWheelAsync(
                            session,
                            window,
                            WinAppSupport.Centre(scrollable.Raw.Bounds!.Value),
                            direction,
                            cancellationToken
                        )
                        .ConfigureAwait(false)
                )
                {
                    return;
                }
            }

            await session
                .CommandAsync(
                    "swipe",
                    (driver, token) => driver.ScrollAsync(scrollable.Handle, direction, token),
                    cancellationToken
                )
                .ConfigureAwait(false);
            await session.SettleAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        if (direction is ScrollDirection.Left or ScrollDirection.Right)
        {
            // The library turns the vertical wheel only, and no key scrolls sideways without a control to take it.
            throw WinAppSupport.NotActionable(
                $"no control on the screen scrolls {direction.ToString().ToLowerInvariant()}; swipe a scrollable node instead"
            );
        }

        if (!session.Options.PhysicalInput)
        {
            throw WinAppSupport.NotActionable(
                "no control on the screen scrolls; turning the wheel over the window needs the real pointer, which only physicalInput uses (WinAppOptions.PhysicalInput)"
            );
        }

        var windows = await session.WindowsAsync(cancellationToken).ConfigureAwait(false);
        var main = windows.FirstOrDefault(info => info.Handle == window)
            ?? throw WinAppSupport.InvalidState("the app window is gone; call app.open()");
        await WheelAsync(session, window, WinAppSupport.Centre(main.Bounds), direction, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Brings the window forward and turns the wheel over a point: up or down by <see cref="SwipeNotches"/> notches.</summary>
    private static async Task WheelAsync(
        WindowSession session,
        long window,
        Point at,
        ScrollDirection direction,
        CancellationToken cancellationToken
    )
    {
        var notches = direction == ScrollDirection.Down ? -SwipeNotches : SwipeNotches;
        await session
            .CommandAsync(
                "swipe",
                async (driver, token) =>
                {
                    await driver.ForegroundAsync(window, token).ConfigureAwait(false);
                    await driver.ScrollWheelAsync(at, notches, token).ConfigureAwait(false);
                },
                cancellationToken
            )
            .ConfigureAwait(false);

        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Captures the main window after an observation, so the secure fields it reported are known, and paints each one over before
    /// the image leaves the engine. A secure field without a box withholds the image: the mask could not cover it.
    /// </summary>
    public async Task<EngineScreenshot> ScreenshotAsync(WindowSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        await session.ObserveAsync(cancellationToken).ConfigureAwait(false);
        if (session.HasUnmaskableSecureField())
        {
            throw WinAppSupport.Failure("screenshot withheld: a secure field on the screen has no box to cover");
        }

        return await CaptureMaskedAsync(session, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The main window with every secure field the last observation reported painted over. The caller has observed and checked that none
    /// lacks a box.
    /// </summary>
    internal static async Task<EngineScreenshot> CaptureMaskedAsync(
        WindowSession session,
        CancellationToken cancellationToken
    )
    {
        var window = session.MainWindow;
        var windows = await session.WindowsAsync(cancellationToken).ConfigureAwait(false);
        var main = windows.FirstOrDefault(info => info.Handle == window)
            ?? throw WinAppSupport.InvalidState("the app window is gone; call app.open()");
        var shot = await session
            .CommandAsync("screenshot", (driver, token) => driver.ScreenshotAsync(window, token), cancellationToken)
            .ConfigureAwait(false);
        var masks = session
            .SecureRects()
            .Select(rect => new Rect(rect.X - main.Bounds.X, rect.Y - main.Bounds.Y, rect.Width, rect.Height))
            .ToList();
        var (png, masked) = WindowScreenshots.Render(shot, masks);
        var scale = main.Bounds.Width > 0 ? shot.Width / (main.Bounds.Width / session.Scale) : session.Scale;
        return new EngineScreenshot(png, scale, masked);
    }

    /// <summary>A hover over the middle of a node.</summary>
    public static async Task HoverAsync(WindowSession session, SemanticNode node, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        RequirePhysicalInput(session, "hover");
        var entry = session.Resolve(node);
        var at = PointOf(entry, "hover");
        await session
            .CommandAsync(
                "perform hover",
                async (driver, token) =>
                {
                    await driver.ForegroundAsync(entry.WindowHandle, token).ConfigureAwait(false);
                    await driver.HoverAsync(at, token).ConfigureAwait(false);
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A right click on the middle of a node.</summary>
    public static async Task SecondaryTapAsync(
        WindowSession session,
        SemanticNode node,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        var entry = session.Resolve(node);
        await session
            .CommandAsync(
                "perform secondaryTap",
                (driver, token) => RightClickAsync(session, driver, entry, token),
                cancellationToken
            )
            .ConfigureAwait(false);
        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A press held on the middle of a node: a drag that goes nowhere, held for the duration.</summary>
    public static async Task LongPressAsync(
        WindowSession session,
        SemanticNode node,
        TimeSpan? duration,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        RequirePhysicalInput(session, "longPress");
        var entry = session.Resolve(node);
        var at = PointOf(entry, "longPress");
        var hold = duration ?? DefaultLongPress;
        await session
            .CommandAsync(
                "perform longPress",
                async (driver, token) =>
                {
                    await driver.ForegroundAsync(entry.WindowHandle, token).ConfigureAwait(false);
                    await driver.DragAsync(at, at, hold, token).ConfigureAwait(false);
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A drag from the middle of one node to the middle of another.</summary>
    public static async Task DragToAsync(
        WindowSession session,
        SemanticNode node,
        SemanticNode destination,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        RequirePhysicalInput(session, "dragTo");
        var from = session.Resolve(node);
        var to = session.Resolve(destination);
        var start = PointOf(from, "dragTo");
        var end = PointOf(to, "dragTo");
        await session
            .CommandAsync(
                "perform dragTo",
                async (driver, token) =>
                {
                    await driver.ForegroundAsync(from.WindowHandle, token).ConfigureAwait(false);
                    await driver.DragAsync(start, end, TimeSpan.Zero, token).ConfigureAwait(false);
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task RunAsync(
        WindowSession session,
        IWindowDriver driver,
        NodeBinding entry,
        LocatorAction action,
        CancellationToken cancellationToken
    )
    {
        switch (action)
        {
            case LocatorAction.Tap:
                await TapAsync(session, driver, entry, doubleClick: false, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.DoubleTap:
                await TapAsync(session, driver, entry, doubleClick: true, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.Fill fill:
                await FillAsync(session, driver, entry, fill.Value, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.Clear:
                await FillAsync(session, driver, entry, "", cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.Press press:
            {
                var keys = WindowKeys.ToWinApp(press.Key, posted: !session.Options.PhysicalInput);
                RefuseHeldCombo(session, press.Key);
                await driver.FocusAsync(entry.Handle, cancellationToken).ConfigureAwait(false);
                await SendKeysAsync(session, driver, entry.WindowHandle, keys, cancellationToken).ConfigureAwait(false);
                await session.SettleAsync(cancellationToken).ConfigureAwait(false);
                break;
            }

            case LocatorAction.Select select:
                await SelectAsync(session, driver, entry, select, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.Check:
                await driver
                    .InvokeAsync(
                        entry.Handle,
                        entry.Role == "radio" ? InvokeKind.Select : InvokeKind.ToggleOn,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Uncheck:
                if (entry.Role == "radio")
                {
                    throw WinAppSupport.NotActionable(
                        "a radio button cannot be unchecked; check another one in its group"
                    );
                }

                await driver.InvokeAsync(entry.Handle, InvokeKind.ToggleOff, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.Focus:
                await driver.FocusAsync(entry.Handle, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.ScrollIntoView:
                await driver.ScrollIntoViewAsync(entry.Handle, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.Hover:
                await ForegroundAndAsync(
                        driver,
                        entry,
                        () => driver.HoverAsync(PointOf(entry, "hover"), cancellationToken),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                await session.SettleAsync(cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.SecondaryTap:
                await RightClickAsync(session, driver, entry, cancellationToken).ConfigureAwait(false);
                await session.SettleAsync(cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.LongPress press:
            {
                var at = PointOf(entry, "longPress");
                await ForegroundAndAsync(
                        driver,
                        entry,
                        () => driver.DragAsync(at, at, press.Duration ?? DefaultLongPress, cancellationToken),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                await session.SettleAsync(cancellationToken).ConfigureAwait(false);
                break;
            }

            case LocatorAction.DragTo drag:
            {
                var start = PointOf(entry, "dragTo");
                var end = PointOf(session.Resolve(drag.Target), "dragTo");
                await ForegroundAndAsync(
                        driver,
                        entry,
                        () => driver.DragAsync(start, end, TimeSpan.Zero, cancellationToken),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                await session.SettleAsync(cancellationToken).ConfigureAwait(false);
                break;
            }

            case LocatorAction.Swipe swipe:
                if (!UiaProjection.Scrolls(entry.Raw.ScrollDir, swipe.Direction))
                {
                    throw WinAppSupport.NotActionable(
                        $"the node does not scroll {swipe.Direction.ToString().ToLowerInvariant()}; swipe a list or scroll viewer, or the screen root"
                    );
                }

                // The wheel over the node, as the viewport swipe turns it; the pattern without physical input, when the desktop cannot take
                // input, or when the swipe is sideways.
                if (
                    session.Options.PhysicalInput
                    && swipe.Direction is ScrollDirection.Up or ScrollDirection.Down
                    && !entry.Raw.IsOffscreen
                    && entry.Raw.Bounds is { Width: > 0, Height: > 0 } box
                )
                {
                    var foreground = true;
                    try
                    {
                        await driver.ForegroundAsync(entry.WindowHandle, cancellationToken).ConfigureAwait(false);
                    }
                    catch (WindowDriverException cause) when (cause.Fault == DriverFault.ForegroundLost)
                    {
                        // Without the foreground the wheel would turn over another app: the pattern below scrolls instead.
                        foreground = false;
                    }

                    if (foreground)
                    {
                        await driver
                            .ScrollWheelAsync(
                                WinAppSupport.Centre(box),
                                swipe.Direction == ScrollDirection.Down ? -SwipeNotches : SwipeNotches,
                                cancellationToken
                            )
                            .ConfigureAwait(false);
                        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
                        break;
                    }
                }

                await driver.ScrollAsync(entry.Handle, swipe.Direction, cancellationToken).ConfigureAwait(false);
                await session.SettleAsync(cancellationToken).ConfigureAwait(false);
                break;
            default:
                throw WinAppSupport.Unsupported($"{KindOf(action)} is not supported by the Windows app engine");
        }
    }

    /// <summary>
    /// Refuses a key combo with a modifier (other than Shift with a letter) without <see cref="WinAppOptions.PhysicalInput"/>, before anything is
    /// sent: only the real keyboard holds a modifier for the app to read. Upstream's refusal in <c>press</c> (<c>win/actions/mod.rs</c>), which
    /// refuses such a combo even when the window happens to be in front, so a test does the same wherever it runs.
    /// </summary>
    internal static void RefuseHeldCombo(WindowSession session, string key)
    {
        if (!session.Options.PhysicalInput && WindowKeys.Held(key))
        {
            throw WinAppSupport.Unsupported(
                "a key combo with a modifier (other than Shift with a letter) needs the real keyboard, which only physicalInput uses (WinAppOptions.PhysicalInput)"
            );
        }
    }

    /// <summary>Brings the control's window forward, then sends a pointer input: the input reaches the foreground window only.</summary>
    private static async Task ForegroundAndAsync(
        IWindowDriver driver,
        NodeBinding entry,
        Func<Task> input,
        CancellationToken cancellationToken
    )
    {
        await driver.ForegroundAsync(entry.WindowHandle, cancellationToken).ConfigureAwait(false);
        await input().ConfigureAwait(false);
    }

    /// <summary>A tap is the element's own pattern when it has one (a button's invoke, a list item's select, a check box's toggle), else a click on its middle.</summary>
    private static async Task TapAsync(
        WindowSession session,
        IWindowDriver driver,
        NodeBinding entry,
        bool doubleClick,
        CancellationToken cancellationToken
    )
    {
        if (!doubleClick && entry.Raw.IsInvokable && entry.Role is not "textbox" and not "document")
        {
            await driver.InvokeAsync(entry.Handle, InvokeKind.Auto, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!session.Options.PhysicalInput)
        {
            // A tap on a text field puts the keyboard there; any other control without a pattern takes a click only from the real pointer.
            if (entry.Role is not ("textbox" or "document"))
            {
                throw WinAppSupport.Unsupported(
                    "the element takes no press: a click at its middle needs the real pointer, which only physicalInput uses (WinAppOptions.PhysicalInput)"
                );
            }

            await driver.FocusAsync(entry.Handle, cancellationToken).ConfigureAwait(false);
            await session.SettleAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var at = PointOf(entry, doubleClick ? "doubleTap" : "tap");
        await driver.ForegroundAsync(entry.WindowHandle, cancellationToken).ConfigureAwait(false);
        await driver.ClickAsync(at, doubleClick, rightClick: false, cancellationToken).ConfigureAwait(false);
        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A right click on the middle of a node: with <see cref="WinAppOptions.PhysicalInput"/> the real pointer, into the window brought
    /// forward; without it the context menu asked of the control's own window (upstream's <c>right_click</c>), which a control with no
    /// window of its own refuses.
    /// </summary>
    private static async Task RightClickAsync(
        WindowSession session,
        IWindowDriver driver,
        NodeBinding entry,
        CancellationToken cancellationToken
    )
    {
        if (!session.Options.PhysicalInput)
        {
            await driver.RightClickAsync(entry.Handle, cancellationToken).ConfigureAwait(false);
            return;
        }

        var at = PointOf(entry, "secondaryTap");
        await driver.ForegroundAsync(entry.WindowHandle, cancellationToken).ConfigureAwait(false);
        await driver.ClickAsync(at, doubleClick: false, rightClick: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A fill is the value pattern when the field takes it, else focus, select all, and type the text, which a rich edit box needs.</summary>
    private static async Task FillAsync(
        WindowSession session,
        IWindowDriver driver,
        NodeBinding entry,
        string value,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await driver.SetValueAsync(entry.Handle, value, cancellationToken).ConfigureAwait(false);
            return;
        }
        catch (WindowDriverException cause) when (cause.Fault == DriverFault.ValueRejected)
        {
            // Fall through to the keyboard.
        }

        var keys =
            value.Length == 0 ? new WinAppKeys("delete", Verbatim: false) : new WinAppKeys(value, Verbatim: true);
        await driver.FocusAsync(entry.Handle, cancellationToken).ConfigureAwait(false);
        if (session.Options.PhysicalInput)
        {
            await driver.ForegroundAsync(entry.WindowHandle, cancellationToken).ConfigureAwait(false);
            await driver
                .SendKeysAsync(entry.WindowHandle, "ctrl+a", verbatim: false, cancellationToken)
                .ConfigureAwait(false);
            await driver
                .SendKeysAsync(entry.WindowHandle, keys.Text, keys.Verbatim, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            // A posted Control-A holds no Control: the field's text is selected through its own message instead.
            await driver.SelectAllAsync(entry.Handle, cancellationToken).ConfigureAwait(false);
            await driver
                .PostKeysAsync(entry.WindowHandle, keys.Text, keys.Verbatim, cancellationToken)
                .ConfigureAwait(false);
        }

        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Selects an option by its name or value: a combo box is expanded first and read again so its list is in the tree; a list,
    /// tab list, or radio group is read as it is. The option is selected through its pattern.
    /// </summary>
    private static async Task SelectAsync(
        WindowSession session,
        IWindowDriver driver,
        NodeBinding entry,
        LocatorAction.Select select,
        CancellationToken cancellationToken
    )
    {
        if (entry.Role == "combobox" && entry.Node.States?.Expanded is not true)
        {
            // A combo box without an expand pattern (a Windows Forms drop-down list, read through its MSAA proxy) opens its list
            // through its own Open button.
            var opener = entry.Raw.ExpandState is not null
                ? entry.Handle
                : session
                    .Latest.FirstOrDefault(candidate =>
                        candidate.Role == "button" && Contains(entry.Node, candidate.Id)
                    )
                    ?.Handle;
            if (opener is not null)
            {
                await driver
                    .InvokeAsync(
                        opener,
                        opener == entry.Handle ? InvokeKind.Expand : InvokeKind.Invoke,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                await session.SettleAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        // The options may live in a popup window of their own, so the whole app is read again.
        await session.ObserveAsync(cancellationToken).ConfigureAwait(false);
        var container = session.Latest.FirstOrDefault(latest => latest.Handle == entry.Handle);
        var options = session
            .Latest.Where(candidate =>
                candidate.Role is "listitem" or "menuitem" or "tab" or "radio" or "option" or "treeitem"
            )
            .Where(candidate =>
                container is null
                || candidate.WindowHandle != container.WindowHandle
                || Contains(container.Node, candidate.Id)
            )
            .ToList();
        var form = select.Option;
        var wanted = select.Text ?? form?.Label ?? form?.Value ?? "";
        var option = (
            form?.Index is { } index
                ? options.ElementAtOrDefault(index)
                : options.FirstOrDefault(candidate => Matches(candidate, wanted))
        )
            ?? throw WinAppSupport.NotActionable(
                form?.Index is { } missing
                    ? $"no option at index {missing} is listed under the node; the options listed are {Listed(options)}"
                    : $"no option named \"{wanted}\" is listed under the node; the options listed are {Listed(options)}"
            );
        await driver.InvokeAsync(option.Handle, InvokeKind.Select, cancellationToken).ConfigureAwait(false);
        await session.SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool Matches(NodeBinding option, string value) =>
        string.Equals(option.Node.Name, value, StringComparison.Ordinal)
        || string.Equals(option.Node.Value, value, StringComparison.Ordinal)
        || string.Equals(option.Node.TestId, value, StringComparison.Ordinal)
        || string.Equals(option.Node.Name?.Trim(), value.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Listed(IReadOnlyList<NodeBinding> options)
    {
        var names = options
            .Select(option => option.Node.Name)
            .Where(name => !string.IsNullOrEmpty(name))
            .Distinct()
            .Take(12)
            .Select(name => $"\"{name}\"")
            .ToList();
        return names.Count == 0 ? "none" : string.Join(", ", names);
    }

    private static bool Contains(SemanticNode node, string id) =>
        (node.Children ?? []).Any(child => child.Ref.Id == id || Contains(child, id));

    /// <summary>The screen point a pointer action lands on: the middle of the element's box. An element without one, or off the screen, cannot take a pointer.</summary>
    private static Point PointOf(NodeBinding entry, string kind)
    {
        if (entry.Raw.IsOffscreen || entry.Raw.Bounds is not { Width: > 0, Height: > 0 } bounds)
        {
            throw WinAppSupport.NotActionable(
                $"the node is off the screen, so {kind} cannot reach it; scroll it into view first"
            );
        }

        return WinAppSupport.Centre(bounds);
    }

    /// <summary>The kind of an action, as the agent and the trace name it.</summary>
    internal static string KindOf(LocatorAction action) =>
        action switch
        {
            LocatorAction.Tap => "tap",
            LocatorAction.DoubleTap => "doubleTap",
            LocatorAction.Fill => "fill",
            LocatorAction.Press => "press",
            LocatorAction.Select => "selectOption",
            LocatorAction.SetInputFiles => "setInputFiles",
            LocatorAction.SetInputFilePayloads => "setInputFilePayloads",
            LocatorAction.Blur => "blur",
            LocatorAction.Check => "check",
            LocatorAction.Uncheck => "uncheck",
            LocatorAction.Clear => "clear",
            LocatorAction.Focus => "focus",
            LocatorAction.ScrollIntoView => "scrollIntoView",
            LocatorAction.SecondaryTap => "secondaryTap",
            LocatorAction.LongPress => "longPress",
            LocatorAction.Hover => "hover",
            LocatorAction.DragTo => "dragTo",
            LocatorAction.Swipe => "swipe",
            _ => action.GetType().Name,
        };
}
