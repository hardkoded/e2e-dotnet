// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using E2E.Electron.Cdp;
using E2E.Electron.InPage;
using E2E.Engine;
using E2E.Internal;
using PageFilePayload = E2E.Electron.InPage.FilePayload;

namespace E2E.Electron;

/// <summary>
/// What every action reads beside its window. <paramref name="Screen"/> is the window the operation names (<see cref="OperationContext.Screen"/>), which a
/// ref the action carries is bound in. Upstream's <c>ActionContext</c>.
/// </summary>
internal sealed record ActionContext(DevTools DevTools, Windows Windows, string ProjectRoot, string? Screen = null);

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

    /// <summary>How long before its operation ends a held press is released: time for the release to reach the app.</summary>
    private static readonly TimeSpan ReleaseMargin = TimeSpan.FromMilliseconds(100);

    /// <summary>How long a paced drag (<c>swipeTo</c>) takes by default.</summary>
    private static readonly TimeSpan SwipeToDuration = TimeSpan.FromMilliseconds(300);

    /// <summary>The time between two moves of a paced drag: one frame at 60 Hz.</summary>
    private const double FrameMs = 16;

    /// <summary>The share of a box one wheel scroll covers, by momentum, as the web engine scrolls.</summary>
    private static double WheelShare(Momentum? momentum) =>
        momentum switch
        {
            Momentum.Slow => 0.75,
            Momentum.Fast => 1.5,
            _ => 0.5,
        };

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
                await TapAsync(step, 1, false, tap.Modifiers).ConfigureAwait(false);
                break;
            case LocatorAction.DoubleTap doubleTap:
                await TapAsync(step, 2, false, doubleTap.Modifiers).ConfigureAwait(false);
                break;
            case LocatorAction.SecondaryTap secondaryTap:
                await TapAsync(step, 1, true, secondaryTap.Modifiers).ConfigureAwait(false);
                break;
            case LocatorAction.MultiTap multiTap:
                await TapAsync(step, (int)multiTap.Count, false, multiTap.Modifiers).ConfigureAwait(false);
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
        switch (action)
        {
            case PointerAction.Tap:
                await ClickAsync(budget, window, at).ConfigureAwait(false);
                break;
            case PointerAction.DoubleTap:
                await ClickAsync(budget, window, at, clickCount: 2).ConfigureAwait(false);
                break;
            case PointerAction.SecondaryTap:
                await ClickAsync(budget, window, at, MouseButton.Right).ConfigureAwait(false);
                break;
            case PointerAction.Hover:
                await HoverAsync(budget, window, at).ConfigureAwait(false);
                break;
            case PointerAction.LongPress longPress:
                await LongPressAsync(budget, window, at, longPress.Duration).ConfigureAwait(false);
                break;
            case PointerAction.DragTo dragTo:
                await DragAsync(budget, window, at, () => Task.FromResult(Actionability.Whole(dragTo.Target)))
                    .ConfigureAwait(false);
                break;
            case PointerAction.SwipeTo swipeTo:
                await DragAsync(
                        budget,
                        window,
                        at,
                        () => Task.FromResult(Actionability.Whole(swipeTo.Target)),
                        swipeTo.Duration ?? SwipeToDuration
                    )
                    .ConfigureAwait(false);
                break;
            case PointerAction.Swipe swipe:
                await SwipeAsync(
                        budget,
                        window,
                        at,
                        (await window.Page.EvaluateAsync<Size>(NodeOps.ViewportSize).ConfigureAwait(false))!,
                        swipe.Direction,
                        swipe.Momentum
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
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(action);
        var size = (await window.Page.EvaluateAsync<Size>(NodeOps.ViewportSize).ConfigureAwait(false))!;
        await SwipeAsync(
                budget,
                window,
                Actionability.Whole(new Point(size.Width / 2, size.Height / 2)),
                size,
                action.Direction,
                action.Momentum
            )
            .ConfigureAwait(false);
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
        if (!await context.DevTools.FocusedTakesTextAsync(window.Page).ConfigureAwait(false))
        {
            throw ElectronErrors.NotActionable("nothing that takes text has keyboard focus; tap the field first");
        }

        if (replace)
        {
            await WithModifiersAsync(budget, window, ["ControlOrMeta"], () => keyboard.PressAsync("A"))
                .ConfigureAwait(false);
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
        await WithModifiersAsync(budget, window, chord.Modifiers, () => window.Page.Keyboard.PressAsync(chord.Key))
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Sends <paramref name="input"/> with <paramref name="modifiers"/> held. Each press passes the budget's check on its own: a modifier the
    /// app was slow to take is not followed by the key once the caller stopped waiting. Every modifier that went down comes up, whatever
    /// happens. Upstream's <c>withModifiers</c>.
    /// </summary>
    public static async Task WithModifiersAsync(
        Budget budget,
        AppWindow window,
        IReadOnlyList<string> modifiers,
        Func<Task> input
    )
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(modifiers);
        var keyboard = window.Page.Keyboard;
        List<string> held = [];
        List<string> pinned = [];
        try
        {
            foreach (var modifier in modifiers)
            {
                // One the test already holds (context.keyboard.down('Shift')) stays the test's to release, and is pinned here in case another window closes.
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

            await budget.SendAsync(input).ConfigureAwait(false);
        }
        finally
        {
            foreach (var modifier in pinned)
            {
                keyboard.UnpinModifier(modifier);
            }

            for (var at = held.Count - 1; at >= 0; at--)
            {
                await keyboard.UpAsync(held[at], local: true).ConfigureAwait(false);
            }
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

    private static async Task TapAsync(Step step, int clickCount, bool secondary, IReadOnlyList<KeyModifier>? modifiers)
    {
        var point = await Actionability.ActionablePointAsync(step, true).ConfigureAwait(false);
        await ClickAsync(
                step.Budget,
                step.Window,
                point,
                secondary ? MouseButton.Right : MouseButton.Left,
                clickCount,
                [.. (modifiers ?? []).Select(modifier => modifier.ToString())]
            )
            .ConfigureAwait(false);
    }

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
                devtools.CallOnAsync<InPage.Readiness?>(window.Page, backendNodeId, NodeOps.SetValue, value)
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
        var own = await devtools
            .CallOnAsync<bool?>(window.Page, backendNodeId, NodeOps.ReadChecked)
            .ConfigureAwait(false);
        if (own is not null)
        {
            return own;
        }

        var tree = await window
            .Page.Session.SendAsync("Accessibility.getPartialAXTree", new { backendNodeId, fetchRelatives = false })
            .ConfigureAwait(false);
        var nodes = tree.GetProperty("nodes");
        if (nodes.GetArrayLength() == 0 || !nodes[0].TryGetProperty("properties", out var properties))
        {
            return null;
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

        return null;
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
        catch (Exception cause) when (IsGone(cause))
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
        catch (Exception cause) when (IsGone(cause))
        {
            return null;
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
        var now = await ReadCheckedAsync(control).ConfigureAwait(false);
        if (now is null)
        {
            throw ElectronErrors.NotActionable(
                $"the element has no checked state to {kind}: it is no checkbox, radio, or switch"
            );
        }

        if (now == want)
        {
            return;
        }

        // A click on a checked native radio leaves it checked: only another radio of its group clears it. A custom radio
        // clears if its app says so, which the read after the click finds out.
        if (
            !want
            && await devtools
                .CallOnAsync<bool>(window.Page, control.BackendNodeId, NodeOps.IsNativeRadio)
                .ConfigureAwait(false)
        )
        {
            throw ElectronErrors.NotActionable(
                "uncheck cannot clear a radio button; select another radio in its group"
            );
        }

        // An enabled label still toggles a control marked aria-disabled: the control is waited on to be enabled, as the node clicked is.
        if (control.BackendNodeId != step.BackendNodeId)
        {
            await Actionability.WaitReadyAsync(control, NodeOps.CheckControlEnabled).ConfigureAwait(false);
        }

        await ClickAsync(
                step.Budget,
                window,
                await Actionability.ActionablePointAsync(step, true).ConfigureAwait(false)
            )
            .ConfigureAwait(false);
        // A custom widget can set its state in a later task: the state is polled until the deadline, as the checks before the click are.
        var read = false;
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
                            state = await ReadCheckedAsync(control).ConfigureAwait(false);
                        }
                        catch (Exception cause)
                        {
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

                            var renamed = await CheckedNamedNowAsync(step, control).ConfigureAwait(false);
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

                            if (!read)
                            {
                                if (await LeftCheckedAsync(control).ConfigureAwait(false) != !want)
                                {
                                    return true;
                                }

                                throw ElectronErrors.NotActionable(
                                    $"clicking the element did not {kind} it: {(control.BackendNodeId == step.BackendNodeId ? "it" : "the control its label names")} left the page {(want ? "unchecked" : "checked")}"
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

    private static async Task PressAsync(Step step, LocatorAction.Press action)
    {
        // A key the keyboard cannot send is refused before focus moves.
        var chord = KeyChordOf(action.Key);
        await Actionability.WaitReadyAsync(step, NodeOps.CheckConnected).ConfigureAwait(false);
        // The key goes to what holds focus after the node is focused, as on the web: a node that cannot take focus (a plain div) leaves it where it was.
        await step
            .Budget.SendAsync(() =>
                step.DevTools.CallOnAsync<string>(step.Window.Page, step.BackendNodeId, NodeOps.Focus)
            )
            .ConfigureAwait(false);
        await WithModifiersAsync(step.Budget, step.Window, chord.Modifiers, () =>
                step.Window.Page.Keyboard.PressAsync(chord.Key)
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
        var outcome = await step
            .Budget.SendAsync(() =>
                step.DevTools.CallOnAsync<InPage.Readiness>(
                    step.Window.Page,
                    step.BackendNodeId,
                    NodeOps.SelectOption,
                    option
                )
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
        if (
            !await step
                .DevTools.CallOnAsync<bool>(step.Window.Page, step.BackendNodeId, NodeOps.IsFileInput)
                .ConfigureAwait(false)
        )
        {
            await ChooseFilesAsync(step, count, attach, directory).ConfigureAwait(false);
            return;
        }

        await Actionability.WaitReadyAsync(step, NodeOps.CheckFileInput).ConfigureAwait(false);
        var takes = await step
            .DevTools.CallOnAsync<InPage.Readiness>(step.Window.Page, step.BackendNodeId, NodeOps.TakesFiles, count)
            .ConfigureAwait(false);
        if (!takes!.Ok)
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
            await step.Budget.SendAsync(() => attach(step.BackendNodeId, true)).ConfigureAwait(false);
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

        var folders = await step
            .DevTools.CallOnAsync<bool>(step.Window.Page, backendNodeId, NodeOps.TakesDirectory)
            .ConfigureAwait(false);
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
            await ClickAsync(
                    step.Budget,
                    step.Window,
                    await Actionability.ActionablePointAsync(step, true).ConfigureAwait(false)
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
                await step.Budget.SendAsync(() => attach(backendNodeId, false)).ConfigureAwait(false);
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
        var point = await Actionability.ActionablePointAsync(step, false).ConfigureAwait(false);
        // The layout can change after the wait for actionability read the box.
        var box = await Actionability.ContentBoxAsync(step).ConfigureAwait(false)
            ?? throw ElectronErrors.NotActionable("the element has no box on screen to swipe");
        await SwipeAsync(
                step.Budget,
                step.Window,
                point,
                new Size { Width = box.Width, Height = box.Height },
                action.Direction,
                action.Momentum
            )
            .ConfigureAwait(false);
    }

    // --- pointer gestures at a point, which node and point actions share ---

    private static Task ClickAsync(
        Budget budget,
        AppWindow window,
        Point at,
        MouseButton button = MouseButton.Left,
        int clickCount = 1,
        IReadOnlyList<string>? modifiers = null
    ) =>
        WithModifiersAsync(budget, window, modifiers ?? [], () =>
            window.Page.Mouse.ClickAsync(at.X, at.Y, button, clickCount)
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

    /// <summary>A wheel scroll with the pointer at a point, its distance a share of <paramref name="box"/> by momentum, then a frame for the app to render it.</summary>
    private static async Task SwipeAsync(
        Budget budget,
        AppWindow window,
        Point at,
        Size box,
        ScrollDirection direction,
        Momentum? momentum
    )
    {
        var extent = direction is ScrollDirection.Up or ScrollDirection.Down ? box.Height : box.Width;
        var distance = Math.Max(1, Math.Floor((extent * WheelShare(momentum)) + 0.5));
        var (deltaX, deltaY) = direction switch
        {
            ScrollDirection.Down => (0d, distance),
            ScrollDirection.Up => (0d, -distance),
            ScrollDirection.Right => (distance, 0d),
            _ => (-distance, 0d),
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
