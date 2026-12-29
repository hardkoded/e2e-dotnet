// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Surface;

/// <summary>Ported from <c>describe('DesktopSurface: mouse')</c> in upstream's <c>packages/desktop/tests/unit/surface-input.test.ts</c>.</summary>
public sealed class DesktopSurfaceMouseTests : SurfaceTestBase
{
    private const DesktopMouseButton Left = DesktopMouseButton.Left;
    private const DesktopMouseButton Right = DesktopMouseButton.Right;

    private static readonly LaunchOptions Physical = new()
    {
        Observe = false,
        Options = new DesktopOptions { PhysicalInput = true },
    };

    private static object Box(int x, int y, int width, int height) =>
        new
        {
            x,
            y,
            width,
            height,
        };

    private static object Window(
        string id,
        int x,
        int y,
        int width = 400,
        int height = 300,
        bool focused = true,
        string? sheet = null
    ) =>
        sheet is null
            ? new
            {
                id,
                is_focused = focused,
                bounds = Box(x, y, width, height),
            }
            : new
            {
                id,
                is_focused = focused,
                sheet_focused = true,
                sheet_id = sheet,
                bounds = Box(x, y, width, height),
            };

    private static Scripted List(params object[] windows) => Windows(_ => windows);

    private static Scripted Win(int x = 100, int y = 200, string? sheet = null) =>
        List(Window("w-mine", x, y, sheet: sheet));

    private static Scripted Gated(Task until, object? data = null) =>
        new Answer
        {
            Ok = true,
            Data = data,
            Until = until,
        };

    private static Answer Refused(string message = "secure desktop") =>
        Failure("ACTION_FAILED", "not_delivered", message);

    private static Answer Released(int released) => Answer.Of(new ReleasedPointer(released));

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static DesktopOperation On(string screen) => Operation(screen: screen);

    private Task<(DesktopSurface Surface, FakeDriver Fake, Func<string, string> ByTestId)> Mouse(
        Scenario? scenario = null
    ) => Launched(scenario ?? new Scenario { ["listWindows"] = [Win()] }, Physical);

    private static uint MoveHolder(FakeDriver fake) => Last<MouseMoveRequest>(fake, "mouseMove")!.PointerHolder;

    private static uint DownHolder(FakeDriver fake) => Last<MouseDownRequest>(fake, "mouseDown")!.PointerHolder;

    private static uint[] ReleasedHolders(FakeDriver fake) =>
        [.. fake.Of("releasePointer").Select(call => (uint)call.Args[0]!)];

    private static Task Move(DesktopSurface surface, double x, double y, DesktopOperation? operation = null) =>
        surface.MouseMoveAsync(x, y, null, operation ?? Operation());

    private static Task Tap(DesktopSurface surface, double x, double y, DesktopOperation? operation = null) =>
        surface.PerformAtAsync(new Point(x, y), new PointerAction.Tap(), operation ?? Operation());

    [Fact]
    public async Task Refuses_screen_mouse_calls_when_physicalInput_is_off()
    {
        var (surface, fake, _) = await Launched(
            new Scenario { ["listWindows"] = [Win()] },
            new LaunchOptions { Observe = false }
        );
        await Rejects(Move(surface, 50, 50), "UNSUPPORTED_CAPABILITY", "physicalInput: true");
        await Rejects(surface.MouseDownAsync(Left, Operation()), "UNSUPPORTED_CAPABILITY", "physicalInput: true");
        await Rejects(surface.MouseUpAsync(Left, Operation()), "UNSUPPORTED_CAPABILITY", "physicalInput: true");
        Assert.Empty(fake.Of("mouseMove"));
        Assert.Empty(fake.Of("mouseDown"));
        Assert.Empty(fake.Of("mouseUp"));
    }

