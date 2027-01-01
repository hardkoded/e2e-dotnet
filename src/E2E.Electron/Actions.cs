// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using E2E.Engine;
using E2E.Engine.Cdp;
using E2E.Engine.InPage;
using E2E.Internal;
using PageFilePayload = E2E.Engine.InPage.FilePayload;

namespace E2E.Electron;

/// <summary>
/// What every action reads beside its window. <paramref name="Screen"/> is the window the operation names (<see cref="OperationContext.Screen"/>), which a
/// ref the action carries is bound in. <paramref name="Touchscreen"/> is whether taps and gestures are a finger's (<c>electron({
/// touchscreen: true })</c>). <paramref name="ChromiumMajor"/> is the major version of the app's Chromium, null until a launch reports one.
/// Upstream's <c>ActionContext</c>.
/// </summary>
internal sealed record ActionContext(
    DevTools DevTools,
    Windows Windows,
    string ProjectRoot,
    string? Screen = null,
    bool Touchscreen = false,
    int? ChromiumMajor = null,
    ActionLocated? Located = null
);

/// <summary>
/// The node an action was located by: its ref, the expression that found it, and a way to run an expression over the same window again.
/// Upstream's <c>Located</c> of <c>actions.ts</c>, named apart from the read's <see cref="Located"/>.
/// </summary>
internal sealed record ActionLocated(
    NodeRef Ref,
    LocatorExpression Expression,
    Func<LocatorExpression, Task<IReadOnlyList<NodeRef>>> Locate
);

/// <summary>Where a finger goes down and where it lifts. Upstream's <c>SwipePath</c>.</summary>
internal sealed record SwipePath(Point From, Point To);

/// <summary>Puts one finger down at a point, runs <paramref name="held"/> while it is down with a <c>going</c> guard, and lifts it. Upstream's <c>Touch</c>.</summary>
internal delegate Task Touch(Point at, Func<Action, Task>? held = null, double? startAt = null);

/// <summary>A size in CSS pixels, as <c>viewportSize</c> answers it.</summary>
internal sealed record Size
{
    /// <summary>The width.</summary>
    [JsonPropertyName("width")]
    public double Width { get; init; }

    /// <summary>The height.</summary>
    [JsonPropertyName("height")]
    public double Height { get; init; }
}

/// <summary>A key of the contract grammar as the keyboard presses it: the key and the modifiers held with it. Upstream's <c>keyChord</c> result.</summary>
internal sealed record KeyChord(string Key, IReadOnlyList<string> Modifiers);

/// <summary>
/// Actions: one function per kind, each waiting for its node as the kind needs, then sending trusted input through the operation's budget. A
/// node action finds the point to act at and makes the gesture a point action makes there. Port of upstream's <c>actions.ts</c>. .NET-only
/// holder name: C# has no free functions.
/// </summary>
internal static class Actions
{
    /// <summary>How long a long press holds by default.</summary>
    private static readonly TimeSpan LongPressDuration = TimeSpan.FromMilliseconds(800);

    /// <summary>The first Chromium that fires <c>cancel</c> on a file input a selection did not change. Upstream's <c>FILE_CANCEL_CHROMIUM</c>.</summary>
    private const int FileCancelChromium = 113;

    /// <summary>How long an older Chromium's input is waited on for a folder that changes nothing. Upstream's <c>UNCHANGED_UPLOAD_MS</c>.</summary>
    private static readonly TimeSpan UnchangedUpload = TimeSpan.FromMilliseconds(1000);

    /// <summary>How long before its operation ends a held press is released: time for the release to reach the app.</summary>
    private static readonly TimeSpan ReleaseMargin = TimeSpan.FromMilliseconds(100);

    /// <summary>How long a paced drag (<c>swipeTo</c>) takes by default.</summary>
    private static readonly TimeSpan SwipeToDuration = TimeSpan.FromMilliseconds(300);

    /// <summary>The first Chromium that reads the times sent with touch events; older ones read them against a stale clock. Upstream's <c>TOUCH_TIMES_CHROMIUM</c>.</summary>
    private const int TouchTimesChromium = 151;

    /// <summary>The time between two moves of a paced drag: one frame at 60 Hz.</summary>
    private const double FrameMs = 16;

    /// <summary>How long an input whose window closed under it waits for the browser to confirm that window's target was destroyed. Upstream's <c>CLOSE_CONFIRM_MS</c>.</summary>
    private static readonly TimeSpan CloseConfirm = TimeSpan.FromMilliseconds(1_000);

    /// <summary>How long a pre-input open check waits on the renderer before assuming a busy window is still open and sending the input. Upstream's <c>OPEN_CHECK_MS</c>.</summary>
    private static readonly TimeSpan OpenCheck = TimeSpan.FromMilliseconds(50);

    /// <summary>How far a finger moves before Chromium starts to scroll the content under it, in window pixels; the content never makes it up. Upstream's <c>TOUCH_SLOP_PX</c>.</summary>
    private const double TouchSlopPx = 15;

    /// <summary>How long a touch drag holds its finger on the source before it moves, as the mobile engine's iOS drag does. Upstream's <c>DRAG_HOLD_MS</c>.</summary>
    private static readonly TimeSpan DragHold = TimeSpan.FromMilliseconds(50);

    /// <summary>How many moves an unpaced touch drag makes: enough for Chromium to read a pan rather than a jump. Upstream's <c>TOUCH_STEPS</c>.</summary>
    private const int TouchSteps = 8;

    /// <summary>The shortest swipe Chromium reads as a pan rather than a tap, in window pixels. Upstream's <c>MIN_TOUCH_SWIPE_PX</c>.</summary>
    private const double MinTouchSwipePx = 16;

    /// <summary>How long a finger rests for Chromium to take it to have stopped: past the 40ms after which it does. Upstream's <c>TOUCH_REST_MS</c>.</summary>
    private static readonly TimeSpan TouchRest = TimeSpan.FromMilliseconds(60);

    /// <summary>The most of its box one drag of a touch swipe scrolls, as the mobile engine's drags do: a longer swipe is several equal drags. Upstream's <c>MAX_DRAG_SHARE</c>.</summary>
    private const double MaxDragShare = 0.65;

    /// <summary>How long a swipe whose frame read failed waits for its window to count a new document, or to close. Upstream's <c>NEW_DOCUMENT_MS</c>.</summary>
    private static readonly TimeSpan NewDocumentWait = TimeSpan.FromMilliseconds(1_000);

    /// <summary>The binding every check reports through, with the id of its own watch: a binding stays in the page's world once added. Upstream's <c>CHECKED_BINDING</c>.</summary>
    private const string CheckedBinding = "__e2e_checked";

    /// <summary>The key, as <c>Symbol.for</c> takes it, of the map in the engine's world that keeps each in-page watch's stop by its id. Upstream's <c>CHECKED_WATCHES</c>.</summary>
    private const string CheckedWatches = "e2e.checkedWatches";

    /// <summary>How many checks this process watched: each reports with an id of its own. Upstream's <c>watches</c>.</summary>
    private static int s_watches;

