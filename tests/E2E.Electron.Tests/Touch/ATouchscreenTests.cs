// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Engine.Cdp;
using E2E.Engine.InPage;
using E2E.Internal;
using AppWindows = E2E.Electron.Windows;
using ElectronActions = E2E.Electron.Actions;

namespace E2E.Electron.Tests.Touch;

/// <summary>Ported from <c>describe('a touchscreen')</c> in upstream's <c>packages/electron/tests/unit/touch.test.ts</c>.</summary>
public sealed class ATouchscreenTests
{
    private static readonly Box DefaultBox = new(0, 0, 20, 20);

    [Fact]
    public async Task Taps_with_a_finger_and_never_moves_the_mouse()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(window.Window, new PointerAction.Tap());
        Assert.Equal(["TouchEvent touchStart", "TouchEvent touchEnd"], TouchSupport.Kinds(window.Sent));
        Assert.Equal([new Point(100, 150)], TouchSupport.TouchPoints(window.Sent[0]));
    }

    [Fact]
    public async Task Cancels_a_slow_touchStart_before_the_step_ends_and_never_cancels_a_later_gesture()
    {
        var releaseFirst = new TaskCompletionSource();
        var starts = 0;
        var window = new TouchWindow(
            new TouchWindowOptions
            {
                BeforeAnswer = async flat =>
                {
                    if (flat["type"]?.GetValue<string>() == "touchStart")
                    {
                        var started = Interlocked.Increment(ref starts);
                        if (started == 1)
                        {
                            await releaseFirst.Task.ConfigureAwait(false);
                        }
                    }
                },
            }
        );
        string[] InputKinds() =>
            TouchSupport.Kinds(
                window.Sent.Where(each =>
                    each["method"]!.GetValue<string>().StartsWith("Input.", StringComparison.Ordinal)
                )
            );
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(window.Window, new PointerAction.Tap(), true, TouchSupport.Call(200))
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        // The cancel went out before the step returned, so the finger is already up before the next gesture starts.
        Assert.Equal(["TouchEvent touchStart", "TouchEvent touchCancel"], InputKinds());
        await TouchSupport.AtAsync(window.Window, new PointerAction.Tap());
        releaseFirst.TrySetResult();
        await Task.Delay(20);
        Assert.Equal(
            ["TouchEvent touchStart", "TouchEvent touchCancel", "TouchEvent touchStart", "TouchEvent touchEnd"],
            InputKinds()
        );
    }

    [Fact]
    public async Task Never_cancels_a_later_touch_when_the_lift_of_an_earlier_one_fails_late()
    {
        var failFirstEnd = new TaskCompletionSource();
        var answerSecondStart = new TaskCompletionSource();
        var starts = 0;
        var window = new TouchWindow(
            new TouchWindowOptions
            {
                BeforeAnswer = async flat =>
                {
                    var type = flat["type"]?.GetValue<string>();
                    if (type == "touchStart")
                    {
                        var started = Interlocked.Increment(ref starts);
                        if (started == 2)
                        {
                            await answerSecondStart.Task.ConfigureAwait(false);
                        }
                    }

                    if (type == "touchEnd" && Volatile.Read(ref starts) == 1)
                    {
                        await failFirstEnd.Task.ConfigureAwait(false);
                    }
                },
            }
        );
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(window.Window, new PointerAction.Tap(), true, TouchSupport.Call(200))
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        // The second finger is down when the first lift fails.
        var second = TouchSupport.AtAsync(window.Window, new PointerAction.Tap());
        var until = DateTime.UtcNow.AddSeconds(2);
        while (Volatile.Read(ref starts) < 2 && DateTime.UtcNow < until)
        {
            await Task.Delay(5);
        }

        Assert.Equal(2, Volatile.Read(ref starts));
        failFirstEnd.TrySetException(new Exception("Internal error"));
        await Task.Delay(20);
        answerSecondStart.TrySetResult();
        await second;
        Assert.Equal(
            ["TouchEvent touchStart", "TouchEvent touchEnd", "TouchEvent touchStart", "TouchEvent touchEnd"],
            TouchSupport.Kinds(
                window.Sent.Where(each =>
                    each["method"]!.GetValue<string>().StartsWith("Input.", StringComparison.Ordinal)
                )
            )
        );
    }

    [Fact]
    public async Task Releases_the_modifier_a_timed_out_tap_pressed_before_the_next_tap_and_keeps_the_keys_the_test_holds()
    {
        var box = new Box(0, 0, 20, 20);
        var window = new TouchWindow(new TouchWindowOptions { HangAt = "touchStart", Box = _ => box });
        await window.Page.Keyboard.DownAsync("Control");
        var node = new TouchNodeOps
        {
            Hit = (_, _) => new global::E2E.Engine.InPage.Readiness { Ok = true },
            Shown = () => box,
        };
        var tapWithShift = TouchSupport.WithBudgetAsync(TouchSupport.Call(200), "tap", budget =>
            ElectronActions.PerformOnNodeAsync(
                TouchSupport.Context(true, node),
                window.Window,
                7,
                new LocatorAction.Tap([KeyModifier.Shift]),
                budget
            )
        );
        var error = await TouchSupport.RejectsAsync(tapWithShift);
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        await TouchSupport.AtAsync(window.Window, new PointerAction.Tap());
        // Control is 2 in the modifier mask, and Shift 8.
        Assert.Equal(
            [
                "rawKeyDown Control 2",
                "rawKeyDown Shift 10",
                "touchStart 10",
                "touchCancel 10",
                "keyUp Shift 2",
                "touchStart 2",
                "touchEnd 2",
            ],
            TouchSupport.KeysAndTouches(window.Sent)
        );
        Assert.True(window.Page.Keyboard.Holds("Control"));
    }

    [Fact]
    public async Task Releases_the_modifier_when_point_resolution_hangs_past_the_step_timeout_before_the_next_tap()
    {
        var window = new TouchWindow();
        var hanging = new HangingDevTools();
        var tapWithShift = TouchSupport.WithBudgetAsync(TouchSupport.Call(200), "tap", budget =>
            ElectronActions.PerformOnNodeAsync(
                TouchSupport.Context(true, hanging),
                window.Window,
                7,
                new LocatorAction.Tap([KeyModifier.Shift]),
                budget
            )
        );
        var error = await TouchSupport.RejectsAsync(tapWithShift);
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        await TouchSupport.AtAsync(window.Window, new PointerAction.Tap());
        Assert.Equal(
            ["rawKeyDown Shift 8", "keyUp Shift 0", "touchStart 0", "touchEnd 0"],
            TouchSupport.KeysAndTouches(window.Sent)
        );
    }

    [Fact]
    public async Task Releases_a_modifier_whose_keydown_hangs_past_the_step_timeout_before_the_next_tap()
    {
        var window = new TouchWindow(new TouchWindowOptions { HangAt = "rawKeyDown" });
        var node = new TouchNodeOps
        {
            Hit = (_, _) => new global::E2E.Engine.InPage.Readiness { Ok = true },
            Shown = () => new Box(0, 0, 20, 20),
        };
        var tapWithShift = TouchSupport.WithBudgetAsync(TouchSupport.Call(200), "tap", budget =>
            ElectronActions.PerformOnNodeAsync(
                TouchSupport.Context(true, node),
                window.Window,
                7,
                new LocatorAction.Tap([KeyModifier.Shift]),
                budget
            )
        );
        var error = await TouchSupport.RejectsAsync(tapWithShift);
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        await TouchSupport.AtAsync(window.Window, new PointerAction.Tap());
        Assert.Equal(
            ["rawKeyDown Shift 8", "keyUp Shift 0", "touchStart 0", "touchEnd 0"],
            TouchSupport.KeysAndTouches(window.Sent)
        );
    }

    [Fact]
    public async Task Never_sends_an_unmodified_touch_when_point_resolution_finishes_after_early_modifier_release()
    {
        var released = new TaskCompletionSource();
        var window = new TouchWindow(
            new TouchWindowOptions
            {
                OnSend = sent =>
                {
                    if (sent["type"]?.GetValue<string>() == "keyUp" && sent["key"]?.GetValue<string>() == "Shift")
                    {
                        released.TrySetResult();
                    }
                },
            }
        );
        // Point resolution finishes once the early release sent Shift's keyup, before the step's deadline.
        var slowPoint = new SlowPointDevTools(released.Task);
        var tapWithShift = TouchSupport.WithBudgetAsync(TouchSupport.Call(200), "tap", budget =>
            ElectronActions.PerformOnNodeAsync(
                TouchSupport.Context(true, slowPoint),
                window.Window,
                7,
                new LocatorAction.Tap([KeyModifier.Shift]),
                budget
            )
        );
        var error = await TouchSupport.RejectsAsync(tapWithShift);
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        var cause = Assert.IsType<EngineException>(error.InnerException);
        Assert.Equal(EngineErrorCodes.OperationTimeout, cause.Code);
        Assert.Contains("cancelled before it ended", cause.Message, StringComparison.Ordinal);
        Assert.Equal(["rawKeyDown Shift 8", "keyUp Shift 0"], TouchSupport.KeysAndTouches(window.Sent));
    }

    [Fact]
    public async Task Fails_closed_when_touchscreen_emulation_failed_on_a_live_window()
    {
        var window = new TouchWindow();
        window.Page.FailTouchEmulation(
            TouchEmulationScope.Window,
            DevTools.TouchEmulationError(
                TouchEmulationScope.Window,
                new Exception("Emulation.setTouchEmulationEnabled: Method not found")
            )
        );
        var error = await TouchSupport.RejectsAsync(TouchSupport.AtAsync(window.Window, new PointerAction.Tap()));
        Assert.Equal(EngineErrorCodes.EngineFailure, error.Code);
        Assert.Contains("touchscreen emulation failed", error.Message, StringComparison.Ordinal);
        Assert.Empty(window.Sent);
    }

    [Fact]
    public async Task Fails_every_action_on_a_node_of_a_window_that_refused_touchscreen_emulation_a_mouse_click_as_a_touch_tap()
    {
        var options = ElectronOptionsResolver.Resolve(new ElectronOptions { Touchscreen = true });
        var windows = new AppWindows();
        var dialogs = new DialogRouter(_ => { });
        var app = new AppProcess(options, windows, dialogs);
        var surface = new ElectronSurface(options, app, windows, dialogs);
        var window = new TouchWindow();
        var registered = windows.Add(window.Page)!;
        window.Page.FailTouchEmulation(
            TouchEmulationScope.Window,
            DevTools.TouchEmulationError(
                TouchEmulationScope.Window,
                new Exception("Emulation.setTouchEmulationEnabled: Internal error")
            )
        );
        var node = new NodeRef($"{registered.Serial}.{window.Page.Generation}.e1", "");
        var call = new OperationContext(OperationOrigin.Test)
        {
            Timeout = TimeSpan.FromMilliseconds(5000),
            RunId = "run",
            AttemptId = "attempt",
        };
        var mouseTap = await TouchSupport.RejectsAsync(
            surface.PerformAsync(node, new LocatorAction.Tap(null, TapPointer.Mouse), call)
        );
        Assert.Equal(EngineErrorCodes.EngineFailure, mouseTap.Code);
        var touchTap = await TouchSupport.RejectsAsync(surface.PerformAsync(node, new LocatorAction.Tap(), call));
        Assert.Equal(EngineErrorCodes.EngineFailure, touchTap.Code);
        var measure = await TouchSupport.RejectsAsync(surface.ViewportIntersectionAsync(node, call));
        Assert.Equal(EngineErrorCodes.EngineFailure, measure.Code);
        Assert.Empty(window.Sent);
    }

    [Fact]
    public async Task Double_taps_as_two_finger_taps()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(window.Window, new PointerAction.DoubleTap());
        Assert.Equal(
            ["TouchEvent touchStart", "TouchEvent touchEnd", "TouchEvent touchStart", "TouchEvent touchEnd"],
            TouchSupport.Kinds(window.Sent)
        );
    }

    [Fact]
    public async Task Clicks_with_the_mouse_when_the_test_asked_for_a_click()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(window.Window, new PointerAction.Tap(TapPointer.Mouse));
        Assert.Equal(
            ["MouseEvent mouseMoved", "MouseEvent mousePressed", "MouseEvent mouseReleased"],
            TouchSupport.Kinds(window.Sent)
        );
    }

    [Fact]
    public async Task Keeps_hover_and_secondary_taps_on_the_mouse()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(window.Window, new PointerAction.Hover());
        await TouchSupport.AtAsync(window.Window, new PointerAction.SecondaryTap());
        Assert.Equal(
            ["MouseEvent mouseMoved", "MouseEvent mouseMoved", "MouseEvent mousePressed", "MouseEvent mouseReleased"],
            TouchSupport.Kinds(window.Sent)
        );
    }

    [Fact]
    public async Task Sends_mouse_input_for_every_tap_when_the_target_emulates_no_touchscreen()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(window.Window, new PointerAction.Tap(), false);
        await TouchSupport.AtAsync(window.Window, new PointerAction.DoubleTap(), false);
        Assert.Equal(
            [
                "MouseEvent mouseMoved",
                "MouseEvent mousePressed",
                "MouseEvent mouseReleased",
                "MouseEvent mouseMoved",
                "MouseEvent mousePressed",
                "MouseEvent mouseReleased",
                "MouseEvent mousePressed",
                "MouseEvent mouseReleased",
            ],
            TouchSupport.Kinds(window.Sent)
        );
    }

    [Fact]
    public async Task Holds_a_long_press_with_the_finger_and_lifts_it_at_the_end()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(window.Window, new PointerAction.LongPress(TimeSpan.FromMilliseconds(50)));
        Assert.Equal(["TouchEvent touchStart", "TouchEvent touchEnd"], TouchSupport.Kinds(window.Sent));
    }

    [Fact]
    public async Task Cancels_a_long_press_the_step_timeout_cuts_short_so_the_app_reads_no_tap()
    {
        var window = new TouchWindow();
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(
                window.Window,
                new PointerAction.LongPress(TimeSpan.FromMilliseconds(5_000)),
                true,
                TouchSupport.Call(300)
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Equal(["TouchEvent touchStart", "TouchEvent touchCancel"], TouchSupport.Kinds(window.Sent));
    }

    [Fact]
    public async Task Cancels_a_long_press_that_wakes_up_past_the_step_timeout_so_the_app_reads_no_tap()
    {
        var window = new TouchWindow(
            new TouchWindowOptions
            {
                BeforeAnswer = async flat =>
                {
                    if (flat["type"]?.GetValue<string>() == "touchStart")
                    {
                        await Task.Run(() => Thread.Sleep(400)).ConfigureAwait(false);
                    }
                },
            }
        );
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(
                window.Window,
                new PointerAction.LongPress(TimeSpan.FromMilliseconds(100)),
                true,
                TouchSupport.Call(300)
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Equal(["TouchEvent touchStart", "TouchEvent touchCancel"], TouchSupport.Kinds(window.Sent));
    }

    [Fact]
    public async Task Cancels_a_long_press_the_test_stops_waiting_for()
    {
        var window = new TouchWindow();
        using var cancel = new CancellationTokenSource();
        var pressing = TouchSupport.AtAsync(
            window.Window,
            new PointerAction.LongPress(TimeSpan.FromMilliseconds(5_000)),
            true,
            TouchSupport.Call(5_000, cancel.Token)
        );
        _ = Task.Delay(50).ContinueWith(_ => cancel.Cancel());
        var error = await TouchSupport.RejectsAsync(pressing);
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        await TouchSupport.WaitUntilAsync(
            () => Task.FromResult<IReadOnlyList<string>>(TouchSupport.Kinds(window.Sent)),
            kinds => kinds.SequenceEqual(["TouchEvent touchStart", "TouchEvent touchCancel"])
        );
        Assert.Equal(["TouchEvent touchStart", "TouchEvent touchCancel"], TouchSupport.Kinds(window.Sent));
    }

    [Fact]
    public async Task Holds_a_drag_on_its_source_then_moves_the_finger_to_the_target_and_lifts_it_there()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(window.Window, new PointerAction.DragTo(new Point(200, 150)));
        var touches = TouchSupport.TouchesOf(window.Sent);
        var (start, move) = (touches[0], touches[1]);
        Assert.Equal("touchStart", start["type"]?.GetValue<string>());
        Assert.Equal("touchMove", move["type"]?.GetValue<string>());
        Assert.True(window.TimeOf(move) - window.TimeOf(start) >= 45);
        Assert.Equal("TouchEvent touchEnd", TouchSupport.KindOf(window.Sent[^1]));
        Assert.Equal([new Point(200, 150)], TouchSupport.TouchPoints(window.Sent[^2]));
        Assert.DoesNotContain(window.Sent, each => each["method"]?.GetValue<string>() == "Input.dispatchMouseEvent");
    }

    [Fact]
    public async Task Fails_a_drag_onto_a_target_out_of_view_naming_the_drop_target_before_the_finger_goes_down()
    {
        var source = new Box(10, 10, 100, 40);
        var window = new TouchWindow(
            new TouchWindowOptions { Box = id => id == 8 ? new Box(10, 500, 100, 40) : source }
        );
        var devtools = new TouchNodeOps
        {
            Hit = (_, _) => new global::E2E.Engine.InPage.Readiness { Ok = true },
            Shown = () => source,
            ShownFor = id => id == 8 ? null : source,
        };
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.DragOnAsync(window.Window, devtools, TouchSupport.Call(300))
        );
        Assert.Equal(EngineErrorCodes.NotActionable, error.Code);
        Assert.Matches("^the drop target .*outside the viewport.*does not scroll to its target", error.Message);
        Assert.Empty(TouchSupport.TouchesOf(window.Sent));
    }

    [Fact]
    public async Task Drops_a_drag_where_its_target_moved_to_while_the_finger_held_the_source()
    {
        var source = new Box(10, 10, 100, 40);
        var target = new Box(200, 100, 40, 40);
        var window = new TouchWindow(
            new TouchWindowOptions
            {
                Box = id => id == 8 ? target : source,
                OnSend = sent =>
                {
                    if (sent["type"]?.GetValue<string>() == "touchStart")
                    {
                        target = new Box(200, 200, 40, 40);
                    }
                },
            }
        );
        var devtools = new TouchNodeOps
        {
            Hit = (_, _) => new global::E2E.Engine.InPage.Readiness { Ok = true },
            Shown = () => source,
            ShownFor = id => id == 8 ? target : source,
        };
        // The target's current box is read from the window's own DOM.getContentQuads.
        await TouchSupport.DragOnAsync(window.Window, devtools);
        var touches = TouchSupport.TouchesOf(window.Sent);
        Assert.Equal([new Point(60, 30)], TouchSupport.TouchPoints(touches[0]));
        Assert.Equal([new Point(220, 220)], TouchSupport.TouchPoints(touches[^2]));
        Assert.Equal("touchEnd", touches[^1]["type"]?.GetValue<string>());
    }

    [Fact]
    public async Task Cancels_a_drag_the_window_failed_under_and_reports_that_the_drag_may_have_landed()
    {
        var window = new TouchWindow(new TouchWindowOptions { FailAt = "touchMove" });
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(window.Window, new PointerAction.DragTo(new Point(200, 150)))
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.False(error.Retryable);
        Assert.Equal("TouchEvent touchStart", TouchSupport.KindOf(window.Sent[0]));
        Assert.Equal("TouchEvent touchCancel", TouchSupport.KindOf(window.Sent[^1]));
        Assert.DoesNotContain("TouchEvent touchEnd", TouchSupport.Kinds(window.Sent));
    }

    [Fact]
    public async Task Swipes_the_content_down_by_moving_the_finger_up_and_lifts_it_at_the_end_of_the_path()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.Swipe(ScrollDirection.Down, 0.4, TimeSpan.FromMilliseconds(400))
        );
        var touches = TouchSupport.TouchEvents(window.Sent);
        var start = touches[0];
        var last = touches[^2];
        Assert.Equal([new Point(100, 150)], TouchSupport.TouchPoints(start));
        Assert.Equal([new Point(100, 134)], TouchSupport.TouchPoints(touches[1]));
        // The finger travels 0.4 of the window's 300px height and the 16px pan start, upward.
        Assert.Equal([new Point(100, 14)], TouchSupport.TouchPoints(last));
        Assert.Equal("touchEnd", touches[^1]["type"]?.GetValue<string>());
    }

    [Fact]
    public async Task Lifts_a_swipe_while_the_finger_still_moves_so_the_page_coasts_on()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.Swipe(ScrollDirection.Left, 0.5, TimeSpan.FromMilliseconds(400))
        );
        var touches = TouchSupport.TouchEvents(window.Sent);
        Assert.Equal("touchEnd", touches[^1]["type"]?.GetValue<string>());
        Assert.Equal([new Point(316, 150)], TouchSupport.TouchPoints(touches[^2]));
        Assert.NotEqual(TouchSupport.TouchPoints(touches[^3]), TouchSupport.TouchPoints(touches[^2]));
        // Lifting right after the last move without resting TOUCH_REST_MS (60 ms) lets Chromium coast.
        Assert.True(window.TimeOf(touches[^1]) - window.TimeOf(touches[^2]) < 50);
    }

    [Theory]
    [InlineData(395)]
    [InlineData(370)]
    public async Task Refuses_a_swipe_with_too_little_room_on_screen_before_the_finger_goes_down(int x)
    {
        var window = new TouchWindow();
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.WithBudgetAsync(TouchSupport.Call(), "swipe", budget =>
                ElectronActions.PerformAtPointAsync(
                    TouchSupport.Context(true),
                    window.Window,
                    new Point(x, 150),
                    new PointerAction.Swipe(ScrollDirection.Left, 0.5, TimeSpan.FromMilliseconds(400)),
                    budget
                )
            )
        );
        Assert.Equal(EngineErrorCodes.NotActionable, error.Code);
        Assert.Empty(TouchSupport.TouchesOf(window.Sent));
    }

    [Fact]
    public async Task Cancels_a_drag_whose_last_move_fails_and_never_lifts_the_finger()
    {
        var window = new TouchWindow(
            new TouchWindowOptions
            {
                FailWhen = sent =>
                    sent["type"]?.GetValue<string>() == "touchMove"
                    && TouchSupport.TouchPoints(sent).FirstOrDefault() == new Point(200, 150),
            }
        );
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(window.Window, new PointerAction.DragTo(new Point(200, 150)))
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Equal("TouchEvent touchCancel", TouchSupport.KindOf(window.Sent[^1]));
        Assert.DoesNotContain("TouchEvent touchEnd", TouchSupport.Kinds(window.Sent));
    }

    [Fact]
    public async Task Swipes_between_two_points_with_a_finger_paced_over_its_whole_duration()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.SwipeTo(new Point(100, 50), TimeSpan.FromMilliseconds(64))
        );
        var touches = TouchSupport.TouchesOf(window.Sent);
        Assert.Equal(
            ["touchStart", "touchMove", "touchMove", "touchMove", "touchMove", "touchEnd"],
            touches.Select(each => each["type"]!.GetValue<string>())
        );
        Assert.Equal([new Point(100, 150)], TouchSupport.TouchPoints(touches[0]));
        Assert.Equal([new Point(100, 50)], TouchSupport.TouchPoints(touches[^2]));
        Assert.True(window.TimeOf(touches[^2]) - window.TimeOf(touches[0]) >= 50);
    }

    [Fact]
    public async Task Refuses_a_touch_swipe_between_two_points_too_close_for_a_pan_before_the_finger_goes_down()
    {
        var window = new TouchWindow();
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(window.Window, new PointerAction.SwipeTo(new Point(100, 136)))
        );
        Assert.Equal(EngineErrorCodes.NotActionable, error.Code);
        Assert.Contains("too short", error.Message, StringComparison.Ordinal);
        Assert.Empty(TouchSupport.TouchesOf(window.Sent));
    }

    [Fact]
    public async Task Waits_out_an_overlay_over_where_a_node_swipe_starts_and_swipes_from_where_the_node_is_once_it_clears()
    {
        var box = new Box(0, 0, 400, 200);
        var covered = true;
        List<(double X, double Y)> tested = [];
        var devtools = new TouchNodeOps
        {
            Hit = (x, y) =>
            {
                tested.Add((x, y));
                if (!covered)
                {
                    return new global::E2E.Engine.InPage.Readiness { Ok = true };
                }

                // The overlay goes, and the layout moves the node down meanwhile.
                covered = false;
                box = new Box(0, 100, 400, 200);
                return new global::E2E.Engine.InPage.Readiness
                {
                    Ok = false,
                    Reason = "another element (div#toast) would receive the click",
                };
            },
            Shown = () => box,
        };
        var window = new TouchWindow(new TouchWindowOptions { Box = _ => box });
        await TouchSupport.SwipeOnAsync(window.Window, devtools);
        // A finger half the box's height and the slop, centred on the box as it is now.
        Assert.Equal([(200d, 158d), (200d, 258d)], tested);
        var touches = TouchSupport.TouchesOf(window.Sent);
        Assert.Equal([new Point(200, 258)], TouchSupport.TouchPoints(touches[0]));
        Assert.Equal([new Point(200, 142)], TouchSupport.TouchPoints(touches[^2]));
    }

    [Fact]
    public async Task Scrolls_a_node_whose_start_a_fixed_footer_covers_to_the_window_centre_and_swipes_from_where_it_lands()
    {
        var box = new Box(0, 100, 400, 200);
        var devtools = new TouchNodeOps
        {
            Hit = (_, y) =>
                y > 220
                    ? new global::E2E.Engine.InPage.Readiness
                    {
                        Ok = false,
                        Reason = "another element (footer) would receive the click",
                    }
                    : new global::E2E.Engine.InPage.Readiness { Ok = true },
            Shown = () => box,
            OnCentre = () => box = new Box(0, 50, 400, 200),
        };
        var window = new TouchWindow(new TouchWindowOptions { Box = _ => box });
        await TouchSupport.SwipeOnAsync(window.Window, devtools);
        var touches = TouchSupport.TouchesOf(window.Sent);
        Assert.Equal([new Point(200, 208)], TouchSupport.TouchPoints(touches[0]));
        Assert.Equal([new Point(200, 92)], TouchSupport.TouchPoints(touches[^2]));
    }

    [Fact]
    public async Task Starts_a_node_swipe_on_the_part_of_the_node_its_clipping_ancestors_leave_in_view_and_splits_it_into_equal_drags_as_far_as_a_wheel_swipe_of_the_whole_node()
    {
        var devtools = new TouchNodeOps
        {
            Hit = (_, _) => new global::E2E.Engine.InPage.Readiness { Ok = true },
            Shown = () => new Box(0, 100, 400, 100),
        };
        var window = new TouchWindow(new TouchWindowOptions { Box = _ => new Box(0, 100, 400, 600) });
        await TouchSupport.SwipeOnAsync(window.Window, devtools);
        // Half of 600 and the slop is more than the window leaves from a pixel inside the part in view, so two drags of 150px
        // and the slop each, from there, travel it.
        var drags = TouchSupport
            .TouchesOf(window.Sent)
            .Where(each =>
                each["type"]?.GetValue<string>() != "touchMove"
                || TouchSupport.TouchPoints(each).FirstOrDefault() == new Point(200, 33)
            )
            .Select(each => (each["type"]?.GetValue<string>(), TouchSupport.TouchPoints(each).FirstOrDefault().Y))
            .ToList();
        Assert.Equal(
            [
                ("touchStart", 199d),
                ("touchMove", 33d),
                ("touchEnd", 0d),
                ("touchStart", 199d),
                ("touchMove", 33d),
                ("touchEnd", 0d),
            ],
            drags
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ends_a_node_swipe_of_two_drags_as_done_once_its_first_drag_scrolls_it_out_of_view_or_covers_it(
        bool scrollsOut
    )
    {
        var box = new Box(0, 0, 400, 200);
        var window = new TouchWindow(new TouchWindowOptions { Box = _ => box });
        var lifted = () => window.Sent.Any(each => each["type"]?.GetValue<string>() == "touchEnd");
        var devtools = new TouchNodeOps
        {
            Hit = (_, _) =>
                lifted() && !scrollsOut
                    ? new global::E2E.Engine.InPage.Readiness
                    {
                        Ok = false,
                        Reason = "another element (div#sheet) would receive the click",
                    }
                    : new global::E2E.Engine.InPage.Readiness { Ok = true },
            Shown = () => lifted() && scrollsOut ? null : box,
        };
        await TouchSupport.SwipeOnAsync(window.Window, devtools, TouchSupport.Call(), 1);
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Fails_a_node_swipe_whose_start_stays_covered_and_never_puts_the_finger_down()
    {
        var box = new Box(0, 0, 400, 200);
        var devtools = new TouchNodeOps
        {
            Hit = (_, _) =>
                new global::E2E.Engine.InPage.Readiness
                {
                    Ok = false,
                    Reason = "another element (div#toast) would receive the click",
                },
            Shown = () => box,
        };
        var window = new TouchWindow(new TouchWindowOptions { Box = _ => box });
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.SwipeOnAsync(window.Window, devtools, TouchSupport.Call(300))
        );
        Assert.Equal(EngineErrorCodes.NotActionable, error.Code);
        Assert.Contains("div#toast", error.Message, StringComparison.Ordinal);
        Assert.Empty(TouchSupport.TouchesOf(window.Sent));
    }

    [Fact]
    public async Task Swipes_the_window_from_the_start_the_page_picks_its_share_of_the_window_and_the_slop()
    {
        var window = new TouchWindow();
        await TouchSupport.WithBudgetAsync(TouchSupport.Call(), "swipe", budget =>
            ElectronActions.SwipeWindowAsync(
                TouchSupport.Context(true),
                window.Window,
                new LocatorAction.Swipe(ScrollDirection.Right, 0.4, TimeSpan.FromMilliseconds(400)),
                budget
            )
        );
        var touches = TouchSupport.TouchesOf(window.Sent);
        // The page picks the window's centre here; the finger moves left 160px and the 16px pan start.
        Assert.Equal([new Point(200, 150)], TouchSupport.TouchPoints(touches[0]));
        Assert.Equal([new Point(24, 150)], TouchSupport.TouchPoints(touches[^2]));
    }

    [Theory]
    [InlineData(0.65, 1)]
    [InlineData(0.6501, 2)]
    public async Task Splits_a_touch_swipe_of_the_window_into_drags_of_at_most_0_65_of_it(double distance, int drags)
    {
        var window = new TouchWindow();
        // The finger moves right from 100px, with room for the whole share of the window's width.
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.Swipe(ScrollDirection.Left, distance, TimeSpan.FromMilliseconds(100))
        );
        Assert.Equal(
            drags,
            TouchSupport.TouchesOf(window.Sent).Count(each => each["type"]?.GetValue<string>() == "touchStart")
        );
    }

    [Fact]
    public async Task Reports_a_split_swipe_whose_renderer_crashes_between_drags_as_possibly_committed_instead_of_navigated()
    {
        var window = new TouchWindow(new TouchWindowOptions { CrashAfter = "touchEnd" });
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(
                window.Window,
                new PointerAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(100))
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Stops_a_split_swipe_without_a_second_drag_when_navigation_commits_during_route_revalidation()
    {
        var window = new TouchWindow();
        var reads = 0;
        var original = window.Page.EvaluateHook!;
        window.Page.EvaluateHook = async (function, args) =>
        {
            if (function == NodeOps.ScrollTarget)
            {
                reads++;
                if (reads == 2)
                {
                    window.Navigate();
                }
            }

            return await original(function, args).ConfigureAwait(false);
        };
        await TouchSupport.WithBudgetAsync(TouchSupport.Call(), "swipe", budget =>
            ElectronActions.SwipeWindowAsync(
                TouchSupport.Context(true),
                window.Window,
                new LocatorAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(100)),
                budget
            )
        );
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Reports_a_tap_whose_connection_to_the_app_dropped_as_the_finger_went_down_as_one_that_may_have_landed()
    {
        var dropping = new DroppingTransport();
        var connection = new E2E.Engine.Cdp.Connection(dropping);
        var page = new PageTarget("T1", connection.Session("S1"), "about:blank");
        var window = new AppWindow(page, 1);
        var error = await TouchSupport.RejectsAsync(TouchSupport.AtAsync(window, new PointerAction.Tap()));
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
    }

    [Fact]
    public async Task Reports_a_double_tap_whose_connection_to_the_app_dropped_between_its_taps_as_one_that_may_have_landed()
    {
        var window = new TouchWindow(new TouchWindowOptions { DropAfter = "touchEnd" });
        var error = await TouchSupport.RejectsAsync(TouchSupport.AtAsync(window.Window, new PointerAction.DoubleTap()));
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Equal(["TouchEvent touchStart", "TouchEvent touchEnd"], TouchSupport.Kinds(window.Sent));
    }

    [Theory]
    [InlineData("tap", "touchStart")]
    [InlineData("doubleTap", "touchEnd")]
    [InlineData("longPress", "touchStart")]
    [InlineData("dragTo", "touchMove")]
    [InlineData("swipe", "touchMove")]
    [InlineData("swipeTwoDrags", "touchEnd")]
    public async Task Succeeds_at_a_gesture_whose_window_closes_once_the_finger_went_down(string name, string closeAt)
    {
        var window = new TouchWindow(new TouchWindowOptions { CloseAt = closeAt });
        PointerAction action = name switch
        {
            "tap" => new PointerAction.Tap(),
            "doubleTap" => new PointerAction.DoubleTap(),
            "longPress" => new PointerAction.LongPress(TimeSpan.FromMilliseconds(50)),
            "dragTo" => new PointerAction.DragTo(new Point(200, 150)),
            "swipe" => new PointerAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            _ => new PointerAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(400)),
        };
        await TouchSupport.AtAsync(window.Window, action);
        Assert.Equal("TouchEvent touchStart", TouchSupport.KindOf(TouchSupport.TouchesOf(window.Sent)[0]));
    }

    [Fact]
    public async Task Releases_every_modifier_a_tap_pressed_and_fails_the_tap_when_one_does_not_come_up()
    {
        var window = new TouchWindow(
            new TouchWindowOptions
            {
                FailWhen = sent =>
                    sent["type"]?.GetValue<string>() == "keyUp" && sent["key"]?.GetValue<string>() == "Alt",
            }
        );
        var node = new TouchNodeOps
        {
            Hit = (_, _) => new global::E2E.Engine.InPage.Readiness { Ok = true },
            Shown = () => new Box(0, 0, 20, 20),
        };
        var tap = TouchSupport.WithBudgetAsync(TouchSupport.Call(), "tap", budget =>
            ElectronActions.PerformOnNodeAsync(
                TouchSupport.Context(true, node),
                window.Window,
                7,
                new LocatorAction.Tap([KeyModifier.Control, KeyModifier.Alt, KeyModifier.Shift]),
                budget
            )
        );
        var error = await TouchSupport.RejectsAsync(tap);
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Equal(
            [
                "rawKeyDown Control 2",
                "rawKeyDown Alt 3",
                "rawKeyDown Shift 11",
                "touchStart 11",
                "touchEnd 11",
                "keyUp Shift 3",
                "keyUp Alt 2",
                "keyUp Control 0",
            ],
            TouchSupport.KeysAndTouches(window.Sent)
        );
    }

    [Fact]
    public async Task Reports_a_swipe_whose_connection_to_the_app_dropped_once_the_finger_lifted_as_one_that_may_have_landed()
    {
        var window = new TouchWindow(new TouchWindowOptions { DropAfter = "touchEnd" });
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.WithBudgetAsync(TouchSupport.Call(), "swipe", budget =>
                ElectronActions.SwipeWindowAsync(
                    TouchSupport.Context(true),
                    window.Window,
                    new LocatorAction.Swipe(ScrollDirection.Up, 0.5, TimeSpan.FromMilliseconds(400)),
                    budget
                )
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
    }

    [Fact]
    public async Task Reports_a_swipe_of_two_drags_whose_app_quit_between_its_drags_as_one_that_may_have_landed_and_sends_no_second_drag()
    {
        var window = new TouchWindow(new TouchWindowOptions { DropAfter = "touchEnd" });
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(
                window.Window,
                new PointerAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(400))
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Stops_a_swipe_of_two_drags_whose_first_drag_took_its_window_to_another_document_as_done()
    {
        var window = new TouchWindow(new TouchWindowOptions { NavigateAfter = "touchEnd" });
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(400))
        );
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Sends_no_later_drag_of_a_swipe_whose_window_went_to_another_document_while_the_drag_checked_it_was_open_as_done()
    {
        TouchWindow window = null!;
        window = new TouchWindow(
            new TouchWindowOptions
            {
                OnOpenCheck = check =>
                {
                    if (check == 2)
                    {
                        window.Navigate();
                    }
                },
            }
        );
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.Swipe(ScrollDirection.Left, 1, TimeSpan.FromMilliseconds(100))
        );
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Succeeds_at_a_swipe_whose_window_closed_alone_while_its_next_drag_checked_it_was_open()
    {
        TouchWindow? window = null;
        window = new TouchWindow(
            new TouchWindowOptions
            {
                OnOpenCheck = check =>
                {
                    if (check == 2)
                    {
                        window?.Close(alone: true);
                    }
                },
            }
        );
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.Swipe(ScrollDirection.Left, 1, TimeSpan.FromMilliseconds(100))
        );
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Fails_a_tap_whose_window_closed_before_the_finger_went_down_and_sends_nothing()
    {
        var window = new TouchWindow();
        window.Close();
        var error = await TouchSupport.RejectsAsync(TouchSupport.AtAsync(window.Window, new PointerAction.DoubleTap()));
        Assert.Equal(EngineErrorCodes.InvalidState, error.Code);
        Assert.Empty(window.Sent);
    }

    [Fact]
    public async Task Stops_a_paced_swipe_at_the_first_move_the_window_fails_and_cancels_the_finger()
    {
        var window = new TouchWindow(new TouchWindowOptions { FailAt = "touchMove" });
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(
                window.Window,
                new PointerAction.SwipeTo(new Point(100, 50), TimeSpan.FromMilliseconds(300))
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Equal(
            ["TouchEvent touchStart", "TouchEvent touchMove", "TouchEvent touchCancel"],
            TouchSupport.Kinds(TouchSupport.TouchesOf(window.Sent))
        );
    }

    [Fact]
    public async Task Refuses_a_drag_whose_source_an_overlay_covers_while_the_source_comes_to_rest_after_its_target_was_waited_on()
    {
        var box = new Box(10, 10, 100, 40);
        var window = new TouchWindow(new TouchWindowOptions { Box = _ => box });
        var targetWaited = false;
        var restedAfterTarget = false;
        var devtools = new RestingDevTools(box, (node, name, _) =>
        {
            if (name == NodeOps.StableBox)
            {
                targetWaited |= node == 8;
                restedAfterTarget |= node == 7 && targetWaited;
                return Answers.StableBox(box);
            }

            var hit =
                node == 7 && restedAfterTarget
                    ? new global::E2E.Engine.InPage.Readiness { Ok = false, Reason = "it is covered by an overlay" }
                    : new global::E2E.Engine.InPage.Readiness { Ok = true };
            if (name == NodeOps.CheckEnabled)
            {
                return JsonSerializer.SerializeToElement(new { ok = true });
            }

            if (name == NodeOps.ProbeActionable)
            {
                return Answers.Probed((_, _) => hit, box);
            }

            return name == NodeOps.HitTest ? JsonSerializer.SerializeToElement(hit) : null;
        });
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.DragOnAsync(window.Window, devtools, TouchSupport.Call(500))
        );
        Assert.Equal(EngineErrorCodes.NotActionable, error.Code);
        Assert.Contains("covered by an overlay", error.Message, StringComparison.Ordinal);
        Assert.Empty(TouchSupport.TouchesOf(window.Sent));
    }

    [Fact]
    public async Task Sends_a_paced_swipe_on_its_pace_without_waiting_for_each_move_to_be_answered()
    {
        var window = new TouchWindow(new TouchWindowOptions { SlowAt = "touchMove" });
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.SwipeTo(new Point(100, 50), TimeSpan.FromMilliseconds(300))
        );
        // Nineteen moves answered half a second late each would take ten seconds one after another.
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds < 2_000);
        Assert.Equal("TouchEvent touchEnd", TouchSupport.KindOf(window.Sent[^1]));
    }

    [Fact]
    public async Task Bounds_the_final_frame_wait_of_a_touch_swipe_when_the_page_never_paints_a_frame()
    {
        var window = new TouchWindow(new TouchWindowOptions { StallFrame = true });
        await TouchSupport.AtAsync(
            window.Window,
            new PointerAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(100)),
            true,
            TouchSupport.Call(400)
        );
        Assert.Equal("TouchEvent touchEnd", TouchSupport.KindOf(TouchSupport.TouchesOf(window.Sent)[^1]));
    }

    [Fact]
    public async Task Paces_touch_swipeTo_over_its_300ms_default_when_durationMs_is_omitted()
    {
        var window = new TouchWindow();
        await TouchSupport.AtAsync(window.Window, new PointerAction.SwipeTo(new Point(100, 50)));
        var touches = TouchSupport.TouchesOf(window.Sent);
        Assert.Equal("touchEnd", touches[^1]["type"]?.GetValue<string>());
        Assert.Equal([new Point(100, 50)], TouchSupport.TouchPoints(touches[^2]));
        Assert.True(window.TimeOf(touches[^2]) - window.TimeOf(touches[0]) >= 250);
    }

    [Fact]
    public async Task Stops_a_split_swipe_as_done_when_route_revalidation_rejects_during_an_in_flight_navigation()
    {
        var window = new TouchWindow();
        var reads = 0;
        var original = window.Page.EvaluateHook!;
        window.Page.EvaluateHook = async (function, args) =>
        {
            if (function == NodeOps.ScrollTarget)
            {
                reads++;
                if (reads == 2)
                {
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(20);
                        window.Navigate();
                    });
                    throw new Exception("Execution context was destroyed");
                }
            }

            return await original(function, args).ConfigureAwait(false);
        };
        await TouchSupport.WithBudgetAsync(TouchSupport.Call(), "swipe", budget =>
            ElectronActions.SwipeWindowAsync(
                TouchSupport.Context(true),
                window.Window,
                new LocatorAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(100)),
                budget
            )
        );
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Keeps_a_split_viewport_swipe_on_the_viewport_and_ends_cleanly_when_a_nested_scroller_covers_the_center()
    {
        var window = new TouchWindow();
        List<object?> calls = [];
        var original = window.Page.EvaluateHook!;
        window.Page.EvaluateHook = async (function, args) =>
        {
            if (function == NodeOps.ScrollTarget)
            {
                calls.Add(args.Length > 3 ? args[3] : null);
                if (calls.Count == 2)
                {
                    return new ScrollTargetResult
                    {
                        Extent = 120,
                        Start = null,
                        HasContainer = false,
                        InFrame = false,
                        Blocked = false,
                    };
                }
            }

            return await original(function, args).ConfigureAwait(false);
        };
        await TouchSupport.WithBudgetAsync(TouchSupport.Call(), "swipe", budget =>
            ElectronActions.SwipeWindowAsync(
                TouchSupport.Context(true),
                window.Window,
                new LocatorAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(100)),
                budget
            )
        );
        Assert.Equal([null, true], calls);
        Assert.Single(TouchSupport.TouchesOf(window.Sent), each => each["type"]?.GetValue<string>() == "touchStart");
    }

    [Fact]
    public async Task Fails_immediately_when_the_renderer_crashes_during_a_swipe_post_lift_frame_wait()
    {
        Action triggerCrash = () => { };
        var window = new TouchWindow(
            new TouchWindowOptions { StallFrame = true, OnNextFrame = () => _ = Task.Run(() => triggerCrash()) }
        );
        triggerCrash = window.Crash;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var error = await TouchSupport.RejectsAsync(
            TouchSupport.AtAsync(
                window.Window,
                new PointerAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(100)),
                true,
                TouchSupport.Call(4_000)
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds < 1_500);
    }

    [Fact]
    public async Task Stops_sending_queued_moves_of_a_touch_drag_once_cancelled_by_abort()
    {
        var window = new TouchWindow();
        using var cancel = new CancellationTokenSource();
        var dragging = TouchSupport.AtAsync(
            window.Window,
            new PointerAction.SwipeTo(new Point(100, 50), TimeSpan.FromMilliseconds(1_000)),
            true,
            TouchSupport.Call(5_000, cancel.Token)
        );
        _ = Task.Delay(50).ContinueWith(_ => cancel.Cancel());
        var error = await TouchSupport.RejectsAsync(dragging);
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        var afterCancel = TouchSupport.Kinds(TouchSupport.TouchesOf(window.Sent));
        var cancelIndex = Array.IndexOf(afterCancel, "TouchEvent touchCancel");
        Assert.True(cancelIndex >= 1);
        Assert.Empty(afterCancel[(cancelIndex + 1)..]);
    }

    private sealed class HangingDevTools : DevTools
    {
        public override Task<JsonElement> CallOnAsync(
            PageTarget page,
            int backendNodeId,
            string name,
            params object?[] args
        ) =>
            name == NodeOps.StableBox
                ? Task.FromResult(Answers.StableBox(null))
                : new TaskCompletionSource<JsonElement>().Task;
    }

    private sealed class SlowPointDevTools(Task released) : DevTools
    {
        public override async Task<JsonElement> CallOnAsync(
            PageTarget page,
            int backendNodeId,
            string name,
            params object?[] args
        )
        {
            var box = new Box(0, 0, 20, 20);
            if (name == NodeOps.StableBox)
            {
                return Answers.StableBox(box);
            }

            if (name != NodeOps.ProbeActionable)
            {
                return JsonSerializer.SerializeToElement(new { ok = true });
            }

            await released.ConfigureAwait(false);
            return Answers.Probed((_, _) => new global::E2E.Engine.InPage.Readiness { Ok = true }, box);
        }
    }

    private sealed class RestingDevTools(Box box, Func<int, string, object?[], JsonElement?> answer) : DevTools
    {
        public override Task<JsonElement> CallOnAsync(
            PageTarget page,
            int backendNodeId,
            string name,
            params object?[] args
        )
        {
            return Task.FromResult(answer(backendNodeId, name, args) ?? default);
        }

        public override Task<Box?> VisibleBoxAsync(PageTarget page, int backendNodeId) => Task.FromResult<Box?>(box);
    }

    private sealed class DroppingTransport : ITransport
    {
        private Action _onClose = () => { };

        public void Send(string message)
        {
            if (message.Contains("touchStart", StringComparison.Ordinal))
            {
                _ = Task.Run(() => _onClose());
            }
        }

        public void OnMessage(Action<string> handler) { }

        public void OnClose(Action handler) => _onClose = handler;

        public void Close() { }
    }

    [Fact]
    public async Task Sends_touch_times_with_a_timed_swipe_only_from_Chromium_151_as_older_versions_read_them_against_a_stale_clock()
    {
        static async Task<bool[]> TimesOnAsync(int? chromiumMajor = null)
        {
            var window = new TouchWindow();
            var action = new PointerAction.SwipeTo(new Point(100, 50), TimeSpan.FromMilliseconds(64));
            await TouchSupport.WithBudgetAsync(TouchSupport.Call(), "swipeTo", budget =>
                ElectronActions.PerformAtPointAsync(
                    TouchSupport.Context(true, chromiumMajor: chromiumMajor),
                    window.Window,
                    new Point(100, 150),
                    action,
                    budget
                )
            );
            return window
                .Sent.Where(each => each["method"]!.GetValue<string>() == "Input.dispatchTouchEvent")
                .Select(each => each.ContainsKey("timestamp"))
                .Distinct()
                .ToArray();
        }

        Assert.Equal(new[] { true }, await TimesOnAsync(151));
        Assert.Equal(new[] { false }, await TimesOnAsync(150));
        Assert.Equal(new[] { false }, await TimesOnAsync());
    }
}