    [Fact]
    public async Task Moves_holds_a_button_down_drags_without_reraising_or_rejecting_mid_drag_sheets_and_releases_at_the_last_posted_point()
    {
        var (surface, fake, _) = await Mouse(
            new Scenario
            {
                ["listWindows"] =
                [
                    Win(),
                    Win(),
                    Win(),
                    Win(),
                    Win(),
                    Win(sheet: "preview"),
                    Win(150, 210, sheet: "preview"),
                ],
            }
        );
        await Move(surface, 50, 60);
        await surface.MouseDownAsync(Left, Operation());
        var raisesBeforeDrag = fake.Of("focusWindow").Count;
        await surface.MouseMoveAsync(200, 60, 4, Operation());
        Assert.Equal(raisesBeforeDrag, fake.Of("focusWindow").Count);
        await surface.MouseUpAsync(Left, Operation());

        var moves = fake.Of("mouseMove").Select(call => (MouseMoveRequest)call.Args[0]!).ToList();
        var down = Last<MouseDownRequest>(fake, "mouseDown")!;
        var up = Last<MouseUpRequest>(fake, "mouseUp")!;
        Assert.Equal(2, moves.Count);
        Assert.Equal((150d, 260d), (moves[0].X, moves[0].Y));
        Assert.Equal(
            (fake.Pid, "w-mine", false),
            (moves[0].Target!.Pid, moves[0].Target!.WindowId, moves[0].Target!.Sheet)
        );
        Assert.Null(moves[0].Steps);
        Assert.Equal((150d, 260d, "left", moves[0].PointerHolder), (down.X, down.Y, down.Button, down.PointerHolder));
        Assert.Equal(
            (300d, 260d, 4, moves[0].PointerHolder),
            (moves[1].X, moves[1].Y, moves[1].Steps!.Value, moves[1].PointerHolder)
        );
        // Upstream also asserts `up.x` and `up.y` are undefined: the port's request has no such member.
        Assert.Equal(("left", moves[0].PointerHolder), (up.Button, up.PointerHolder));
    }

    [Fact]
    public async Task Requires_mouse_move_on_the_same_window_before_mouse_down_and_refuses_duplicate_button_presses()
    {
        var pair = List(Window("w-a", 100, 100, 300, 200), Window("w-b", 500, 100, 300, 200, focused: false));
        var (surface, fake, _) = await Mouse(new Scenario { ["listWindows"] = [pair] });
        await Rejects(surface.MouseDownAsync(Left, On("w-a")), "NOT_ACTIONABLE", @"screen\.mouse\.move");
        await Move(surface, 20, 30, On("w-a"));
        await Rejects(surface.MouseDownAsync(Left, On("w-b")), "NOT_ACTIONABLE", @"screen\.mouse\.move");
        await surface.MouseDownAsync(Left, On("w-a"));
        await Rejects(surface.MouseDownAsync(Left, On("w-a")), "NOT_ACTIONABLE", "already held down");
        await surface.MouseUpAsync(Right, On("w-a"));
        Assert.Empty(fake.Of("mouseUp"));
        await surface.MouseUpAsync(Left, On("w-a"));
        Assert.Single(fake.Of("mouseUp"));
    }

    [Fact]
    public async Task Refuses_out_of_bounds_moves_and_conflicting_pointer_actions_while_a_button_is_held_down()
    {
        var (surface, fake, _) = await Mouse();
        await Rejects(Move(surface, 450, 10), "NOT_ACTIONABLE", "outside");
        await Rejects(Move(surface, -1, 10), "NOT_ACTIONABLE", "outside");
        await Move(surface, 40, 40);
        await surface.MouseDownAsync(Left, Operation());
        await Rejects(Tap(surface, 50, 50), "NOT_ACTIONABLE", "mouse button is held down");
        Assert.Empty(fake.Of("pointer"));
        await surface.MouseUpAsync(Left, Operation());
        await Tap(surface, 50, 50);
        Assert.Single(fake.Of("pointer"));
    }

