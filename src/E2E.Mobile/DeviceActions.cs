// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// What a <see cref="DeviceSession"/> does for each action of the contract: the translation of a node and an action
/// into agent-device commands, the transition wait a test's step makes, and the pointer dispatch that agrees with the
/// kinds a device declares.
/// </summary>
public sealed class DeviceActions : IDeviceActions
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
        DeviceSession session,
        SemanticNode node,
        LocatorAction action,
        CancellationToken cancellationToken
    ) => PerformAsync(session, node, action, session.DefaultContext, cancellationToken);

    public async Task PerformAsync(
        DeviceSession session,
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

        // The harness's token does not abort at the action timeout, so each input enforces its own budget.
        // A scroll to an edge runs as long as the operation's budget says, however many drags that takes.
        var input =
            action is LocatorAction.ScrollTo && context.Timeout is { } scrollBudget
                ? session.InputBudget(KindOf(action), scrollBudget, cancellationToken)
                : session.InputBudget(KindOf(action), cancellationToken);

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

            await ScrollScreenAsync(session, screenSwipe.Direction, context, input, cancellationToken)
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
                            DeviceSession.GestureStabilization(context),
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
        DeviceSession session,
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
                    .PressAsync(client, Args(settle, DeviceSession.ActionTarget(target, control: true)))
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

                await input.PressAsync(client, Args(settle, DeviceSession.ActionTarget(target))).ConfigureAwait(false);
                break;
            case LocatorAction.DoubleTap:
                await input
                    .PressAsync(
                        client,
                        Args(settle, DeviceSession.ActionTarget(target), ("count", JsonValue.Create(2)))
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.MultiTap multi:
                await input
                    .PressAsync(
                        client,
                        Args(settle, DeviceSession.ActionTarget(target), ("count", JsonValue.Create(multi.Count)))
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Fill fill:
                await DeviceSession
                    .SendInputAsync(
                        input,
                        () =>
                            client.CallAsync(
                                DeviceMethods.InteractionsFill,
                                Args(
                                    settle,
                                    DeviceSession.ActionTarget(target),
                                    ("text", JsonValue.Create(fill.Value))
                                ),
                                cancellationToken
                            ),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Clear:
                await DeviceSession
                    .SendInputAsync(
                        input,
                        () =>
                            client.CallAsync(
                                DeviceMethods.InteractionsFill,
                                Args(settle, DeviceSession.ActionTarget(target), ("text", JsonValue.Create(""))),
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
                        .PressAsync(client, Args(settle, DeviceSession.ActionTarget(target, control: true)))
                        .ConfigureAwait(false);
                }

                break;
            case LocatorAction.Press press:
                await PressKeyAsync(client, target, press.Key, settle, input, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.Swipe swipe:
                await SwipeNodeAsync(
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
    /// Keys on a touch surface, in the contract's key grammar: <c>Enter</c> submits through the soft keyboard,
    /// <c>Space</c> and any single character are typed into the focused field. A field that is not focused is tapped first. agent-device exposes no key event bus,
    /// so modifiers and the other named keys (<c>Escape</c>, <c>Tab</c>, <c>Backspace</c>, the arrows) have nothing to
    /// land on and are refused.
    /// </summary>
    private static async Task PressKeyAsync(
        IDeviceClient client,
        NodeBinding entry,
        string key,
        JsonObject settle,
        InputBudget input,
        CancellationToken cancellationToken
    )
    {
        var typed = SoftKeyboardKey(key);

        // A key reaches the field through the soft keyboard, which is up only while the field holds focus. Each command of the
        // input is sent on its own, so no keystroke follows a focus tap that used the budget up.
        if (entry.Node.Role == "textbox" && !(entry.States.TryGetValue("focused", out var focused) && focused))
        {
            await input.PressAsync(client, Args(settle, DeviceSession.ActionTarget(entry))).ConfigureAwait(false);
        }

        if (typed is null)
        {
            await DeviceSession
                .SendInputAsync(
                    input,
                    () =>
                        client.CallAsync(
                            DeviceMethods.CommandKeyboard,
                            DeviceArgs.Of(("action", JsonValue.Create("enter"))),
                            cancellationToken
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return;
        }

        await DeviceSession
            .SendInputAsync(
                input,
                () =>
                    client.CallAsync(
                        DeviceMethods.InteractionsType,
                        DeviceArgs.Of(("text", JsonValue.Create(typed))),
                        cancellationToken
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// What a key reaches on the soft keyboard: null for <c>Enter</c>, the text to type for <c>Space</c> and a single
    /// character. Any other key, and every modifier, is refused.
    /// </summary>
    private static string? SoftKeyboardKey(string key)
    {
        var parsed = KeyGrammar.ParseKey(key)
            ?? throw DeviceSupport.Unsupported(
                $"\"{key}\" is not a key: press takes one key in the form [Modifier+]...Key, a named key ({string.Join(", ", KeyGrammar.KeyNames)}) or one character"
            );
        if (parsed.Modifiers.Count > 0)
        {
            throw DeviceSupport.Unsupported(
                $"agent-device cannot hold {string.Join('+', parsed.Modifiers)} on a device surface; press the key alone"
            );
        }

        return parsed switch
        {
            { Name: "Enter" } => null,
            { Name: "Space" } => " ",
            { Name: null } => parsed.Character,
            _ => throw DeviceSupport.Unsupported(
                $"agent-device cannot press {parsed.Name} on a device surface; only Enter, Space, and single characters reach the soft keyboard"
            ),
        };
    }

    private static async Task SwipeNodeAsync(
        IDeviceClient client,
        NodeBinding target,
        ScrollDirection direction,
        Momentum? momentum,
        JsonObject stabilization,
        InputBudget? input,
        CancellationToken cancellationToken
    )
    {
        if (target.Node.Rect is not { } rect)
        {
            throw DeviceSupport.NotActionable($"node {target.Id} has no bounds to swipe within");
        }

        if (target.OriginUnknown)
        {
            throw DeviceSupport.NotActionable(
                $"perform swipe failed: the {DeviceErrors.OriginUnknownBounds} Nothing was sent. Swipe the screen with screen.swipe({{ direction }}), or between screen points with screen.swipe({{ from, to }}) not taken from those bounds."
            );
        }

        var (from, to) = DeviceSupport.SwipeWithin(
            new Rect(rect.X, rect.Y, rect.Width, rect.Height),
            direction,
            momentum
        );
        await DeviceSession
            .SendInputAsync(
                input,
                () =>
                    client.CallAsync(
                        DeviceMethods.InteractionsSwipe,
                        Args(
                            stabilization,
                            ("from", DeviceSession.PointNode(from)),
                            ("to", DeviceSession.PointNode(to))
                        ),
                        cancellationToken
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    private static async Task ScrollScreenAsync(
        DeviceSession session,
        ScrollDirection direction,
        OperationContext context,
        InputBudget? input,
        CancellationToken cancellationToken
    )
    {
        // A test's swipe of the screen waits out the transition the last action started, as a test's tap waits for its control.
        if (context.Origin == OperationOrigin.Test)
        {
            await session.WaitOutTransitionAsync(input, cancellationToken).ConfigureAwait(false);
        }

        var before = session.LatestScreen;
        await session
            .CommandAsync(
                "swipe",
                (client, token) =>
                    DeviceSession.SendInputAsync(
                        input,
                        () =>
                            client.CallAsync(
                                DeviceMethods.InteractionsScroll,
                                Args(
                                    session.ActionSettle(context),
                                    DeviceSession.GestureStabilization(context),
                                    ("direction", JsonValue.Create(DirectionName(direction)))
                                ),
                                token
                            ),
                        token
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
        session.NoteGesture(context);
        session.MarkAction(before);
    }

    public Task PressAsync(DeviceSession session, string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        return PressFocusedAsync(session, key, session.InputBudget("press", cancellationToken), cancellationToken);
    }

    /// <summary>
    /// One key to the focused field, with the same reach as a node press: Enter submits through the soft keyboard, Space
    /// and single characters are typed. Modifiers and the other named keys have no event bus to land on.
    /// </summary>
    private static async Task PressFocusedAsync(
        DeviceSession session,
        string key,
        InputBudget input,
        CancellationToken cancellationToken
    )
    {
        var typed = SoftKeyboardKey(key);
        var before = session.LatestScreen;
        if (typed is null)
        {
            await session
                .CommandAsync(
                    "keyboard.press",
                    (client, token) =>
                        DeviceSession.SendInputAsync(
                            input,
                            () =>
                                client.CallAsync(
                                    DeviceMethods.CommandKeyboard,
                                    DeviceArgs.Of(("action", JsonValue.Create("enter"))),
                                    token
                                ),
                            token
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        else
        {
            await session
                .CommandAsync(
                    "keyboard.press",
                    (client, token) =>
                        DeviceSession.SendInputAsync(
                            input,
                            () =>
                                client.CallAsync(
                                    DeviceMethods.InteractionsType,
                                    DeviceArgs.Of(("text", JsonValue.Create(typed))),
                                    token
                                ),
                            token
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        session.MarkAction(before);
    }

    public Task SwipeAsync(DeviceSession session, ScrollDirection direction, CancellationToken cancellationToken) =>
        SwipeAsync(session, direction, session.DefaultContext, cancellationToken);

    public Task SwipeAsync(
        DeviceSession session,
        ScrollDirection direction,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);
        return ScrollScreenAsync(
            session,
            direction,
            context,
            session.InputBudget("swipe", cancellationToken),
            cancellationToken
        );
    }

    public Task<EngineScreenshot> ScreenshotAsync(DeviceSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.MaskedScreenshotAsync(session.InputBudget("screenshot", cancellationToken), cancellationToken);
    }

    public Task<EngineScreenshot> ScreenshotAsync(
        DeviceSession session,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.MaskedScreenshotAsync(
            session.InputBudget("screenshot", timeout, cancellationToken),
            cancellationToken
        );
    }

    // --- what the contract has no verb for ---

    /// <summary>A hold on a node. Without a duration it holds <see cref="DefaultLongPress"/>.</summary>
    internal static Task LongPressAsync(
        DeviceSession session,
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
        DeviceSession.SendInputAsync(
            input,
            () =>
                client.CallAsync(
                    DeviceMethods.InteractionsLongPress,
                    Args(
                        settle,
                        DeviceSession.ActionTarget(target),
                        ("durationMs", JsonValue.Create((duration ?? DefaultLongPress).TotalMilliseconds))
                    ),
                    token
                ),
            token,
            hold: duration ?? DefaultLongPress
        );

    /// <summary>A pointer hover over a node. agent-device sends no settle wait with it.</summary>
    internal static Task HoverAsync(DeviceSession session, SemanticNode node, CancellationToken cancellationToken) =>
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
        DeviceSession.SendInputAsync(
            input,
            () =>
                client.CallAsync(
                    DeviceMethods.InteractionsHover,
                    DeviceArgs.Of(DeviceSession.ActionTarget(target)),
                    token
                ),
            token
        );

    /// <summary>A drag from one node to another.</summary>
    internal static Task DragToAsync(
        DeviceSession session,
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
        DeviceSession session,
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
        return DeviceSession.SendInputAsync(
            input,
            () =>
                client.CallAsync(
                    DeviceMethods.InteractionsDrag,
                    DeviceArgs.Of(
                        ("source", DeviceSession.ActionTarget(source).Value),
                        ("destination", DeviceSession.ActionTarget(to).Value)
                    ),
                    token
                ),
            token
        );
    }

    /// <summary>A swipe inside a node's bounds, as far as <paramref name="momentum"/> says.</summary>
    internal static Task SwipeAsync(
        DeviceSession session,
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
                            client,
                            target,
                            direction,
                            momentum,
                            DeviceSession.GestureStabilization(OperationContext.Test),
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
        DeviceSession session,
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
                return input.SendAsync(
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
                return input.SendAsync(
                    token =>
                        client.CallAsync(
                            DeviceMethods.InteractionsSwipe,
                            Args(
                                stabilization,
                                ("from", DeviceSession.PointNode(point)),
                                ("to", DeviceSession.PointNode(swipe.Target))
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
