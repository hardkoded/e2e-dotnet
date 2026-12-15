// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using E2E.Bidi.InPage;
using E2E.Engine;
using E2E.Internal;
using WebDriverBiDi;
using WebDriverBiDi.Input;
using WebDriverBiDi.Script;
using PointerAction = E2E.Engine.PointerAction;

namespace E2E.Bidi;

/// <summary>What every action reads beside its tab. Upstream's <c>ActionContext</c>.</summary>
/// <param name="ProjectRoot">The directory a relative path an action names resolves against.</param>
/// <param name="Home">Where another node of the attempt lives, for a drag's target. Upstream's <c>home</c>.</param>
internal sealed record ActionContext(string ProjectRoot, Func<NodeRef, NodeHome> Home);

/// <summary>
/// Actions: one function per kind, each waiting for its node as the kind needs, then sending trusted input through the operation's budget,
/// as <c>@e2e-dev/electron</c>'s actions do. A node action finds the point to act at and makes the gesture a point action makes there.
/// Page-side checks run in the node's own document; points are moved into the tab's viewport through the frames between. Port of
/// upstream's <c>packages/bidi/src/actions.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Actions
{
    /// <summary>How long a long press holds by default. Upstream's <c>LONG_PRESS_MS</c>.</summary>
    private static readonly TimeSpan s_longPress = TimeSpan.FromMilliseconds(800);

    /// <summary>How long before its operation ends a held press is released: time for the release to reach the app. Upstream's <c>RELEASE_MARGIN_MS</c>.</summary>
    private static readonly TimeSpan s_releaseMargin = TimeSpan.FromMilliseconds(100);

    /// <summary>How long a paced drag (<c>swipeTo</c>) takes by default. Upstream's <c>SWIPE_TO_MS</c>.</summary>
    private static readonly TimeSpan s_swipeTo = TimeSpan.FromMilliseconds(300);

    /// <summary>The time between two moves of a paced drag: one frame at 60 Hz. Upstream's <c>FRAME_MS</c>.</summary>
    private const double FrameMs = 16;

    /// <summary>.NET-only: <c>JSON.stringify</c> of a string, which upstream's messages use to quote a key.</summary>
    private static readonly JsonSerializerOptions s_quote = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Performs a locator action on a node. Upstream's <c>performOnNode</c>.</summary>
    public static async Task PerformOnNodeAsync(
        ActionContext context,
        NodeHome home,
        LocatorAction action,
        Budget budget
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(budget);
        var step = new Step(home, budget.Call, budget.Waits, budget.Clock, context, budget);
        var tab = home.Tab;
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
                await HoverAsync(budget, tab, await ActionablePointAsync(step, false).ConfigureAwait(false))
                    .ConfigureAwait(false);
                break;
            case LocatorAction.LongPress longPress:
                await LongPressAsync(
                        budget,
                        tab,
                        await ActionablePointAsync(step, true).ConfigureAwait(false),
                        longPress.Duration
                    )
                    .ConfigureAwait(false);
                break;
            case LocatorAction.Focus:
                await FocusAsync(step).ConfigureAwait(false);
                break;
            case LocatorAction.Blur:
                await WaitReadyAsync(step, NodeOps.CheckConnected).ConfigureAwait(false);
                await budget.SendAsync(() => OpAsync<JsonElement?>(step, NodeOps.Blur)).ConfigureAwait(false);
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
            case LocatorAction.SetInputFilePayloads:
                throw BidiErrors.Unsupported("setInputFilePayloads is not supported; pass file paths to setInputFiles");
            case LocatorAction.DragTo dragTo:
                await DragToAsync(step, dragTo).ConfigureAwait(false);
                break;
            case LocatorAction.Swipe swipe:
                await SwipeNodeAsync(step, swipe).ConfigureAwait(false);
                break;
            case LocatorAction.ScrollTo scrollTo:
                await ScrollToAsync(step, scrollTo).ConfigureAwait(false);
                break;
            default:
                throw BidiErrors.Unsupported($"{action.GetType().Name} is not supported");
        }
    }

    /// <summary>A pointer action at a viewport point of the tab. Upstream's <c>performAtPoint</c>.</summary>
    public static async Task PerformAtPointAsync(Tab tab, Point point, PointerAction action, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(budget);
        var at = Whole(point);
        switch (action)
        {
            case PointerAction.Tap:
                await ClickAsync(budget, tab, at, 1, MouseButton.Left, []).ConfigureAwait(false);
                break;
            case PointerAction.DoubleTap:
                await ClickAsync(budget, tab, at, 2, MouseButton.Left, []).ConfigureAwait(false);
                break;
            case PointerAction.SecondaryTap:
                await ClickAsync(budget, tab, at, 1, MouseButton.Right, []).ConfigureAwait(false);
                break;
            case PointerAction.Hover:
                await HoverAsync(budget, tab, at).ConfigureAwait(false);
                break;
            case PointerAction.LongPress longPress:
                await LongPressAsync(budget, tab, at, longPress.Duration).ConfigureAwait(false);
                break;
            case PointerAction.DragTo dragTo:
                await DragAsync(budget, tab, at, () => Task.FromResult(Whole(dragTo.Target)), null, true)
                    .ConfigureAwait(false);
                break;
            case PointerAction.SwipeTo swipeTo:
                await DragAsync(
                        budget,
                        tab,
                        at,
                        () => Task.FromResult(Whole(swipeTo.Target)),
                        swipeTo.Duration ?? s_swipeTo,
                        true
                    )
                    .ConfigureAwait(false);
                break;
            case PointerAction.Swipe swipe:
            {
                var metrics = (
                    await tab.CallAsync<PageMetrics>("metrics", [], budget.Call.Signal).ConfigureAwait(false)
                )!;
                await SwipeAsync(budget, tab, at, metrics.Width, metrics.Height, swipe.Direction, swipe.Momentum)
                    .ConfigureAwait(false);
                break;
            }
        }
    }

    /// <summary>
    /// A swipe on the tab itself: a wheel where the pointer is, as the web engine sends it, so a scrollable pane under the viewport's centre
    /// does not take a gesture meant for the page. A pointer outside the viewport wheels from its centre. Upstream's <c>swipeTab</c>.
    /// </summary>
    public static async Task SwipeTabAsync(Tab tab, LocatorAction.Swipe action, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(budget);
        var metrics = (await tab.CallAsync<PageMetrics>("metrics", [], budget.Call.Signal).ConfigureAwait(false))!;
        var (x, y) = (tab.Mouse.Position.X, tab.Mouse.Position.Y);
        var inside = x >= 0 && y >= 0 && x < metrics.Width && y < metrics.Height;
        await SwipeAsync(
                budget,
                tab,
                inside ? new Point(x, y) : Whole(new Point(metrics.Width / 2, metrics.Height / 2)),
                metrics.Width,
                metrics.Height,
                action.Direction,
                action.Momentum
            )
            .ConfigureAwait(false);
    }

    /// <summary><c>scrollTo</c> on the tab itself: the document's scrolling, to an edge. Upstream's <c>scrollTabTo</c>.</summary>
    public static async Task ScrollTabToAsync(Tab tab, ScrollEdge edge, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(budget);
        if (tab.RootPageId is null)
        {
            throw BidiErrors.Stale("the page has not been read yet");
        }

        var home = new NodeHome(tab, tab.Context, tab.RootPageId);
        await budget
            .SendAsync(() =>
                tab.OpAsync<ScrollAtEdge>(home, NodeOps.ScrollToEdge, [EdgeName(edge)], budget.Call.Signal)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Types into the focused element, one character at a time: no key goes out once the caller stopped waiting. Upstream's <c>typeText</c>.</summary>
    public static async Task TypeTextAsync(Tab tab, string text, bool replace, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(budget);
        var signal = budget.Call.Signal;
        if (await tab.FocusedAsync<bool?>(NodeOps.TakesText, [], signal).ConfigureAwait(false) != true)
        {
            throw BidiErrors.NotActionable("nothing that takes text has keyboard focus; tap the field first");
        }

        if (replace)
        {
            // Selected in the page rather than with a shortcut, which a browser driven this way does not run on every platform.
            // Focus that left between the check and here would send the Delete to whatever holds it now.
            if (
                await budget
                    .SendAsync(() => tab.FocusedAsync<bool?>(NodeOps.SelectAll, [], signal))
                    .ConfigureAwait(false) != true
            )
            {
                throw BidiErrors.LostFocus();
            }

            await budget.SendAsync(() => tab.Keyboard.PressAsync("Delete", signal)).ConfigureAwait(false);
        }

        await TypeKeysAsync(tab, text, TimeSpan.Zero, budget).ConfigureAwait(false);
    }

    /// <summary>Presses a key in the tab, wherever focus is. Upstream's <c>pressKey</c>.</summary>
    public static async Task PressKeyAsync(Tab tab, string key, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(budget);
        var chord = KeyChordOf(key);
        await WithModifiersAsync(budget, tab, chord.Modifiers, () =>
                tab.Keyboard.PressAsync(chord.Key, budget.Call.Signal)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Types text into whatever holds focus, key by key, <paramref name="delay"/> apart. Upstream's <c>typeKeys</c>.</summary>
    private static async Task TypeKeysAsync(Tab tab, string text, TimeSpan delay, Budget budget)
    {
        var signal = budget.Call.Signal;
        if (delay <= TimeSpan.Zero)
        {
            await budget.SendAsync(() => tab.Keyboard.TypeAsync(text, signal)).ConfigureAwait(false);
            return;
        }

        var first = true;
        foreach (var character in text.EnumerateRunes())
        {
            if (!first)
            {
                await Time.Sleep(delay, budget.Clock, signal).ConfigureAwait(false);
            }

            first = false;
            var typed = character.ToString();
            await budget.SendAsync(() => tab.Keyboard.TypeAsync(typed, signal)).ConfigureAwait(false);
        }
    }

    // --- waits ---

    /// <summary>Runs one node operation on a node of a wait's tab. Upstream's <c>op</c>.</summary>
    private static Task<T?> OpAsync<T>(WaitTarget target, string name, params object?[] args) =>
        target.Home.Tab.OpAsync<T>(target.Home, name, args, target.Call.Signal);

    /// <summary>
    /// Runs a wait's own page call, such as a scroll, only while the wait runs: until its deadline passes or its call is cancelled. A page
    /// call that waited for the page library's install past that is never sent, and answers <c>Ended</c>, which the wait reads as its time
    /// running out. Upstream's <c>whileWaiting</c>.
    /// </summary>
    private static async Task<(bool Ended, T? Value)> WhileWaitingAsync<T>(WaitTarget target, Func<Task<T?>> send)
    {
        try
        {
            var value = await InputWindows
                .WithInputWindow(
                    InputWindows.ClosingWindow(() =>
                        !target.Deadline.Expired(target.Clock.GetUtcNow())
                        && !target.Call.Signal.IsCancellationRequested
                    ),
                    send
                )
                .ConfigureAwait(false);
            return (false, value);
        }
        catch (WaitEndedException)
        {
            return (true, default);
        }
    }

    /// <summary>Waits until a page-side check passes, for actions that need no point. Gives up with the check's last reason at the deadline. Upstream's <c>waitReady</c>.</summary>
    private static async Task WaitReadyAsync(WaitTarget target, string check, params object?[] args)
    {
        var reason = "";
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = target.Deadline,
                    Clock = target.Clock,
                    Token = target.Call.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        var state = (await OpAsync<InPage.Readiness>(target, check, args).ConfigureAwait(false))!;
                        if (state.Ok)
                        {
                            return true;
                        }

                        if (state.Final == true)
                        {
                            throw BidiErrors.NotActionable($"the element cannot take the action: {state.Reason}");
                        }

                        reason = state.Reason ?? "";
                        return false;
                    },
                    OnTimeout = _ => BidiErrors.NotActionable($"the element cannot take the action: {reason}"),
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Waits until the node can take a pointer action, then returns the point to send it to, in the tab's viewport: in the document, enabled
    /// when <paramref name="enabled"/> asks, scrolled into view, laid out with a box that holds still for a frame, still enabled then, and
    /// the topmost thing at its centre (or a label for it). Upstream's <c>actionablePoint</c>.
    /// </summary>
    private static async Task<Point> ActionablePointAsync(WaitTarget target, bool enabled)
    {
        var reason = "it never became actionable";
        Point? point = null;
        var covered = false;
        var tab = target.Home.Tab;
        var signal = target.Call.Signal;

        bool Over() => target.Deadline.Expired(target.Clock.GetUtcNow()) || signal.IsCancellationRequested;

        async Task<(Point? Found, string? Reason)> ProbeAsync()
        {
            var state = (await OpAsync<InPage.Readiness>(target, NodeOps.CheckEnabled, enabled).ConfigureAwait(false))!;
            if (!state.Ok)
            {
                return (null, state.Reason);
            }

            // A reply that came after the wait gave up sends no scroll: the operation has ended, and nothing more may reach the app.
            if (Over())
            {
                return (null, reason);
            }

            // After a read where something covered the element, it is scrolled to the centre, clear of sticky chrome at an edge. The scroll
            // may wait for the page library's install first, and goes out only while the wait still runs.
            var recenter = covered;
            covered = false;
            var scrolled = await WhileWaitingAsync<JsonElement?>(target, () =>
                    recenter
                        ? OpAsync<JsonElement?>(target, NodeOps.ScrollIntoView)
                        : OpAsync<JsonElement?>(target, NodeOps.ScrollIntoViewIfNeeded, true)
                )
                .ConfigureAwait(false);
            if (scrolled.Ended || Over())
            {
                return (null, reason);
            }

            // The read waits up to two frames: one that would end past the wait's deadline leaves it to report what it waited for.
            var settled = await Budgets
                .AnswerOrAsync<StableBoxResult?>(
                    OpAsync<StableBoxResult>(target, NodeOps.StableBox),
                    target.Deadline.Remaining(target.Clock.GetUtcNow()),
                    null
                )
                .ConfigureAwait(false);
            if (settled is null || signal.IsCancellationRequested)
            {
                return (null, reason);
            }

            if (settled.Box is not { } box)
            {
                return (null, "it has no box on screen (hidden, or empty)");
            }

            if (settled.Moving)
            {
                return (null, "it is still moving");
            }

            // Checked again once the box holds still: an app can disable or block the element as it scrolls in or settles.
            var settledState = (
                await OpAsync<InPage.Readiness>(target, NodeOps.CheckEnabled, enabled).ConfigureAwait(false)
            )!;
            if (!settledState.Ok)
            {
                return (null, settledState.Reason);
            }

            // Measure the element's own document viewport so oversized or partially scrolled elements inside an iframe clip to the frame's visible area.
            var metrics = (
                await PageLib
                    .PageCallAsync<PageMetrics>(tab.Driver, target.Home.Context, "metrics", [], signal)
                    .ConfigureAwait(false)
            )!;
            var shown = Clip(box, metrics.Width, metrics.Height);
            if (shown is null)
            {
                return (null, "it is outside the viewport");
            }

            var centre = Whole(new Point(shown.X + (shown.Width / 2), shown.Y + (shown.Height / 2)));
            var hit = (
                await OpAsync<InPage.Readiness>(target, NodeOps.HitTest, centre.X, centre.Y).ConfigureAwait(false)
            )!;
            covered = !hit.Ok;
            if (!hit.Ok)
            {
                return (null, hit.Reason);
            }

            var offset = await tab.OffsetOfAsync(target.Home.Context, (centre.X, centre.Y), signal)
                .ConfigureAwait(false);
            if (offset is null)
            {
                throw BidiErrors.Stale("the frame the element is in went away");
            }

            if (!offset.Hit)
            {
                covered = true;
                return (null, "the frame it is in is hidden, or something covers the frame there");
            }

            return (Whole(new Point(centre.X + offset.X, centre.Y + offset.Y)), null);
        }

        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = target.Deadline,
                    Clock = target.Clock,
                    Token = signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        var (found, why) = await ProbeAsync().ConfigureAwait(false);
                        if (found is null)
                        {
                            reason = why ?? "";
                            return false;
                        }

                        point = found;
                        return true;
                    },
                    OnTimeout = _ => BidiErrors.NotActionable($"the element cannot take the action: {reason}"),
                }
            )
            .ConfigureAwait(false);
        return point ?? throw BidiErrors.NotActionable($"the element cannot take the action: {reason}");
    }

    /// <summary>Rounds a point to whole CSS pixels. Upstream's <c>whole</c>.</summary>
    private static Point Whole(Point point) => new(Input.Round(point.X), Input.Round(point.Y));

    /// <summary>The part of a box inside a viewport of the given size, or null when none of it is. Upstream's <c>clip</c>.</summary>
    private static NodeBox? Clip(NodeBox box, double width, double height)
    {
        var left = Math.Max(0, box.X);
        var top = Math.Max(0, box.Y);
        var right = Math.Min(width, box.X + box.Width);
        var bottom = Math.Min(height, box.Y + box.Height);
        return right > left && bottom > top
            ? new NodeBox
            {
                X = left,
                Y = top,
                Width = right - left,
                Height = bottom - top,
            }
            : null;
    }

    // --- node actions ---

    private static async Task TapAsync(Step step, int clickCount, bool secondary, IReadOnlyList<KeyModifier>? modifiers)
    {
        var point = await ActionablePointAsync(step, true).ConfigureAwait(false);
        await ClickAsync(
                step.Budget,
                step.Home.Tab,
                point,
                clickCount,
                secondary ? MouseButton.Right : MouseButton.Left,
                [.. (modifiers ?? []).Select(modifier => modifier.ToString())]
            )
            .ConfigureAwait(false);
    }

    private static async Task FocusAsync(Step step)
    {
        await WaitReadyAsync(step, NodeOps.CheckConnected).ConfigureAwait(false);
        if (await step.Budget.SendAsync(() => OpAsync<string>(step, NodeOps.Focus)).ConfigureAwait(false) == "moved")
        {
            throw BidiErrors.LostFocus();
        }
    }

    /// <summary>
    /// Scrolls the element into view once it lays out a box, as Playwright does: one of no size counts, and it is scrolled once. Waiting for
    /// a box with an area instead scrolled again whenever the first scroll made the page grow, such as a lazy loader that fills the element
    /// when it comes into view.
    /// </summary>
    private static async Task ScrollIntoViewAsync(Step step)
    {
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = step.Deadline,
                    Clock = step.Clock,
                    Token = step.Call.Signal,
                    Negated = false,
                    // A poll's scroll may wait for the page library's install first, and goes out only while the wait still runs.
                    Evaluate = async () =>
                        (
                            await WhileWaitingAsync<bool?>(step, () =>
                                    OpAsync<bool?>(step, NodeOps.ScrollIntoViewIfNeeded)
                                )
                                .ConfigureAwait(false)
                        )
                            is { Ended: false, Value: true },
                    OnTimeout = _ =>
                        BidiErrors.NotActionable(
                            "the element cannot be scrolled into view: it lays out no box (display: none, or not in the page)"
                        ),
                }
            )
            .ConfigureAwait(false);
    }

    private static async Task FillAsync(Step step, string value)
    {
        var (budget, home) = (step.Budget, step.Home);
        await WaitReadyAsync(step, NodeOps.CheckEditable).ConfigureAwait(false);

        // A date, time, color, or range input takes no typed text: its value is set, as a browser's own picker does.
        var set = await budget
            .SendAsync(() => OpAsync<InPage.Readiness>(step, NodeOps.SetValue, value))
            .ConfigureAwait(false);
        if (set is not null)
        {
            if (!set.Ok)
            {
                throw BidiErrors.NotActionable(set.Reason ?? "");
            }

            return;
        }

        // The app's focus handler can hand focus on; text goes only to the node that still holds it.
        if (await budget.SendAsync(() => OpAsync<bool?>(step, NodeOps.SelectContents)).ConfigureAwait(false) != true)
        {
            throw BidiErrors.LostFocus();
        }

        // The selection is replaced by the text inserted, with input events and no key events, as a paste does; pressSequentially types keys.
        if (await budget.SendAsync(() => OpAsync<bool?>(step, NodeOps.InsertText, value)).ConfigureAwait(false) == true)
        {
            return;
        }

        // A browser that refuses the insertion gets the keys typed; an empty value is a Delete key.
        if (value == "")
        {
            await budget
                .SendAsync(() => home.Tab.Keyboard.PressAsync("Delete", step.Call.Signal))
                .ConfigureAwait(false);
        }
        else
        {
            await budget.SendAsync(() => home.Tab.Keyboard.TypeAsync(value, step.Call.Signal)).ConfigureAwait(false);
        }
    }

    private static async Task SetCheckedAsync(Step step, bool want)
    {
        var kind = want ? "check" : "uncheck";
        var now = await OpAsync<bool?>(step, NodeOps.ReadChecked).ConfigureAwait(false);
        if (now is null)
        {
            throw BidiErrors.NotActionable(
                $"Not a checkbox or radio button: the element has no checked state to {kind}"
            );
        }

        if (now == want)
        {
            return;
        }

        if (!want && await OpAsync<bool?>(step, NodeOps.IsNativeRadio).ConfigureAwait(false) == true)
        {
            throw BidiErrors.NotActionable("uncheck cannot clear a radio button; select another radio in its group");
        }

        await ClickAsync(
                step.Budget,
                step.Home.Tab,
                await ActionablePointAsync(step, true).ConfigureAwait(false),
                1,
                MouseButton.Left,
                []
            )
            .ConfigureAwait(false);
        var read = false;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = step.Deadline,
                    Clock = step.Clock,
                    Token = step.Call.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        bool? state;
                        try
                        {
                            state = await OpAsync<bool?>(step, NodeOps.ReadChecked).ConfigureAwait(false);
                        }
#pragma warning disable CA1031 // Upstream reads any failure: only a node that is gone is told apart.
                        catch (Exception cause)
                            when (!read && cause is not OperationCanceledException && BidiErrors.IsGone(cause))
#pragma warning restore CA1031
                        {
                            // The control left the page before its state was read: a todo list removes a row once its box is checked, but an
                            // app can also cancel the click and render an unchecked copy. A native box is read as it left the page; a custom
                            // control, whose state no detached node keeps, is taken to have done its work, as the Electron engine does.
                            if (await LeftCheckedAsync(step).ConfigureAwait(false) != !want)
                            {
                                return true;
                            }

                            throw BidiErrors.NotActionable(
                                $"clicking the element did not {kind} it: it left the page {(want ? "unchecked" : "checked")}"
                            );
                        }

                        read = true;
                        return state == want;
                    },
                    OnTimeout = _ => BidiErrors.NotActionable($"clicking the element did not {kind} it"),
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The checked state a native checkbox or radio had when it left the page, or null when the node is no such input or the page no longer
    /// holds it. Read from the page's registry directly: a node op refuses a detached node. Upstream's <c>leftChecked</c>.
    /// </summary>
    private static async Task<bool?> LeftCheckedAsync(Step step)
    {
        var parameters = new CallFunctionCommandParameters(
            "(id, key) => { const found = globalThis[Symbol.for(key)]?.get(id)?.deref(); return found instanceof HTMLInputElement && (found.type === 'checkbox' || found.type === 'radio') ? found.checked : null; }",
            new ContextTarget(step.Home.Context),
            false
        )
        {
            ResultOwnership = ResultOwnership.None,
        };
        parameters.Arguments.Add(LocalValue.String(step.Home.PageId));
        parameters.Arguments.Add(LocalValue.String(ReadNode.RegistryKey));
        EvaluateResult? answer;
        try
        {
            answer = await step
                .Home.Tab.Driver.Script.CallFunctionAsync(parameters, null, step.Call.Signal)
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream reads any failure: only a node that is gone is told apart.
        catch (Exception cause) when (cause is not OperationCanceledException && BidiErrors.IsGone(cause))
#pragma warning restore CA1031
        {
            answer = null;
        }

        // A probe that threw proves nothing about the box; the click already ran, so it is not tried again.
        if (answer is EvaluateResultException failed)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"the element left the page and its checked state could not be read: {failed.ExceptionDetails.Text}",
                false
            );
        }

        return answer is EvaluateResultSuccess { Result: BooleanRemoteValue { Value: var value } } ? value : null;
    }

    private static async Task PressAsync(Step step, LocatorAction.Press action)
    {
        var chord = KeyChordOf(action.Key);
        await WaitReadyAsync(step, NodeOps.CheckConnected).ConfigureAwait(false);
        await step.Budget.SendAsync(() => OpAsync<string>(step, NodeOps.Focus)).ConfigureAwait(false);
        await WithModifiersAsync(step.Budget, step.Home.Tab, chord.Modifiers, () =>
                step.Home.Tab.Keyboard.PressAsync(chord.Key, step.Call.Signal)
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
        await WaitReadyAsync(step, NodeOps.CheckSelect, option).ConfigureAwait(false);
        var outcome = (
            await step
                .Budget.SendAsync(() => OpAsync<InPage.Readiness>(step, NodeOps.SelectOption, option))
                .ConfigureAwait(false)
        )!;
        if (!outcome.Ok)
        {
            throw BidiErrors.NotActionable(outcome.Reason ?? "");
        }
    }

    /// <summary>
    /// Files for a file input, through the protocol's <c>input.setFiles</c>; for a control that opens a file chooser (a button over a hidden
    /// input), the control is tapped and the files go to the input the chooser was opened for.
    /// </summary>
    private static async Task SetInputFilesAsync(Step step, LocatorAction.SetInputFiles action)
    {
        var files = action.Paths.Select(file => Path.GetFullPath(file, step.Context.ProjectRoot)).ToList();

        // The protocol attaches a directory as a file named after it: only regular files go out.
        foreach (var file in files)
        {
            switch (KindOf(file))
            {
                case null:
                    throw new TestException("INVALID_ARGUMENT", $"setInputFiles: no file at {file}");
                case PathKind.Directory:
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        $"setInputFiles: {file} is a directory; pass the files themselves"
                    );
                case PathKind.Other:
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        $"setInputFiles: {file} is not a regular file; pass the files themselves"
                    );
            }
        }

        if (await OpAsync<bool?>(step, NodeOps.IsFileInput).ConfigureAwait(false) != true)
        {
            await ChooseFilesAsync(step, files).ConfigureAwait(false);
            return;
        }

        await WaitReadyAsync(step, NodeOps.CheckFileInput).ConfigureAwait(false);
        var takes = (await OpAsync<InPage.Readiness>(step, NodeOps.TakesFiles, files.Count).ConfigureAwait(false))!;
        if (!takes.Ok)
        {
            throw new TestException("INVALID_ARGUMENT", $"setInputFiles: {takes.Reason}");
        }

        if (files.Count == 0)
        {
            await step.Budget.SendAsync(() => OpAsync<JsonElement?>(step, NodeOps.ClearFiles)).ConfigureAwait(false);
            return;
        }

        var element = await SharedReferenceAsync(step).ConfigureAwait(false);
        await step
            .Budget.SendAsync(() =>
                SetFilesAsync(step.Home.Tab.Driver, step.Home.Context, element, files, step.Call.Signal)
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// What is at a path to upload, or null when nothing is. A path the file system refuses to read (too long, a link loop, no permission)
    /// is the test's argument to fix, as a missing file is. Upstream's <c>statOf</c>.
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
    /// Taps a control and sets <paramref name="files"/> on the file input whose chooser the tap opened, reported as
    /// <c>input.fileDialogOpened</c> (the session dismisses the dialog itself). <c>ACTION_FAILED</c> when no chooser opens before the
    /// deadline. Upstream's <c>chooseFiles</c>.
    /// </summary>
    private static async Task ChooseFilesAsync(Step step, IReadOnlyList<string> files)
    {
        var tab = step.Home.Tab;
        var chooser = new TaskCompletionSource<FileDialogOpenedEventArgs>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var observer = tab.Driver.Input.OnFileDialogOpened.AddObserver(info =>
        {
            if (info.BrowsingContextId == step.Home.Context || info.BrowsingContextId == tab.Context)
            {
                chooser.TrySetResult(info);
            }
        });
        try
        {
            var point = await ActionablePointAsync(step, true).ConfigureAwait(false);
            await ClickAsync(step.Budget, tab, point, 1, MouseButton.Left, []).ConfigureAwait(false);
            var wait = step.Deadline.Remaining(step.Clock.GetUtcNow());
            wait = wait < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : wait;
            var info = await Time.WithTimeout(chooser.Task, wait, () =>
                    new TestException(
                        "ACTION_FAILED",
                        $"the control opened no file chooser within {(long)wait.TotalMilliseconds}ms of the tap"
                    )
                )
                .ConfigureAwait(false);
            if (info.Element is null)
            {
                throw BidiErrors.Unsupported(
                    "the file chooser the control opened names no file input to take the files"
                );
            }

            var element = new SharedReference(info.Element.SharedId);
            await step
                .Budget.SendAsync(() =>
                    SetFilesAsync(tab.Driver, info.BrowsingContextId, element, files, step.Call.Signal)
                )
                .ConfigureAwait(false);
        }
        finally
        {
            observer.Unobserve();
        }
    }

    private static async Task SetFilesAsync(
        BiDiDriver driver,
        string context,
        SharedReference element,
        IReadOnlyList<string> files,
        CancellationToken cancellationToken
    )
    {
        var parameters = new SetFilesCommandParameters(context, element);
        foreach (var file in files)
        {
            parameters.Files.Add(file);
        }

        await driver.Input.SetFilesAsync(parameters, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The protocol's reference to the node's element, which only commands that take an element (<c>input.setFiles</c>) need: the page hands
    /// the element back from its registry, and the browser names it. Upstream's <c>sharedReference</c>.
    /// </summary>
    private static async Task<SharedReference> SharedReferenceAsync(Step step)
    {
        var parameters = new CallFunctionCommandParameters(
            "(id, key) => { const found = globalThis[Symbol.for(key)]?.get(id)?.deref(); if (found === undefined || !found.isConnected) throw new Error('Node is detached: it is no longer in the document'); return found; }",
            new ContextTarget(step.Home.Context),
            false
        )
        {
            ResultOwnership = ResultOwnership.None,
            SerializationOptions = new SerializationOptions { MaxDomDepth = 0 },
        };
        parameters.Arguments.Add(LocalValue.String(step.Home.PageId));
        parameters.Arguments.Add(LocalValue.String(ReadNode.RegistryKey));
        var answer = await step
            .Home.Tab.Driver.Script.CallFunctionAsync(parameters, null, step.Call.Signal)
            .ConfigureAwait(false);
        if (answer is EvaluateResultException failed)
        {
            throw new PageCallException(failed.ExceptionDetails.Text);
        }

        return answer is EvaluateResultSuccess { Result: NodeRemoteValue { SharedId: { } shared } }
            ? new SharedReference(shared)
            : throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the browser gave the element no shared id",
                false
            );
    }

    private static async Task DragToAsync(Step step, LocatorAction.DragTo action)
    {
        var target = step.Context.Home(action.Target);

        // The drag runs on the source tab's mouse: a point measured in another tab's viewport would drop somewhere else.
        if (target.Tab != step.Home.Tab)
        {
            throw BidiErrors.NotActionable("the drop target is in another tab than the element dragged");
        }

        await DragAsync(
                step.Budget,
                step.Home.Tab,
                await ActionablePointAsync(step, true).ConfigureAwait(false),
                async () =>
                {
                    try
                    {
                        return await ActionablePointAsync(step with { Home = target }, false).ConfigureAwait(false);
                    }
                    catch (EngineException cause) when (cause.Code == EngineErrorCodes.NotActionable)
                    {
                        var said = cause.Message.StartsWith("the element ", StringComparison.Ordinal)
                            ? cause.Message["the element ".Length..]
                            : cause.Message;
                        throw new EngineException(
                            EngineErrorCodes.ActionMayHaveCommitted,
                            $"the drop target {said}, and the source was already pressed",
                            false,
                            cause
                        );
                    }
                },
                null,
                true
            )
            .ConfigureAwait(false);
    }

    private static async Task SwipeNodeAsync(Step step, LocatorAction.Swipe action)
    {
        var point = await ActionablePointAsync(step, false).ConfigureAwait(false);
        var box = await OpAsync<NodeBox>(step, NodeOps.Box).ConfigureAwait(false)
            ?? throw BidiErrors.NotActionable("the element has no box on screen to swipe");
        await SwipeAsync(step.Budget, step.Home.Tab, point, box.Width, box.Height, action.Direction, action.Momentum)
            .ConfigureAwait(false);
    }

    /// <summary>Scrolls the node's container to an edge, then waits for it to stay there, as content that loads on reaching the edge may move it.</summary>
    private static async Task ScrollToAsync(Step step, LocatorAction.ScrollTo action)
    {
        var edge = EdgeName(action.Edge);
        await WaitReadyAsync(step, NodeOps.CheckConnected).ConfigureAwait(false);
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = step.Deadline,
                    Clock = step.Clock,
                    Token = step.Call.Signal,
                    Negated = false,
                    Evaluate = async () =>
                        (
                            await step
                                .Budget.SendAsync(() => OpAsync<ScrollAtEdge>(step, NodeOps.ScrollToEdge, edge))
                                .ConfigureAwait(false)
                        )!.AtEdge,
                    OnTimeout = _ => new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        $"the container did not stay at its {edge} edge",
                        false
                    ),
                }
            )
            .ConfigureAwait(false);
    }

    // --- pointer gestures at a point, which node and point actions share ---

    private static async Task ClickAsync(
        Budget budget,
        Tab tab,
        Point at,
        int clickCount,
        MouseButton button,
        IReadOnlyList<string> modifiers
    ) =>
        await WithModifiersAsync(budget, tab, modifiers, () =>
                tab.Mouse.ClickAsync(at.X, at.Y, button, clickCount, budget.Call.Signal)
            )
            .ConfigureAwait(false);

    private static async Task HoverAsync(Budget budget, Tab tab, Point at) =>
        await budget.SendAsync(() => tab.Mouse.MoveAsync(at.X, at.Y, null, budget.Call.Signal)).ConfigureAwait(false);

    /// <summary>Presses at a point and holds for <paramref name="duration"/>, never past the operation's end, and releases whatever happens. Upstream's <c>longPress</c>.</summary>
    private static async Task LongPressAsync(Budget budget, Tab tab, Point at, TimeSpan? duration)
    {
        var wanted = duration ?? s_longPress;
        var signal = budget.Call.Signal;
        await budget.SendAsync(() => tab.Mouse.MoveAsync(at.X, at.Y, null, signal)).ConfigureAwait(false);
        await budget.SendAsync(() => tab.Mouse.DownAsync(MouseButton.Left, signal)).ConfigureAwait(false);
        var room = budget.Deadline.Remaining(budget.Clock.GetUtcNow()) - s_releaseMargin;
        var left = room > TimeSpan.Zero ? room : TimeSpan.Zero;
        var held = wanted < left ? wanted : left;
        try
        {
            await Time.Sleep(held, budget.Clock, signal).ConfigureAwait(false);
        }
        finally
        {
            await tab.Mouse.UpAsync().ConfigureAwait(false);
        }

        budget.Check();
        if (held < wanted)
        {
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"the press was released after {Input.Round(held.TotalMilliseconds)}ms of {Input.Round(wanted.TotalMilliseconds)}ms: the step's timeout ran out"
                ),
                false
            );
        }
    }

    /// <summary>
    /// Presses at <paramref name="from"/> and drags to the point <paramref name="target"/> answers once the pointer is down, through a move in
    /// between so drag handlers see motion before the drop. With <paramref name="html"/>, a drag that starts on a <c>draggable</c> element is
    /// an HTML drag instead: the page fires its drag events, since the protocol's pointer input starts no HTML drag in Chromium, nor in
    /// Firefox for a paced swipe. Those events are not trusted, so an app that checks <c>isTrusted</c> on them ignores the drop. Upstream's
    /// <c>drag</c>.
    /// </summary>
    private static async Task DragAsync(
        Budget budget,
        Tab tab,
        Point from,
        Func<Task<Point>> target,
        TimeSpan? duration,
        bool html
    )
    {
        var (mouse, signal) = (tab.Mouse, budget.Call.Signal);
        await budget.SendAsync(() => mouse.MoveAsync(from.X, from.Y, null, signal)).ConfigureAwait(false);
        if (html)
        {
            var to = await target().ConfigureAwait(false);
            var dragged = await budget
                .SendAsync(() => tab.CallAsync<string>("htmlDrag", [from.X, from.Y, to.X, to.Y], signal))
                .ConfigureAwait(false);
            if (dragged is "dropped" or "refused")
            {
                await budget.SendAsync(() => mouse.MoveAsync(to.X, to.Y, null, signal)).ConfigureAwait(false);
                return;
            }

            // An app that cancels `dragstart` follows the pointer itself (a sortable list), so the drag is the pointer's. The pointer's own
            // drag fires `dragstart` once more, which the app cancels again.
        }

        await budget.SendAsync(() => mouse.DownAsync(MouseButton.Left, signal)).ConfigureAwait(false);
        try
        {
            // Measured again: an app may rearrange on the press (a list lifting the item).
            var to = await target().ConfigureAwait(false);
            var steps = duration is null
                ? 2
                : (int)Math.Max(2, Input.Round(duration.Value.TotalMilliseconds / FrameMs));
            for (var index = 1; index <= steps; index += 1)
            {
                var at = index;
                await budget
                    .SendAsync(() =>
                        mouse.MoveAsync(
                            from.X + ((to.X - from.X) * at / steps),
                            from.Y + ((to.Y - from.Y) * at / steps),
                            null,
                            signal
                        )
                    )
                    .ConfigureAwait(false);
                if (duration is { } paced)
                {
                    await Time.Sleep(paced / steps, budget.Clock, signal).ConfigureAwait(false);
                }
            }

            await budget.SendAsync(() => mouse.MoveAsync(to.X, to.Y, null, signal)).ConfigureAwait(false);
        }
        finally
        {
            await mouse.UpAsync().ConfigureAwait(false);
        }
    }

    /// <summary>A wheel scroll with the pointer at a point, its distance a share of the box by momentum, then a frame for the app to render it. Upstream's <c>swipe</c>.</summary>
    private static async Task SwipeAsync(
        Budget budget,
        Tab tab,
        Point at,
        double width,
        double height,
        ScrollDirection direction,
        Momentum? momentum
    )
    {
        var signal = budget.Call.Signal;
        var extent = direction is ScrollDirection.Up or ScrollDirection.Down ? height : width;
        var share = momentum switch
        {
            Momentum.Slow => 0.75,
            Momentum.Fast => 1.5,
            _ => 0.5,
        };
        var distance = Math.Max(1, Input.Round(extent * share));
        var (deltaX, deltaY) = direction switch
        {
            ScrollDirection.Down => (0d, distance),
            ScrollDirection.Up => (0d, -distance),
            ScrollDirection.Right => (distance, 0d),
            _ => (-distance, 0d),
        };
        await tab.SyncWheelFrameAsync(budget).ConfigureAwait(false);
        await budget.SendAsync(() => tab.Mouse.MoveAsync(at.X, at.Y, null, signal)).ConfigureAwait(false);
        await budget.SendAsync(() => tab.Mouse.WheelAsync(deltaX, deltaY, signal)).ConfigureAwait(false);
        try
        {
            await tab.CallAsync<JsonElement?>("nextFrame", [], signal).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure: the frame is a courtesy to the app.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // A page that cannot say it rendered has still been scrolled.
        }
    }

    /// <summary>
    /// Sends <paramref name="input"/> with <paramref name="modifiers"/> held. Every modifier that went down comes up, whatever happens; one
    /// the test already holds stays the test's. Upstream's <c>withModifiers</c>.
    /// </summary>
    private static async Task WithModifiersAsync(
        Budget budget,
        Tab tab,
        IReadOnlyList<string> modifiers,
        Func<Task> input
    )
    {
        var keyboard = tab.Keyboard;
        List<string> held = [];
        try
        {
            foreach (var modifier in modifiers)
            {
                if (keyboard.Holds(modifier))
                {
                    continue;
                }

                await budget
                    .SendAsync(() =>
                    {
                        held.Add(modifier);
                        return keyboard.DownAsync(modifier, budget.Call.Signal);
                    })
                    .ConfigureAwait(false);
            }

            await budget.SendAsync(input).ConfigureAwait(false);
        }
        finally
        {
            for (var index = held.Count - 1; index >= 0; index -= 1)
            {
                try
                {
                    await keyboard.UpAsync(held[index]).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Upstream's catch takes any failure: every modifier that went down gets its release.
                catch (Exception)
#pragma warning restore CA1031
                {
                    // The next modifier is released all the same.
                }
            }
        }
    }

    /// <summary>A key as the keyboard presses it: the key and the modifiers held with it. Upstream's <c>keyChord</c>.</summary>
    private static KeyChord KeyChordOf(string key) =>
        Input.ParseChord(key) ?? throw BidiErrors.Unsupported($"Unknown key: {JsonSerializer.Serialize(key, s_quote)}");

    /// <summary>An edge as the page library names it. .NET-only: upstream's edge is the string itself.</summary>
    private static string EdgeName(ScrollEdge edge) =>
        edge switch
        {
            ScrollEdge.Top => "top",
            ScrollEdge.Bottom => "bottom",
            ScrollEdge.Left => "left",
            _ => "right",
        };

    private enum PathKind
    {
        File,
        Directory,
        Other,
    }

    /// <summary>One node an action waits on: where it is, and the deadline the wait gives up at. Upstream's <c>WaitTarget</c>.</summary>
    private record WaitTarget(NodeHome Home, OperationContext Call, Deadline Deadline, TimeProvider Clock);

    /// <summary>One action on one node: the node it waits on, and the budget its input goes through. Upstream's <c>Step</c>.</summary>
    private sealed record Step(
        NodeHome Home,
        OperationContext Call,
        Deadline Deadline,
        TimeProvider Clock,
        ActionContext Context,
        Budget Budget
    ) : WaitTarget(Home, Call, Deadline, Clock);
}
