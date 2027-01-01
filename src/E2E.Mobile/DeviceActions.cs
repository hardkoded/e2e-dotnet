// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>What the engine hands the code that turns a node and an action into device commands.</summary>
/// <remarks>
/// Upstream's <c>AgentDeviceSurface</c> owns these members next to observe and the session hooks. <see cref="DeviceActions"/> is
/// the implementation the engine uses unless a test sets another through <see cref="MobileRuntime.Actions"/>.
/// </remarks>
internal interface IDeviceActions
{
    Task PerformAsync(
        MobileSurface session,
        SemanticNode node,
        LocatorAction action,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// <see cref="PerformAsync(MobileSurface, SemanticNode, LocatorAction, CancellationToken)"/> with <paramref name="context"/>, who acts
    /// (upstream's <c>operation.origin</c>). The default drops the context (.NET-only), so an implementation that defines only the member
    /// without one keeps compiling.
    /// </summary>
    Task PerformAsync(
        MobileSurface session,
        SemanticNode node,
        LocatorAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => PerformAsync(session, node, action, cancellationToken);

    Task PressAsync(MobileSurface session, string key, CancellationToken cancellationToken);

    /// <summary><see cref="PressAsync(MobileSurface, string, CancellationToken)"/> with its input budget named <paramref name="budgetLabel"/>. The default drops the name (.NET-only).</summary>
    Task PressAsync(MobileSurface session, string key, string budgetLabel, CancellationToken cancellationToken) =>
        PressAsync(session, key, cancellationToken);

    Task SwipeAsync(MobileSurface session, LocatorAction.Swipe swipe, CancellationToken cancellationToken);

    /// <summary><see cref="SwipeAsync(MobileSurface, LocatorAction.Swipe, CancellationToken)"/> with <paramref name="context"/>. The default drops it, as <see cref="PerformAsync(MobileSurface, SemanticNode, LocatorAction, OperationContext, CancellationToken)"/> does.</summary>
    Task SwipeAsync(
        MobileSurface session,
        LocatorAction.Swipe swipe,
        OperationContext context,
        CancellationToken cancellationToken
    ) => SwipeAsync(session, swipe, cancellationToken);

    Task<EngineScreenshot> ScreenshotAsync(MobileSurface session, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="ScreenshotAsync(MobileSurface, CancellationToken)"/> within <paramref name="timeout"/>, the operation budget its snapshot
    /// and capture share (upstream's <c>operation.timeoutMs</c>). The default drops the budget (.NET-only), so an implementation that
    /// defines only the member without a timeout keeps compiling.
    /// </summary>
    Task<EngineScreenshot> ScreenshotAsync(
        MobileSurface session,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => ScreenshotAsync(session, cancellationToken);
}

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

    /// <summary>The iOS runner's recovery interval gives a live formatter time to commit each digit before the next edit. Upstream's <c>IOS_DIGIT_DELAY_MS</c>.</summary>
    private static readonly TimeSpan IosDigitDelay = TimeSpan.FromMilliseconds(80);

    /// <summary>Digit-only text of two or more digits: the strings a formatter can drop digits from while typing.</summary>
    private static readonly System.Text.RegularExpressions.Regex IosPacedDigits = new(
        @"^[0-9]{2,}\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>The most presses agent-device's <c>press</c> sends in one <c>count</c>; it refuses more. Upstream's <c>MAX_TAP_COUNT</c>.</summary>
    public const int MaxTapCount = 200;

    /// <summary>
    /// The action kinds a device honors, declared so the harness offers exactly these: no <c>select</c> verb on a device
    /// (<c>selectOption</c> and <c>setInputFiles</c> have no touch equivalent), and an action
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
        "scrollIntoView",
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
        var input = session.InputBudget(
            KindOf(action),
            context.Timeout ?? session.ActionTimeout,
            cancellationToken,
            context.TimeoutSignal
        );

        // The observation root is the screen. A swipe on it scrolls the container under the screen's centre, or the whole screen when
        // there isn't one.
        if (node.Ref.Id == SnapshotProjection.RootId)
        {
            if (action is not (LocatorAction.Swipe or LocatorAction.ScrollTo))
            {
                throw DeviceSupport.NotActionable(
                    $"the screen root takes swipe and scrollTo only, not {KindOf(action)}; act on a node"
                );
            }

            var deterministic = context.Origin == OperationOrigin.Test;
            var settle = deterministic ? new JsonObject() : session.SettleArgs();
            if (deterministic)
            {
                // The search just checked the viewport again. Keep the full budget for a new gesture or a tap.
                var transition = TimeSpan.FromMilliseconds(session.Options.TransitionMilliseconds);
                var cap = TimeSpan.FromMilliseconds(MobileOptions.DefaultTransitionMilliseconds);
                var interval =
                    action is LocatorAction.Swipe { Continuation: true } && cap < transition ? cap : transition;
                await session.WaitOutTransitionAsync(input, interval, cancellationToken).ConfigureAwait(false);
            }

            if (action is LocatorAction.ScrollTo screenScroll)
            {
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

            var screenSwipe = (LocatorAction.Swipe)action;
            var (_, projected) = await session.FullCaptureAsync(input, cancellationToken).ConfigureAwait(false);
            var viewport = session.KnownViewport ?? projected.Screen;
            var screen = viewport is { } known ? new Rect(0, 0, known.Width, known.Height) : (Rect?)null;
            // Ignore containers when the capture couldn't place the window on screen, because their bounds are in a different coordinate space.
            var container =
                screen is { } whole && !projected.OriginUnknown
                    ? SnapshotProjection.ScrollBoxAt(
                        projected.Index,
                        new Point(whole.Width / 2, whole.Height / 2),
                        screenSwipe.Direction
                    )
                    : null;
            var region = MobileSurface.ScrollRegion(container?.Rect ?? screen, viewport, projected.Read, "the screen");
            try
            {
                await session
                    .CommandAsync(
                        "swipe",
                        async (client, token) =>
                        {
                            await session
                                .PanAsync(
                                    client,
                                    DeviceSupport.SwipeDrags(region, screenSwipe.Direction, screenSwipe.Distance),
                                    screenSwipe.Duration,
                                    settle,
                                    input,
                                    token
                                )
                                .ConfigureAwait(false);
                            return true;
                        },
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            finally
            {
                // A split swipe that fails after its first drag still moved the screen, so the next action waits for it to settle.
                if (input.Sent)
                {
                    session.NoteGesture(context);
                    session.MarkAction(projected);
                }
            }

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
        if (action is LocatorAction.Swipe && entry.OriginUnknown)
        {
            throw RefuseSwipeOfUnknownOrigin();
        }

        var client = session.Client;
        Exception? covered = null;
        LocatorExpression? coveredBy = null;
        var tryStartedAt = session.NowUtc;
        var sendingFrom = default(DateTimeOffset);
        var steadyUntil = DateTimeOffset.MinValue;

        async Task RunOnceAsync()
        {
            NodeBinding target;
            if (covered is null)
            {
                var aimed = await session
                    .AimedAsync(
                        entry,
                        KindOf(action),
                        context,
                        input,
                        binding => RefuseFill(action, binding),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                target = aimed.Target;
                steadyUntil = aimed.SteadyUntil;
                tryStartedAt = session.NowUtc - target.Read.Duration;
            }
            else
            {
                var locatedBy = coveredBy!;
                ProjectedNode? Pick(IReadOnlyList<ProjectedNode> index) =>
                    session.OnlyMatch(locatedBy, entry, index, action is LocatorAction.Press);
                target = await session
                    .RelocatedAsync(entry, input, cancellationToken, filling, Pick)
                    .ConfigureAwait(false);
                var waitingFrom = session.NowUtc;
                try
                {
                    target = await session
                        .SettledAsync(target, input, cancellationToken, filling, false, Pick)
                        .ConfigureAwait(false);
                    if (steadyUntil > session.NowUtc)
                    {
                        target = await session
                            .SettledAsync(
                                await session
                                    .SteadiedAsync(target, input, cancellationToken, filling, steadyUntil, Pick)
                                    .ConfigureAwait(false),
                                input,
                                cancellationToken,
                                filling,
                                false,
                                Pick
                            )
                            .ConfigureAwait(false);
                    }
                }
                finally
                {
                    tryStartedAt += session.NowUtc - waitingFrom;
                }

                if (filling && !target.TakesText)
                {
                    throw RefuseFill(action, target);
                }
            }

            before = session.LatestScreen;
            sendingFrom = session.NowUtc;
            await RunAsync(
                    session,
                    client,
                    target,
                    action,
                    context,
                    before,
                    session.ActionSettle(context),
                    MobileSurface.GestureStabilization(context),
                    input,
                    cancellationToken,
                    covered is not null
                )
                .ConfigureAwait(false);
        }

        async Task TriesAsync()
        {
            for (; ; )
            {
                tryStartedAt = session.NowUtc;
                Exception cause;
                try
                {
                    await Timing
                        .RaceAbortAsync(
                            () => session.Track(RunOnceAsync()),
                            cancellationToken,
                            label,
                            context.TimeoutSignal
                        )
                        .ConfigureAwait(false);
                    return;
                }
                catch (Exception caught)
                {
                    cause = caught;
                }

                if (
                    cancellationToken.IsCancellationRequested
                    && cause is OperationCanceledException or EngineException { Code: EngineErrorCodes.Cancelled }
                )
                {
                    cause = Timing.CallAborted(cancellationToken, context.TimeoutSignal, label);
                }

                if (
                    covered is not null
                    && !input.Sent
                    && cause is EngineException { Code: EngineErrorCodes.OperationTimeout }
                )
                {
                    throw DeviceErrors.StaleOr(covered, label, session.Where);
                }

                var refusal =
                    covered is not null
                    && !input.Sent
                    && (DeviceErrors.IsUnreadableCapture(cause) || DeviceErrors.IsIncompleteAndroidCapture(cause))
                        ? covered
                        : cause;
                if (
                    entry.LocatedBy is null
                    || !session.RetriesCover(refusal, context, input, session.NowUtc - tryStartedAt)
                )
                {
                    if ((action is LocatorAction.Swipe or LocatorAction.ScrollIntoView) && input.Sent)
                    {
                        session.NoteGesture(context);
                        session.MarkAction(before);
                    }

                    if (covered is null || !input.Sent)
                    {
                        throw DeviceErrors.StaleOr(refusal, label, session.Where);
                    }

                    throw DeviceErrors.AfterCover(
                        DeviceErrors.StaleOr(input.Settle(refusal), label, session.Where),
                        DeviceErrors.StaleOr(covered, label, session.Where)
                    );
                }

                covered = refusal;
                coveredBy = entry.LocatedBy;
                if (ReferenceEquals(refusal, cause))
                {
                    input.ReserveFirstSend(session.NowUtc - sendingFrom, () =>
                        DeviceErrors.StaleOr(refusal, label, session.Where)
                    );
                }

                await session.PauseCoverAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        await session.Track(TriesAsync()).ConfigureAwait(false);

        if (input.Sent && action is LocatorAction.Swipe or LocatorAction.ScrollIntoView)
        {
            session.NoteGesture(context);
        }

        // A check or uncheck marks its tap itself, before it reads the state back, and one that found the control already set
        // sent nothing to mark.
        if (action is LocatorAction.Check or LocatorAction.Uncheck)
        {
            return;
        }

        // Keeping focus or finding the control already in view sends no input, so the next control doesn't wait on a no-op.
        if (action is not (LocatorAction.Focus or LocatorAction.ScrollIntoView) || input.Sent)
        {
            session.MarkAction(before);
        }
    }

    private static EngineException RefuseSwipeOfUnknownOrigin() =>
        DeviceSupport.NotActionable(
            $"perform swipe failed: the {DeviceErrors.OriginUnknownBounds} Nothing was sent. Swipe the screen with screen.swipe({{ direction }}), or between screen points with screen.swipe({{ from, to }}) not taken from those bounds."
        );

    private static EngineException RefuseFill(LocatorAction action, NodeBinding binding) =>
        DeviceSupport.Unsupported(
            $"agent-device can only {KindOf(action)} editable fields; node {binding.Id} is {binding.Node.Role ?? "unknown"}"
        );

    private static async Task RunAsync(
        MobileSurface session,
        IDeviceClient client,
        NodeBinding target,
        LocatorAction action,
        OperationContext context,
        ProjectedSnapshot? before,
        JsonObject settle,
        JsonObject stabilization,
        InputBudget input,
        CancellationToken cancellationToken,
        bool retryingCover
    )
    {
        switch (action)
        {
            case LocatorAction.Tap:
                await PressAsync(session, client, target, context, settle, [], input, cancellationToken, control: true)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Focus:
                await session
                    .FocusFieldAsync(client, target, context, settle, input, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.DoubleTap:
                await PressAsync(
                        session,
                        client,
                        target,
                        context,
                        settle,
                        [("count", JsonValue.Create(2))],
                        input,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.MultiTap multi:
                await PressAsync(
                        session,
                        client,
                        target,
                        context,
                        settle,
                        [("count", JsonValue.Create(multi.Count))],
                        input,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Fill or LocatorAction.Clear:
            {
                var text = action is LocatorAction.Fill typed ? typed.Value : "";
                if (target.OneLine && text.AsSpan().ContainsAny('\r', '\n'))
                {
                    throw DeviceSupport.Unsupported(
                        $"agent-device cannot fill a line break into single-line field node {target.Id}: the device would press Return, which moves focus or submits the form. Remove the line break, and press Enter on the field to submit."
                    );
                }

                // iOS doesn't expose the formatter. Pace raw digits in one bound replacement because a formatted read-back can't
                // distinguish lost digits from an app edit.
                var paced =
                    session.Options.Platform == MobilePlatform.Ios
                    && (
                        session.LeaseProvider is not { } provider
                        || !MobileSurface.ProviderTextBackends.Contains(provider)
                    )
                    && action is LocatorAction.Fill { Sensitive: false }
                    && !(target.States.TryGetValue("secure", out var secure) && secure)
                    && IosPacedDigits.IsMatch(text);
                var fillArgs = Args(
                    settle,
                    await session
                        .TapTargetAsync(target, context, input, TapMethod.Fill, cancellationToken)
                        .ConfigureAwait(false),
                    ("text", JsonValue.Create(text)),
                    ("delayMs", paced ? JsonValue.Create((int)IosDigitDelay.TotalMilliseconds) : null)
                );
                await MobileSurface
                    .SendInputAsync(
                        input,
                        () => client.CallAsync(DeviceMethods.InteractionsFill, fillArgs, cancellationToken),
                        cancellationToken,
                        paced ? IosDigitDelay * (text.Length - 1) : null
                    )
                    .ConfigureAwait(false);
                break;
            }
            case LocatorAction.Check or LocatorAction.Uncheck:
                // A toggle whose state the tree does not expose (a radio or checkbox the app gives no checked state)
                // cannot be set, only flipped. Flipping blind could undo a correct state.
                if (!target.States.TryGetValue("checked", out var isChecked))
                {
                    throw DeviceSupport.Unsupported(
                        $"agent-device cannot read whether node {target.Id} is checked; tap it instead"
                    );
                }

                var wanted = action is LocatorAction.Check;
                if (isChecked == wanted)
                {
                    break;
                }

                if (!wanted && target.Node.Role == "radio")
                {
                    throw DeviceSupport.NotActionable(
                        "uncheck cannot clear a radio button; select another radio in its group"
                    );
                }

                // The read the tap aims at, after any settle or steady read: lookalikes in `before` may have left since,
                // and a toggle now alone is followed.
                var pressed = session.LatestScreen;
                await PressAsync(session, client, target, context, settle, [], input, cancellationToken, control: true)
                    .ConfigureAwait(false);

                // The tap went out whatever the reads find, and the next control's transition counts from it, not from the
                // end of the reads.
                session.MarkAction(before);
                await session
                    .ConfirmCheckedAsync(target, wanted, pressed, input, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Press press:
                await PressKeyAsync(session, client, target, press.Key, context, settle, input, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Swipe swipe:
                await SwipeNodeAsync(session, client, target, swipe, settle, input, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.ScrollIntoView:
                await session.ScrollIntoViewAsync(client, target, input, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.ScrollTo scroll:
                await session
                    .ScrollToEdgeAsync(
                        client,
                        target,
                        scroll.Edge,
                        input,
                        cancellationToken,
                        recheck: context.Origin == OperationOrigin.Test && session.InTransition
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.LongPress hold:
                await LongPressNodeAsync(
                        session,
                        client,
                        target,
                        hold.Duration,
                        context,
                        settle,
                        input,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Hover:
                await HoverNodeAsync(client, target, input, cancellationToken).ConfigureAwait(false);
                break;
            case LocatorAction.DragTo drag:
                await DragNodeAsync(
                        session,
                        client,
                        target,
                        session.DropTarget(drag.Target, retryingCover),
                        input,
                        cancellationToken
                    )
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
        OperationContext context,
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
        var tapped = false;
        if (field && !(entry.States.TryGetValue("focused", out var focused) && focused))
        {
            if (entry.Node.States?.Disabled == true)
            {
                throw DeviceSupport.NotActionable(
                    $"node {entry.Id} is {Keyboard.DescribeField(entry.Node)}, which a tap does not focus, so the key would not reach it; nothing was sent. Wait until it is enabled (expect(locator).toBeEnabled()) before pressing"
                );
            }

            await PressAsync(session, client, entry, context, settle, [], input, cancellationToken)
                .ConfigureAwait(false);
            tapped = true;
        }

        var newlineEnter =
            sent is SoftKey.Enter
            && await session
                .SoftKeyboardVisibleForEnterAsync(client, input, cancellationToken, tapped ? null : entry.Read)
                .ConfigureAwait(false);
        await input
            .SendAsync(token => Keyboard.SendSoftKeyAsync(client, sent, newlineEnter, token), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task SwipeNodeAsync(
        MobileSurface session,
        IDeviceClient client,
        NodeBinding target,
        LocatorAction.Swipe swipe,
        JsonObject settle,
        InputBudget? input,
        CancellationToken cancellationToken
    )
    {
        if (target.Node.Rect is null)
        {
            throw DeviceSupport.NotActionable($"node {target.Id} has no bounds to swipe within");
        }

        if (target.OriginUnknown)
        {
            throw RefuseSwipeOfUnknownOrigin();
        }

        // The gesture runs inside the node's box cut off above the soft keyboard, as scrollTo does.
        var box = target.Node.Rect!;
        var region = MobileSurface.ScrollRegion(
            new Rect(box.X, box.Y, box.Width, box.Height),
            session.KnownViewport ?? target.CaptureViewport,
            target.Read,
            $"node {target.Id}"
        );
        await session
            .PanAsync(
                client,
                DeviceSupport.SwipeDrags(region, swipe.Direction, swipe.Distance),
                swipe.Duration,
                settle,
                input!,
                cancellationToken
            )
            .ConfigureAwait(false);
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
                async (client, token) =>
                {
                    var newlineEnter =
                        sent is SoftKey.Enter
                        && await session.SoftKeyboardVisibleForEnterAsync(client, input, token).ConfigureAwait(false);
                    return await input
                        .SendAsync(request => Keyboard.SendSoftKeyAsync(client, sent, newlineEnter, request), token)
                        .ConfigureAwait(false);
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        session.MarkAction(before);
    }

    public Task SwipeAsync(MobileSurface session, LocatorAction.Swipe swipe, CancellationToken cancellationToken) =>
        SwipeAsync(session, swipe, session.DefaultContext, cancellationToken);

    public Task SwipeAsync(
        MobileSurface session,
        LocatorAction.Swipe swipe,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);
        return PerformAsync(
            session,
            new SemanticNode(new NodeRef(SnapshotProjection.RootId, "")),
            swipe,
            context,
            cancellationToken
        );
    }

    public Task<EngineScreenshot> ScreenshotAsync(MobileSurface session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.RequireApp();
        return session.TakeScreenshotAsync(session.InputBudget("screenshot", cancellationToken), cancellationToken);
    }

    public Task<EngineScreenshot> ScreenshotAsync(
        MobileSurface session,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        session.RequireApp();
        return session.TakeScreenshotAsync(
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
    ) => session.PerformAsync(node, new LocatorAction.LongPress(duration), OperationContext.Test, cancellationToken);

    private static async Task LongPressNodeAsync(
        MobileSurface session,
        IDeviceClient client,
        NodeBinding target,
        TimeSpan? duration,
        OperationContext context,
        JsonObject settle,
        InputBudget input,
        CancellationToken token
    )
    {
        var held = duration ?? DefaultLongPress;
        var receiver = await session
            .TapTargetAsync(target, context, input, TapMethod.LongPress, token)
            .ConfigureAwait(false);
        var options = Args(settle, receiver, ("durationMs", JsonValue.Create(held.TotalMilliseconds)));
        try
        {
            await MobileSurface
                .SendInputAsync(
                    input,
                    () => client.CallAsync(DeviceMethods.InteractionsLongPress, options, token),
                    token,
                    minimum: held
                )
                .ConfigureAwait(false);
        }
        catch (AgentDeviceError cause) when (IsButtonLabelCovered(cause, session, target))
        {
            await MobileSurface
                .SendInputAsync(
                    input,
                    () =>
                        client.CallAsync(
                            DeviceMethods.InteractionsLongPress,
                            PointArgs(settle, target, [("durationMs", JsonValue.Create(held.TotalMilliseconds))]),
                            token
                        ),
                    token,
                    minimum: held
                )
                .ConfigureAwait(false);
        }
    }

    /// <summary>A pointer hover over a node. agent-device sends no settle wait with it.</summary>
    internal static Task HoverAsync(MobileSurface session, SemanticNode node, CancellationToken cancellationToken) =>
        session.PerformAsync(node, new LocatorAction.Hover(), OperationContext.Test, cancellationToken);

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
        session.PerformAsync(node, new LocatorAction.DragTo(destination.Ref), OperationContext.Test, cancellationToken);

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

    /// <summary>A swipe over one node, through the harness's action path.</summary>
    internal static Task SwipeAsync(
        MobileSurface session,
        SemanticNode node,
        LocatorAction.Swipe swipe,
        CancellationToken cancellationToken
    ) => session.PerformAsync(node, swipe, session.DefaultContext, cancellationToken);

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

    /// <summary>
    /// Taps a node, falling back to its centre point when the iOS runner refuses a UIKit button whose own title label
    /// (<c>UIButtonLabel</c>) it counts as an interactive descendant of the button.
    /// </summary>
    internal static async Task PressAsync(
        MobileSurface session,
        IDeviceClient client,
        NodeBinding target,
        OperationContext context,
        JsonObject settle,
        (string Key, JsonNode? Value)[] extras,
        InputBudget input,
        CancellationToken cancellationToken,
        bool control = false
    )
    {
        var receiver = await session
            .TapTargetAsync(target, context, input, TapMethod.Press, cancellationToken, control)
            .ConfigureAwait(false);
        try
        {
            await input.PressAsync(client, Args(settle, [receiver, .. extras])).ConfigureAwait(false);
        }
        catch (AgentDeviceError cause)
            when (IsButtonLabelCovered(cause, session, target)
                // A ref press the keyboard check left to the driver's hit test must not turn into a blind point tap.
                && (control ? target.ControlTapBlock : target.TapBlock) is null
            )
        {
            await input.PressAsync(client, PointArgs(settle, target, extras)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether the failure is agent-device refusing a button on iOS because its own title label is reported as an
    /// interactive descendant covering the button's touch point. Every competitor must be a descendant the runner
    /// spells <c>UIButtonLabel</c>; any other interactive descendant is the app's to tap.
    /// </summary>
    private static bool IsButtonLabelCovered(AgentDeviceError cause, MobileSurface session, NodeBinding target)
    {
        if (
            cause.Code != "COMMAND_FAILED"
            || session.Options.Platform != MobilePlatform.Ios
            || target.Node.Role != "button"
            || target.Node.Rect is not { }
        )
        {
            return false;
        }

        var details = cause.Details;
        if (
            details?.GetValueOrDefault("reason") is not string reason
            || reason != "covered_by_interactive_descendants"
            || details.GetValueOrDefault("competitorRefs") is not JsonArray competitors
            || competitors.Count == 0
            || session.LatestScreen is not { } screen
        )
        {
            return false;
        }

        var entry = screen.Index.FirstOrDefault(item => item.Id == target.Id);
        if (entry is null)
        {
            return false;
        }

        foreach (var competitor in competitors)
        {
            if (competitor is not JsonValue value || !value.TryGetValue<string>(out var reference))
            {
                return false;
            }

            var name = reference.StartsWith('@') ? reference[1..] : reference;
            var node = screen.Index.FirstOrDefault(item => item.Ref == name);
            if (
                node is null
                || !IsDescendant(node, entry)
                || !string.Equals(node.Raw.Role, "UIButtonLabel", StringComparison.Ordinal)
            )
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDescendant(ProjectedNode node, ProjectedNode ancestor)
    {
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (ReferenceEquals(parent, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The options of a point action at the node's centre, with the action's own fields and settle wait.</summary>
    private static JsonObject PointArgs(
        JsonObject settle,
        NodeBinding target,
        (string Key, JsonNode? Value)[] extras
    ) =>
        target.Node.Rect is { } rect
            ? Args(
                settle,
                [
                    ("x", JsonValue.Create(rect.X + (rect.Width / 2))),
                    ("y", JsonValue.Create(rect.Y + (rect.Height / 2))),
                    .. extras.Select(extra => (extra.Key, extra.Value?.DeepClone())),
                ]
            )
            : throw DeviceSupport.NotActionable($"node {target.Id} has no bounds to press at");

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