    /// <summary>Performs a locator action on a node of the shown window. Upstream's <c>performOnNode</c>.</summary>
    public static async Task PerformOnNodeAsync(
        ActionContext context,
        AppWindow window,
        int backendNodeId,
        LocatorAction action,
        Budget budget
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(budget);
        var step = new Step(context, budget, window, backendNodeId);
        switch (action)
        {
            case LocatorAction.Tap tap:
                await TapAsync(step, 1, false, tap.Modifiers, tap.Pointer).ConfigureAwait(false);
                break;
            case LocatorAction.DoubleTap doubleTap:
                await TapAsync(step, 2, false, doubleTap.Modifiers, doubleTap.Pointer).ConfigureAwait(false);
                break;
            case LocatorAction.SecondaryTap secondaryTap:
                await TapAsync(step, 1, true, secondaryTap.Modifiers, null).ConfigureAwait(false);
                break;
            case LocatorAction.MultiTap multiTap:
                await TapAsync(step, (int)multiTap.Count, false, multiTap.Modifiers, multiTap.Pointer)
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Hover:
                await HoverAsync(
                        budget,
                        window,
                        await Actionability.ActionablePointAsync(step, false).ConfigureAwait(false)
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.LongPress longPress:
                if (context.Touchscreen)
                {
                    await TouchLongPressAsync(
                            budget,
                            window,
                            () => Actionability.ActionablePointAsync(step, true, stable: true),
                            longPress.Duration
                        )
                        .ConfigureAwait(false);
                    break;
                }

                await LongPressAsync(
                        budget,
                        window,
                        await Actionability.ActionablePointAsync(step, true).ConfigureAwait(false),
                        longPress.Duration
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Focus:
                await FocusAsync(step).ConfigureAwait(false);
                break;
            case LocatorAction.Blur:
                await Actionability.WaitReadyAsync(step, NodeOps.CheckConnected).ConfigureAwait(false);
                await budget
                    .SendAsync(() =>
                        context.DevTools.CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.Blur)
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.ScrollIntoView:
                await ScrollIntoViewAsync(step).ConfigureAwait(false);
                break;
            case LocatorAction.Fill fill:
                await FillAsync(step, fill.Value).ConfigureAwait(false);
                break;
            case LocatorAction.Clear:
                await FillAsync(step, "").ConfigureAwait(false);
                break;
            case LocatorAction.Check:
                await SetCheckedAsync(step, true).ConfigureAwait(false);
                break;
            case LocatorAction.Uncheck:
                await SetCheckedAsync(step, false).ConfigureAwait(false);
                break;
            case LocatorAction.Press press:
                await PressAsync(step, press).ConfigureAwait(false);
                break;
            case LocatorAction.Select select:
                await SelectOptionAsync(step, select).ConfigureAwait(false);
                break;
            case LocatorAction.SetInputFiles setInputFiles:
                await SetInputFilesAsync(step, setInputFiles).ConfigureAwait(false);
                break;
            case LocatorAction.SetInputFilePayloads setInputFilePayloads:
                await SetInputFilePayloadsAsync(step, setInputFilePayloads).ConfigureAwait(false);
                break;
            case LocatorAction.DragTo dragTo:
                await DragToAsync(step, dragTo).ConfigureAwait(false);
                break;
            case LocatorAction.Swipe swipe:
                await SwipeNodeAsync(step, swipe).ConfigureAwait(false);
                break;
            case LocatorAction.ScrollTo:
                // Not among the engine's declared actions, so the harness refuses it first.
                throw ElectronErrors.Unsupported(
                    "scrollTo is not supported; swipe the container, or scroll a node into view"
                );
            default:
                throw ElectronErrors.Unsupported($"{action.GetType().Name} is not supported");
        }
    }

    /// <summary>A pointer action at a viewport point of the shown window. Upstream's <c>performAtPoint</c>.</summary>
    public static async Task PerformAtPointAsync(
        ActionContext context,
        AppWindow window,
        Point point,
        PointerAction action,
        Budget budget
    )
    {
        ArgumentNullException.ThrowIfNull(action);
        var at = Actionability.Whole(point);
        var touch = context.Touchscreen;
        switch (action)
        {
            case PointerAction.Tap tap:
                if (touch && tap.Pointer != TapPointer.Mouse)
                {
                    await TouchTapAsync(budget, window, () => Task.FromResult(at), 1, []).ConfigureAwait(false);
                }
                else
                {
                    await ClickAsync(budget, window, at).ConfigureAwait(false);
                }

                break;
            case PointerAction.DoubleTap:
                if (touch)
                {
                    await TouchTapAsync(budget, window, () => Task.FromResult(at), 2, []).ConfigureAwait(false);
                }
                else
                {
                    await ClickAsync(budget, window, at, clickCount: 2).ConfigureAwait(false);
                }

                break;
            case PointerAction.SecondaryTap:
                await ClickAsync(budget, window, at, MouseButton.Right).ConfigureAwait(false);
                break;
            case PointerAction.Hover:
                await HoverAsync(budget, window, at).ConfigureAwait(false);
                break;
            case PointerAction.LongPress longPress:
                if (touch)
                {
                    await TouchLongPressAsync(budget, window, () => Task.FromResult(at), longPress.Duration)
                        .ConfigureAwait(false);
                }
                else
                {
                    await LongPressAsync(budget, window, at, longPress.Duration).ConfigureAwait(false);
                }

                break;
            case PointerAction.DragTo dragTo:
                if (!touch)
                {
                    await DragAsync(budget, window, at, () => Task.FromResult(Actionability.Whole(dragTo.Target)))
                        .ConfigureAwait(false);
                    break;
                }

                await TouchDragAsync(
                        context,
                        budget,
                        window,
                        new SwipePath(at, Actionability.Whole(dragTo.Target)),
                        holdMs: DragHold
                    )
                    .ConfigureAwait(false);
                break;
            case PointerAction.SwipeTo swipeTo:
            {
                var to = Actionability.Whole(swipeTo.Target);
                if (!touch)
                {
                    await DragAsync(budget, window, at, () => Task.FromResult(to), swipeTo.Duration ?? SwipeToDuration)
                        .ConfigureAwait(false);
                    break;
                }

                var zoom = await ZoomOfAsync(window).ConfigureAwait(false);
                if (Hypot(to.X - at.X, to.Y - at.Y) < MinTouchSwipePx / zoom)
                {
                    throw ElectronErrors.NotActionable(
                        "the requested touch swipe path is too short for Chromium to read as a pan"
                    );
                }

                await TouchDragAsync(
                        context,
                        budget,
                        window,
                        new SwipePath(at, to),
                        durationMs: swipeTo.Duration ?? SwipeToDuration
                    )
                    .ConfigureAwait(false);
                break;
            }
            case PointerAction.Swipe swipe:
                if (touch)
                {
                    await TouchSwipeWindowAsync(
                            context,
                            budget,
                            window,
                            swipe.Direction,
                            swipe.Distance,
                            swipe.Duration,
                            at
                        )
                        .ConfigureAwait(false);
                    break;
                }

                await SwipeAsync(
                        budget,
                        window,
                        at,
                        await WheelExtentAsync(window, swipe.Direction, at).ConfigureAwait(false),
                        swipe.Direction,
                        swipe.Distance
                    )
                    .ConfigureAwait(false);
                break;
        }
    }

    /// <summary>A swipe on the window itself, from its centre. Upstream's <c>swipeWindow</c>.</summary>
    public static async Task SwipeWindowAsync(
        ActionContext context,
        AppWindow window,
        LocatorAction.Swipe action,
        Budget budget
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(action);
        if (context.Touchscreen)
        {
            await TouchSwipeWindowAsync(context, budget, window, action.Direction, action.Distance, action.Duration)
                .ConfigureAwait(false);
            return;
        }

        var size = (await window.Page.EvaluateAsync<Size>(NodeOps.ViewportSize).ConfigureAwait(false))!;
        var at = Actionability.Whole(new Point(size.Width / 2, size.Height / 2));
        var extent = await WheelExtentAsync(window, action.Direction, at).ConfigureAwait(false);
        await SwipeAsync(budget, window, at, extent, action.Direction, action.Distance).ConfigureAwait(false);
    }

    /// <summary>Types into the focused element of the shown window, one character at a time: no key goes out once the caller stopped waiting. Upstream's <c>typeText</c>.</summary>
    public static async Task TypeTextAsync(
        ActionContext context,
        AppWindow window,
        string text,
        bool replace,
        Budget budget
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(budget);
        var keyboard = window.Page.Keyboard;
        var field = await context.DevTools.FocusedTextFieldAsync(window.Page, replace).ConfigureAwait(false);
        if (field is not { } focused)
        {
            throw ElectronErrors.NotActionable("nothing that takes text has keyboard focus; tap the field first");
        }

        if (replace)
        {
            await WithModifiersAsync(budget, window, ["ControlOrMeta"], () =>
                    budget.SendAsync(() => keyboard.PressAsync("A"))
                )
                .ConfigureAwait(false);
            if (
                !await context.DevTools.SelectFocusedAsync(window.Page, focused, budget.SendAsync).ConfigureAwait(false)
            )
            {
                throw ElectronErrors.LostFocus();
            }

            await budget.SendAsync(() => keyboard.PressAsync("Delete")).ConfigureAwait(false);
        }

        await TypeKeysAsync(window, text, TimeSpan.Zero, budget).ConfigureAwait(false);
    }

    /// <summary>Types text into whatever holds focus, key by key, <paramref name="delay"/> apart: each character's key, or the character inserted when the layout has none. Upstream's <c>typeKeys</c>.</summary>
    public static async Task TypeKeysAsync(AppWindow window, string text, TimeSpan delay, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(budget);
        var first = true;
        // Upstream iterates code points, so a surrogate pair is one character.
        foreach (var character in text.EnumerateRunes())
        {
            if (!first && delay > TimeSpan.Zero)
            {
                await Time.Sleep(delay, budget.Clock, budget.Call.Signal).ConfigureAwait(false);
            }

            first = false;
            var typed = character.ToString();
            await budget.SendAsync(() => window.Page.Keyboard.TypeAsync(typed)).ConfigureAwait(false);
        }
    }

    /// <summary>Presses a key in the shown window, wherever focus is. Upstream's <c>pressKey</c>.</summary>
    public static async Task PressKeyAsync(AppWindow window, string key, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(window);
        var chord = KeyChordOf(key);
        await ClosingOwnWindowAsync(budget, window, () =>
                WithModifiersAsync(budget, window, chord.Modifiers, () =>
                    budget.SendAsync(() => window.Page.Keyboard.PressAsync(chord.Key))
                )
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs <paramref name="input"/> with <paramref name="modifiers"/> held. Each press passes the budget's check on its own: a modifier the
    /// app was slow to take is not followed by the key once the caller stopped waiting. <paramref name="input"/> sends through the budget
    /// itself, so a gesture that reads its point first counts as sent only once it sends. Every modifier that went down comes up, whatever
    /// happens, once: at the end, or earlier through the <c>release</c> that <paramref name="arm"/> is given before the first modifier goes
    /// down, so a keydown the window never answers can still be undone. No modifier goes down once released. <paramref name="arm"/> returns
    /// what disarms it once <paramref name="input"/> settles, before the release at the end. A release sends every keyup at once, so a window
    /// that answers none of them holds none of its modifiers for the next gesture, and one keyup that fails fails the action, unless the input
    /// failed first. Upstream's <c>withModifiers</c>.
    /// </summary>
    public static async Task WithModifiersAsync(
        Budget budget,
        AppWindow window,
        IReadOnlyList<string> modifiers,
        Func<Task> input,
        Func<Func<Task>, Action>? arm = null
    )
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(modifiers);
        ArgumentNullException.ThrowIfNull(input);
        var keyboard = window.Page.Keyboard;
        List<string> held = [];
        List<string> pinned = [];
        Task? released = null;
        var releaseGate = new object();
        Task ReleaseAll()
        {
            foreach (var modifier in pinned)
            {
                keyboard.UnpinModifier(modifier);
            }

            return Task.WhenAll(
                Enumerable.Range(0, held.Count).Reverse().Select(index => keyboard.UpAsync(held[index], local: true))
            );
        }

        Task Release()
        {
            lock (releaseGate)
            {
                if (released is not null)
                {
                    return released;
                }

                // Completed through a task of its own: a synchronous continuation inside the key-up send can re-enter
                // Release before ReleaseAll returns, as a single-threaded event loop never does.
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                released = gate.Task;
                _ = CompleteReleaseAsync(gate);
                return gate.Task;
            }
        }

        async Task CompleteReleaseAsync(TaskCompletionSource gate)
        {
            try
            {
                await ReleaseAll().ConfigureAwait(false);
                gate.TrySetResult();
            }
#pragma warning disable CA1031 // The release's failure reaches the caller through the returned task.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                gate.TrySetException(cause);
            }
        }

        Exception? failed = null;
        var disarm = arm?.Invoke(Release);
        try
        {
            foreach (var modifier in modifiers)
            {
                if (released is not null)
                {
                    break;
                }

                // One the test already holds (screen.keyboard.down('Shift')) stays the test's to release, and is pinned here in case another window closes.
                if (keyboard.Holds(modifier))
                {
                    keyboard.PinModifier(modifier);
                    pinned.Add(modifier);
                    continue;
                }

                await budget
                    .SendAsync(() =>
                    {
                        held.Add(modifier);
                        return keyboard.DownAsync(modifier, local: true);
                    })
                    .ConfigureAwait(false);
            }

            budget.Check();
            await input().ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            failed = cause;
        }

        disarm?.Invoke();
        try
        {
            await Release().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's release failure is kept for the failure after the input, unless one came first.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            failed ??= cause;
        }

        if (failed is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
        }
    }

    /// <summary>
    /// A key of the contract grammar as the keyboard presses it: the key and the modifiers held with it. The keyboard has the named keys and
    /// the characters of a US layout; any other character (<c>é</c>, <c>ß</c>) is <c>UNSUPPORTED_CAPABILITY</c>, as the contract asks of a key
    /// a surface cannot deliver. Upstream's <c>keyChord</c>.
    /// </summary>
    public static KeyChord KeyChordOf(string key)
    {
        var parsed = KeyGrammar.ParseKey(key)
            ?? throw ElectronErrors.Unsupported($"{JsonQuote.Of(key)} is not a key of the contract grammar");
        var name = parsed.Name ?? parsed.Character ?? "";
        if (!Input.HasKey(name))
        {
            throw ElectronErrors.Unsupported(
                $"the keyboard cannot press {JsonQuote.Of(name)}: only named keys and the characters of a US keyboard have a key; type other text with fill or pressSequentially"
            );
        }

        return new KeyChord(name, parsed.Modifiers);
    }

    // --- node actions ---

    private static async Task TapAsync(
        Step step,
        int clickCount,
        bool secondary,
        IReadOnlyList<KeyModifier>? modifiers,
        TapPointer? pointer
    )
    {
        var count = clickCount;
        var names = (modifiers ?? []).Select(modifier => modifier.ToString()).ToArray();
        if (step.Context.Touchscreen && !secondary && pointer != TapPointer.Mouse)
        {
            await TouchTapAsync(
                    step.Budget,
                    step.Window,
                    () => Actionability.ActionablePointAsync(step, true, stable: true),
                    count,
                    names
                )
                .ConfigureAwait(false);
            return;
        }

        await ClickAsync(
                step.Budget,
                step.Window,
                await Actionability.ActionablePointAsync(step, true).ConfigureAwait(false),
                secondary ? MouseButton.Right : MouseButton.Left,
                count,
                names
            )
            .ConfigureAwait(false);
    }

    /// <summary>The tap a check or a file chooser makes on the step's node: a finger's on a touchscreen, else a left click. Upstream's <c>primaryTap</c>.</summary>
    private static Task PrimaryTapAsync(Step step, Point at) =>
        step.Context.Touchscreen
            ? TouchTapAsync(step.Budget, step.Window, () => Task.FromResult(at), 1, [])
            : step.Budget.SendAsync(() => step.Window.Page.Mouse.ClickAsync(at.X, at.Y, MouseButton.Left, 1));

    private static async Task FocusAsync(Step step)
    {
        // A node that is gone fails as stale before anything is sent, so the harness locates it again.
        await Actionability.WaitReadyAsync(step, NodeOps.CheckConnected).ConfigureAwait(false);
        // pressSequentially focuses, then types into whatever holds focus: the node must be the one that does. An element that
        // cannot take focus leaves it where it was, as on the web; the typing that follows says nothing takes text.
        var moved = await step
            .Budget.SendAsync(() =>
                step.DevTools.CallOnAsync<string>(step.Window.Page, step.BackendNodeId, NodeOps.Focus)
            )
            .ConfigureAwait(false);
        if (moved == "moved")
        {
            throw ElectronErrors.LostFocus();
        }
    }

    /// <summary>Scrolls the element into view, waiting until it has a box to scroll to: an element that is not rendered cannot be.</summary>
    private static async Task ScrollIntoViewAsync(Step step)
    {
        var session = step.Window.Page.Session;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = step.Deadline,
                    Clock = step.Clock,
                    Token = step.Operation.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        try
                        {
                            await session
                                .SendAsync("DOM.scrollIntoViewIfNeeded", new { backendNodeId = step.BackendNodeId })
                                .ConfigureAwait(false);
                        }
                        catch (Exception)
                        {
                            await step
                                .DevTools.CallOnAsync<JsonElement>(
                                    step.Window.Page,
                                    step.BackendNodeId,
                                    NodeOps.ScrollIntoView
                                )
                                .ConfigureAwait(false);
                        }

                        return await Actionability.ContentBoxAsync(step).ConfigureAwait(false) is not null;
                    },
                    OnTimeout = _ =>
                        ElectronErrors.NotActionable(
                            "the element cannot be scrolled into view: it has no box on screen (hidden, or empty)"
                        ),
                }
            )
            .ConfigureAwait(false);
    }

    private static async Task FillAsync(Step step, string value)
    {
        var (devtools, window, budget) = (step.DevTools, step.Window, step.Budget);
        // The text of a label fills the control the label names, as check() acts on it: the control is the one that must be
        // editable and that no modal dialog blocks, since it is the one written to. A label inside a modal can name a control
        // behind it.
        var control = step with
        {
            BackendNodeId = await devtools.FollowLabelAsync(window.Page, step.BackendNodeId).ConfigureAwait(false),
        };
        var backendNodeId = control.BackendNodeId;
        await Actionability.WaitReadyAsync(control, NodeOps.CheckEditable).ConfigureAwait(false);
        // A date, time, color, or range input takes no typed text: its value is set, as a browser's own picker does.
        var set = await budget
            .SendAsync(() =>
                devtools.CallOnAsync<E2E.Engine.InPage.Readiness?>(window.Page, backendNodeId, NodeOps.SetValue, value)
            )
            .ConfigureAwait(false);
        if (set is not null)
        {
            if (!set.Ok)
            {
                throw ElectronErrors.NotActionable(set.Reason ?? "");
            }

            return;
        }

        // The app's focus handler can hand focus on; text goes only to the node that still holds it.
        var selected = await budget
            .SendAsync(() => devtools.CallOnAsync<string>(window.Page, backendNodeId, NodeOps.SelectContents))
            .ConfigureAwait(false);
        if (selected == "moved")
        {
            throw ElectronErrors.LostFocus();
        }

        // Text replaces the selection as typing would, with input events and no key events, as fill promises; an empty value
        // is a Delete key, so an editor that keeps its own model sees beforeinput. An empty element in an editing host leaves
        // only a caret, and Delete there would take the text after it: there is nothing to clear.
        if (value != "")
        {
            await budget.SendAsync(() => window.Page.Keyboard.InsertTextAsync(value)).ConfigureAwait(false);
        }
        else if (selected == "selected")
        {
            await budget.SendAsync(() => window.Page.Keyboard.PressAsync("Delete")).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The checked state of a node, as the page reads it, else as Chromium's tree does: a custom element can give itself a role and a state
    /// through its ElementInternals, which no attribute shows. Null when it has none.
    /// </summary>
    private static async Task<bool?> ReadCheckedAsync(Step step)
    {
        var (devtools, window, backendNodeId) = (step.DevTools, step.Window, step.BackendNodeId);
        var own = await devtools.CallOnAsync(window.Page, backendNodeId, NodeOps.ReadChecked).ConfigureAwait(false);
        if (own.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return own.GetBoolean();
        }

        // A role that should state whether it is checked, and does not, is not checked when Chromium's tree says nothing either.
        bool? unstated = own.ValueKind == JsonValueKind.String ? false : null;

        var tree = await window
            .Page.Session.SendAsync("Accessibility.getPartialAXTree", new { backendNodeId, fetchRelatives = false })
            .ConfigureAwait(false);
        var nodes = tree.GetProperty("nodes");
        if (nodes.GetArrayLength() == 0 || !nodes[0].TryGetProperty("properties", out var properties))
        {
            return unstated;
        }

        foreach (var property in properties.EnumerateArray())
        {
            if (property.GetProperty("name").GetString() != "checked")
            {
                continue;
            }

            var checkedValue = property.GetProperty("value").GetProperty("value");
            // A mixed checkbox is not checked: check() clicks it.
            return checkedValue.ValueKind == JsonValueKind.True
                || (checkedValue.ValueKind == JsonValueKind.String && checkedValue.GetString() == "true");
        }

        return unstated;
    }

    /// <summary>The checked state a native checkbox or radio had when it left the page, or null when the node is no such input or can no longer be reached.</summary>
    private static async Task<bool?> LeftCheckedAsync(Step control)
    {
        try
        {
            return await control
                .DevTools.CallOnAsync<bool?>(control.Window.Page, control.BackendNodeId, NodeOps.ReadCheckedAsLeft)
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (IsGone(cause) && !ElectronErrors.TornDown(cause))
        {
            return null;
        }
    }

    /// <summary>
    /// The checked state of the control that the label the step clicked names now, when the label is still in the page and names a control other
    /// than <paramref name="gone"/>, the one that left. Null when the step's node is the control itself, the label left too, or it names no
    /// control with a checked state.
    /// </summary>
    private static async Task<bool?> CheckedNamedNowAsync(Step step, Step gone)
    {
        if (gone.BackendNodeId == step.BackendNodeId)
        {
            return null;
        }

        try
        {
            var backendNodeId = await step
                .DevTools.FollowLabelAsync(step.Window.Page, step.BackendNodeId)
                .ConfigureAwait(false);
            if (backendNodeId == step.BackendNodeId || backendNodeId == gone.BackendNodeId)
            {
                return null;
            }

            return await ReadCheckedAsync(step with { BackendNodeId = backendNodeId }).ConfigureAwait(false);
        }
        catch (Exception cause) when (IsGone(cause) && !ElectronErrors.TornDown(cause))
        {
            return null;
        }
    }

    /// <summary>A watch on a native box for its checked state to become the wanted one, until <see cref="CheckedWatch.Stop"/> runs. Upstream's <c>CheckedWatch</c>.</summary>
    private sealed record CheckedWatch(Func<bool> Reported, Action Stop);

    /// <summary>
    /// Watches the native box <paramref name="control"/> for its checked state to become <paramref name="want"/> until <c>stop</c>: the page
    /// reports it through a binding only the engine's world has. A report sent before the change closes the window arrives before the browser
    /// destroys the window's target. A control that is no native checkbox or radio never reports. Upstream's <c>watchChecked</c>.
    /// </summary>
    private static async Task<CheckedWatch> WatchCheckedAsync(Step control, bool want)
    {
        var page = control.Window.Page;
        var generation = page.Generation;
        var id = Interlocked.Increment(ref s_watches).ToString(CultureInfo.InvariantCulture);
        var reported = 0;
        var installed = false;
        var off = page.Session.On("Runtime.bindingCalled", @event =>
        {
            if (
                @event.GetProperty("name").GetString() == CheckedBinding
                && @event.GetProperty("payload").GetString() == id
            )
            {
                Volatile.Write(ref reported, 1);
            }
        });
        // A watch that reported has stopped itself in the page.
        void Stop()
        {
            off.Dispose();
            if (installed && Volatile.Read(ref reported) == 0)
            {
                control.DevTools.UnwatchChecked(page, CheckedWatches, id, generation);
            }
        }

        try
        {
            await page.EnsureBindingAsync(CheckedBinding).ConfigureAwait(false);
            var remaining = control.Deadline.Remaining(control.Clock.GetUtcNow());
            installed = await control
                .DevTools.CallOnAsync<bool>(
                    page,
                    control.BackendNodeId,
                    NodeOps.WatchChecked,
                    CheckedBinding,
                    CheckedWatches,
                    id,
                    want,
                    remaining.TotalMilliseconds
                )
                .ConfigureAwait(false);
        }
        catch
        {
            Stop();
            throw;
        }

        return new CheckedWatch(() => Volatile.Read(ref reported) == 1, Stop);
    }

    /// <summary>What <c>check</c> reads after the click once the control left the page: the control its locator finds now.</summary>
    private sealed record Replacement(Step Control, bool? Checked = null);

    /// <summary>Whether the toggle still has to happen: null when the control already is as wanted. Upstream's <c>toggleOf</c>.</summary>
    private static async Task<CheckStateResult?> ToggleOfAsync(Step control, bool want, string kind)
    {
        var state = (
            await control
                .DevTools.CallOnAsync<CheckStateResult>(
                    control.Window.Page,
                    control.BackendNodeId,
                    NodeOps.CheckState,
                    want
                )
                .ConfigureAwait(false)
        )!;
        if (state.Kind == "radio")
        {
            // A click on a checked native radio leaves it checked: only another radio of its group clears it.
            throw ElectronErrors.NotActionable(
                "uncheck cannot clear a radio button; select another radio in its group"
            );
        }

        if (state.Kind is "already" or "toggle")
        {
            return state.Kind == "already" ? null : state;
        }

        var now = await ReadCheckedAsync(control).ConfigureAwait(false);
        if (now is null)
        {
            throw ElectronErrors.NotActionable(
                $"the element has no checked state to {kind}: it is no checkbox, radio, or switch"
            );
        }

        return now == want ? null : new CheckStateResult("toggle");
    }

    /// <summary>The nodes a positional locator chose from before the click, so a sibling it finds after is not taken for the clicked one. Upstream's <c>matchesBefore</c>.</summary>
    private static async Task<HashSet<string>?> MatchesBeforeAsync(Step step)
    {
        if (step.Context.Located is not { } located)
        {
            return null;
        }

        var broad = LocatorExpressions.WithoutIndexes(located.Expression);
        if (ReferenceEquals(broad, located.Expression))
        {
            return null;
        }

        try
        {
            return [.. (await located.Locate(broad).ConfigureAwait(false)).Select(each => each.Id)];
        }
        catch (EngineException)
        {
            return null;
        }
    }

    /// <summary>The control the locator finds now, in place of the one a click removed; null when the click is done. Upstream's <c>replacementOf</c>.</summary>
    private static async Task<Replacement?> ReplacementOfAsync(Step step, Step current, HashSet<string>? earlier)
    {
        if (step.Context.Located is not { } located)
        {
            return null;
        }

        IReadOnlyList<NodeRef> matches;
        try
        {
            matches = await located.Locate(located.Expression).ConfigureAwait(false);
        }
        catch (EngineException cause) when (cause.Code == EngineErrorCodes.NodeStale)
        {
            return null;
        }

        if (matches is not [var match] || (earlier?.Contains(match.Id) == true && match.Id != located.Ref.Id))
        {
            return null;
        }

        try
        {
            var found = await step
                .DevTools.BackendNodeOfAsync(
                    step.Window.Page,
                    step.Context.Windows.Bind(match, step.Context.Screen).Node
                )
                .ConfigureAwait(false);
            var control = step with
            {
                BackendNodeId = await step.DevTools.FollowLabelAsync(step.Window.Page, found).ConfigureAwait(false),
            };
            var now = await ReadCheckedAsync(control).ConfigureAwait(false);
            return now is null ? null : new Replacement(control, now);
        }
        catch (Exception cause) when (IsGone(cause) && !ElectronErrors.TornDown(cause))
        {
            return new Replacement(current);
        }
    }

    private static async Task SetCheckedAsync(Step step, bool want)
    {
        var (devtools, window) = (step.DevTools, step.Window);
        var kind = want ? "check" : "uncheck";
        // The text of a label acts on the control the label names, as on the web: the control is the one whose state is read
        // and that must be enabled, and the label is only what is clicked. A label that replaces itself on the click leaves
        // the control to read.
        var control = step with
        {
            BackendNodeId = await devtools.FollowLabelAsync(window.Page, step.BackendNodeId).ConfigureAwait(false),
        };
        if (await ToggleOfAsync(control, want, kind).ConfigureAwait(false) is null)
        {
            return;
        }

        // An enabled label still toggles a control marked aria-disabled: the control is waited on to be enabled, as the node clicked is.
        if (control.BackendNodeId != step.BackendNodeId)
        {
            await Actionability.WaitReadyAsync(control, NodeOps.CheckControlEnabled).ConfigureAwait(false);
        }

        var watch = await WatchCheckedAsync(control, want).ConfigureAwait(false);
        var navigations = window.Page.DocumentNavigations;
        var read = false;
        var current = control;
        // A window that closed once the click went out can be read no more: the click is done only if its box reported the
        // wanted state and no read found it unchanged first, since a click that went out can have changed nothing, as one a
        // handler cancels. The app quitting or its connection dropping closes the window too, and says nothing of the box.
        // A window that closes tears its document down a moment before the browser reports its target destroyed: a failure
        // that says the document went away waits for that report, or for the window to go to another document, which tears
        // its document down too. Null when the window did not close, or the caller stopped waiting.
        async Task<bool?> ClosedAfterAsync(Exception cause)
        {
            if (step.Budget.Call.Signal.IsCancellationRequested || cause is EngineException)
            {
                return null;
            }

            var mayHaveClosed =
                window.Page.IsClosed() || ElectronErrors.ClosedWindow(cause) || ElectronErrors.TornDown(cause);
            if (!mayHaveClosed)
            {
                return null;
            }

            if (await ClosedAloneAsync(window.Page, step.Budget, navigations).ConfigureAwait(false))
            {
                if (watch.Reported() && !read)
                {
                    return true;
                }

                throw ElectronErrors.NotActionable($"clicking the element did not {kind} it before its window closed");
            }

            if (window.Page.IsClosed() || ElectronErrors.ClosedWindow(cause))
            {
                throw cause;
            }

            return null;
        }

        try
        {
            var earlier = await MatchesBeforeAsync(step).ConfigureAwait(false);
            var at = await Actionability
                .ActionablePointAsync(
                    step,
                    true,
                    stable: step.Context.Touchscreen,
                    control: step.Context.Touchscreen && control.BackendNodeId != step.BackendNodeId
                        ? control.BackendNodeId
                        : null
                )
                .ConfigureAwait(false);
            // An app can update the control while the stability wait settles; don't toggle it back if it already matches `want`.
            if (await ReadCheckedAsync(control).ConfigureAwait(false) == want)
            {
                return;
            }

            var generation = window.Page.Generation;
            try
            {
                await PrimaryTapAsync(step, at).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (await ClosedAfterAsync(cause).ConfigureAwait(false) == true)
                {
                    return;
                }

                throw;
            }

            // A custom widget can set its state in a later task: the state is polled until the deadline, as the checks before the click are.
            await Time.PollConditionAsync(
                    new PollConditionOptions
                    {
                        Deadline = step.Deadline,
                        Clock = step.Clock,
                        Token = step.Operation.Signal,
                        Negated = false,
                        Evaluate = async () =>
                        {
                            bool? state;
                            try
                            {
                                state = await ReadCheckedAsync(current).ConfigureAwait(false);
                            }
                            catch (Exception cause)
                            {
                                var closed = await ClosedAfterAsync(cause).ConfigureAwait(false);
                                if (closed is not null)
                                {
                                    return closed;
                                }

                                // The control left the page before its state was read. A label that stays and names a new control now, as an
                                // app that renders the box again does, is followed again and that control read, as Playwright reads the
                                // label's control after the click. Otherwise leaving says nothing either way: a todo list removes a row once
                                // its box is checked, and an app can answer the click with a "Saved" in the box's place, but it can also
                                // cancel the click and render an unchecked copy along with its label. A native box is read as it left the
                                // page; a custom control, whose state no detached node keeps, is taken to have done its work. One that goes
                                // away after it was read unchanged did not take the click.
                                if (!IsGone(cause))
                                {
                                    throw;
                                }

                                // A window that navigated rather than closed leaves its nodes behind, as one that removed them does.
                                bool? renamed = null;
                                bool? left = null;
                                try
                                {
                                    renamed = await CheckedNamedNowAsync(step, current).ConfigureAwait(false);
                                    if (renamed is null && !read)
                                    {
                                        left = await LeftCheckedAsync(current).ConfigureAwait(false);
                                    }
                                }
                                catch (Exception later)
                                {
                                    var closedLater = await ClosedAfterAsync(later).ConfigureAwait(false);
                                    if (closedLater is not null)
                                    {
                                        return closedLater;
                                    }

                                    if (!IsGone(later))
                                    {
                                        throw;
                                    }
                                }

                                if (renamed is not null)
                                {
                                    if (renamed == want)
                                    {
                                        return true;
                                    }

                                    throw ElectronErrors.NotActionable(
                                        $"clicking the element did not {kind} it: the control its label names now is {(want ? "unchecked" : "checked")}"
                                    );
                                }

                                if (!read && left is null)
                                {
                                    if (watch.Reported() || window.Page.Generation != generation)
                                    {
                                        return true;
                                    }

                                    Replacement? replacement;
                                    try
                                    {
                                        replacement = await ReplacementOfAsync(step, current, earlier)
                                            .ConfigureAwait(false);
                                    }
                                    catch (Exception later)
                                    {
                                        var closedLater = await ClosedAfterAsync(later).ConfigureAwait(false);
                                        if (closedLater is not null)
                                        {
                                            return closedLater;
                                        }

                                        if (ElectronErrors.TornDown(later))
                                        {
                                            return true;
                                        }

                                        throw;
                                    }

                                    if (replacement is null)
                                    {
                                        return true;
                                    }

                                    current = replacement.Control;
                                    return replacement.Checked == want;
                                }

                                if (!read)
                                {
                                    if (left == want)
                                    {
                                        return true;
                                    }

                                    throw ElectronErrors.NotActionable(
                                        $"clicking the element did not {kind} it: {(control.BackendNodeId == step.BackendNodeId ? "it" : "the control its label names")} left the page {(want ? "unchecked" : "checked")}"
                                    );
                                }

                                if (current != control)
                                {
                                    throw ElectronErrors.NotActionable(
                                        $"clicking the element did not {kind} it before the control was replaced"
                                    );
                                }

                                throw;
                            }

                            read = true;
                            return state == want;
                        },
                        OnTimeout = _ => ElectronErrors.NotActionable($"clicking the element did not {kind} it"),
                    }
                )
                .ConfigureAwait(false);
        }
        finally
        {
            watch.Stop();
        }
    }

    private static async Task PressAsync(Step step, LocatorAction.Press action)
    {
        // A key the keyboard cannot send is refused before focus moves.
        var chord = KeyChordOf(action.Key);
        await Actionability.WaitReadyAsync(step, NodeOps.CheckConnected).ConfigureAwait(false);
        // The key goes to what holds focus after the node is focused, as on the web: a node that cannot take focus (a plain div) leaves it where it was.
        // A focus handler can close the window, which takes effect a moment later: the key would reach a window on its way out.
        var focused = await step
            .Budget.SendAsync(() =>
                step.DevTools.CallOnAsync<string>(step.Window.Page, step.BackendNodeId, NodeOps.Focus, true)
            )
            .ConfigureAwait(false);
        if (focused == "closed")
        {
            throw new EngineException(
                "ACTION_MAY_HAVE_COMMITTED",
                "focusing the element closed its window before the key was sent",
                retryable: false
            );
        }

        await ClosingOwnWindowAsync(step.Budget, step.Window, () =>
                WithModifiersAsync(step.Budget, step.Window, chord.Modifiers, () =>
                    step.Budget.SendAsync(() => step.Window.Page.Keyboard.PressAsync(chord.Key))
                )
            )
            .ConfigureAwait(false);
    }

    private static async Task SelectOptionAsync(Step step, LocatorAction.Select action)
    {
        var option = action.Option is { } named
            ? new WantedOption
            {
                Label = named.Label,
                Value = named.Value,
                Index = named.Index,
            }
            : new WantedOption { Label = action.Text };
        // An app can fill its options in after a request: the wait lasts until the option is there and enabled.
        await Actionability.WaitReadyAsync(step, NodeOps.CheckSelect, option).ConfigureAwait(false);
        var (devtools, window) = (step.DevTools, step.Window);
        var control = await devtools.FollowLabelAsync(window.Page, step.BackendNodeId).ConfigureAwait(false);
        await step
            .Budget.SendAsync(() => devtools.CallOnAsync<JsonElement>(window.Page, control, NodeOps.Focus))
            .ConfigureAwait(false);
        var ready = await devtools
            .CallOnAsync<E2E.Engine.InPage.Readiness>(window.Page, step.BackendNodeId, NodeOps.CheckSelect, option)
            .ConfigureAwait(false);
        if (!ready!.Ok)
        {
            throw ElectronErrors.NotActionable($"the element cannot take the action: {ready.Reason}");
        }

        var outcome = await step
            .Budget.SendAsync(() =>
                devtools.CallOnAsync<E2E.Engine.InPage.Readiness>(window.Page, control, NodeOps.SelectOption, option)
            )
            .ConfigureAwait(false);
        if (!outcome!.Ok)
        {
            throw ElectronErrors.NotActionable(outcome.Reason ?? "");
        }
    }

    private static async Task SetInputFilesAsync(Step step, LocatorAction.SetInputFiles action)
    {
        var files = action.Paths.Select(file => Path.GetFullPath(file, step.Context.ProjectRoot)).ToArray();
        // The DevTools call takes a path that names nothing and attaches nothing, reporting success. It attaches a directory as
        // a file named after it, except to an input with webkitdirectory, which takes the files under it: one directory, alone,
        // as a folder upload is.
        var directory = false;
        foreach (var file in files)
        {
            var kind = KindOf(file);
            if (kind is null)
            {
                throw new TestException("INVALID_ARGUMENT", $"setInputFiles: no file at {file}");
            }

            if (kind == PathKind.Directory && files.Length == 1)
            {
                directory = true;
            }
            else if (kind == PathKind.Directory)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"setInputFiles: {file} is a directory; pass the files themselves, or one directory alone"
                );
            }
            else if (kind != PathKind.File)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"setInputFiles: {file} is not a regular file; pass the files themselves"
                );
            }
        }

        await AttachFilesAsync(
                step,
                files.Length,
                (backendNodeId, _) =>
                    step.Window.Page.Session.SendAsync("DOM.setFileInputFiles", new { files, backendNodeId }),
                directory
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// What is at a path to upload, or null when nothing is. A path the file system refuses to read (too long, a link loop, no permission) is
    /// the test's argument to fix, as a missing file is. Upstream's <c>statOf</c>.
    /// </summary>
    private static PathKind? KindOf(string file)
    {
        try
        {
            if (Directory.Exists(file))
            {
                return PathKind.Directory;
            }

            if (!File.Exists(file))
            {
                return null;
            }

            var attributes = File.GetAttributes(file);
            return (attributes & FileAttributes.Device) == 0 ? PathKind.File : PathKind.Other;
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"setInputFiles: cannot read {file} ({cause.GetType().Name})",
                cause
            );
        }
    }

    /// <summary>
    /// In-memory files, made in the page with the name and MIME type the test gave: the DevTools protocol sets a file input from paths only,
    /// and the type of a file read from disk is the one its name implies.
    /// </summary>
    private static async Task SetInputFilePayloadsAsync(Step step, LocatorAction.SetInputFilePayloads action)
    {
        var files = action
            .Files.Select(file => new PageFilePayload
            {
                Name = file.Name,
                MimeType = file.MimeType,
                Base64 = Convert.ToBase64String(file.Buffer),
            })
            .ToArray();
        await AttachFilesAsync(step, files.Length, (backendNodeId, inDocument) =>
                step.DevTools.CallOnAsync<JsonElement>(
                    step.Window.Page,
                    backendNodeId,
                    NodeOps.SetFiles,
                    files,
                    inDocument
                )
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Gives <paramref name="count"/> files, through <paramref name="attach"/>, to the file input the node is, or to the one the file chooser it
    /// opens belongs to. <c>[]</c> clears the input: the DevTools call leaves it as it was for an empty list. <paramref name="attach"/> is told
    /// whether the input must still be in the document: the one the test named must, a chooser's need not.
    /// </summary>
    private static async Task AttachFilesAsync(
        Step step,
        int count,
        Func<int, bool, Task> attach,
        bool directory = false
    )
    {
        Task<FileInputState?> StateAsync() =>
            step.DevTools.CallOnAsync<FileInputState>(
                step.Window.Page,
                step.BackendNodeId,
                NodeOps.FileInputState,
                count
            );
        if ((await StateAsync().ConfigureAwait(false))!.Kind == "chooser")
        {
            await ChooseFilesAsync(step, count, attach, directory).ConfigureAwait(false);
            return;
        }

        await Actionability.WaitReadyAsync(step, NodeOps.CheckFileInput).ConfigureAwait(false);
        var takes = (await StateAsync().ConfigureAwait(false))!;
        if (takes.Kind == "invalid")
        {
            throw new TestException("INVALID_ARGUMENT", $"setInputFiles: {takes.Reason}");
        }

        await CheckFolderUploadAsync(step, step.BackendNodeId, count, directory).ConfigureAwait(false);
        if (count == 0)
        {
            await step
                .Budget.SendAsync(() =>
                    step.DevTools.CallOnAsync<JsonElement>(
                        step.Window.Page,
                        step.BackendNodeId,
                        NodeOps.ClearFiles,
                        true
                    )
                )
                .ConfigureAwait(false);
        }
        else
        {
            await SendFilesAsync(step, step.BackendNodeId, true, attach, directory).ConfigureAwait(false);
        }
    }

    /// <summary>Gives the input its files, and for a folder waits until the input took them. Upstream's <c>sendFiles</c>.</summary>
    private static async Task SendFilesAsync(
        Step step,
        int backendNodeId,
        bool inDocument,
        Func<int, bool, Task> attach,
        bool directory
    )
    {
        var (devtools, window, budget) = (step.DevTools, step.Window, step.Budget);
        if (!directory)
        {
            await budget.SendAsync(() => attach(backendNodeId, inDocument)).ConfigureAwait(false);
            return;
        }

        await devtools.CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.WatchUpload).ConfigureAwait(false);
        try
        {
            await budget.SendAsync(() => attach(backendNodeId, inDocument)).ConfigureAwait(false);
            Task<JsonElement> Settled() =>
                devtools.CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.UploadSettled);
            var left = step.Deadline.Remaining(step.Clock.GetUtcNow());
            if (step.Context.ChromiumMajor < FileCancelChromium && left > UnchangedUpload)
            {
                var unchanged = new Exception("the selection changed nothing");
                try
                {
                    await budget
                        .SendAsync(() => Time.WithTimeout(Settled(), UnchangedUpload, () => unchanged))
                        .ConfigureAwait(false);
                }
                catch (Exception cause) when (ReferenceEquals(cause, unchanged))
                {
                    // The selection was the one the input already held, which fires no event before Chromium 113.
                    return;
                }

                return;
            }

            var late = left > TimeSpan.FromMilliseconds(1) ? left : TimeSpan.FromMilliseconds(1);
            await budget
                .SendAsync(() =>
                    Time.WithTimeout(Settled(), late, () =>
                        new EngineException(
                            EngineErrorCodes.OperationTimeout,
                            "the input did not take the folder's files before the step's timeout ran out",
                            false
                        )
                    )
                )
                .ConfigureAwait(false);
        }
        finally
        {
            try
            {
                await devtools
                    .CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.UnwatchUpload)
                    .ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Upstream's .catch(() => undefined): the window may be gone.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                System.Diagnostics.Debug.WriteLine($"removing the upload watch: {cause.Message}");
            }
        }
    }

    /// <summary>
    /// Refuses a directory to a file input without webkitdirectory, and files to one with it, as Playwright does: such an input lets the user
    /// pick a folder only. Clearing the input passes either way.
    /// </summary>
    private static async Task CheckFolderUploadAsync(Step step, int backendNodeId, int count, bool directory)
    {
        if (count == 0)
        {
            return;
        }

        var folders = (
            await step
                .DevTools.CallOnAsync<FileInputKind>(step.Window.Page, backendNodeId, NodeOps.FileInputKind)
                .ConfigureAwait(false)
        )!.Directory;
        if (directory && !folders)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "setInputFiles: the file input takes no directory: it has no webkitdirectory attribute; pass the files themselves"
            );
        }

        if (!directory && folders)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "setInputFiles: the file input takes a directory: it has a webkitdirectory attribute; pass the path of one directory"
            );
        }
    }

    /// <summary>
    /// Files for a control that is no file input itself: a button whose click opens a file chooser. The chooser is held back from the screen,
    /// the control clicked, and the files given to the input the chooser belongs to.
    /// </summary>
    private static async Task ChooseFilesAsync(Step step, int count, Func<int, bool, Task> attach, bool directory)
    {
        var session = step.Window.Page.Session;
        var chooser = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stopListening = session.On("Page.fileChooserOpened", opened => chooser.TrySetResult(opened));
        await session.SendAsync("Page.setInterceptFileChooserDialog", new { enabled = true }).ConfigureAwait(false);
        try
        {
            await PrimaryTapAsync(
                    step,
                    await Actionability
                        .ActionablePointAsync(step, true, stable: step.Context.Touchscreen)
                        .ConfigureAwait(false)
                )
                .ConfigureAwait(false);
            var left = step.Deadline.Remaining(step.Clock.GetUtcNow());
            var opened = await Time.WithTimeout(
                    chooser.Task,
                    left > TimeSpan.FromMilliseconds(1) ? left : TimeSpan.FromMilliseconds(1),
                    () =>
                        ElectronErrors.NotActionable(
                            "the element is not a file input, and clicking it opened no file chooser"
                        )
                )
                .ConfigureAwait(false);
            if (!opened.TryGetProperty("backendNodeId", out var node) || node.ValueKind != JsonValueKind.Number)
            {
                throw ElectronErrors.NotActionable(
                    "the file chooser the element opened belongs to no input in the window"
                );
            }

            var backendNodeId = node.GetInt32();
            var mode = opened.TryGetProperty("mode", out var modeValue) ? modeValue.GetString() : null;
            if (count > 1 && mode != "selectMultiple")
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"setInputFiles: the file chooser takes one file, not {count.ToString(CultureInfo.InvariantCulture)}"
                );
            }

            await CheckFolderUploadAsync(step, backendNodeId, count, directory).ConfigureAwait(false);
            if (count == 0)
            {
                await step
                    .Budget.SendAsync(() =>
                        step.DevTools.CallOnAsync<JsonElement>(
                            step.Window.Page,
                            backendNodeId,
                            NodeOps.ClearFiles,
                            false
                        )
                    )
                    .ConfigureAwait(false);
            }
            else
            {
                await SendFilesAsync(step, backendNodeId, false, attach, directory).ConfigureAwait(false);
            }
        }
        finally
        {
            try
            {
                await session
                    .SendAsync("Page.setInterceptFileChooserDialog", new { enabled = false })
                    .ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Upstream's .catch(() => undefined): the window may be gone.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                // Nothing to restore: the session may be gone already.
                System.Diagnostics.Debug.WriteLine($"restoring the file chooser: {cause.Message}");
            }
        }
    }

    /// <summary>Whether a failure says the node is no longer in the document. Upstream's <c>isGone</c>.</summary>
    private static bool IsGone(Exception cause) =>
        cause is EngineException { Code: EngineErrorCodes.NodeStale } || ElectronErrors.Gone().IsMatch(cause.Message);

    private static async Task DragToAsync(Step step, LocatorAction.DragTo action)
    {
        var target = await step
            .DevTools.BackendNodeOfAsync(
                step.Window.Page,
                step.Context.Windows.Bind(action.Target, step.Context.Screen).Node
            )
            .ConfigureAwait(false);
        if (step.Context.Touchscreen)
        {
            await TouchDragToAsync(step, target).ConfigureAwait(false);
            return;
        }

        // The source is pressed where it is now; only then does the target scroll into view, under the held pointer. It is
        // waited for as the source was: in view, and the topmost element at the point the drop lands on.
        await DragAsync(
                step.Budget,
                step.Window,
                await Actionability.ActionablePointAsync(step, true).ConfigureAwait(false),
                async () =>
                {
                    try
                    {
                        return await Actionability
                            .ActionablePointAsync(step with { BackendNodeId = target }, false)
                            .ConfigureAwait(false);
                    }
                    catch (EngineException cause) when (cause.Code == EngineErrorCodes.NotActionable)
                    {
                        var reason = cause.Message.StartsWith("the element ", StringComparison.Ordinal)
                            ? cause.Message["the element ".Length..]
                            : cause.Message;
                        throw new EngineException(
                            EngineErrorCodes.ActionMayHaveCommitted,
                            $"the drop target {reason}, and the source was already pressed",
                            false,
                            cause
                        );
                    }
                }
            )
            .ConfigureAwait(false);
    }

    private static async Task SwipeNodeAsync(Step step, LocatorAction.Swipe action)
    {
        if (step.Context.Touchscreen)
        {
            await TouchSwipeNodeAsync(step, action).ConfigureAwait(false);
            return;
        }

        var centre = await Actionability.ActionablePointAsync(step, false).ConfigureAwait(false);
        // The layout can change after the wait for actionability read the box.
        var box = await Actionability.ContentBoxAsync(step).ConfigureAwait(false)
            ?? throw ElectronErrors.NotActionable("the element has no box on screen to swipe");
        var vertical = action.Direction is ScrollDirection.Up or ScrollDirection.Down;
        var aimed = (
            await step
                .DevTools.CallOnAsync<SwipeBoxResult>(step.Window.Page, step.BackendNodeId, NodeOps.SwipeBox, vertical)
                .ConfigureAwait(false)
        )!;
        await SwipeAsync(
                step.Budget,
                step.Window,
                aimed.Ok ? Actionability.Whole(new Point(aimed.Point!.X, aimed.Point.Y)) : centre,
                vertical ? box.Height : box.Width,
                action.Direction,
                action.Distance
            )
            .ConfigureAwait(false);
    }

    // --- touch gestures and window-closing handling ---

    /// <summary>
    /// Runs a click or a key press, which reads nothing before it sends: one that fails because its window closed, as a button that closes its
    /// window on mousedown or on a modifier's keydown does before the rest of the input lands, succeeded once the browser confirms it destroyed
    /// that window's target while the app stays open. The app quitting or its connection dropping closes the window too, and the input fails as
    /// one that may have committed. A window that closed before the input started took none of it. Upstream's <c>closingOwnWindow</c>.
    /// </summary>
    private static async Task ClosingOwnWindowAsync(Budget budget, AppWindow window, Func<Task> input)
    {
        var page = window.Page;
        var navigations = page.DocumentNavigations;
        await CheckOpenAsync(budget, page).ConfigureAwait(false);
        try
        {
            await input().ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // A call the caller stopped waiting for, or one the budget refused before its input went out, is not done.
            if (budget.Call.Signal.IsCancellationRequested || cause is EngineException)
            {
                throw;
            }

            var closed = page.IsClosed() || ElectronErrors.ClosedWindow(cause);
            if (closed && await ClosedAloneAsync(page, budget, navigations).ConfigureAwait(false))
            {
                return;
            }

            throw;
        }
    }

    /// <summary>Fails with <c>INVALID_STATE</c> before an input starts in a window that closed. Upstream's <c>checkOpen</c>.</summary>
    private static async Task CheckOpenAsync(Budget budget, PageTarget page)
    {
        if (page.IsClosed() || page.Session.IsDetached)
        {
            throw ElectronErrors.InvalidState("the window closed before the input was sent");
        }

        // The browser destroys the target of a window that closed a moment after the window's document says it closed, as
        // one the step before closes does: an input sent in between fails as the window closes, and would read as done.
        // A busy renderer cannot answer a script probe before the action's input goes out, so bound the probe tightly and
        // treat no answer in time as open so the input still sends within its budget.
        var remaining = budget.Deadline.Remaining(budget.Clock.GetUtcNow());
        var probeMs =
            remaining.TotalMilliseconds < OpenCheck.TotalMilliseconds * 4
                ? TimeSpan.FromMilliseconds(Math.Floor(remaining.TotalMilliseconds / 4))
                : OpenCheck;
        bool? open = null;
        if (probeMs > TimeSpan.Zero)
        {
            async Task<bool?> EvaluateAsync()
            {
                try
                {
                    var answer = await page
                        .Session.SendAsync(
                            "Runtime.evaluate",
                            new { expression = "!window.closed", returnByValue = true }
                        )
                        .ConfigureAwait(false);
                    return answer.GetProperty("result").TryGetProperty("value", out var value)
                        && value.ValueKind == JsonValueKind.True;
                }
                catch (Exception cause) when (ElectronErrors.ClosedWindow(cause))
                {
                    return false;
                }
            }

            open = await Budgets.AnswerWithinAsync(EvaluateAsync(), probeMs, budget.Clock).ConfigureAwait(false);
        }

        if (open == false || page.IsClosed() || page.Session.IsDetached)
        {
            throw ElectronErrors.InvalidState("the window closed before the input was sent");
        }
    }

    /// <summary>
    /// Whether the window closed while its app stays open: the browser destroyed the window's own target, which it reports a moment after a send
    /// to the closing window fails, waited for up to <c>CLOSE_CONFIRM_MS</c>, and the app's main process says it is not quitting. Never past the
    /// operation's end. A window whose main frame went to another document since it had <paramref name="navigations"/> of them navigated rather
    /// than closed, and one the caller stopped waiting for is not taken as closed. Upstream's <c>closedAlone</c>.
    /// </summary>
    internal static async Task<bool> ClosedAloneAsync(PageTarget page, Budget budget, int navigations)
    {
        var signal = budget.Call.Signal;
        if (signal.IsCancellationRequested)
        {
            return false;
        }

        if (!page.IsClosed() && (page.DocumentNavigations == navigations || page.Session.IsDetached))
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var close = page.On(PageEvent.Close, () => done.TrySetResult());
            using var navigate = page.On(PageEvent.Navigate, () => done.TrySetResult());
            using var abort = signal.Register(() => done.TrySetResult());
            using var connectionClose = page.Session.OnConnectionClose(() => done.TrySetResult());
            var wait = Min(CloseConfirm, budget.Deadline.Remaining(budget.Clock.GetUtcNow()));
            await AnswerWithinAsync(done.Task, wait, budget.Clock).ConfigureAwait(false);
        }

        if (signal.IsCancellationRequested)
        {
            return false;
        }

        return await Budgets
            .AnswerWithinAsync(
                page.ClosedAloneAsync(),
                budget.Deadline.Remaining(budget.Clock.GetUtcNow()),
                budget.Clock
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Calls <paramref name="stop"/> when the call is cancelled, or <c>RELEASE_MARGIN_MS</c> before its deadline (a quarter of the time left now
    /// if less), until the returned disarm runs. A call with little time left keeps a share of it, so a tap that takes a moment is not cancelled
    /// at once. Upstream's <c>stopBeforeEnd</c>.
    /// </summary>
    private static Action StopBeforeEnd(Budget budget, Action stop)
    {
        var signal = budget.Call.Signal;
        var registration = signal.IsCancellationRequested
            ? (CancellationTokenRegistration?)null
            : signal.Register(stop);
        var leftMs = budget.Deadline.Remaining(budget.Clock.GetUtcNow()).TotalMilliseconds;
        var delay = Math.Max(0, leftMs - Math.Min(ReleaseMargin.TotalMilliseconds, leftMs / 4));
        CancellationTokenSource? timer = null;
        if (double.IsFinite(delay) && delay <= PageTarget.MaxTimerMs)
        {
            timer = new CancellationTokenSource();
            var token = timer.Token;
            _ = Task.Delay(TimeSpan.FromMilliseconds(delay), budget.Clock, token)
                .ContinueWith(
                    finished =>
                    {
                        if (!finished.IsCanceled)
                        {
                            stop();
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
        }

        return () =>
        {
            timer?.Cancel();
            timer?.Dispose();
            registration?.Dispose();
        };
    }

    /// <summary>
    /// Runs one touch gesture with <paramref name="modifiers"/> held from before it reads where to touch until its finger lifts, so a page that
    /// changes as a modifier goes down is read as the touch finds it. The gesture puts its finger down with <c>touch</c>, which counts the finger
    /// as down once its touchStart is sent, since a send that failed may still have reached the window: any failure from then on, the call's
    /// cancellation, and <c>RELEASE_MARGIN_MS</c> before its deadline (or a quarter of the time left when the touch starts if less) cancel the
    /// touch so the app never reads the failed gesture as a tap. A cancellation also releases the modifiers the gesture pressed, as a touchStart
    /// the window never answers keeps the gesture from ending before the next one starts. Nothing the finger does after the cancel goes out, the
    /// finger lifts once, and only while no later touch started, so a late reply cannot cancel a later gesture. A window that closes once a
    /// modifier or a finger went down closed because of the gesture, which is done, once the browser confirms that window's target was destroyed
    /// while the app stays open. A window that closed before took no input. Then, unless <paramref name="waitFrame"/> is false, it waits for the
    /// window's next frame until <c>RELEASE_MARGIN_MS</c> before the operation's end. Given the <paramref name="generation"/> of the document an
    /// earlier gesture of the step touched, it sends nothing and answers false when the window closed or left that document before the finger
    /// goes down, which the earlier gesture can have caused; otherwise it answers true. Upstream's <c>touchGesture</c>.
    /// </summary>
    [SlopwatchSuppress("SW003", "A failed cancel never replaces the gesture failure, as upstream catches and ignores")]
    private static async Task<bool> TouchGestureAsync(
        Budget budget,
        AppWindow window,
        IReadOnlyList<string> modifiers,
        Func<Touch, Task> gesture,
        bool waitFrame = true,
        int? generation = null
    )
    {
        var page = window.Page;
        if (page.TouchEmulationError is { } touchFailure)
        {
            throw touchFailure;
        }

        var navigations = page.DocumentNavigations;
        if (generation is null)
        {
            await CheckOpenAsync(budget, page).ConfigureAwait(false);
        }
        else
        {
            var open = await CheckOpenAsync(budget, page)
                .ContinueWith(
                    task =>
                    {
                        if (task.IsFaulted)
                        {
                            var cause = task.Exception?.GetBaseException();
                            if (cause is EngineException { Code: EngineErrorCodes.InvalidState })
                            {
                                return false;
                            }

                            throw cause ?? new InvalidOperationException("the open check failed");
                        }

                        return true;
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                )
                .ConfigureAwait(false);
            // The open check waits on the renderer, which can take the window to another document meanwhile: a touch then would
            // land on the new one.
            if (!open || page.IsClosed() || page.IsCrashed() || page.Generation != generation)
            {
                return false;
            }
        }

        EngineException Cut() =>
            new(
                EngineErrorCodes.OperationTimeout,
                "the touch was cancelled before it ended: the step timed out",
                false
            );
        Func<Task> releaseModifiers = () => Task.CompletedTask;
        var inTouch = false;
        var gestureStopped = false;
        Touch touch = async (at, held, startAt) =>
        {
            budget.Check();
            if (gestureStopped)
            {
                throw Cut();
            }

            if (page.IsClosed())
            {
                // A modifier's keydown goes down before the finger, so the window may have taken input before the first touch too.
                if (budget.Sent)
                {
                    throw new EngineException(
                        EngineErrorCodes.ActionMayHaveCommitted,
                        "the window closed after the gesture had sent input, before its next touch",
                        false
                    );
                }

                throw ElectronErrors.InvalidState("the window closed before the finger went down");
            }

            // A window can refuse to emulate a touchscreen while the gesture waited for its point.
            if (page.TouchEmulationError is { } refused)
            {
                throw refused;
            }

            inTouch = true;
            // Which touch of the page this one is, once its touchStart is sent.
            int? started = null;
            var stopped = false;
            Task? lifting = null;
            bool OwnsTouch() => started.HasValue && started.Value == page.Touchscreen.Started;
            // A cancel or lift after a later touch started would end that touch instead.
            Task CancelAsync() => OwnsTouch() ? page.Touchscreen.CancelAsync() : Task.CompletedTask;
            async Task LiftEndAsync()
            {
                try
                {
                    // A lift the browser refused can leave the touch active, and the next gesture would start inside it.
                    if (OwnsTouch())
                    {
                        await page.Touchscreen.EndAsync().ConfigureAwait(false);
                    }
                }
                catch
                {
                    try
                    {
                        await CancelAsync().ConfigureAwait(false);
                    }
#pragma warning disable CA1031 // Upstream's `.catch(() => undefined)`: the original failure is what it reports.
                    catch (Exception)
#pragma warning restore CA1031
                    {
                        // The cancel failure does not replace the lift's own.
                    }

                    throw;
                }
            }

            var liftedGate = new object();
            Task LiftAsync(bool cancelling)
            {
                lock (liftedGate)
                {
                    if (lifting is null && started.HasValue)
                    {
                        lifting = cancelling ? CancelAsync() : LiftEndAsync();
                    }

                    return lifting ?? Task.CompletedTask;
                }
            }

            void Stop()
            {
                stopped = true;
                gestureStopped = true;
                Ignore(LiftAsync(true));
                Ignore(releaseModifiers());
            }

            // Fails what the finger does next once the call ended, the touch was cancelled, or a later touch replaced it. The
            // budget goes first, so a call its caller cancelled fails as cancelled, not as timed out.
            Action Going = () =>
            {
                budget.Check();
                if (stopped || (started.HasValue && !OwnsTouch()))
                {
                    throw Cut();
                }
            };
            var disarm = StopBeforeEnd(budget, Stop);
            try
            {
                await budget
                    .SendAsync(async () =>
                    {
                        var sent = page.Touchscreen.StartAsync(at.X, at.Y, startAt);
                        started = page.Touchscreen.Started;
                        await sent.ConfigureAwait(false);
                    })
                    .ConfigureAwait(false);
                Going();
                if (held is not null)
                {
                    await held(Going).ConfigureAwait(false);
                }

                Going();
                await LiftAsync(false).ConfigureAwait(false);
            }
            catch
            {
                try
                {
                    await LiftAsync(true).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Upstream's `.catch(() => undefined)`: the gesture's own failure is what it reports.
                catch (Exception)
#pragma warning restore CA1031
                {
                    // A cancel failure does not replace the gesture's own.
                }

                throw;
            }
            finally
            {
                inTouch = false;
                disarm();
            }
        };
        void StopBeforeTouch()
        {
            if (!inTouch)
            {
                gestureStopped = true;
                Ignore(releaseModifiers());
            }
        }

        // Unless a modifier goes down, nothing is sent before the point is read, so a node that goes stale meanwhile is still one to retry.
        try
        {
            await WithModifiersAsync(
                    budget,
                    window,
                    modifiers,
                    async () =>
                    {
                        if (gestureStopped)
                        {
                            throw Cut();
                        }

                        await gesture(touch).ConfigureAwait(false);
                    },
                    // Armed before the first keydown, so a modifier the window is slow to take still comes up before the step ends.
                    release =>
                    {
                        releaseModifiers = release;
                        return modifiers.Count > 0 ? StopBeforeEnd(budget, StopBeforeTouch) : () => { };
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // A call the caller stopped waiting for is not done, and neither is one that sent nothing before its window closed.
            var windowGone = page.IsClosed() || ElectronErrors.ClosedWindow(cause);
            if (
                budget.Sent
                && !budget.Call.Signal.IsCancellationRequested
                && windowGone
                && await ClosedAloneAsync(page, budget, navigations).ConfigureAwait(false)
            )
            {
                return true;
            }

            throw;
        }

        // FIXME: Chromium on Linux can answer the lift of a touch no listener can cancel before the page runs its touchend
        // handlers, so a step that returned then would let the next read see the page as it was before the lift. The page
        // handles the input it was sent before its next frame runs. The gesture is done either way, so a window that closed,
        // left its document, or drew no frame in time, such as one a dialog its handler opened holds, ends the wait and not the
        // step. The wait ends before the operation does, since the operation fails at its end.
        if (waitFrame)
        {
            await Budgets
                .AnswerWithinAsync(
                    page.EvaluateAsync<JsonElement>(NodeOps.NextFrame),
                    budget.Deadline.Remaining(budget.Clock.GetUtcNow()) - ReleaseMargin,
                    budget.Clock
                )
                .ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>
    /// Waits <paramref name="duration"/> with a finger down, never past <c>RELEASE_MARGIN_MS</c> before the operation's end, so the cancel lands
    /// before the step fails: a wait the operation cuts short, or one that starts with no time left before then, fails with
    /// <c>OPERATION_TIMEOUT</c>. Upstream's <c>holdFinger</c>.
    /// </summary>
    private static async Task HoldFingerAsync(Budget budget, TimeSpan duration)
    {
        var left = budget.Deadline.Remaining(budget.Clock.GetUtcNow()) - ReleaseMargin;
        if (left <= TimeSpan.Zero)
        {
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                "the touch was cancelled: the step's timeout ran out",
                false
            );
        }

        var held = Min(duration, left);
        await Time.Sleep(held, budget.Clock, budget.Call.Signal).ConfigureAwait(false);
        if (held < duration)
        {
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"the touch was cancelled after {Ms(held.TotalMilliseconds)}ms of {Ms(duration.TotalMilliseconds)}ms: the step's timeout ran out",
                false
            );
        }
    }

    /// <summary><paramref name="count"/> taps of one finger at the point <paramref name="point"/> answers once <paramref name="modifiers"/> are held. Upstream's <c>touchTap</c>.</summary>
    private static async Task TouchTapAsync(
        Budget budget,
        AppWindow window,
        Func<Task<Point>> point,
        int count,
        IReadOnlyList<string> modifiers
    ) =>
        await TouchGestureAsync(budget, window, modifiers, async touch =>
            {
                var at = await point().ConfigureAwait(false);
                for (var sent = 0; sent < count; sent += 1)
                {
                    await touch(at).ConfigureAwait(false);
                }
            })
            .ConfigureAwait(false);

    /// <summary>Holds a finger at the point <paramref name="point"/> answers for <paramref name="duration"/>, never past the operation's end. Upstream's <c>touchLongPress</c>.</summary>
    private static async Task TouchLongPressAsync(
        Budget budget,
        AppWindow window,
        Func<Task<Point>> point,
        TimeSpan? duration
    )
    {
        var wanted = duration ?? LongPressDuration;
        await TouchGestureAsync(budget, window, [], async touch =>
            {
                var at = await point().ConfigureAwait(false);
                await touch(at, _ => HoldFingerAsync(budget, wanted)).ConfigureAwait(false);
            })
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Puts a finger down at <paramref name="route"/>'s start, holds it there for <paramref name="holdMs"/> when given, moves it to the route's
    /// end, or to where <paramref name="target"/> answers after the hold when given, and lifts it; paced over <paramref name="durationMs"/> when
    /// given. Every wait is bound by the operation's end, and the lift goes out only once every move was answered, so a move that failed is
    /// followed by a cancel instead. <paramref name="waitFrame"/> and <paramref name="generation"/> go to <see cref="TouchGestureAsync"/>,
    /// whose answer it gives. Upstream's <c>touchDrag</c>.
    /// </summary>
    private static async Task<bool> TouchDragAsync(
        ActionContext context,
        Budget budget,
        AppWindow window,
        SwipePath route,
        TimeSpan? holdMs = null,
        TimeSpan? durationMs = null,
        bool waitFrame = true,
        int? generation = null,
        Func<Task<Point>>? target = null,
        double? pan = null
    )
    {
        var touchscreen = window.Page.Touchscreen;
        var from = route.From;
        // Planned touch times in epoch milliseconds, so a stalled process does not change the speed Chromium reads from a paced drag.
        double? clock =
            (context.ChromiumMajor ?? 0) >= TouchTimesChromium
                ? (DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds - StopwatchMs()
                : null;
        var steps = durationMs is null
            ? TouchSteps
            : Math.Max(2, (int)Floor((durationMs.Value.TotalMilliseconds / FrameMs) + 0.5));
        return await TouchGestureAsync(
                budget,
                window,
                [],
                touch =>
                    touch(
                        from,
                        async going =>
                        {
                            Task MoveAsync(Point point, double? at = null)
                            {
                                going();
                                return budget.SendAsync(() => touchscreen.MoveAsync(point.X, point.Y, at));
                            }

                            // FIXME: a move that scrolls is answered with the page's next frame, about a second away in a `show: false` window on
                            // Linux: one after another, a swipe's moves outlast the step's timeout. So moves go out without waiting for their answers,
                            // which are all awaited before the finger lifts. A paced move that failed stops the ones after it.
                            List<Task> replies = [];
                            Exception? failed = null;
                            var failedGate = new object();
                            void Send(Point point, double? at = null)
                            {
                                var reply = MoveAsync(point, at);
                                _ = reply.ContinueWith(
                                    finished =>
                                    {
                                        if (finished.IsFaulted)
                                        {
                                            lock (failedGate)
                                            {
                                                failed ??= finished.Exception?.GetBaseException();
                                            }
                                        }
                                    },
                                    CancellationToken.None,
                                    TaskContinuationOptions.ExecuteSynchronously,
                                    TaskScheduler.Default
                                );
                                replies.Add(reply);
                            }

                            if (holdMs is not null)
                            {
                                await HoldFingerAsync(budget, holdMs.Value).ConfigureAwait(false);
                            }

                            var to = target is null
                                ? route.To
                                : Actionability.Whole(await target().ConfigureAwait(false));
                            // A swipe's first move goes just past the touch slop Chromium reads as a pan, then spreads the rest evenly.
                            var length = Hypot(to.X - from.X, to.Y - from.Y);
                            Point? panned =
                                pan is { } panValue && panValue < length
                                    ? Actionability.Whole(
                                        new Point(
                                            from.X + ((to.X - from.X) * panValue) / length,
                                            from.Y + ((to.Y - from.Y) * panValue) / length
                                        )
                                    )
                                    : null;
                            var moves = panned is null
                                ? Enumerable
                                    .Range(0, steps - 1)
                                    .Select(index =>
                                        Actionability.Whole(
                                            new Point(
                                                from.X + ((to.X - from.X) * (index + 1)) / steps,
                                                from.Y + ((to.Y - from.Y) * (index + 1)) / steps
                                            )
                                        )
                                    )
                                    .ToList()
                                : new List<Point> { panned.Value }
                                    .Concat(
                                        Enumerable
                                            .Range(0, Math.Max(0, steps - 2))
                                            .Select(index =>
                                                Actionability.Whole(
                                                    new Point(
                                                        panned.Value.X
                                                            + ((to.X - panned.Value.X) * (index + 1)) / (steps - 1),
                                                        panned.Value.Y
                                                            + ((to.Y - panned.Value.Y) * (index + 1)) / (steps - 1)
                                                    )
                                                )
                                            )
                                    )
                                    .ToList();
                            if (durationMs is null)
                            {
                                // FIXME: Chromium reads moves sent together as a jump, and a fling from a jump can run backwards, so the finger then
                                // rests until Chromium takes it to have stopped, and makes its last two moves after the rest.
                                var last = moves.Count > 0 ? moves[^1] : (Point?)null;
                                if (moves.Count > 0)
                                {
                                    moves.RemoveAt(moves.Count - 1);
                                }

                                foreach (var point in moves)
                                {
                                    Send(point);
                                }

                                await Task.WhenAll(replies).ConfigureAwait(false);
                                await HoldFingerAsync(budget, TouchRest).ConfigureAwait(false);
                                if (last is { } lastPoint)
                                {
                                    await MoveAsync(lastPoint).ConfigureAwait(false);
                                }

                                await MoveAsync(to).ConfigureAwait(false);
                            }
                            else
                            {
                                var startedAt = StopwatchMs();
                                var paced = new List<Point>(moves) { to };
                                for (var index = 0; index < paced.Count; index += 1)
                                {
                                    var due = startedAt + (durationMs.Value.TotalMilliseconds * (index + 1) / steps);
                                    await HoldFingerAsync(
                                            budget,
                                            TimeSpan.FromMilliseconds(Math.Max(0, due - StopwatchMs()))
                                        )
                                        .ConfigureAwait(false);
                                    if (failed is not null)
                                    {
                                        throw failed;
                                    }

                                    lock (failedGate)
                                    {
                                        if (failed is not null)
                                        {
                                            throw failed;
                                        }
                                    }

                                    Send(paced[index], clock + due);
                                }

                                await Task.WhenAll(replies).ConfigureAwait(false);
                            }
                        },
                        durationMs is null ? null : clock + StopwatchMs()
                    ),
                waitFrame,
                generation
            )
            .ConfigureAwait(false);
    }

    private static double StopwatchMs() => System.Diagnostics.Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    /// <summary>
    /// The page's zoom: how many window pixels one CSS pixel spans. Chromium's touch thresholds are in window pixels, so a page zoomed out to 75%
    /// takes a third more CSS pixels to pass them. Upstream's <c>zoomOf</c>.
    /// </summary>
    private static async Task<double> ZoomOfAsync(AppWindow window)
    {
        var metrics = await window.Page.Session.SendAsync("Page.getLayoutMetrics").ConfigureAwait(false);
        var viewport = metrics.GetProperty("cssVisualViewport");
        return viewport.TryGetProperty("zoom", out var zoom) && zoom.ValueKind == JsonValueKind.Number
            ? zoom.GetDouble()
            : 1;
    }

    /// <summary>How far a swipe's first move goes past the touch slop Chromium reads as a pan: the slop, rounded up, plus one, in window
    /// pixels. Upstream's <c>panStart</c>.
    /// </summary>
    private static double PanStart(double zoom) => Math.Ceiling(TouchSlopPx / zoom) + 1;

    /// <summary>
    /// The path of one finger that drags the content under it <paramref name="scroll"/> pixels in <paramref name="direction"/>: the finger moves
    /// the other way, that far and the slop Chromium takes before it scrolls, at the page's <paramref name="zoom"/>. From <paramref name="at"/>
    /// when given, else centred on <paramref name="area"/>, a pixel inside it; it ends where it gets to inside the window. Null when the path is
    /// too short for Chromium to read as a pan. Upstream's <c>touchSwipePath</c>.
    /// </summary>
    private static SwipePath? TouchSwipePath(
        Box? area,
        double scroll,
        ScrollDirection direction,
        Size viewport,
        double zoom,
        Point? at = null
    )
    {
        var travel = Math.Max(1, Round(scroll)) + PanStart(zoom);
        // Content scrolls down as the finger moves up.
        var vertical = direction is ScrollDirection.Up or ScrollDirection.Down;
        double sign = direction is ScrollDirection.Down or ScrollDirection.Right ? -1 : 1;
        var (dx, dy) = vertical ? (0d, sign) : (sign, 0d);
        double Inside(double value, double start, double extent) =>
            Math.Min(start + extent - 1, Math.Max(start + 1, value));
        var box = area ?? new Box(0, 0, viewport.Width, viewport.Height);
        var from = at
            ?? Actionability.Whole(
                new Point(
                    Inside(box.X + (box.Width / 2) - (dx * travel / 2), box.X, box.Width),
                    Inside(box.Y + (box.Height / 2) - (dy * travel / 2), box.Y, box.Height)
                )
            );
        var to = Actionability.Whole(
            new Point(
                Math.Min(viewport.Width - 1, Math.Max(1, from.X + (dx * travel))),
                Math.Min(viewport.Height - 1, Math.Max(1, from.Y + (dy * travel)))
            )
        );
        return Hypot(to.X - from.X, to.Y - from.Y) < MinTouchSwipePx / zoom ? null : new SwipePath(from, to);
    }

    /// <summary>
    /// The drags of a touch swipe that scrolls <paramref name="total"/> pixels, <paramref name="drags"/> of them at least, from
    /// <paramref name="planned"/>, the path of the first. When the window's edge cut <paramref name="planned"/> short of its share, there are as
    /// many more as cover <paramref name="total"/>, on the equal shorter path <paramref name="pathOf"/> answers for each one's share. Null when
    /// the edge leaves less than a pan's room, which would take dozens of drags. Upstream's <c>touchSwipeDrags</c>.
    /// </summary>
    private static (SwipePath Route, int Drags)? TouchSwipeDrags(
        SwipePath planned,
        double total,
        int drags,
        double zoom,
        Func<double, SwipePath?> pathOf
    )
    {
        var reach = Hypot(planned.To.X - planned.From.X, planned.To.Y - planned.From.Y) - PanStart(zoom);
        // A path in whole pixels can fall a pixel short of its share with no edge in the way.
        if (reach >= Round(total / drags) - 1)
        {
            return (planned, drags);
        }

        if (reach < MinTouchSwipePx / zoom)
        {
            return null;
        }

        var more = Math.Max(drags, (int)Math.Ceiling(total / reach));
        var route = pathOf(total / more);
        return route is null ? null : (route, more);
    }

    /// <summary>
    /// A touch swipe in the window for <paramref name="distance"/> of the scroll container under <paramref name="at"/>, or under the window's
    /// centre, as <c>SwipeAction</c> sizes a swipe of the screen: from <paramref name="at"/> when given, else centred on the part of that container
    /// the window shows, or on the window when no container scrolls there, so the finger goes down on what was measured. A start over another
    /// container, or over a <c>touch-action</c> that stops the pan, moves back toward the centre, and so does the start of each later drag. A
    /// path too short for a pan fails before the finger goes down, and one the window's edge cuts short is split into more equal drags. A later
    /// drag with no room left ends the swipe as done. Upstream's <c>touchSwipeWindow</c>.
    /// </summary>
    private static async Task TouchSwipeWindowAsync(
        ActionContext context,
        Budget budget,
        AppWindow window,
        ScrollDirection direction,
        double distance,
        TimeSpan duration,
        Point? at = null
    )
    {
        var page = window.Page;
        var viewport = (await page.EvaluateAsync<Size>(NodeOps.ViewportSize).ConfigureAwait(false))!;
        var anchor = at ?? Actionability.Whole(new Point(viewport.Width / 2, viewport.Height / 2));
        var planned = (int)Math.Ceiling(distance / MaxDragShare);
        var zoom = await ZoomOfAsync(window).ConfigureAwait(false);
        var directionName = direction switch
        {
            ScrollDirection.Up => "up",
            ScrollDirection.Down => "down",
            ScrollDirection.Left => "left",
            _ => "right",
        };
        var startArg = at is null ? (object)new { share = distance / planned, slop = PanStart(zoom) } : null!;
        var target = (
            await page.EvaluateAsync<ScrollTargetResult>(
                    NodeOps.ScrollTarget,
                    directionName,
                    new { x = anchor.X, y = anchor.Y },
                    startArg
                )
                .ConfigureAwait(false)
        )!;
        var total = target.Extent * distance;
        SwipePath? PathFrom(Point from, double scroll) => TouchSwipePath(null, scroll, direction, viewport, zoom, from);
        var initialStart = target.Start;
        Point? startPoint = initialStart is null ? null : ToPoint(initialStart);
        var first = startPoint is null ? null : PathFrom(startPoint.Value, total / planned);
        var split =
            first is null || startPoint is null
                ? null
                : TouchSwipeDrags(first, total, planned, zoom, scroll => PathFrom(startPoint.Value, scroll));
        if (split is null)
        {
            throw ElectronErrors.NotActionable($"there is no room on screen to swipe {directionName} from there");
        }

        var drags = split.Value.Drags;
        var pageOnly = !target.HasContainer && !target.InFrame;
        await TouchSwipeAsync(context, budget, window, split.Value.Route, drags, duration, PanStart(zoom), async last =>
            {
                if (at is not null)
                {
                    return last;
                }

                var again = await page.EvaluateAsync<ScrollTargetResult>(
                        NodeOps.ScrollTarget,
                        directionName,
                        new { x = anchor.X, y = anchor.Y },
                        new { x = last.From.X, y = last.From.Y },
                        pageOnly,
                        target.Blocked
                    )
                    .ConfigureAwait(false);
                if (again is null)
                {
                    return null;
                }

                if (target.HasContainer && !again.HasContainer)
                {
                    return null;
                }

                if (target.InFrame && !again.InFrame)
                {
                    return null;
                }

                return again.Start is null ? null : PathFrom(ToPoint(again.Start), total / drags);
            })
            .ConfigureAwait(false);
    }

    private static Point ToPoint(LabelPointResult point) => new(point.X, point.Y);

    /// <summary>
    /// A touch swipe on the node for <paramref name="action"/>'s distance of its box, from the part of its box its overflow-clipping ancestors
    /// and the window leave in view. The box and the point the swipe starts at are read again until the node is there to take it, has stopped
    /// moving, with room for a pan, and nothing covers the start: an overlay that passes is waited out, a node a sticky bar covers is scrolled to
    /// the window's centre, and a layout that moves the node moves the path with it. A path the window's edge cuts short is split into more equal
    /// drags. Before each later drag, the path is read again from the part in view, and its start hit-tested: a swipe whose node is gone, has no
    /// room on screen, or is covered at the start then ends as done. Upstream's <c>touchSwipeNode</c>.
    /// </summary>
    private static async Task TouchSwipeNodeAsync(Step step, LocatorAction.Swipe action)
    {
        var (devtools, window, backendNodeId) = (step.DevTools, step.Window, step.BackendNodeId);
        var vertical = action.Direction is ScrollDirection.Up or ScrollDirection.Down;
        var planned = (int)Math.Ceiling(action.Distance / MaxDragShare);
        string? reason = null;
        (SwipePath Route, int Drags)? split = null;
        var covered = false;
        // What each drag's path is read against.
        Size viewport = new();
        double zoom = 1;
        double TotalOf(Box box) => (vertical ? box.Height : box.Width) * action.Distance;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = step.Deadline,
                    Clock = step.Clock,
                    Token = step.Operation.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        var state = await devtools
                            .CallOnAsync<E2E.Engine.InPage.Readiness>(
                                window.Page,
                                backendNodeId,
                                NodeOps.CheckEnabled,
                                false
                            )
                            .ConfigureAwait(false);
                        if (!state!.Ok)
                        {
                            reason = state.Reason ?? "";
                            return false;
                        }

                        // After a read where something covered the start, the node is scrolled to the window's centre, clear of sticky chrome at an edge.
                        if (covered)
                        {
                            await devtools
                                .CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.ScrollIntoView)
                                .ConfigureAwait(false);
                        }
                        else
                        {
                            try
                            {
                                await window
                                    .Page.Session.SendAsync("DOM.scrollIntoViewIfNeeded", new { backendNodeId })
                                    .ConfigureAwait(false);
                            }
                            catch (Exception)
                            {
                                await devtools
                                    .CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.ScrollIntoView)
                                    .ConfigureAwait(false);
                            }
                        }

                        var still = await Actionability.CheckStableAsync(step, reason).ConfigureAwait(false);
                        if (!still.Ok)
                        {
                            reason = still.Reason ?? "";
                            return false;
                        }

                        var box = await Actionability.ContentBoxAsync(step).ConfigureAwait(false);
                        var shown = await devtools.VisibleBoxAsync(window.Page, backendNodeId).ConfigureAwait(false);
                        if (box is null || shown is null)
                        {
                            reason = "it has no box on screen to swipe";
                            return false;
                        }

                        viewport = (await window.Page.EvaluateAsync<Size>(NodeOps.ViewportSize).ConfigureAwait(false))!;
                        zoom = await ZoomOfAsync(window).ConfigureAwait(false);
                        var total = TotalOf(box.Value);
                        SwipePath? PathOf(double scroll) =>
                            TouchSwipePath(shown, scroll, action.Direction, viewport, zoom);
                        var first = PathOf(total / planned);
                        split = first is null ? null : TouchSwipeDrags(first, total, planned, zoom, PathOf);
                        if (split is null)
                        {
                            reason = $"it has too little room on screen to swipe {DirectionName(action.Direction)}";
                            return false;
                        }

                        var hit = await Actionability
                            .HitTestAsync(step, split.Value.Route.From.X, split.Value.Route.From.Y)
                            .ConfigureAwait(false);
                        covered = !hit!.Ok;
                        if (!hit.Ok)
                        {
                            reason = $"the swipe cannot start on it: {hit.Reason ?? ""}";
                        }

                        return hit.Ok;
                    },
                    OnTimeout = _ =>
                        ElectronErrors.NotActionable(
                            $"the element cannot take the swipe: {reason ?? "it never became actionable"}"
                        ),
                }
            )
            .ConfigureAwait(false);
        if (split is null)
        {
            throw ElectronErrors.NotActionable(
                $"the element cannot take the swipe: {reason ?? "it never became actionable"}"
            );
        }

        var drags = split.Value.Drags;
        // A drag can close the drawer the node is in, scroll it away, or open an overlay over it: the next drag would land on what is there now.
        await TouchSwipeAsync(
                step.Context,
                step.Budget,
                window,
                split.Value.Route,
                drags,
                action.Duration,
                PanStart(zoom),
                async _ =>
                {
                    try
                    {
                        var box = await Actionability.ContentBoxAsync(step).ConfigureAwait(false);
                        var shown = await devtools.VisibleBoxAsync(window.Page, backendNodeId).ConfigureAwait(false);
                        var next =
                            box is null || shown is null
                                ? null
                                : TouchSwipePath(shown, TotalOf(box.Value) / drags, action.Direction, viewport, zoom);
                        if (next is null)
                        {
                            return null;
                        }

                        return (
                            await Actionability.HitTestAsync(step, next.From.X, next.From.Y).ConfigureAwait(false)
                        )!.Ok
                            ? next
                            : null;
                    }
                    catch (Exception cause) when (IsGone(cause) && !ElectronErrors.TornDown(cause))
                    {
                        return null;
                    }
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Drags the node onto <paramref name="target"/> with a finger, as XCUITest's <c>press(forDuration:thenDragTo:)</c> does: the source is
    /// scrolled into view and waited on, then the target is waited on where it is, since a finger that holds the source cannot scroll to it. Both
    /// must be on screen and the topmost element at their points before the finger goes down; it then holds <c>DRAG_HOLD_MS</c>, finds the target
    /// again where the hold left it, moves there, and lifts. A source that moved or turned disabled while the target was waited on, or a source or
    /// target covered by then, is waited on again until the step's deadline. A target the hold left unable to take the drop fails as input that may
    /// have reached the app. Upstream's <c>touchDragTo</c>.
    /// </summary>
    private static async Task TouchDragToAsync(Step step, int target)
    {
        var (devtools, window, backendNodeId) = (step.DevTools, step.Window, step.BackendNodeId);
        async Task<Point> DropPointAsync()
        {
            try
            {
                return await Actionability
                    .ActionablePointAsync(step with { BackendNodeId = target }, false, scroll: false, stable: true)
                    .ConfigureAwait(false);
            }
            catch (EngineException cause) when (cause.Code == EngineErrorCodes.NotActionable)
            {
                var reason = $"the drop target {CauseReason(cause.Message)}";
                if (step.Budget.Sent)
                {
                    throw new EngineException(
                        EngineErrorCodes.ActionMayHaveCommitted,
                        $"{reason}, and the source was already pressed",
                        false,
                        cause
                    );
                }

                throw new EngineException(
                    EngineErrorCodes.NotActionable,
                    $"{reason}; a touch dragTo does not scroll to its target, so bring the target into view first",
                    false,
                    cause
                );
            }
        }

        string? reason = null;
        SwipePath? route = null;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = step.Deadline,
                    Clock = step.Clock,
                    Token = step.Operation.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        var from = await Actionability
                            .ActionablePointAsync(step, true, stable: true)
                            .ConfigureAwait(false);
                        var to = await DropPointAsync().ConfigureAwait(false);
                        // The wait for the target can outlast a layout that moved the source or set it moving, or an app that disabled it: the
                        // finger must land where the source was checked, on a source at rest that still takes it, and lift on the target
                        // where it was checked. Both are hit-tested once the source rests, so an overlay drawn while it settled is seen.
                        var settled = await Actionability.CheckStableAsync(step, reason).ConfigureAwait(false);
                        if (!settled.Ok)
                        {
                            reason =
                                settled.Reason == reason
                                    ? reason
                                    : $"the source moved while its target was waited on: {settled.Reason}";
                            return false;
                        }

                        var dropped = await Actionability
                            .HitTestAsync(step with { BackendNodeId = target }, to.X, to.Y)
                            .ConfigureAwait(false);
                        if (!dropped.Ok)
                        {
                            reason = $"the target is covered: {dropped.Reason ?? ""}";
                            return false;
                        }

                        var still = await Actionability.HitTestAsync(step, from.X, from.Y).ConfigureAwait(false);
                        if (!still.Ok)
                        {
                            reason =
                                $"the source is covered or moved while its target was waited on: {still.Reason ?? ""}";
                            return false;
                        }

                        var enabled = await devtools
                            .CallOnAsync<E2E.Engine.InPage.Readiness>(
                                window.Page,
                                backendNodeId,
                                NodeOps.CheckEnabled,
                                true
                            )
                            .ConfigureAwait(false);
                        if (!enabled!.Ok)
                        {
                            reason = $"the source cannot take the drag: {enabled.Reason ?? ""}";
                            return false;
                        }

                        route = new SwipePath(from, to);
                        return true;
                    },
                    OnTimeout = _ =>
                        ElectronErrors.NotActionable(
                            $"the element cannot take the drag: {reason ?? "it never became actionable"}"
                        ),
                }
            )
            .ConfigureAwait(false);
        if (route is null)
        {
            throw ElectronErrors.NotActionable(
                $"the element cannot take the drag: {reason ?? "it never became actionable"}"
            );
        }

        var before = route.To;
        await TouchDragAsync(
                step.Context,
                step.Budget,
                window,
                route,
                holdMs: DragHold,
                // A page can rearrange itself as the finger goes down, so the target is found again once the hold ends.
                target: async () =>
                {
                    try
                    {
                        return await DropPointAsync().ConfigureAwait(false);
                    }
                    catch
                    {
                        // A window the touch closed has no target to find: the move that follows reports the window closing as the drag's doing.
                        if (window.Page.IsClosed())
                        {
                            return before;
                        }

                        throw;
                    }
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Swipes one finger along <paramref name="route"/> <paramref name="drags"/> times, as the mobile engine does: each drag takes
    /// <paramref name="durationMs"/> and lifts while the finger moves, so the content coasts on, further after a shorter drag. Then it waits a
    /// frame for the app to render the scroll. Drags that cannot fit in the time left fail with <c>OPERATION_TIMEOUT</c> before the finger goes
    /// down, with an <c>OPERATION_TIMEOUT</c> cause. Before each later drag, <paramref name="next"/> reads the path again from the last one, since
    /// a drag can scroll a sticky bar or a nested scroller under where the next starts; when it answers no path, the swipe ends as done after the
    /// frame. A later drag that no longer fits is not started, and one cut short once a drag went out fails too, both as input that may have
    /// reached the app. A window the swipe took to another document is done with, no further drag and no frame, and so is one the swipe closed,
    /// once the browser confirms it destroyed that window's target while the app stays open, even when that shows only as the next drag's finger
    /// goes down. One whose app quits between drags, whose renderer crashes, or whose connection drops after the finger lifted, may have scrolled,
    /// and the swipe fails as one that may have committed. Upstream's <c>touchSwipe</c>.
    /// </summary>
    private static async Task TouchSwipeAsync(
        ActionContext context,
        Budget budget,
        AppWindow window,
        SwipePath route,
        int drags,
        TimeSpan durationMs,
        double pan,
        Func<SwipePath, Task<SwipePath?>> next
    )
    {
        var page = window.Page;
        var generation = page.Generation;
        var needed = drags * durationMs.TotalMilliseconds;
        var left = (budget.Deadline.Remaining(budget.Clock.GetUtcNow()) - ReleaseMargin).TotalMilliseconds;
        if (needed >= left)
        {
            var shortError = new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"the swipe's drags take {Ms(needed)} ms, but only {Ms(Math.Max(0, Math.Floor(left)))} ms of its timeout remain",
                false
            );
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{shortError.Message}. Nothing was sent.",
                false,
                shortError
            );
        }

        var navigations = page.DocumentNavigations;
        bool Navigated() => !page.IsClosed() && !page.IsCrashed() && page.Generation != generation;
        // Whether the swipe is done with its window: one it took to another document, or closed while its app stays open.
        async Task<bool> FinishedAsync(int sent)
        {
            if (
                page.IsClosed()
                && !page.IsCrashed()
                && await ClosedAloneAsync(page, budget, navigations).ConfigureAwait(false)
            )
            {
                return true;
            }

            if (page.IsClosed() || page.IsCrashed())
            {
                throw new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"the window {(page.IsCrashed() ? "crashed" : "closed")} after the swipe sent {sent} of its {drags} drags",
                    false
                );
            }

            return Navigated();
        }

        async Task WaitForDocumentOrEndAsync()
        {
            if (page.IsClosed() || page.IsCrashed() || page.Generation != generation)
            {
                return;
            }

            var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var document = page.On(PageEvent.Document, () => settled.TrySetResult());
            using var close = page.On(PageEvent.Close, () => settled.TrySetResult());
            using var crash = page.On(PageEvent.Crash, () => settled.TrySetResult());
            var wait = Min(NewDocumentWait, budget.Deadline.Remaining(budget.Clock.GetUtcNow()) - ReleaseMargin);
            await AnswerWithinAsync(settled.Task, wait, budget.Clock).ConfigureAwait(false);
        }

        var current = route;
        var sent = 0;
        while (sent < drags)
        {
            if (sent > 0)
            {
                if (await FinishedAsync(sent).ConfigureAwait(false))
                {
                    return;
                }

                SwipePath? again;
                try
                {
                    again = await next(current).ConfigureAwait(false);
                }
                catch
                {
                    // Revalidation can fail as the previous drag navigates the window, before the page counts the new document.
                    await WaitForDocumentOrEndAsync().ConfigureAwait(false);
                    if (await FinishedAsync(sent).ConfigureAwait(false))
                    {
                        return;
                    }

                    throw;
                }

                // The window can navigate, close, or crash while `next` reads the page for the next drag.
                if (await FinishedAsync(sent).ConfigureAwait(false))
                {
                    return;
                }

                if (again is null)
                {
                    break;
                }

                current = again;
                var remaining = (budget.Deadline.Remaining(budget.Clock.GetUtcNow()) - ReleaseMargin).TotalMilliseconds;
                if (durationMs.TotalMilliseconds >= remaining)
                {
                    var shortText =
                        $"the next takes {Ms(durationMs.TotalMilliseconds)} ms, but only {Ms(Math.Max(0, Math.Floor(remaining)))} ms of its timeout remain";
                    throw new EngineException(
                        EngineErrorCodes.ActionMayHaveCommitted,
                        $"the swipe sent {sent} of its {drags} drags, and {shortText}. Raise the timeout.",
                        false,
                        new EngineException(EngineErrorCodes.OperationTimeout, $"the swipe's {shortText}", false)
                    );
                }
            }

            // The swipe waits for a frame after its last drag instead. A later drag hands back a window that closed or left the
            // swipe's document before its finger went down.
            if (
                !await TouchDragAsync(
                        context,
                        budget,
                        window,
                        current,
                        durationMs: durationMs,
                        waitFrame: false,
                        generation: sent > 0 ? generation : null,
                        pan: pan
                    )
                    .ConfigureAwait(false)
            )
            {
                // The open check can see the window closed a moment before the page counts it closed.
                await WaitForDocumentOrEndAsync().ConfigureAwait(false);
                if (await FinishedAsync(sent).ConfigureAwait(false))
                {
                    return;
                }

                throw new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"the swipe sent {sent} of its {drags} drags, and its window closed before the next",
                    false
                );
            }

            sent++;
        }

        if (await FinishedAsync(sent).ConfigureAwait(false))
        {
            return;
        }

        var frameWait = new Exception("no frame in time");
        var pageEnded = new Exception("the window ended during the post-swipe frame wait");
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var crashWait = page.On(PageEvent.Crash, () => ended.TrySetException(pageEnded));
        using var closeWait = page.On(PageEvent.Close, () => ended.TrySetException(pageEnded));
        _ = ended.Task.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        async Task<bool> RaceAsync()
        {
            var frame = page.EvaluateAsync<JsonElement>(NodeOps.NextFrame);
            // A read the window's end beats still fails later, and nothing awaits it then.
            Ignore(frame);
            var first = await Task.WhenAny(frame, ended.Task).ConfigureAwait(false);
            if (ReferenceEquals(first, frame))
            {
                await frame.ConfigureAwait(false);
                return true;
            }

            await ended.Task.ConfigureAwait(false);
            return true;
        }

        try
        {
            await Time.WithTimeout(
                    RaceAsync(),
                    Max(
                        TimeSpan.FromMilliseconds(1),
                        budget.Deadline.Remaining(budget.Clock.GetUtcNow()) - ReleaseMargin
                    ),
                    () => frameWait
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (await FinishedAsync(sent).ConfigureAwait(false))
            {
                return;
            }

            // The swipe already landed: a blocking dialog or a hidden window slow to draw ends the frame wait, not the step.
            if (ReferenceEquals(cause, frameWait))
            {
                return;
            }

            // The read fails as the swipe takes the window to another document, a moment before the page counts the new one.
            await WaitForDocumentOrEndAsync().ConfigureAwait(false);
            if (await FinishedAsync(sent).ConfigureAwait(false))
            {
                return;
            }

            throw new EngineException(
                EngineErrorCodes.ActionMayHaveCommitted,
                "the swipe went out, and its window did not render the frame after it",
                false,
                cause
            );
        }
    }

    private static string DirectionName(ScrollDirection direction) =>
        direction switch
        {
            ScrollDirection.Up => "up",
            ScrollDirection.Down => "down",
            ScrollDirection.Left => "left",
            _ => "right",
        };

    private static string CauseReason(string message) =>
        message.StartsWith("the element ", StringComparison.Ordinal) ? message["the element ".Length..] : message;

    private static double Round(double value) => Math.Floor(value + 0.5);

    private static double Hypot(double x, double y) => Math.Sqrt((x * x) + (y * y));

    private static Task<bool?> AnswerTaskAsync(Task task)
    {
        return WaitAsync(task);
        static async Task<bool?> WaitAsync(Task task)
        {
            await task.ConfigureAwait(false);
            return true;
        }
    }

    private static async Task AnswerWithinAsync(Task task, TimeSpan timeout, TimeProvider clock) =>
        await Budgets.AnswerWithinAsync(AnswerTaskAsync(task), timeout, clock).ConfigureAwait(false);

    private static double Floor(double value) => Math.Floor(value);

    private static string Ms(double ms) =>
        ms == Math.Floor(ms)
            ? ((long)ms).ToString(CultureInfo.InvariantCulture)
            : ms.ToString("0.####", CultureInfo.InvariantCulture);

    private static void Ignore(Task task) =>
        _ = task.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );

    // --- pointer gestures at a point, which node and point actions share ---

    private static Task ClickAsync(
        Budget budget,
        AppWindow window,
        Point at,
        MouseButton button = MouseButton.Left,
        int clickCount = 1,
        IReadOnlyList<string>? modifiers = null
    ) =>
        ClosingOwnWindowAsync(budget, window, () =>
            WithModifiersAsync(budget, window, modifiers ?? [], () =>
                budget.SendAsync(() => window.Page.Mouse.ClickAsync(at.X, at.Y, button, clickCount))
            )
        );

    private static Task HoverAsync(Budget budget, AppWindow window, Point at) =>
        budget.SendAsync(() => window.Page.Mouse.MoveAsync(at.X, at.Y));

    /// <summary>
    /// Presses at a point and holds for <paramref name="duration"/>, never past the operation's end, and releases whatever happens: a release
    /// that waited for a press longer than its operation would land on whatever control the next action leaves the pointer over.
    /// </summary>
    private static async Task LongPressAsync(Budget budget, AppWindow window, Point at, TimeSpan? duration)
    {
        var wanted = duration ?? LongPressDuration;
        var mouse = window.Page.Mouse;
        await budget.SendAsync(() => mouse.MoveAsync(at.X, at.Y)).ConfigureAwait(false);
        await budget.SendAsync(() => mouse.DownAsync(MouseButton.Left, 1, local: true)).ConfigureAwait(false);
        // The release lands before the operation's bound fires, so a press its budget cuts short is up when the step fails.
        var room = budget.Deadline.Remaining(budget.Clock.GetUtcNow()) - ReleaseMargin;
        var held = Min(wanted, room > TimeSpan.Zero ? room : TimeSpan.Zero);
        try
        {
            await Time.Sleep(held, budget.Clock, budget.Call.Signal).ConfigureAwait(false);
        }
        finally
        {
            await mouse.UpAsync(MouseButton.Left, 1, local: true).ConfigureAwait(false);
        }

        budget.Check();
        if (held < wanted)
        {
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"the press was released after {Math.Round(held.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)}ms of {Math.Round(wanted.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)}ms: the step's timeout ran out",
                false
            );
        }
    }

    /// <summary>
    /// Presses at <paramref name="from"/> and drags to the point <paramref name="target"/> answers once the pointer is down, through a move in
    /// between so drag handlers see motion before the drop, and a second move at the target so an HTML drag drops there; paced over
    /// <paramref name="duration"/> when given.
    /// </summary>
    private static async Task DragAsync(
        Budget budget,
        AppWindow window,
        Point from,
        Func<Task<Point>> target,
        TimeSpan? duration = null
    )
    {
        var mouse = window.Page.Mouse;
        await budget.SendAsync(() => mouse.MoveAsync(from.X, from.Y)).ConfigureAwait(false);
        await budget.SendAsync(() => mouse.DownAsync(MouseButton.Left, 1, local: true)).ConfigureAwait(false);
        try
        {
            var to = await target().ConfigureAwait(false);
            var steps = duration is null
                ? 2
                : Math.Max(2, (int)Math.Floor((duration.Value.TotalMilliseconds / FrameMs) + 0.5));
            for (var step = 1; step <= steps; step++)
            {
                var x = Math.Floor(from.X + ((to.X - from.X) * step / steps) + 0.5);
                var y = Math.Floor(from.Y + ((to.Y - from.Y) * step / steps) + 0.5);
                await budget.SendAsync(() => mouse.MoveAsync(x, y)).ConfigureAwait(false);
                if (duration is not null)
                {
                    await Time.Sleep(duration.Value / steps, budget.Clock, budget.Call.Signal).ConfigureAwait(false);
                }
            }

            // An HTML drag drops only once the target has seen a move after the one that entered it: a release right after the
            // first move over the target ends the drag with no drop.
            await budget.SendAsync(() => mouse.MoveAsync(to.X, to.Y)).ConfigureAwait(false);
        }
        finally
        {
            await mouse.UpAsync(MouseButton.Left, 1, local: true).ConfigureAwait(false);
        }
    }

    /// <summary>The client size, along the swipe's axis, of the container a wheel at <paramref name="at"/> scrolls.</summary>
    private static async Task<double> WheelExtentAsync(AppWindow window, ScrollDirection direction, Point at) =>
        (
            await window
                .Page.EvaluateAsync<ScrollTargetResult>(
                    NodeOps.ScrollTarget,
                    DirectionName(direction),
                    new { x = at.X, y = at.Y },
                    null
                )
                .ConfigureAwait(false)
        )!.Extent;

    /// <summary>
    /// A wheel scroll with the pointer at a point for <paramref name="distance"/> of what scrolls under <paramref name="at"/>, then a frame for the app to render
    /// it. Ignores the action's duration because wheel events have no drag.
    /// </summary>
    private static async Task SwipeAsync(
        Budget budget,
        AppWindow window,
        Point at,
        double extent,
        ScrollDirection direction,
        double distance
    )
    {
        var zoom = await ZoomOfAsync(window).ConfigureAwait(false);
        var distanceInPixels = Math.Max(1, Math.Floor((extent * distance * zoom) + 0.5));
        var (deltaX, deltaY) = direction switch
        {
            ScrollDirection.Down => (0d, distanceInPixels),
            ScrollDirection.Up => (0d, -distanceInPixels),
            ScrollDirection.Right => (distanceInPixels, 0d),
            _ => (-distanceInPixels, 0d),
        };
        await budget.SendAsync(() => window.Page.Mouse.MoveAsync(at.X, at.Y)).ConfigureAwait(false);
        await SendWheelAsync(budget, window, deltaX, deltaY).ConfigureAwait(false);
    }

    /// <summary>
    /// A wheel turn where the pointer is, then a frame. Chromium answers the send once the compositor took the event, and the page gets it
    /// with its next frame. Wait for that frame even in a <c>show: false</c> window that reports visible. A document that reports hidden
    /// might never render a frame, so the send alone is enough there. Upstream's <c>sendWheel</c>.
    /// </summary>
    public static async Task SendWheelAsync(Budget budget, AppWindow window, double deltaX, double deltaY)
    {
        await budget.SendAsync(() => window.Page.Mouse.WheelAsync(deltaX, deltaY)).ConfigureAwait(false);
        await window.Page.EvaluateAsync<JsonElement>(NodeOps.NextFrame).ConfigureAwait(false);
    }

    private static TimeSpan Min(TimeSpan first, TimeSpan second) => first <= second ? first : second;

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first >= second ? first : second;

    private enum PathKind
    {
        File,
        Directory,
        Other,
    }

    /// <summary>One action on one node: the node it waits on, and the budget its input goes through. Upstream's <c>Step</c>.</summary>
    private sealed record Step : WaitTarget
    {
        public Step(ActionContext context, Budget budget, AppWindow window, int backendNodeId)
            : base(context.DevTools, window, backendNodeId, budget.Call, budget.Waits, budget.Clock)
        {
            Context = context;
            Budget = budget;
        }

        public ActionContext Context { get; init; }

        public Budget Budget { get; init; }
    }
}
