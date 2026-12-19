// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// What a <see cref="MobileSurface"/> does for each action of the contract: the translation of a node and an action
/// into agent-device commands, the transition wait a test's step makes, and the pointer dispatch that agrees with the
/// kinds a device declares.
/// </summary>
internal sealed class DeviceActions : IDeviceActions
{
    /// <summary>
    /// How long a long press holds when the caller names no duration: the agent's <c>long_press</c> tool and a test's
    /// bare <c>longPress()</c>. agent-device's own default is under half a second, shorter than a React Native
    /// <c>Pressable</c>'s <c>delayLongPress</c> of 500 ms, let alone the longer thresholds apps set, so a default hold
    /// there registers as a tap. One second clears them the way Detox's default does. A test that needs more passes a
    /// duration.
    /// </summary>
    public static readonly TimeSpan DefaultLongPress = TimeSpan.FromSeconds(1);

    /// <summary>The most presses agent-device's <c>press</c> sends in one <c>count</c>; it refuses more. Upstream's <c>MAX_TAP_COUNT</c>.</summary>
    public const int MaxTapCount = 200;

    /// <summary>
    /// The action kinds a device honors, declared so the harness offers exactly these: no <c>select</c> verb on a device
    /// (<c>selectOption</c>, <c>setInputFiles</c>, and <c>scrollIntoView</c> have no touch equivalent), and an action
    /// still refuses a declared kind one node cannot take (<c>check</c> on a toggle whose state is unknown,
    /// <c>focus</c> on anything but a field).
    /// </summary>
    public static IReadOnlyList<string> NodeActionKinds { get; } =
    [
        "tap",
        "doubleTap",
        "multiTap",
        "longPress",
        "fill",
        "clear",
        "press",
        "check",
        "uncheck",
        "focus",
        "hover",
        "dragTo",
        "swipe",
        "scrollTo",
    ];

    /// <summary>
    /// The pointer actions a device honors at a bare point: agent-device presses and swipes by coordinates, so taps,
    /// double taps, long presses, and a swipe to another point land anywhere. A coordinate hover, secondary tap, or drag
    /// (a hold before the move, unlike a swipe) has no touch equivalent it exposes without a node, and a directional
    /// swipe at a bare point has no length, so only the screen root scrolls that way.
    /// </summary>
    public static IReadOnlyList<string> PointerActionKinds { get; } = ["tap", "doubleTap", "longPress", "swipeTo"];

    public Task PerformAsync(
        MobileSurface session,
        SemanticNode node,
        LocatorAction action,
        CancellationToken cancellationToken
    ) => PerformAsync(session, node, action, session.DefaultContext, cancellationToken);

