// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

internal sealed partial class MobileSurface
{
    /// <summary>
    /// One pointer action at a screen point in logical pixels, the space every node's bounds are in, with no element
    /// resolved behind it. A test's step carries no settle wait, as the node taps do not.
    /// </summary>
    public Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken = default) =>
        PerformAtAsync(point, action, DefaultContext, cancellationToken);

    /// <summary><see cref="PerformAtAsync(Point, PointerAction, CancellationToken)"/> for the caller <paramref name="context"/> names.</summary>
    public async Task PerformAtAsync(
        Point point,
        PointerAction action,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(context);
        RequireApp();
        var input = InputBudget(
            PointerLabel(action),
            context.Timeout ?? ActionTimeout,
            cancellationToken,
            context.TimeoutSignal
        );

        // A test's point has no control to check for movement, so it waits out the remaining transition budget, as a screen swipe does:
        // the point may belong to a modal still sliding in. A point placed from a read after the last action is current.
        if (context.Origin == OperationOrigin.Test && _screenReadAction != _actions)
        {
            await WaitOutTransitionAsync(input, cancellationToken).ConfigureAwait(false);
        }

        var before = _latestScreen;
        if (
            Options.Platform == MobilePlatform.Ios
            && action is PointerAction.Tap or PointerAction.DoubleTap or PointerAction.LongPress
        )
        {
            await TapSnapshotAsync(input, point, cancellationToken).ConfigureAwait(false);
        }

        await CommandAsync(
                $"{PointerLabel(action)} at point",
                async (client, token) =>
                {
                    try
                    {
                        return await DeviceActions
                            .PointerInteractionAsync(
                                client,
                                point,
                                action,
                                ActionSettle(context),
                                GestureStabilization(context),
                                input
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause) when (cause is not OperationCanceledException)
                    {
                        if (action is not PointerAction.SwipeTo swipe)
                        {
                            throw DeviceErrors.StaleOr(cause, $"{PointerLabel(action)} at point", Where);
                        }

                        throw await DeviceErrors
                            .RefusedSwipePathAsync(
                                cause,
                                $"{PointerLabel(action)} at point",
                                swipe.Duration is not null,
                                context.Origin,
                                () => ViewportAsync(ActionTimeout, token)
                            )
                            .ConfigureAwait(false);
                    }
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        if (action is PointerAction.SwipeTo)
        {
            NoteGesture(context);
        }

        MarkAction(before);
    }

    /// <summary>
    /// Types into whatever holds focus through the device's text-input path: agent-device's <c>type</c> lands on the
    /// focused field. Replacing is not a device primitive without a target, so it is refused rather than faked: the model
    /// clears a listed field by filling it by id.
    /// </summary>
    public Task TypeTextAsync(string text, bool replace = false, CancellationToken cancellationToken = default) =>
        TypeTextAsync(text, replace, "type", cancellationToken);

    /// <summary><see cref="TypeTextAsync(string, bool, CancellationToken)"/>, its budget named <paramref name="budgetLabel"/>.</summary>
    internal async Task TypeTextAsync(
        string text,
        bool replace,
        string budgetLabel,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        RequireApp();
        if (replace)
        {
            throw DeviceSupport.Unsupported(
                "agent-device cannot clear the focused field without a node; type into a listed field by id to replace its value"
            );
        }

        var input = InputBudget(budgetLabel, cancellationToken);
        var before = _latestScreen;
        await CommandAsync(
                "keyboard.type",
                (client, token) =>
                    SendInputAsync(
                        input,
                        () =>
                            client.CallAsync(
                                DeviceMethods.InteractionsType,
                                DeviceArgs.Of(("text", JsonValue.Create(text))),
                                token
                            ),
                        token
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
        MarkAction(before);
    }

    /// <summary>
    /// <see cref="Keyboard.SoftKeyOf"/> on this device. On Android, the typed <c>\b</c> becomes <c>KEYCODE_DEL</c> only through
    /// agent-device's adb backend. The cloud providers in <see cref="ProviderTextBackends"/> take text through their own backend instead
    /// (a WebDriver session inserts the character, and Revyl types only at a point), so Backspace is refused there before anything is
    /// sent. Limrun reaches its Android instances over adb, so it keeps it. Upstream's private <c>softKey</c> on the surface.
    /// </summary>
    internal SoftKey ToSoftKey(string key)
    {
        var sent = Keyboard.SoftKeyOf(key);
        if (
            sent is SoftKey.Delete
            && Options.Platform == MobilePlatform.Android
            && LeaseProvider is { } provider
            && ProviderTextBackends.Contains(provider)
        )
        {
            throw DeviceSupport.Unsupported(
                $"agent-device cannot press Backspace on an Android device leased from {provider}: only its own adb backend types \\b as the delete key; clear the field with locator.clear() or fill() instead"
            );
        }

        return sent;
    }

    /// <summary>Whether this session drives an iOS device no provider leased. Upstream's private <c>localIos</c>.</summary>
    private bool LocalIos() => Options.Platform == MobilePlatform.Ios && _worker.Binding?.LeaseId is null;

    /// <summary>
    /// Whether Enter may be typed as a newline: on a local iOS device with the software keyboard shown. A fresh
    /// <paramref name="read"/> of the screen answers, else the device is asked. A status it cannot give reads as hidden.
    /// Upstream's private <c>softKeyboardVisibleForEnter</c>.
    /// </summary>
    internal async Task<bool> SoftKeyboardVisibleForEnterAsync(
        IDeviceClient client,
        InputBudget input,
        CancellationToken cancellationToken,
        ScreenRead? read = null
    )
    {
        if (!LocalIos())
        {
            return false;
        }

        if (read is { KeyboardVisible: { } shown } && read.Action == _actions)
        {
            return shown;
        }

        try
        {
            var status = await input
                .ReadAsync(
                    token =>
                        client.CallAsync(
                            DeviceMethods.CommandKeyboard,
                            DeviceArgs.Of(("action", JsonValue.Create("status"))),
                            token
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return status?["visible"] is JsonValue value && value.TryGetValue<bool>(out var visible) && visible;
        }
        catch (Exception error)
            when (!cancellationToken.IsCancellationRequested && DeviceErrors.IsKeyboardStatusUnavailable(error))
        {
            return false;
        }
    }

    /// <summary>
    /// These providers bypass agent-device's iOS runner and Android adb text entry. BrowserStack and TestMu AI use WebDriver. Revyl types
    /// at a point. Upstream's <c>PROVIDER_TEXT_BACKENDS</c>.
    /// </summary>
    internal static readonly HashSet<string> ProviderTextBackends = ["browserstack", "testmu", "revyl"];

    /// <summary>The <c>leaseProvider</c> of the client configuration this session's device was leased with, when it has one.</summary>
    internal string? LeaseProvider =>
        _worker.Binding?.Client?["leaseProvider"] is JsonValue value && value.TryGetValue<string>(out var provider)
            ? provider
            : null;

    /// <summary>A hold on a node. Without a duration it holds <see cref="DeviceActions.DefaultLongPress"/>.</summary>
    public Task LongPressAsync(
        SemanticNode node,
        TimeSpan? duration = null,
        CancellationToken cancellationToken = default
    ) => DeviceActions.LongPressAsync(this, node, duration, cancellationToken);

    /// <summary>A pointer hover over a node.</summary>
    public Task HoverAsync(SemanticNode node, CancellationToken cancellationToken = default) =>
        DeviceActions.HoverAsync(this, node, cancellationToken);

    /// <summary>A drag from one node to another.</summary>
    public Task DragToAsync(
        SemanticNode node,
        SemanticNode destination,
        CancellationToken cancellationToken = default
    ) => DeviceActions.DragToAsync(this, node, destination, cancellationToken);

    /// <summary>A swipe over one node or the screen root, through the harness's action path.</summary>
    public Task SwipeAsync(
        SemanticNode node,
        LocatorAction.Swipe swipe,
        CancellationToken cancellationToken = default
    ) => DeviceActions.SwipeAsync(this, node, swipe, cancellationToken);

    private static string PointerLabel(PointerAction action) =>
        action switch
        {
            PointerAction.Tap => "tap",
            PointerAction.DoubleTap => "doubleTap",
            PointerAction.LongPress => "longPress",
            PointerAction.SwipeTo => "swipeTo",
            PointerAction.SecondaryTap => "secondaryTap",
            PointerAction.Hover => "hover",
            PointerAction.DragTo => "dragTo",
            _ => "swipe",
        };
}