    [Fact]
    public async Task Releases_native_pointer_state_on_close_closeApp_and_restart_retries_failed_releases_and_skips_cleanup_when_mouse_was_unused()
    {
        var unused = await Mouse();
        await unused.Surface.CloseAsync(CancellationToken.None, 2_000);
        Assert.Empty(unused.Fake.Of("releasePointer"));

        var moved = await Mouse();
        await Move(moved.Surface, 40, 40);
        var moveHolder = MoveHolder(moved.Fake);
        await moved.Surface.CloseAsync(CancellationToken.None, 2_000);
        Assert.Equal([moveHolder], ReleasedHolders(moved.Fake));

        var onClose = await Mouse();
        await Move(onClose.Surface, 40, 40);
        await onClose.Surface.MouseDownAsync(Left, Operation());
        var holder = DownHolder(onClose.Fake);
        await onClose.Surface.CloseAsync(CancellationToken.None, 2_000);
        Assert.Equal([holder], ReleasedHolders(onClose.Fake));

        var transient = await Mouse(
            new Scenario { ["listWindows"] = [Win()], ["releasePointer"] = [Refused(), Released(1)] }
        );
        await Move(transient.Surface, 40, 40);
        await transient.Surface.MouseDownAsync(Left, Operation());
        var transientHolder = DownHolder(transient.Fake);
        await transient.Surface.CloseAppAsync(Operation(timeoutMs: 2_000));
        Assert.Equal([transientHolder, transientHolder], ReleasedHolders(transient.Fake));

        var retry = await Mouse(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["releasePointer"] = [Refused(), Refused(), Refused(), Released(1)],
            }
        );
        await Move(retry.Surface, 40, 40);
        await retry.Surface.MouseDownAsync(Left, Operation());
        var stuckHolder = DownHolder(retry.Fake);
        await retry.Surface.CloseAppAsync(Operation(timeoutMs: 2_000));
        Assert.Equal(3, retry.Fake.Of("releasePointer").Count);
        await retry.Surface.CloseAsync(CancellationToken.None, 2_000);
        Assert.Equal([stuckHolder, stuckHolder, stuckHolder, stuckHolder], ReleasedHolders(retry.Fake));