    public async Task PerformAsync(
        MobileSurface session,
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
        session.RequireApp();

        // The harness's token does not abort at the action timeout, so each input enforces its own budget.
        // A scroll to an edge runs as long as the operation's budget says, however many drags that takes.
        var input =
            action is LocatorAction.ScrollTo && context.Timeout is { } scrollBudget
                ? session.InputBudget(KindOf(action), scrollBudget, cancellationToken, context.TimeoutSignal)
                : session.InputBudget(KindOf(action), cancellationToken, context.TimeoutSignal);

        // The observation root is the screen: a swipe on it scrolls the whole viewport, which is the one action a screen
        // takes. It sends no amount and keeps agent-device's default for every momentum: agent-device centres the
        // gesture on the viewport, so the finger starts at 0.5 + amount / 2 of the height, and a larger amount lands it
        // in bottom chrome (a sticky footer, a tab bar) that swallows the drag.
        if (node.Ref.Id == SnapshotProjection.RootId)
        {
            if (action is LocatorAction.ScrollTo screenScroll)
            {
                if (context.Origin == OperationOrigin.Test)
                {
                    await session.WaitOutTransitionAsync(input, cancellationToken).ConfigureAwait(false);
                }

                var screenBefore = session.LatestScreen;
                await session
                    .ActAsync(
                        "perform scrollTo",
                        (client, token) => session.ScrollToEdgeAsync(client, null, screenScroll.Edge, input, token),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                session.MarkAction(screenBefore);
                return;
            }

            if (action is not LocatorAction.Swipe screenSwipe)
            {
                throw DeviceSupport.NotActionable(
                    $"the screen root takes swipe and scrollTo only, not {KindOf(action)}; act on a node"
                );
            }

            await ScrollScreenAsync(
                    session,
                    screenSwipe.Direction,
                    context,
                    screenSwipe.Continuation,
                    input,
                    cancellationToken
                )
                .ConfigureAwait(false);
            return;
        }

        var entry = session.Resolve(node);
        var filling = action is LocatorAction.Fill or LocatorAction.Clear;
        if (filling && !entry.TakesText)
        {
            throw RefuseFill(action, entry);
        }

        if (action is LocatorAction.MultiTap { Count: > MaxTapCount } many)
        {
            throw DeviceSupport.Unsupported(
                $"agent-device presses at most {MaxTapCount} times in a row; got a count of {many.Count}"
            );
        }

        var label = $"perform {KindOf(action)}";

        // A toggle already in the wanted state sends nothing, so it neither waits for a transition nor counts as an
        // action the next control must wait on.
        if (
            action is LocatorAction.Check or LocatorAction.Uncheck
            && entry.States.TryGetValue("checked", out var current)
            && current == (action is LocatorAction.Check)
        )
        {
            return;
        }

        var before = session.LatestScreen;
        await session
            .ActAsync(
                label,
                async (client, token) =>
                {
                    var settle = session.ActionSettle(context);
                    NodeBinding target;
                    if (filling)
                    {
                        // The field is read again before it is typed into, and what it reads as may have changed.
                        if (context.Origin == OperationOrigin.Test)
                        {
                            await session.WaitForTransitionAsync(entry, input, token).ConfigureAwait(false);
                        }

                        target = await session
                            .RelocatedAsync(entry, input, token, forInput: true)
                            .ConfigureAwait(false);
                        if (context.Origin == OperationOrigin.Test)
                        {
                            target = await session
                                .SteadiedAsync(target, input, token, forInput: true)
                                .ConfigureAwait(false);
                        }

                        if (!target.TakesText)
                        {
                            throw RefuseFill(action, target);
                        }
                    }
                    else
                    {
                        target =
                            context.Origin == OperationOrigin.Test
                                ? await session.SettledAsync(entry, input, token).ConfigureAwait(false)
                                : entry;
                        if (context.Origin == OperationOrigin.Test)
                        {
                            target = await session.SteadiedAsync(target, input, token).ConfigureAwait(false);
                        }
                    }

                    await RunAsync(
                            session,
                            client,
                            target,
                            action,
                            settle,
                            MobileSurface.GestureStabilization(context),
                            input,
                            token
                        )
                        .ConfigureAwait(false);
                    if (action is LocatorAction.Swipe)
                    {
                        session.NoteGesture(context);
                    }
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        session.MarkAction(before);
    }

    private static EngineException RefuseFill(LocatorAction action, NodeBinding binding) =>
        DeviceSupport.Unsupported(
            $"agent-device can only {KindOf(action)} editable fields; node {binding.Id} is {binding.Node.Role ?? "unknown"}"
        );

    private static async Task RunAsync(
        MobileSurface session,
        IDeviceClient client,
        NodeBinding target,
        LocatorAction action,
        JsonObject settle,
        JsonObject stabilization,
        InputBudget input,
        CancellationToken cancellationToken
    )
    {
        switch (action)
        {
            case LocatorAction.Tap:
                await input
                    .PressAsync(client, Args(settle, MobileSurface.ActionTarget(target, control: true)))
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Focus:
                // A touch surface focuses by tapping, and a tap on anything but an editable field activates it. Focus is
                // offered for fields only.
                if (target.Node.Role != "textbox")
                {
                    throw DeviceSupport.Unsupported(
                        $"agent-device can only focus editable fields; node {target.Id} is {target.Node.Role ?? "unknown"}"
                    );
                }

                await input.PressAsync(client, Args(settle, MobileSurface.ActionTarget(target))).ConfigureAwait(false);
                break;
            case LocatorAction.DoubleTap:
                await input
                    .PressAsync(
                        client,
                        Args(settle, MobileSurface.ActionTarget(target), ("count", JsonValue.Create(2)))
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.MultiTap multi:
                await input
                    .PressAsync(
                        client,
                        Args(settle, MobileSurface.ActionTarget(target), ("count", JsonValue.Create(multi.Count)))
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Fill fill:
                await MobileSurface
                    .SendInputAsync(
                        input,
                        () =>
                            client.CallAsync(
                                DeviceMethods.InteractionsFill,
                                Args(
                                    settle,
                                    MobileSurface.ActionTarget(target),
                                    ("text", JsonValue.Create(fill.Value))
                                ),
                                cancellationToken
                            ),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Clear:
                await MobileSurface
                    .SendInputAsync(
                        input,
                        () =>
                            client.CallAsync(
                                DeviceMethods.InteractionsFill,
                                Args(settle, MobileSurface.ActionTarget(target), ("text", JsonValue.Create(""))),
                                cancellationToken
                            ),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Check or LocatorAction.Uncheck:
                // A toggle whose state the tree does not expose (a radio or checkbox the app gives no checked state)
                // cannot be set, only flipped. Flipping blind could undo a correct state.
                if (!target.States.TryGetValue("checked", out var isChecked))
                {
                    throw DeviceSupport.Unsupported(
                        $"agent-device cannot read whether node {target.Id} is checked; tap it instead"
                    );
                }

                if (isChecked != (action is LocatorAction.Check))
                {
                    await input
                        .PressAsync(client, Args(settle, MobileSurface.ActionTarget(target, control: true)))
                        .ConfigureAwait(false);
                }

                break;
            case LocatorAction.Press press:
                await PressKeyAsync(session, client, target, press.Key, settle, input, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Swipe swipe:
                await SwipeNodeAsync(
                        session,
                        client,
                        target,
                        swipe.Direction,
                        swipe.Momentum,
                        stabilization,
                        input,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.ScrollTo scroll:
                await session
                    .ScrollToEdgeAsync(client, target, scroll.Edge, input, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.LongPress hold:
                await LongPressNodeAsync(client, target, hold.Duration, settle, input, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Hover:
                await HoverNodeAsync(client, target, input, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.DragTo drag:
                await DragNodeAsync(session, client, target, session.Resolve(drag.Target), input, cancellationToken)
                    .ConfigureAwait(false);
                break;
            default:
                // Not in NodeActionKinds, so the harness never sends them. A device has no touch equivalent.
                throw DeviceSupport.Unsupported(
                    $"agent-device cannot perform \"{KindOf(action)}\" on a device surface"
                );
        }
    }

    /// <summary>
    /// Keys on a touch surface, in the contract's key grammar, sent to the field once it holds focus: see
    /// <see cref="Keyboard.SoftKeyOf"/>. A field that is not focused is tapped first.
    /// </summary>
    private static async Task PressKeyAsync(
        MobileSurface session,
        IDeviceClient client,
        NodeBinding entry,
        string key,
        JsonObject settle,
        InputBudget input,
        CancellationToken cancellationToken
    )
    {
        var sent = session.ToSoftKey(key);
        var field = Keyboard.TypesIntoNode(entry);

        // A tap on anything but a field, and on a disabled or read-only one, leaves focus where it was, so Backspace on it would delete
        // from whichever field kept focus.
        if (
            sent is SoftKey.Delete
            && (
                !Keyboard.DeletesFromNode(entry.Node)
                || entry.Node.States?.Disabled == true
                || entry.Node.States?.Readonly == true
            )
        )
        {
            var instead =
                field && entry.Node.Role == "other"
                    ? "; an unclassified element may hold text without being a field, so use fill() or clear() on it"
                    : "";
            throw DeviceSupport.Unsupported(
                $"agent-device can only press Backspace on an enabled, editable field; node {entry.Id} is {Keyboard.DescribeField(entry.Node)}{instead}"
            );
        }

        // A key reaches the field through the soft keyboard, which is up only while the field holds focus. A tap does not focus a
        // disabled field, so its key would go to the field that kept focus. An enabled read-only field is still tapped: on Android
        // the tap may focus it. Each command of the input is sent on its own, so no keystroke follows a focus tap that used the
        // budget up.
        if (field && !(entry.States.TryGetValue("focused", out var focused) && focused))
        {
            if (entry.Node.States?.Disabled == true)
            {
                throw DeviceSupport.NotActionable(
                    $"node {entry.Id} is {Keyboard.DescribeField(entry.Node)}, which a tap does not focus, so the key would not reach it; nothing was sent. Wait until it is enabled (expect(locator).toBeEnabled()) before pressing"
                );
            }

            await input.PressAsync(client, Args(settle, MobileSurface.ActionTarget(entry))).ConfigureAwait(false);
        }

        await MobileSurface
            .SendInputAsync(input, () => Keyboard.SendSoftKeyAsync(client, sent, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task SwipeNodeAsync(
        MobileSurface session,
        IDeviceClient client,
        NodeBinding target,
        ScrollDirection direction,
        Momentum? momentum,
        JsonObject stabilization,
        InputBudget? input,
        CancellationToken cancellationToken
    )
    {
        if (target.Node.Rect is null)
        {
            throw DeviceSupport.NotActionable($"node {target.Id} has no bounds to swipe within");
        }

        // The gesture runs inside the node's box cut off above the soft keyboard, as scrollTo does.
        var region = await session.SwipeRegionAsync(target, input, cancellationToken).ConfigureAwait(false);
        var (from, to) = DeviceSupport.SwipeWithin(region, direction, momentum);
        await MobileSurface
            .SendInputAsync(
                input,
                () =>
                    client.CallAsync(
                        DeviceMethods.InteractionsSwipe,
                        Args(
                            stabilization,
                            ("from", MobileSurface.PointNode(from)),
                            ("to", MobileSurface.PointNode(to))
                        ),
                        cancellationToken
                    ),
                cancellationToken,
                swipe: true
            )
            .ConfigureAwait(false);
    }

    private static async Task ScrollScreenAsync(
        MobileSurface session,
        ScrollDirection direction,
        OperationContext context,
        bool continuation,
        InputBudget? input,
        CancellationToken cancellationToken
    )
    {
        // A test's swipe of the screen waits out the transition the last action started, as a test's tap waits for its control.
        // The search just checked the viewport again, so a further swipe of it caps the wait; the first swipe and a tap keep the budget.
        if (context.Origin == OperationOrigin.Test)
        {
            var transition = TimeSpan.FromMilliseconds(session.Options.TransitionMilliseconds);
            var cap = TimeSpan.FromMilliseconds(MobileOptions.DefaultTransitionMilliseconds);
            await session
                .WaitOutTransitionAsync(input, continuation && cap < transition ? cap : transition, cancellationToken)
                .ConfigureAwait(false);
        }

        var before = session.LatestScreen;
        await session
            .CommandAsync(
                "swipe",
                (client, token) =>
                    MobileSurface.SendInputAsync(
                        input,
                        () =>
                            client.CallAsync(
                                DeviceMethods.InteractionsScroll,
                                Args(
                                    session.ActionSettle(context),
                                    MobileSurface.GestureStabilization(context),
                                    ("direction", JsonValue.Create(DirectionName(direction)))
                                ),
                                token
                            ),
                        token,
                        swipe: true
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
        session.NoteGesture(context);
        session.MarkAction(before);
    }

    public Task PressAsync(MobileSurface session, string key, CancellationToken cancellationToken) =>
        PressAsync(session, key, "press", cancellationToken);

    public Task PressAsync(MobileSurface session, string key, string budgetLabel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.RequireApp();
        return PressFocusedAsync(session, key, session.InputBudget(budgetLabel, cancellationToken), cancellationToken);
    }

    /// <summary>One key to the focused field, with the same reach as a node press: see <see cref="Keyboard.SoftKeyOf"/>.</summary>
    private static async Task PressFocusedAsync(
        MobileSurface session,
        string key,
        InputBudget input,
        CancellationToken cancellationToken
    )
    {
        var sent = session.ToSoftKey(key);
        var before = session.LatestScreen;
        await session
            .CommandAsync(
                "keyboard.press",
                (client, token) =>
                    MobileSurface.SendInputAsync(input, () => Keyboard.SendSoftKeyAsync(client, sent, token), token),
                cancellationToken
            )
            .ConfigureAwait(false);
        session.MarkAction(before);
    }

    public Task SwipeAsync(MobileSurface session, ScrollDirection direction, CancellationToken cancellationToken) =>
        SwipeAsync(session, direction, session.DefaultContext, cancellationToken);

    public Task SwipeAsync(
        MobileSurface session,
        ScrollDirection direction,
        OperationContext context,
        CancellationToken cancellationToken
    ) => SwipeAsync(session, direction, context, continuation: false, cancellationToken);

    public Task SwipeAsync(
        MobileSurface session,
        ScrollDirection direction,
        OperationContext context,
        bool continuation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);
        return ScrollScreenAsync(
            session,
            direction,
            context,
            continuation,
            session.InputBudget("swipe", cancellationToken, context.TimeoutSignal),
            cancellationToken
        );
    }

    public Task<EngineScreenshot> ScreenshotAsync(MobileSurface session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.RequireApp();
        return session.MaskedScreenshotAsync(session.InputBudget("screenshot", cancellationToken), cancellationToken);
    }

    public Task<EngineScreenshot> ScreenshotAsync(
        MobileSurface session,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        session.RequireApp();
        return session.MaskedScreenshotAsync(
            session.InputBudget("screenshot", timeout, cancellationToken),
            cancellationToken
        );
    }

    // --- what the contract has no verb for ---

    /// <summary>A hold on a node. Without a duration it holds <see cref="DefaultLongPress"/>.</summary>
    internal static Task LongPressAsync(
        MobileSurface session,
        SemanticNode node,
        TimeSpan? duration,
        CancellationToken cancellationToken
    ) =>
        RunNodeAsync(
            session,
            node,
            "longPress",
            (client, target, settle, input, token) =>
                LongPressNodeAsync(client, target, duration, settle, input, token),
            cancellationToken
        );

    private static Task LongPressNodeAsync(
        IDeviceClient client,
        NodeBinding target,
        TimeSpan? duration,
        JsonObject settle,
        InputBudget input,
        CancellationToken token
    ) =>
        MobileSurface.SendInputAsync(
            input,
            () =>
                client.CallAsync(
                    DeviceMethods.InteractionsLongPress,
                    Args(
                        settle,
                        MobileSurface.ActionTarget(target),
                        ("durationMs", JsonValue.Create((duration ?? DefaultLongPress).TotalMilliseconds))
                    ),
                    token
                ),
            token,
            hold: duration ?? DefaultLongPress
        );

    /// <summary>A pointer hover over a node. agent-device sends no settle wait with it.</summary>
    internal static Task HoverAsync(MobileSurface session, SemanticNode node, CancellationToken cancellationToken) =>
        RunNodeAsync(
            session,
            node,
            "hover",
            (client, target, _, input, token) => HoverNodeAsync(client, target, input, token),
            cancellationToken
        );

    private static Task HoverNodeAsync(
        IDeviceClient client,
        NodeBinding target,
        InputBudget input,
        CancellationToken token
    ) =>
        MobileSurface.SendInputAsync(
            input,
            () =>
                client.CallAsync(
                    DeviceMethods.InteractionsHover,
                    DeviceArgs.Of(MobileSurface.ActionTarget(target)),
                    token
                ),
            token
        );

    /// <summary>A drag from one node to another.</summary>
    internal static Task DragToAsync(
        MobileSurface session,
        SemanticNode node,
        SemanticNode destination,
        CancellationToken cancellationToken
    ) =>
        RunNodeAsync(
            session,
            node,
            "dragTo",
            (client, target, _, input, token) =>
                DragNodeAsync(session, client, target, session.Resolve(destination), input, token),
            cancellationToken
        );

    private static Task DragNodeAsync(
        MobileSurface session,
        IDeviceClient client,
        NodeBinding target,
        NodeBinding destination,
        InputBudget input,
        CancellationToken token
    )
    {
        // A test locates the drop target in a capture of its own, after the source's; agent-device takes both refs
        // from the newest one only.
        var source = session.Current(target);
        var to = session.Current(destination);
        return MobileSurface.SendInputAsync(
            input,
            () =>
                client.CallAsync(
                    DeviceMethods.InteractionsDrag,
                    DeviceArgs.Of(
                        ("source", MobileSurface.ActionTarget(source).Value),
                        ("destination", MobileSurface.ActionTarget(to).Value)
                    ),
                    token
                ),
            token
        );
    }

    /// <summary>A swipe inside a node's bounds, as far as <paramref name="momentum"/> says.</summary>
    internal static Task SwipeAsync(
        MobileSurface session,
        SemanticNode node,
        ScrollDirection direction,
        Momentum? momentum,
        CancellationToken cancellationToken
    ) =>
        node.Ref.Id == SnapshotProjection.RootId
            ? ScrollScreenAsync(
                session,
                direction,
                OperationContext.Test,
                continuation: false,
                session.InputBudget("swipe", cancellationToken),
                cancellationToken
            )
            : RunNodeAsync(
                session,
                node,
                "swipe",
                async (client, target, _, input, token) =>
                {
                    await SwipeNodeAsync(
                            session,
                            client,
                            target,
                            direction,
                            momentum,
                            MobileSurface.GestureStabilization(OperationContext.Test),
                            input,
                            token
                        )
                        .ConfigureAwait(false);
                    session.NoteGesture(OperationContext.Test);
                },
                cancellationToken
            );

    /// <summary>One action the fixture methods above run: a test's own step, as upstream marks every action a test performs.</summary>
    private static async Task RunNodeAsync(
        MobileSurface session,
        SemanticNode node,
        string kind,
        Func<IDeviceClient, NodeBinding, JsonObject, InputBudget, CancellationToken, Task> run,
        CancellationToken cancellationToken
    )
    {
        var input = session.InputBudget(kind, cancellationToken);
        var label = $"perform {kind}";
        var entry = session.Resolve(node);
        var before = session.LatestScreen;
        await session
            .ActAsync(
                label,
                async (client, token) =>
                {
                    var settle = session.ActionSettle(OperationContext.Test);
                    var target = await session.SettledAsync(entry, input, token).ConfigureAwait(false);
                    target = await session.SteadiedAsync(target, input, token).ConfigureAwait(false);
                    await run(client, target, settle, input, token).ConfigureAwait(false);
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        session.MarkAction(before);
    }

    /// <summary>
    /// Issues one pointer action at a screen point in logical pixels. A double tap is two presses (<c>count: 2</c>), as
    /// it is on a node: agent-device's own double-tap gesture reaches a React Native <c>Pressable</c> on iOS as one
    /// press, while two presses in a row land about 285 to 335 ms apart. The kinds outside <see cref="PointerActionKinds"/> are
    /// refused here.
    /// </summary>
    internal static Task<JsonNode?> PointerInteractionAsync(
        IDeviceClient client,
        Point point,
        PointerAction action,
        JsonObject settle,
        JsonObject stabilization,
        InputBudget input
    )
    {
        (string, JsonNode?)[] at = [("x", JsonValue.Create(point.X)), ("y", JsonValue.Create(point.Y))];
        switch (action)
        {
            case PointerAction.Tap:
                return input.PressAsync(client, Args(settle, at));
            case PointerAction.DoubleTap:
                return input.PressAsync(client, Args(settle, [.. at, ("count", JsonValue.Create(2))]));
            case PointerAction.LongPress hold:
                var held = hold.Duration ?? DefaultLongPress;
                return input.SendAsync(
                    token =>
                        client.CallAsync(
                            DeviceMethods.InteractionsLongPress,
                            Args(settle, [.. at, ("durationMs", JsonValue.Create(held.TotalMilliseconds))]),
                            token
                        ),
                    CancellationToken.None,
                    held
                );
            case PointerAction.SwipeTo { Duration: { } duration } swipe:
                return input.SwipeAsync(
                    token =>
                        client.CallAsync(
                            DeviceMethods.InteractionsPan,
                            DeviceArgs.Of(
                                ("x", JsonValue.Create(point.X)),
                                ("y", JsonValue.Create(point.Y)),
                                ("dx", JsonValue.Create(swipe.Target.X - point.X)),
                                ("dy", JsonValue.Create(swipe.Target.Y - point.Y)),
                                ("durationMs", JsonValue.Create(duration.TotalMilliseconds))
                            ),
                            token
                        ),
                    CancellationToken.None,
                    duration
                );
            case PointerAction.SwipeTo swipe:
                return input.SwipeAsync(
                    token =>
                        client.CallAsync(
                            DeviceMethods.InteractionsSwipe,
                            Args(
                                stabilization,
                                ("from", MobileSurface.PointNode(point)),
                                ("to", MobileSurface.PointNode(swipe.Target))
                            ),
                            token
                        ),
                    CancellationToken.None
                );
            default:
                return Task.FromException<JsonNode?>(
                    DeviceSupport.Unsupported(
                        $"agent-device cannot perform \"{PointerKindOf(action)}\" at a bare point"
                    )
                );
        }
    }

    internal static string DirectionName(ScrollDirection direction) =>
        direction switch
        {
            ScrollDirection.Up => "up",
            ScrollDirection.Down => "down",
            ScrollDirection.Left => "left",
            ScrollDirection.Right => "right",
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null),
        };

    /// <summary>The kind of an action as the contract names it, for a message.</summary>
    private static string KindOf(LocatorAction action) =>
        action switch
        {
            LocatorAction.Tap => "tap",
            LocatorAction.DoubleTap => "doubleTap",
            LocatorAction.MultiTap => "multiTap",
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
            LocatorAction.Swipe => "swipe",
            LocatorAction.ScrollTo => "scrollTo",
            LocatorAction.SecondaryTap => "secondaryTap",
            LocatorAction.LongPress => "longPress",
            LocatorAction.Hover => "hover",
            LocatorAction.DragTo => "dragTo",
            _ => action.GetType().Name,
        };

    private static string PointerKindOf(PointerAction action) =>
        action switch
        {
            PointerAction.Tap => "tap",
            PointerAction.DoubleTap => "doubleTap",
            PointerAction.LongPress => "longPress",
            PointerAction.SwipeTo => "swipeTo",
            PointerAction.SecondaryTap => "secondaryTap",
            PointerAction.Hover => "hover",
            PointerAction.DragTo => "dragTo",
            PointerAction.Swipe => "swipe",
            _ => action.GetType().Name,
        };

    /// <summary>The options of one command: the settle wait, the post-gesture stabilization, then the fields the action names.</summary>
    private static JsonObject Args(
        JsonObject settle,
        JsonObject stabilization,
        params (string Key, JsonNode? Value)[] fields
    )
    {
        var args = Args(settle, fields);
        foreach (var (key, value) in stabilization)
        {
            args[key] = value?.DeepClone();
        }

        return args;
    }

    /// <summary>The options of one command: the settle wait, then the fields the action names.</summary>
    private static JsonObject Args(JsonObject settle, params (string Key, JsonNode? Value)[] fields)
    {
        var args = DeviceArgs.Of(fields);
        foreach (var (key, value) in settle)
        {
            args[key] = value?.DeepClone();
        }

        return args;
    }
}