        var onRestart = await Mouse();
        await Move(onRestart.Surface, 40, 40);
        await onRestart.Surface.MouseDownAsync(DesktopMouseButton.Middle, Operation());
        await onRestart.Surface.OpenAppAsync(Operation(), restart: true);
        Assert.Single(onRestart.Fake.Of("releasePointer"));
    }

    [Fact]
    public async Task Tracks_uncertain_mouseDown_failures_for_cleanup_and_ignores_confirmed_not_delivered_refusals()
    {
        var refused = await Mouse(new Scenario { ["listWindows"] = [Win()], ["mouseDown"] = [Refused("covered")] });
        await Move(refused.Surface, 40, 40);
        await Rejects(refused.Surface.MouseDownAsync(Left, Operation()), "NOT_ACTIONABLE");
        await refused.Surface.MouseUpAsync(Left, Operation());
        Assert.Empty(refused.Fake.Of("mouseUp"));

        var uncertain = await Mouse(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["mouseDown"] = [Failure("ACTION_FAILED", "delivered_unverified", "lost")],
            }
        );
        await Move(uncertain.Surface, 40, 40);
        await Rejects(uncertain.Surface.MouseDownAsync(Left, Operation()), "ACTION_MAY_HAVE_COMMITTED");
        await uncertain.Surface.MouseUpAsync(Left, Operation());
        Assert.Single(uncertain.Fake.Of("mouseUp"));
    }

    [Fact]
    public async Task Omits_stale_coordinates_on_mouseUp_after_a_partially_delivered_mouseMove_so_the_driver_releases_at_its_last_waypoint()
    {
        var (surface, fake, _) = await Mouse(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["mouseMove"] = [Ok(null), Failure("TIMEOUT", "delivered_unverified", "timed out mid-drag")],
            }
        );
        await Move(surface, 50, 60);
        await surface.MouseDownAsync(Left, Operation());
        await Rejects(surface.MouseMoveAsync(300, 60, 20, Operation()), "ACTION_MAY_HAVE_COMMITTED");
        await surface.MouseUpAsync(Left, Operation());
        // Upstream also asserts `up.x` and `up.y` are undefined: the port's request has no such member.
        Assert.Equal("left", Last<MouseUpRequest>(fake, "mouseUp")!.Button);
    }

    [Fact]
    public async Task Invalidates_cached_pointer_position_after_another_physical_pointer_action_so_mouse_down_requires_a_fresh_move()
    {
        var (surface, fake, _) = await Mouse();
        await Move(surface, 50, 60);
        var firstHolder = MoveHolder(fake);
        await Tap(surface, 200, 60);
        await Rejects(surface.MouseDownAsync(Left, Operation()), "NOT_ACTIONABLE", @"screen\.mouse\.move");
        await surface.MouseMoveAsync(220, 60, 4, Operation());
        Assert.NotEqual(firstHolder, MoveHolder(fake));
    }

    [Fact]
    public async Task Still_releases_a_held_button_when_its_own_window_closed_mid_drag_while_refusing_a_closed_screen_from_releasing_another_window()
    {
        var pair = List(Window("w-a", 100, 100, 300, 200), Window("w-b", 500, 100, 300, 200, focused: false));
        var (surface, fake, _) = await Mouse(new Scenario { ["listWindows"] = [pair] });
        await Move(surface, 50, 60, On("w-a"));
        await surface.MouseDownAsync(Left, On("w-a"));
        await Rejects(surface.MouseUpAsync(Left, On("w-old")), "ACTION_FAILED");
        Assert.Empty(fake.Of("mouseUp"));
        await surface.MouseUpAsync(Left, On("w-b"));
        Assert.Empty(fake.Of("mouseUp"));
        fake.Rescript(new Scenario { ["listWindows"] = [List()] });
        await surface.MouseUpAsync(Left, On("w-a"));
        Assert.Equal("left", Last<MouseUpRequest>(fake, "mouseUp")!.Button);
    }

    [Fact]
    public async Task Refuses_mouse_down_when_a_sheet_opened_or_closed_between_mouse_move_and_mouse_down_without_an_observation()
    {
        var withSheet = Win(sheet: "s-1");
        var withoutSheet = Win();
        var (surface, fake, _) = await Mouse(
            new Scenario { ["listWindows"] = [withSheet, withSheet, withSheet, withoutSheet, withoutSheet] }
        );
        await Move(surface, 50, 60);
        await Rejects(surface.MouseDownAsync(Left, Operation()), "NOT_ACTIONABLE", "sheet.*closed");
        Assert.Empty(fake.Of("mouseDown"));
    }

    [Fact]
    public async Task Serializes_overlapping_mouse_down_mouse_up_and_tapAt_calls()
    {
        var downGate = Gate();
        var (surface, fake, _) = await Mouse(
            new Scenario { ["listWindows"] = [Win()], ["mouseDown"] = [Gated(downGate.Task)] }
        );
        await Move(surface, 50, 60);
        var down = surface.MouseDownAsync(Left, Operation());
        var tap = Tap(surface, 80, 60);
        var up = surface.MouseUpAsync(Left, Operation());
        downGate.SetResult();
        await down;
        await Rejects(tap, "NOT_ACTIONABLE", "mouse button is held down");
        await up;
        Assert.Empty(fake.Of("pointer"));
        Assert.Single(fake.Of("mouseUp"));
        Assert.Equal(DownHolder(fake), Last<MouseUpRequest>(fake, "mouseUp")!.PointerHolder);
    }

    [Fact]
    public async Task Preserves_ACTION_MAY_HAVE_COMMITTED_when_a_timeout_aborts_a_dispatched_pointer_call()
    {
        var gate = Gate();
        var (surface, fake, _) = await Mouse(
            new Scenario { ["listWindows"] = [Win()], ["pointer"] = [Gated(gate.Task)] }
        );
        // A timeout cancels both the call's token and its timeout token: the port's form of upstream's abort reason.
        using var controller = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource();
        var tap = Tap(surface, 50, 50, Operation(signal: controller.Token, timeoutSignal: timeout.Token));
        using var queuedController = new CancellationTokenSource();
        using var queuedTimeout = new CancellationTokenSource();
        var queuedMove = Move(
            surface,
            60,
            60,
            Operation(signal: queuedController.Token, timeoutSignal: queuedTimeout.Token)
        );
        await WaitFor(() => fake.Of("pointer").Count == 1);
        await queuedTimeout.CancelAsync();
        await queuedController.CancelAsync();
        await Rejects(queuedMove, "OPERATION_TIMEOUT");
        await timeout.CancelAsync();
        await controller.CancelAsync();
        await Rejects(tap, "ACTION_MAY_HAVE_COMMITTED");
        Assert.Empty(fake.Of("mouseMove"));
        gate.SetResult();
    }

    [Fact]
    public async Task Keeps_closeApp_ordered_before_an_overlapping_openApp_and_blocks_mouseDown_mid_close()
    {
        var (surface, fake, _) = await Mouse();
        await Task.WhenAll(surface.CloseAppAsync(Operation(timeoutMs: 5_000)), surface.OpenAppAsync(Operation()));
        Assert.Equal(2, fake.Of("launch").Count);
        Assert.Equal("w-mine", Assert.Single(await surface.ScreensAsync(Operation())).Id);

        var release = Gate();
        fake.Rescript(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["releasePointer"] = [Gated(release.Task, new ReleasedPointer(0))],
            }
        );
        await Move(surface, 50, 50);
        var closing = surface.CloseAppAsync(Operation(timeoutMs: 5_000));
        await WaitFor(() => fake.Of("releasePointer").Count == 1);
        var lateDown = Rejects(surface.MouseDownAsync(Left, Operation()), "INVALID_STATE");
        release.SetResult();
        await closing;
        await lateDown;
        Assert.Empty(fake.Of("mouseDown"));
    }

    [Fact]
    public async Task Prioritizes_active_held_button_holders_ahead_of_obsolete_position_only_holders_during_cleanup()
    {
        var (surface, fake, _) = await Mouse(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["releasePointer"] =
                [
                    new Answer
                    {
                        Ok = true,
                        Data = new ReleasedPointer(0),
                        SleepMs = 40,
                    },
                ],
            }
        );
        for (var i = 0; i < 4; i++)
        {
            await Move(surface, 20 + i, 20);
            await Tap(surface, 30, 30);
        }

        await Move(surface, 50, 50);
        await surface.MouseDownAsync(Left, Operation());
        var activeHolder = DownHolder(fake);
        await surface.CloseAsync(CancellationToken.None, 200);
        Assert.Equal(activeHolder, ReleasedHolders(fake)[0]);
    }

    [Fact]
    public async Task Allows_the_source_window_to_release_a_drag_after_moving_over_a_sibling_window_and_blocks_locator_secondaryTap_while_held()
    {
        var pair = List(Window("w-8032", 100, 100, 300, 200), Window("w-b", 500, 100, 300, 200, focused: false));
        var (surface, fake, byTestId) = await Launched(
            new Scenario { ["listWindows"] = [pair] },
            Physical with
            {
                Observe = true,
            }
        );
        await Move(surface, 50, 60, On("w-8032"));
        await surface.MouseDownAsync(Left, On("w-8032"));
        await Rejects(
            surface.PerformAsync(byTestId("sign-in"), new LocatorAction.SecondaryTap(), Operation()),
            "NOT_ACTIONABLE",
            "mouse button is held down"
        );
        Assert.Empty(fake.Acted());
        await Move(surface, 50, 60, On("w-b"));
        await surface.MouseUpAsync(Left, On("w-8032"));
        Assert.Single(fake.Of("mouseUp"));
    }

    [Fact]
    public async Task Blocks_mouseDown_during_app_restart_preserves_FIRST_SCREEN_release_across_window_replacement_and_retries_unresolved_held_releases_before_fresh_input()
    {
        var restartRelease = Gate();
        var restarting = await Mouse(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["releasePointer"] = [Gated(restartRelease.Task, new ReleasedPointer(0))],
            }
        );
        await Move(restarting.Surface, 40, 40);
        var restart = restarting.Surface.OpenAppAsync(Operation(), restart: true);
        await WaitFor(() => restarting.Fake.Of("releasePointer").Count == 1);
        var midRestartDown = Rejects(restarting.Surface.MouseDownAsync(Left, Operation()), "INVALID_STATE");
        restartRelease.SetResult();
        await restart;
        await midRestartDown;
        Assert.Empty(restarting.Fake.Of("mouseDown"));

        Scenario Listing(params object[] windows) => new() { ["listWindows"] = [List(windows)] };

        var replaced = await Mouse(Listing(Window("w-8032", 100, 200)));
        await Move(replaced.Surface, 40, 40, On(OperationContext.FirstScreen));
        await replaced.Surface.MouseDownAsync(Left, On(OperationContext.FirstScreen));
        replaced.Fake.Rescript(Listing());
        await replaced.Surface.ScreensAsync(Operation());
        replaced.Fake.Rescript(Listing(Window("w-new", 100, 200)));
        await replaced.Surface.ScreensAsync(Operation());
        await replaced.Surface.MouseUpAsync(Left, On(OperationContext.FirstScreen));
        Assert.Single(replaced.Fake.Of("mouseUp"));

        var explicitReplaced = await Mouse(Listing(Window("w-first", 100, 200)));
        await Move(explicitReplaced.Surface, 40, 40, On("w-first"));
        await explicitReplaced.Surface.MouseDownAsync(Left, On("w-first"));
        explicitReplaced.Fake.Rescript(Listing());
        await explicitReplaced.Surface.ScreensAsync(Operation());
        explicitReplaced.Fake.Rescript(Listing(Window("w-replacement", 100, 200)));
        await explicitReplaced.Surface.ScreensAsync(Operation());
        await explicitReplaced.Surface.MouseUpAsync(Left, On(OperationContext.FirstScreen));
        Assert.Empty(explicitReplaced.Fake.Of("mouseUp"));
        await explicitReplaced.Surface.MouseUpAsync(Left, On("w-first"));
        Assert.Single(explicitReplaced.Fake.Of("mouseUp"));

        var drainGate = Gate();
        var stuck = await Mouse(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["releasePointer"] =
                [
                    Refused(),
                    Refused(),
                    Refused(),
                    Refused("still locked"),
                    Gated(drainGate.Task, new ReleasedPointer(0)),
                    new Answer
                    {
                        Ok = true,
                        Data = new ReleasedPointer(0),
                        SleepMs = 100,
                    },
                    Released(1),
                ],
            }
        );
        await Move(stuck.Surface, 40, 40);
        await stuck.Surface.MouseDownAsync(Left, Operation());
        await stuck.Surface.OpenAppAsync(Operation(), restart: true);
        await Rejects(Tap(stuck.Surface, 50, 50), "NOT_ACTIONABLE", "could not be released");
        using var cancel = new CancellationTokenSource();
        var cancelledDrain = Tap(stuck.Surface, 50, 50, Operation(signal: cancel.Token));
        await WaitFor(() => stuck.Fake.Of("releasePointer").Count == 5);
        await cancel.CancelAsync();
        await Rejects(cancelledDrain, "CANCELLED");
        await Rejects(Tap(stuck.Surface, 50, 50, Operation(timeoutMs: 15)), "OPERATION_TIMEOUT");
        Assert.Empty(stuck.Fake.Of("pointer"));
        await Tap(stuck.Surface, 50, 50);
        Assert.Single(stuck.Fake.Of("pointer"));

        var stuckOnClose = await Mouse(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["releasePointer"] = [Refused(), Refused(), Refused(), Released(1)],
            }
        );
        await Move(stuckOnClose.Surface, 40, 40);
        await stuckOnClose.Surface.MouseDownAsync(Left, Operation());
        await stuckOnClose.Surface.CloseAppAsync(Operation(timeoutMs: 5_000));
        await stuckOnClose.Surface.MouseUpAsync(Left, Operation());
        Assert.Equal(4, stuckOnClose.Fake.Of("releasePointer").Count);
        await Rejects(stuckOnClose.Surface.MouseUpAsync(Left, Operation()), "INVALID_STATE");
    }

    [Fact]
    public async Task Rotates_holder_on_non_drag_move_to_a_different_window_and_checks_sheet_identity_on_a_second_button_press()
    {
        var pair = List(Window("w-a", 100, 100, 300, 200), Window("w-b", 500, 100, 300, 200));
        var (surface, fake, _) = await Mouse(
            new Scenario
            {
                ["listWindows"] = [pair],
                ["mouseMove"] =
                [
                    Ok(null),
                    Ok(null),
                    Failure("TIMEOUT", "delivered_unverified", "timed out mid-drag"),
                    Ok(null),
                ],
            }
        );
        await Move(surface, 50, 60, On("w-a"));
        var holderA = MoveHolder(fake);
        await surface.MouseMoveAsync(50, 60, 5, On("w-b"));
        var holderB = MoveHolder(fake);
        Assert.NotEqual(holderA, holderB);

        await surface.MouseDownAsync(Left, On("w-b"));
        await Rejects(surface.MouseMoveAsync(200, 60, 10, On("w-b")), "ACTION_MAY_HAVE_COMMITTED");
        await surface.MouseUpAsync(Left, On("w-b"));
        await surface.MouseMoveAsync(50, 60, 5, On("w-a"));
        Assert.NotEqual(holderB, MoveHolder(fake));

        await Move(surface, 50, 60, On("w-b"));
        await surface.MouseDownAsync(Left, On("w-b"));
        fake.Rescript(new Scenario { ["listWindows"] = [List(Window("w-b", 500, 100, 300, 200, sheet: "s-new"))] });
        await Rejects(surface.MouseDownAsync(Right, On("w-b")), "NOT_ACTIONABLE", "sheet opened");
    }

    [Fact]
    public async Task Refuses_mouse_down_when_the_window_moved_since_mouse_move()
    {
        var beforeRaise = await Mouse(new Scenario { ["listWindows"] = [Win(100, 100)] });
        await Move(beforeRaise.Surface, 50, 60);
        beforeRaise.Fake.Rescript(new Scenario { ["listWindows"] = [Win(240, 100)] });
        await Rejects(beforeRaise.Surface.MouseDownAsync(Left, Operation()), "NOT_ACTIONABLE", "window moved");
        Assert.Single(beforeRaise.Fake.Of("focusWindow"));
        Assert.Empty(beforeRaise.Fake.Of("mouseDown"));
        await Move(beforeRaise.Surface, 50, 60);
        await beforeRaise.Surface.MouseDownAsync(Left, Operation());
        Assert.Single(beforeRaise.Fake.Of("mouseDown"));

        var listCalls = 0;
        var shiftOnRaise = await Mouse(
            new Scenario
            {
                ["listWindows"] =
                [
                    Windows(_ =>
                    {
                        listCalls++;
                        return [Window("w-1", listCalls >= 5 ? 260 : 100, 100, 300, 200)];
                    }),
                ],
            }
        );
        await Move(shiftOnRaise.Surface, 50, 60);
        await Rejects(shiftOnRaise.Surface.MouseDownAsync(Left, Operation()), "NOT_ACTIONABLE", "window moved");
        Assert.Equal(2, shiftOnRaise.Fake.Of("focusWindow").Count);
        Assert.Empty(shiftOnRaise.Fake.Of("mouseDown"));
    }

    [Fact]
    public async Task Clears_cached_pointerPosition_after_a_delivered_mouseDown_failure_and_keeps_closingApp_set_across_queued_closes()
    {
        var failedDown = await Mouse(
            new Scenario
            {
                ["listWindows"] = [Win()],
                ["mouseDown"] = [Failure("ACTION_FAILED", "delivered_unverified", "pointer moved away")],
            }
        );
        await Move(failedDown.Surface, 40, 40);
        var initialHolder = MoveHolder(failedDown.Fake);
        await Rejects(failedDown.Surface.MouseDownAsync(Left, Operation()), "ACTION_MAY_HAVE_COMMITTED");
        await failedDown.Surface.MouseUpAsync(Left, Operation());
        await failedDown.Surface.MouseMoveAsync(80, 40, 5, Operation());
        Assert.NotEqual(initialHolder, MoveHolder(failedDown.Fake));

        var secondClose = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = Gate();
        var closing = await Mouse();
        var lookupCalls = 0;
        closing.Fake.CarryingLookup = async () =>
        {
            if (Interlocked.Increment(ref lookupCalls) == 1)
            {
                return null;
            }

            secondStarted.TrySetResult();
            await secondClose.Task;
            return [];
        };
        var close1 = closing.Surface.CloseAppAsync(Operation(timeoutMs: 5_000));
        var close2 = closing.Surface.CloseAppAsync(Operation(timeoutMs: 5_000));
        await Rejects(close1, message: "looking for its launch token failed");
        await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Rejects(Move(closing.Surface, 40, 40), "INVALID_STATE", "closing or restarting");
        secondClose.SetResult();
        await close2;
    }
}
