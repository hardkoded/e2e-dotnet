// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.EngineInput;

/// <summary>Upstream's <c>describe('deterministic actions')</c> of <c>packages/mobile/tests/unit/engine-input.test.ts</c>.</summary>
public sealed class DeterministicActionsTests
{
    private static readonly TimeSpan ShortTransition = TimeSpan.FromMilliseconds(100);

    private static Harness WithTransition(int milliseconds) =>
        Harness.Create(options => options with { TransitionMilliseconds = milliseconds });

    private static Task Tap(DeviceSession session, SemanticNode node) =>
        session.PerformAsync(node, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None);

    /// <summary>
    /// Taps with the clock stopped. A press that goes out without asking for a delay is one that neither settled nor
    /// waited out a transition budget. The delay is what stands for the wait, whatever the machine's speed.
    /// </summary>
    private static async Task TapsAtOnce(Harness h, DeviceSession session, SemanticNode node, string expected)
    {
        var delays = h.Delays.Count;
        await Tap(session, node);
        Assert.Equal(delays, h.Delays.Count);
        JsonAssert.Args(expected, h.Fake.LastArgs("interactions.press"));
    }

    private static int Presses(Harness h) => h.Fake.Methods().Count(method => method == "interactions.press");

    private static int Snapshots(Harness h) => h.Fake.Methods().Count(method => method == "capture.snapshot");

    [Fact]
    public async Task Acts_at_once_and_without_settling_on_a_control_that_was_already_on_screen_before_the_last_action()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);

        // Two looks at the screen: the second is the one the action resolves from, the first stands for the screen before the launch.
        await Observed(session, "About");
        await Tap(session, await Observed(session, "Back"));
        var looks = Snapshots(h);
        await TapsAtOnce(h, session, await Observed(session, "About"), """{"ref":"@e4"}""");

        // The observation the tap resolves from is the only new look: nothing is waited out or found again.
        Assert.Equal(looks + 1, Snapshots(h));
    }

    [Fact]
    public async Task Gives_a_control_that_came_with_the_last_action_the_transition_budget_before_acting_on_it()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        await Tap(session, await Observed(session, "Back"));

        // The next look shows a control that was not there before the tap: a sheet's button.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshotWith(Submit()));
        var submit = await Observed(session, "Submit");
        var delays = h.Delays.Count;
        await Tap(session, submit);
        Assert.True(h.Delays.Skip(delays).Sum(delay => delay.TotalMilliseconds) >= ShortTransition.TotalMilliseconds);
        JsonAssert.Args("""{"ref":"@e11"}""", h.Fake.LastArgs("interactions.press"));
    }

    [Fact]
    public async Task Acts_on_a_control_that_came_with_the_last_action_where_a_fresh_snapshot_lists_it_once_the_budget_has_passed()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        await Tap(session, await Observed(session, "Back"));

        // Android reports a sliding modal's frames in flight: the button is first seen below the screen, and lands on
        // it with a new ref by the time the budget has passed.
        JsonObject submit(double y, string reference) =>
            FakeDeviceClient.SettingsSnapshotWith(
                Submit(reference, y, type: "android.widget.Button", identifier: "submit")
            );
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => submit(2000, "@e11"));
        var inFlight = await Observed(session, "Submit");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => submit(600, "@e42"));
        await Tap(session, inFlight);
        JsonAssert.Args("""{"ref":"@e42"}""", h.Fake.LastArgs("interactions.press"));

        // A missing control must be resolved again before any input is dispatched.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        await Tap(session, await Observed(session, "Back"));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => submit(600, "@e42"));
        var landed = await Observed(session, "Submit");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        var presses = Presses(h);
        var stale = await Assert.ThrowsAsync<EngineException>(() => Tap(session, landed));
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
        Assert.Equal(presses, Presses(h));
    }

    [Fact]
    public async Task Does_not_tap_a_recycled_ref_when_a_native_button_becomes_a_tab_during_relocation()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        await Tap(session, await Observed(session, "Back"));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SettingsSnapshotWith(Submit("@e11", 600, "Chat"))
        );
        var chat = await Observed(session, "Chat");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SettingsSnapshotWith(
                N("@e10", index: 10, parentIndex: 0, depth: 1, type: "tab-bar"),
                N("@e12", index: 11, parentIndex: 10, depth: 2, type: "button", label: "Chat"),
                N("@e11", index: 12, parentIndex: 10, depth: 2, type: "button", label: "Orders")
            )
        );
        var presses = Presses(h);
        var stale = await Assert.ThrowsAsync<EngineException>(() => Tap(session, chat));
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
        Assert.Equal(presses, Presses(h));

        await Tap(session, await Observed(session, "Chat"));
        JsonAssert.Args("""{"ref":"@e12"}""", h.Fake.LastArgs("interactions.press"));
    }

    public static TheoryData<string, string> KeyboardOpens()
    {
        var data = new TheoryData<string, string>();
        foreach (
            var action in new[] { "tap", "focus", "fill", "clear", "type", "press character", "focused character" }
        )
        {
            foreach (var signal in new[] { "measured", "tree" })
            {
                data.Add(action, signal);
            }
        }

        return data;
    }

    private static readonly JsonObject VisibleKeyboard = new()
    {
        ["kind"] = "visible",
        ["frame"] = new JsonObject
        {
            ["x"] = 0,
            ["y"] = 580,
            ["width"] = 390,
            ["height"] = 264,
        },
    };

    private static readonly JsonObject AbsentKeyboard = new() { ["kind"] = "absent" };

    /// <summary>The Settings screen with the About cell moved up to a new ref, as the app lays it out once the keyboard transition ends.</summary>
    private static IEnumerable<RawNode> AboutLanded(IEnumerable<RawNode> nodes) =>
        nodes.Select(node =>
            node.Identifier == "ABOUT" || node.Label == "About"
                ? node with
                {
                    Ref = "@e42",
                    Rect = new Rect(0, 200, 390, 44),
                }
                : node
        );

    [Theory]
    [MemberData(nameof(KeyboardOpens))]
    public async Task Reobserves_after_action_when_signal_keyboard_state_changes_before_the_control_moves(
        string action,
        string signal
    )
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        var keyboardNode = N("@keyboard", index: 11, type: "Keyboard", rect: new Rect(0, 580, 390, 264));
        JsonObject Visible(IEnumerable<RawNode> nodes) =>
            signal == "measured"
                ? FakeDeviceClient.SnapshotOf(nodes, ("keyboard", VisibleKeyboard.DeepClone()))
                : FakeDeviceClient.SnapshotOf([.. nodes, keyboardNode]);
        var search = await Observed(session, "Search");
        switch (action)
        {
            case "type":
                await session.Surface.TypeTextAsync("blue", replace: false);
                break;
            case "focused character":
                await session.PressAsync("a", CancellationToken.None);
                break;
            case "press character":
                await session.PerformAsync(
                    search,
                    new LocatorAction.Press("a"),
                    OperationContext.Test,
                    CancellationToken.None
                );
                break;
            case "fill":
                await session.PerformAsync(
                    search,
                    new LocatorAction.Fill("blue"),
                    OperationContext.Test,
                    CancellationToken.None
                );
                break;
            case "clear":
                await session.PerformAsync(
                    search,
                    new LocatorAction.Clear(),
                    OperationContext.Test,
                    CancellationToken.None
                );
                break;
            case "focus":
                await session.PerformAsync(
                    search,
                    new LocatorAction.Focus(),
                    OperationContext.Test,
                    CancellationToken.None
                );
                break;
            default:
                await session.PerformAsync(
                    search,
                    new LocatorAction.Tap(),
                    OperationContext.Test,
                    CancellationToken.None
                );
                break;
        }

        // The first stale layout already reports the keyboard, as in the live probe.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Visible(SettingsNodes));
        var stale = await Observed(session, "About");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Visible(AboutLanded(SettingsNodes)));

        await Tap(session, stale);

        JsonAssert.Args("""{"ref":"@e42"}""", h.Fake.LastArgs("interactions.press"));
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("focused Enter")]
    [InlineData("dismiss")]
    public async Task Reobserves_after_action_hides_the_keyboard_before_the_control_moves(string action)
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(SettingsNodes, ("keyboard", VisibleKeyboard.DeepClone()))
        );
        var search = await Observed(session, "Search");
        switch (action)
        {
            case "Enter":
                await session.PerformAsync(
                    search,
                    new LocatorAction.Press("Enter"),
                    OperationContext.Test,
                    CancellationToken.None
                );
                break;
            case "focused Enter":
                await session.PressAsync("Enter", CancellationToken.None);
                break;
            default:
                await session.DismissKeyboardAsync(CancellationToken.None);
                break;
        }

        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(SettingsNodes, ("keyboard", AbsentKeyboard.DeepClone()))
        );
        var stale = await Observed(session, "About");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(AboutLanded(SettingsNodes), ("keyboard", AbsentKeyboard.DeepClone()))
        );

        await Tap(session, stale);

        JsonAssert.Args("""{"ref":"@e42"}""", h.Fake.LastArgs("interactions.press"));
    }

    [Theory]
    [InlineData("type")]
    [InlineData("fill")]
    [InlineData("clear")]
    public async Task Keeps_unchanged_controls_immediate_after_action_when_keyboard_state_is_unchanged(string action)
    {
        foreach (var visible in new[] { false, true })
        {
            var h = WithTransition(120);
            var session = await OpenAttempt(h);
            h.Clock.Advance(TimeSpan.FromMilliseconds(150));
            h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
                FakeDeviceClient.SnapshotOf(
                    SettingsNodes,
                    ("keyboard", (visible ? VisibleKeyboard : AbsentKeyboard).DeepClone())
                )
            );
            var search = await Observed(session, "Search");
            switch (action)
            {
                case "type":
                    await session.Surface.TypeTextAsync("blue", replace: false);
                    break;
                case "fill":
                    await session.PerformAsync(
                        search,
                        new LocatorAction.Fill("blue"),
                        OperationContext.Test,
                        CancellationToken.None
                    );
                    break;
                default:
                    await session.PerformAsync(
                        search,
                        new LocatorAction.Clear(),
                        OperationContext.Test,
                        CancellationToken.None
                    );
                    break;
            }

            await TapsAtOnce(h, session, await Observed(session, "About"), """{"ref":"@e4"}""");
        }
    }

    [Fact]
    public async Task Acts_on_the_duplicate_nearest_where_the_control_was_when_a_fresh_snapshot_lists_several_alike()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        await Tap(session, await Observed(session, "Back"));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SettingsSnapshotWith(Submit("@e11", 600, "Add"))
        );
        var arriving = await Observed(session, "Add");

        // A list of rows that each carry an identical Add button: the row the test meant has settled 10 points lower.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SettingsSnapshotWith(Submit("@e20", 200, "Add"), Submit("@e21", 610, "Add", index: 11))
        );
        await Tap(session, arriving);
        JsonAssert.Args("""{"ref":"@e21"}""", h.Fake.LastArgs("interactions.press"));
    }

    [Fact]
    public async Task Gives_a_control_that_moved_with_the_last_action_the_budget_too_and_skips_it_once_the_budget_has_elapsed()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        await Tap(session, await Observed(session, "Back"));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                SettingsNodes.Select(node =>
                    node.Identifier == "ABOUT" || node.Label == "About"
                        ? node with
                        {
                            Rect = new Rect(0, 300, 390, 44),
                        }
                        : node
                )
            )
        );
        var delays = h.Delays.Count;
        await Tap(session, await Observed(session, "About"));
        Assert.True(h.Delays.Skip(delays).Sum(delay => delay.TotalMilliseconds) >= ShortTransition.TotalMilliseconds);

        // Well after the last action, nothing waits.
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        await TapsAtOnce(h, session, await Observed(session, "About"), """{"ref":"@e4"}""");
    }

    [Fact]
    public async Task Fills_goes_back_and_taps_at_a_point_without_settling_the_agent_keeps_the_settle_path()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var search = await Observed(session, "Search");
        await session.PerformAsync(
            search,
            new LocatorAction.Fill("blue"),
            OperationContext.Test,
            CancellationToken.None
        );
        JsonAssert.Args("""{"ref":"@e7","text":"blue"}""", h.Fake.LastArgs("interactions.fill"));
        await session.BackAsync(OperationContext.Test, CancellationToken.None);
        JsonAssert.Args("{}", h.Fake.LastArgs("command.back"));
        var point = new Point(10, 20);
        await session.PerformAtAsync(point, new PointerAction.Tap(), OperationContext.Test, CancellationToken.None);
        JsonAssert.Args("""{"x":10,"y":20}""", h.Fake.LastArgs("interactions.press"));
        await session.PerformAtAsync(
            point,
            new PointerAction.DoubleTap(),
            OperationContext.Test,
            CancellationToken.None
        );
        JsonAssert.Args("""{"x":10,"y":20,"count":2}""", h.Fake.LastArgs("interactions.press"));
        await session.PerformAtAsync(
            point,
            new PointerAction.LongPress(TimeSpan.FromMilliseconds(700)),
            OperationContext.Test,
            CancellationToken.None
        );
        JsonAssert.Args("""{"x":10,"y":20,"durationMs":700}""", h.Fake.LastArgs("interactions.longPress"));
        await session.PerformAtAsync(
            point,
            new PointerAction.LongPress(),
            OperationContext.Test,
            CancellationToken.None
        );
        JsonAssert.Args("""{"x":10,"y":20,"durationMs":1000}""", h.Fake.LastArgs("interactions.longPress"));
        await session.PerformAtAsync(
            point,
            new PointerAction.SwipeTo(new Point(10, 300)),
            OperationContext.Test,
            CancellationToken.None
        );
        JsonAssert.Args(
            """{"from":{"x":10,"y":20},"to":{"x":10,"y":300},"postGestureStabilization":false}""",
            h.Fake.LastArgs("interactions.swipe")
        );
        await session.PerformAtAsync(
            point,
            new PointerAction.SwipeTo(new Point(10, 300), TimeSpan.FromMilliseconds(400)),
            OperationContext.Test,
            CancellationToken.None
        );
        JsonAssert.Args("""{"x":10,"y":20,"dx":0,"dy":280,"durationMs":400}""", h.Fake.LastArgs("interactions.pan"));
        Assert.Equal(["tap", "doubleTap", "longPress", "swipeTo"], DeviceActions.PointerActionKinds);

        var about = await Observed(session, "About");
        await session.PerformAsync(about, new LocatorAction.Tap(), OperationContext.Agent, CancellationToken.None);
        JsonAssert.Args("""{"ref":"@e4","settle":true,"settleQuietMs":150}""", h.Fake.LastArgs("interactions.press"));
        JsonAssert.PressesCarryASignal(h.Fake);
    }

    [Fact]
    public async Task Fails_a_point_swipe_agent_device_refuses_as_off_its_viewport_as_NOT_ACTIONABLE_naming_duration_only_when_the_keyboard_cut_an_untimed_swipe()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        Func<JsonNode?> Refuse(double width, int height, int x, int y) =>
            () =>
                throw new AgentDeviceError(
                    "INVALID_ARGS",
                    $"Gesture point ({x}, {y}) is outside the usable area of the {width}x{height} viewport",
                    new Dictionary<string, object?>
                    {
                        ["reason"] = "GESTURE_TRAJECTORY_OUT_OF_BOUNDS",
                        ["viewport"] = new JsonObject
                        {
                            ["x"] = 0,
                            ["y"] = 0,
                            ["width"] = width,
                            ["height"] = height,
                        },
                        ["sample"] = new JsonObject
                        {
                            ["offsetMs"] = 100,
                            ["point"] = new JsonObject { ["x"] = x, ["y"] = y },
                        },
                        ["hint"] =
                            "Use the coordinate units snapshot reports: points on Apple platforms, not screenshot pixels.",
                    }
                )
                {
                    Reported = true,
                };
        Task Swipe(TimeSpan? duration, OperationContext context) =>
            session.PerformAtAsync(
                new Point(201, 261),
                new PointerAction.SwipeTo(new Point(201, 610), duration),
                context,
                CancellationToken.None
            );
        async Task RefusedWith(Func<JsonNode?> respond, TimeSpan? duration, string hint)
        {
            h.Fake.Respond("interactions.swipe", _ => respond());
            h.Fake.Respond("interactions.pan", _ => respond());
            var failure = await Assert.ThrowsAsync<EngineException>(() => Swipe(duration, OperationContext.Test));
            Assert.Equal(EngineErrorCodes.NotActionable, failure.Code);
            Assert.False(failure.Retryable);
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(failure.Message, hint), failure.Message);
        }

        const string keyboardHint =
            @"Hint: Nothing was sent\. The open soft keyboard cuts the 844-point screen .*pass duration to send the path as given, across the keyboard\.\z";
        const string ownHint = "viewport Hint: Use the coordinate units";

        // No observation before the swipe: the screen is read when the refusal needs it.
        await RefusedWith(Refuse(390, 500, 201, 610), null, keyboardHint);
        await RefusedWith(Refuse(390, 500, 201, 610), TimeSpan.FromMilliseconds(100), ownHint);
        // The agent's swipe_at takes no duration, so its hint names what it can do.
        h.Fake.Respond("interactions.swipe", _ => Refuse(390, 500, 201, 610)());
        var agent = await Assert.ThrowsAsync<EngineException>(() => Swipe(null, OperationContext.Agent));
        Assert.Matches(
            @"soft keyboard cuts the 844-point screen .*dismiss the keyboard first, or end the swipe above it\.\z",
            agent.Message
        );
        await RefusedWith(Refuse(390, 500, 0, 400), null, ownHint);
        await RefusedWith(Refuse(390, 500, 603, 1800), null, ownHint);
        await RefusedWith(Refuse(390, 844, 201, 5000), null, ownHint);
        await RefusedWith(Refuse(844, 390, 201, 610), null, ownHint);
        // A viewport under a point narrower than the screen is another screen in points.
        await RefusedWith(Refuse(389.5, 500, 201, 610), null, ownHint);
    }

    // .NET-only: upstream's operation always carries an origin. A caller of the members that take no context (the ones IEngineSession had
    // before it) is the agent, and the obsolete Origin property still names who it is until it is removed.
    [Fact]
    public async Task NET_only_an_action_that_carries_no_context_settles_as_the_agent_unless_the_obsolete_session_origin_says_a_test()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var about = await Observed(session, "About");

        await session.PerformAsync(about, new LocatorAction.Tap(), CancellationToken.None);
        JsonAssert.Args("""{"ref":"@e4","settle":true,"settleQuietMs":150}""", h.Fake.LastArgs("interactions.press"));

#pragma warning disable CS0618 // The property under test.
        session.Origin = ActionOrigin.Test;
#pragma warning restore CS0618
        await session.PerformAsync(about, new LocatorAction.Tap(), CancellationToken.None);
        JsonAssert.Args("""{"ref":"@e4"}""", h.Fake.LastArgs("interactions.press"));
    }

    [Fact]
    public async Task Does_not_dispatch_an_action_whose_transition_wait_was_cancelled()
    {
        var h = WithTransition(300);
        h.Waits.Wait = (_, token) => Task.Delay(Timeout.Infinite, token);
        var session = await OpenAttempt(h);
        var about = await Observed(session, "About");
        using var controller = new CancellationTokenSource();
        controller.CancelAfter(TimeSpan.FromMilliseconds(20));
        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.Tap(), OperationContext.Test, controller.Token)
        );
        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Treats_every_control_as_arriving_after_a_launch_even_one_the_previous_screen_also_had()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        await Observed(session, "About");

        // A relaunch: the same About cell at the same place is on the new screen too.
        await session.RestartAsync(CancellationToken.None);
        var delays = h.Delays.Count;
        await Tap(session, await Observed(session, "About"));
        Assert.True(h.Delays.Skip(delays).Sum(delay => delay.TotalMilliseconds) >= ShortTransition.TotalMilliseconds);
    }

    [Fact]
    public async Task Does_not_count_a_toggle_already_in_the_wanted_state_as_an_action()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));

        // Airplane Mode reads unchecked, so uncheck sends nothing.
        await session.PerformAsync(
            await Observed(session, "Airplane Mode"),
            new LocatorAction.Uncheck(),
            OperationContext.Test,
            CancellationToken.None
        );
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SettingsSnapshotWith(Submit("@e11", 600, "Save"))
        );
        await TapsAtOnce(h, session, await Observed(session, "Save"), """{"ref":"@e11"}""");
    }

    private static LocatorAction Swipe(
        ScrollDirection direction = ScrollDirection.Down,
        bool continuation = false,
        double distance = 0.5
    ) => new LocatorAction.Swipe(direction, distance, TimeSpan.FromMilliseconds(400), Continuation: continuation);

    /// <summary>The screen root as a swipe names it, without a look: a swipe of the screen needs only its ref.</summary>
    private static SemanticNode ScreenRoot() => new SemanticNode(new NodeRef(SnapshotProjection.RootId, ""));

    private static int Scrolls(Harness h) => h.Fake.Calls.Count(call => call.Method == "interactions.pan");

    /// <summary>iOS can report the same stationary text field on either side of the keyboard transition.</summary>
    private static JsonObject Composer(bool focused, string reference = "@e7") =>
        FakeDeviceClient.SnapshotOf(
            RawNodes.SettingsNodes.Select(node =>
                node.Label == "Search"
                    ? node with
                    {
                        Identifier = "composer",
                        Focused = focused,
                        Ref = reference,
                    }
                    : node
            )
        );

    private static LocatorExpression TestIdQuery(string testId) =>
        LocatorExpression.For("testid", TextMatch.FromString(testId), new TextMatchOptions(), nameof(testId));

    private static Task<IReadOnlyList<SemanticNode>> Located(DeviceSession session, LocatorExpression expression) =>
        session.LocateAsync(expression, TimeSpan.FromSeconds(5), CancellationToken.None);

    private static Task Focus(DeviceSession session, SemanticNode node) =>
        session.PerformAsync(node, new LocatorAction.Focus(), OperationContext.Test, CancellationToken.None);

    [Fact]
    public async Task Keeps_the_iOS_caret_on_refocus_but_still_taps_and_switches_fields_without_a_second_wait()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                RawNodes
                    .SettingsNodes.Select(node =>
                        node.Label == "Search" ? node with { Identifier = "composer", Focused = true } : node
                    )
                    .Append(
                        RawNodes.N(
                            "@e20",
                            index: 20,
                            type: "text-field",
                            label: "Subject",
                            rect: new Rect(20, 185, 180, 30)
                        )
                    )
            )
        );
        h.Clock.Advance(TimeSpan.FromMilliseconds(120));
        var field = (await Located(session, TestIdQuery("composer")))[0];
        await Focus(session, field);
        await Focus(session, field);
        Assert.Equal(0, Presses(h));
        await Tap(session, field);
        JsonAssert.Args("""{"ref":"@e7"}""", h.Fake.LastArgs("interactions.press"));

        var subject = await Observed(session, "Subject");
        var delays = h.Delays.Count;
        await Focus(session, subject);
        JsonAssert.Args("""{"ref":"@e20"}""", h.Fake.LastArgs("interactions.press"));
        Assert.Equal(delays, h.Delays.Count);
    }

    [Fact]
    public async Task Preserves_focus_acquired_after_tapping_a_placeholder_even_if_the_first_read_is_slow()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Composer(false));
        var placeholder = await Observed(session, "About");
        await Tap(session, placeholder);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            h.Clock.Advance(TimeSpan.FromMilliseconds(150));
            return Composer(false);
        });
        var field = await Observed(session, "Search");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Composer(true));
        var stale = await Assert.ThrowsAsync<EngineException>(() => Focus(session, field));
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
        var current = await Observed(session, "Search");
        await Focus(session, current);
        JsonAssert.Args("""{"ref":"@e4"}""", h.Fake.LastArgs("interactions.press"));
    }

    [Fact]
    public async Task Refocuses_an_unmoved_field_that_lost_focus_while_the_previous_action_settled()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Composer(true));
        var other = await Observed(session, "About");
        await Tap(session, other);
        var field = await Observed(session, "Search");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Composer(false, "@e42"));
        var stale = await Assert.ThrowsAsync<EngineException>(() => Focus(session, field));
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
        var current = await Observed(session, "Search");
        await Focus(session, current);
        JsonAssert.Args("""{"ref":"@e42"}""", h.Fake.LastArgs("interactions.press"));
    }

    [Fact]
    public async Task Lets_the_scoped_locator_find_a_second_row_when_another_identical_field_moves_into_its_place()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        static RawNode[] Row(int index, double y)
        {
            var rect = new Rect(40, y, 160, 40);
            return
            [
                RawNodes.N(
                    $"@e{index}",
                    index: index,
                    parentIndex: 0,
                    depth: 1,
                    type: "cell",
                    identifier: $"row-{index}",
                    rect: rect
                ),
                RawNodes.N(
                    $"@e{index + 1}",
                    index: index + 1,
                    parentIndex: index,
                    depth: 2,
                    type: "text-field",
                    label: "Quantity",
                    rect: rect,
                    focused: index == 9
                ),
            ];
        }

        double offset = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([
                .. RawNodes.SettingsNodes.Take(7),
                .. Row(7, 220 + offset),
                .. Row(9, 280 + offset),
            ])
        );
        Task<IReadOnlyList<SemanticNode>> quantity() =>
            Located(
                session,
                LocatorExpression.ForRole("textbox", null, new RoleOptions()) with
                {
                    Parent = TestIdQuery("row-9"),
                }
            );
        var before = await Observed(session, "About");
        await Tap(session, before);
        var target = (await quantity())[0];
        offset = 60;
        var stale = await Assert.ThrowsAsync<EngineException>(() => Focus(session, target));
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
        var next = (await quantity())[0];
        await Focus(session, next);
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Reports_mobile_debug_phases_without_device_arguments_counting_only_actual_waits_and_dispatches()
    {
        var h = WithTransition(120);
        var timings = new List<(string Phase, double Ms)>();
        var session = await OpenAttempt(h, onTiming: (phase, ms) => timings.Add((phase, ms)));
        var root = await RootOf(session);
        await session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None);
        h.Clock.Advance(TimeSpan.FromSeconds(2));
        var field = await Observed(session, "Search");
        await session.PerformAsync(
            field,
            new LocatorAction.Fill("private-value", Sensitive: true),
            OperationContext.Test,
            CancellationToken.None
        );

        Assert.Equal([("mobile.wait.transition", 120d)], timings.Where(t => t.Phase == "mobile.wait.transition"));
        Assert.Equal(Snapshots(h), timings.Count(t => t.Phase == "mobile.snapshot"));
        Assert.Equal(
            ["mobile.launch", "mobile.wait.transition", "mobile.swipe", "mobile.relocate", "mobile.input"],
            timings.Where(t => t.Phase != "mobile.snapshot").Select(t => t.Phase)
        );
    }

    [Fact]
    public async Task Keeps_device_errors_intact_when_the_timing_listener_throws()
    {
        var h = Harness.Create();
        var calls = 0;
        var session = await OpenAttempt(h, onTiming: (_, _) =>
        {
            calls++;
            throw new InvalidOperationException("diagnostic failure");
        });
        var root = await RootOf(session);
        h.Fake.Respond(DeviceMethods.InteractionsPan, _ => throw new InvalidOperationException("scroll failed"));

        var failure = await Record.ExceptionAsync(() =>
            session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None)
        );

        Assert.NotNull(failure);
        Assert.Contains("scroll failed", failure.ToString());
        Assert.True(calls > 0);
    }

    [Fact]
    public async Task Keeps_agent_origin_screen_swipes_immediate_with_driver_settling()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        var screen = await RootOf(session);
        var startedAt = h.Clock.GetUtcNow();

        await session.PerformAsync(screen, Swipe(), OperationContext.Agent, CancellationToken.None);

        Assert.Equal(startedAt, h.Clock.GetUtcNow());
        JsonAssert.Args(
            """{"x":195,"y":633,"dx":0,"dy":-422,"durationMs":400,"settle":true,"settleQuietMs":150}""",
            h.Fake.LastArgs("interactions.pan")
        );
    }

    public static TheoryData<string, PointerAction, string> PointActions =>
        new()
        {
            { "tap", new PointerAction.Tap(), "interactions.press" },
            { "doubleTap", new PointerAction.DoubleTap(), "interactions.press" },
            { "swipeTo", new PointerAction.SwipeTo(new Point(10, 300)), "interactions.swipe" },
        };

    [Theory]
    [MemberData(nameof(PointActions))]
    public async Task Waits_out_the_remaining_transition_budget_before_a_test_action_at_a_point(
        string name,
        PointerAction action,
        string method
    )
    {
        _ = name;
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        var about = await Observed(session, "About");
        await Tap(session, about);
        var tappedAt = h.Clock.GetUtcNow();
        h.Clock.Advance(TimeSpan.FromMilliseconds(30));

        await session.PerformAtAsync(new Point(10, 20), action, OperationContext.Test, CancellationToken.None);

        Assert.Equal(TimeSpan.FromMilliseconds(120), h.Clock.GetUtcNow() - tappedAt);
        Assert.Equal(method == "interactions.press" ? 2 : 1, h.Fake.Methods().Count(call => call == method));
    }

    [Fact]
    public async Task Partial_Sends_no_point_tap_when_its_timeout_covers_only_the_rest_of_the_transition()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        var about = await Observed(session, "About");
        await Tap(session, about);
        var tappedAt = h.Clock.GetUtcNow();
        h.Clock.Advance(TimeSpan.FromMilliseconds(30));

        var timeout = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAtAsync(
                new Point(10, 20),
                new PointerAction.Tap(),
                OperationContext.Test with
                {
                    // Upstream's 90 ms is the 90 ms of transition left, plus the milliseconds its real clock spends before the wait. The
                    // fake clock spends none, so the budget is 5 ms short of the rest instead of equal to it.
                    Timeout = TimeSpan.FromMilliseconds(85),
                },
                CancellationToken.None
            )
        );

        Assert.Equal("OPERATION_TIMEOUT", timeout.Code);
        Assert.Equal(TimeSpan.FromMilliseconds(115), h.Clock.GetUtcNow() - tappedAt);
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Sends_a_point_at_once_when_the_screen_was_read_after_the_last_action()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        var about = await Observed(session, "About");
        await Tap(session, about);
        await Observed(session, "About");
        var readAt = h.Clock.GetUtcNow();

        await session.PerformAtAsync(
            new Point(10, 20),
            new PointerAction.Tap(),
            OperationContext.Test,
            CancellationToken.None
        );

        Assert.True(h.Clock.GetUtcNow() - readAt < TimeSpan.FromMilliseconds(60));
        Assert.Equal(2, Presses(h));
    }

    [Fact]
    public async Task Keeps_agent_origin_point_actions_immediate()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        var startedAt = h.Clock.GetUtcNow();

        await session.PerformAtAsync(new Point(10, 20), new PointerAction.Tap(), CancellationToken.None);

        Assert.Equal(startedAt, h.Clock.GetUtcNow());
        JsonAssert.Args("""{"x":10,"y":20,"settle":true,"settleQuietMs":150}""", h.Fake.LastArgs("interactions.press"));
    }

    [Fact]
    public async Task Does_not_tap_at_a_point_whose_transition_wait_was_cancelled()
    {
        var h = WithTransition(300);
        h.Waits.Wait = (_, token) => Task.Delay(Timeout.Infinite, token);
        var session = await OpenAttempt(h);
        using var controller = new CancellationTokenSource();
        controller.CancelAfter(TimeSpan.FromMilliseconds(20));

        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAtAsync(new Point(10, 20), new PointerAction.Tap(), OperationContext.Test, controller.Token)
        );

        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Ends_a_point_tap_transition_at_its_action_budget_without_tapping()
    {
        var h = WithTransition(160);
        var session = await OpenAttempt(h);
        var startedAt = h.Clock.GetUtcNow();

        var timeout = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAtAsync(
                new Point(10, 20),
                new PointerAction.Tap(),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromMilliseconds(20),
                },
                CancellationToken.None
            )
        );

        Assert.Equal("OPERATION_TIMEOUT", timeout.Code);
        Assert.Equal(TimeSpan.FromMilliseconds(20), h.Clock.GetUtcNow() - startedAt);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Counts_captures_between_consecutive_screen_swipes_toward_the_transition_budget()
    {
        var h = WithTransition(120);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        var screen = await RootOf(session);
        await session.PerformAsync(screen, Swipe(), OperationContext.Test, CancellationToken.None);
        var firstSwipeAt = h.Clock.GetUtcNow();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            h.Clock.Advance(TimeSpan.FromMilliseconds(50));
            return FakeDeviceClient.SettingsSnapshot();
        });
        var nextScreen = await RootOf(session);

        await session.PerformAsync(nextScreen, Swipe(), OperationContext.Test, CancellationToken.None);

        // The 50 ms read counts toward the 120 ms transition. The screen can
        // change during the rest of the wait, so the swipe reads it again.
        Assert.Equal(TimeSpan.FromMilliseconds(170), h.Clock.GetUtcNow() - firstSwipeAt);
        Assert.Equal(2, Scrolls(h));
    }

    [Fact]
    public async Task Shortens_only_repeat_swipes_counting_the_read_and_preserving_the_next_transition()
    {
        var h = WithTransition(1_500);
        var session = await OpenAttempt(h);
        var screen = await RootOf(session);
        var startedAt = h.Clock.GetUtcNow();

        await session.PerformAsync(screen, Swipe(), OperationContext.Test, CancellationToken.None);
        Assert.Equal(TimeSpan.FromMilliseconds(1_500), h.Clock.GetUtcNow() - startedAt);

        h.Clock.Advance(TimeSpan.FromMilliseconds(200));
        await session.PerformAsync(screen, Swipe(continuation: true), OperationContext.Test, CancellationToken.None);
        Assert.Equal(TimeSpan.FromMilliseconds(2_000), h.Clock.GetUtcNow() - startedAt);

        await session.PerformAsync(screen, Swipe(), OperationContext.Test, CancellationToken.None);
        Assert.Equal(TimeSpan.FromMilliseconds(3_500), h.Clock.GetUtcNow() - startedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(120)]
    [InlineData(500)]
    public async Task Never_extends_a_ms_transition_for_a_repeat_swipe(int transition)
    {
        var h = WithTransition(transition);
        var session = await OpenAttempt(h);
        var screen = await RootOf(session);
        await session.PerformAsync(screen, Swipe(), OperationContext.Test, CancellationToken.None);
        var startedAt = h.Clock.GetUtcNow();

        await session.PerformAsync(screen, Swipe(continuation: true), OperationContext.Test, CancellationToken.None);

        Assert.Equal(TimeSpan.FromMilliseconds(transition), h.Clock.GetUtcNow() - startedAt);
    }

    [Fact]
    public async Task Does_not_dispatch_a_repeat_swipe_when_the_remaining_deadline_cannot_fit_the_interval()
    {
        var h = WithTransition(1_500);
        var session = await OpenAttempt(h);
        var screen = await RootOf(session);
        await session.PerformAsync(screen, Swipe(), OperationContext.Test, CancellationToken.None);

        var timeout = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                screen,
                Swipe(continuation: true),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromMilliseconds(200),
                },
                CancellationToken.None
            )
        );

        Assert.Equal("OPERATION_TIMEOUT", timeout.Code);
        Assert.Equal(1, Scrolls(h));
    }

    [Fact]
    public async Task Does_not_dispatch_a_screen_swipe_whose_transition_wait_was_cancelled()
    {
        var h = WithTransition(300);
        h.Waits.Wait = (_, token) => Task.Delay(Timeout.Infinite, token);
        var session = await OpenAttempt(h);
        var screen = await RootOf(session);
        using var controller = new CancellationTokenSource();
        controller.CancelAfter(TimeSpan.FromMilliseconds(20));

        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(screen, Swipe(), OperationContext.Test, controller.Token)
        );

        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.DoesNotContain("interactions.pan", h.Fake.Methods());
    }

    [Fact]
    public async Task Rejects_an_already_cancelled_screen_swipe_without_starting_its_transition_wait()
    {
        var h = WithTransition(300);
        var session = await OpenAttempt(h);
        var screen = await RootOf(session);
        using var controller = new CancellationTokenSource();
        controller.Cancel();
        var startedAt = h.Clock.GetUtcNow();

        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(screen, Swipe(), OperationContext.Test, controller.Token)
        );

        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.Equal(startedAt, h.Clock.GetUtcNow());
        Assert.DoesNotContain("interactions.pan", h.Fake.Methods());
    }

    [Fact]
    public async Task Ends_a_screen_swipe_transition_at_its_action_budget_without_sending_a_gesture()
    {
        var h = WithTransition(160);
        var session = await OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(20));
        var screen = ScreenRoot();
        var startedAt = h.Clock.GetUtcNow();

        var timeout = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(screen, Swipe(), OperationContext.Test, CancellationToken.None)
        );

        Assert.Equal("OPERATION_TIMEOUT", timeout.Code);
        Assert.Equal(TimeSpan.FromMilliseconds(20), h.Clock.GetUtcNow() - startedAt);
        Assert.DoesNotContain("interactions.pan", h.Fake.Methods());
    }

    // Partial: upstream's `it` also has the timer wake a sub-millisecond early against a lagging Date.now. The fake clock
    // cannot lag its own delays, so this checks only that a capped swipe the transition outlasts is not sent.
    [Theory]
    [InlineData(20)]
    [InlineData(20.5)]
    public async Task Partial_Does_not_send_a_capped_screen_swipe_the_transition_outlasts(double timeoutMs)
    {
        var h = WithTransition(160);
        var session = await OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(timeoutMs));

        // The screen root needs no look: a look is a read the same sub-frame budget bounds, and its first call can outlast it.
        var screen = ScreenRoot();
        var startedAt = h.Clock.GetUtcNow();

        var timeout = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(screen, Swipe(), OperationContext.Test, CancellationToken.None)
        );

        Assert.Equal("OPERATION_TIMEOUT", timeout.Code);
        Assert.False(timeout.Retryable);
        Assert.True(h.Clock.GetUtcNow() - startedAt <= TimeSpan.FromMilliseconds(timeoutMs));
        Assert.DoesNotContain("interactions.pan", h.Fake.Methods());
    }

    [Fact]
    public async Task Sends_a_screen_swipe_when_its_action_budget_can_accommodate_the_full_transition()
    {
        var h = WithTransition(160);
        var session = await OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(200));
        var screen = await RootOf(session);
        var startedAt = h.Clock.GetUtcNow();

        await session.PerformAsync(
            screen,
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(20)),
            OperationContext.Test,
            CancellationToken.None
        );

        Assert.Equal(TimeSpan.FromMilliseconds(160), h.Clock.GetUtcNow() - startedAt);
        Assert.Equal(1, Scrolls(h));
    }

    [Fact]
    public async Task Reports_cancellation_when_the_caller_aborts_a_capped_transition_wait()
    {
        var h = WithTransition(160);
        h.Waits.Wait = (_, token) => Task.Delay(Timeout.Infinite, token);
        var session = await OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(20));
        var screen = ScreenRoot();
        using var controller = new CancellationTokenSource();
        controller.CancelAfter(TimeSpan.FromMilliseconds(10));

        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(screen, Swipe(), OperationContext.Test, controller.Token)
        );

        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.DoesNotContain("interactions.pan", h.Fake.Methods());
    }

    [Fact]
    public async Task Ends_an_arriving_control_transition_at_its_action_budget_without_tapping()
    {
        var h = WithTransition(160);
        var session = await OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(20));
        var about = await Observed(session, "About");
        var startedAt = h.Clock.GetUtcNow();

        var timeout = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None)
        );

        Assert.Equal("OPERATION_TIMEOUT", timeout.Code);
        Assert.Equal(TimeSpan.FromMilliseconds(20), h.Clock.GetUtcNow() - startedAt);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    private static Harness Resting() =>
        Harness.Create(options => options with { Settle = false, TransitionMilliseconds = 0 });

    private static JsonObject Snapshot(string reference, Func<RawNode, RawNode> change) =>
        FakeDeviceClient.SnapshotOf([
            .. RawNodes.SettingsNodes.Select(node => node.Ref == reference ? change(node) : node),
        ]);

    private static Rect MovedTo(RawNode node, double y) =>
        new(node.Rect!.Value.X, y, node.Rect.Value.Width, node.Rect.Value.Height);

    [Fact]
    public async Task Sends_a_screen_or_node_swipe_as_one_timed_drag_for_a_test_and_for_the_agent()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var scroller = Named(root, "Scroller");

        static void AssertDrag(JsonNode? args)
        {
            Assert.NotNull(args);
            Assert.NotNull(args["x"]);
            Assert.NotNull(args["y"]);
            Assert.Equal(0, args["dx"]!.GetValue<double>());
            Assert.True(args["dy"]!.GetValue<double>() != 0);
            Assert.Equal(400, args["durationMs"]!.GetValue<double>());
            Assert.Null(args["settle"]);
        }

        await session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None);
        AssertDrag(h.Fake.LastArgs("interactions.pan"));
        await session.PerformAsync(scroller, Swipe(), OperationContext.Test, CancellationToken.None);
        AssertDrag(h.Fake.LastArgs("interactions.pan"));

        await session.PerformAsync(root, Swipe(), OperationContext.Agent, CancellationToken.None);
        AssertDrag(h.Fake.LastArgs("interactions.pan"));
        await session.PerformAsync(scroller, Swipe(), OperationContext.Agent, CancellationToken.None);
        AssertDrag(h.Fake.LastArgs("interactions.pan"));
        Assert.DoesNotContain("interactions.scroll", h.Fake.Methods());
        Assert.DoesNotContain("interactions.swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Re_reads_a_control_until_it_rests_before_a_test_acts_on_it_after_a_gesture_that_skipped_the_stabilization_wait()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var about = Named(root, "About");
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            reads++;
            return Snapshot("@e4", node => node with { Rect = MovedTo(node, reads == 1 ? 150 : 180) });
        });

        await session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None);
        await Tap(session, about);

        // Two reads while the control still moved, one more to see it rest.
        Assert.Equal(3, reads);
        Assert.Equal(["capture.snapshot", "interactions.press"], h.Fake.Methods().TakeLast(2));

        reads = 10;
        await Tap(session, about);
        Assert.Equal(10, reads);
    }

    [Fact]
    public async Task Re_reads_a_control_until_it_rests_after_a_split_swipe_that_failed_once_its_first_drag_went_out()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var about = await Observed(session, "About");

        // The first drag is acknowledged late, so too little of the budget is left for the second.
        h.Fake.RespondAsync(DeviceMethods.InteractionsPan, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(700));
            return Task.FromResult<JsonNode?>(new JsonObject());
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                root,
                Swipe(distance: 1),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromMilliseconds(1_000),
                },
                CancellationToken.None
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, failure.Code);

        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            reads += 1;
            var y = reads == 1 ? 150 : 180;
            return Snapshot("@e4", node => node with { Rect = MovedTo(node, y) });
        });
        await Tap(session, about);
        // One read that sees the control moved, two more to see it rest.
        Assert.Equal(3, reads);
        Assert.Equal(["capture.snapshot", "interactions.press"], h.Fake.Methods().TakeLast(2));
    }

    [Fact]
    public async Task Keeps_the_input_checks_on_every_re_read_so_a_field_that_turned_disabled_after_a_gesture_is_never_filled()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var search = Named(root, "Search");
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            reads++;
            return Snapshot("@e7", node =>
                node with
                {
                    Enabled = reads == 1 ? node.Enabled : false,
                    Rect = MovedTo(node, 220 + (reads * 10)),
                }
            );
        });

        await session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None);
        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(search, new LocatorAction.Fill("blue"), OperationContext.Test, CancellationToken.None)
        );

        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
    }

    [Fact]
    public async Task Stops_re_reading_a_moving_control_once_the_action_budget_cannot_fit_another_poll_and_sends_nothing()
    {
        var h = Resting();
        // The budget's waits end only when the test spends time, not in real time: a slow runner cannot cut a read short.
        h.Clock.ManualTimers = true;
        var session = await OpenAttempt(h);
        // The poll's pause spends the action's budget, as a real wait does.
        h.Waits.Wait = (span, _) =>
        {
            h.Clock.Spend(span);
            return Task.CompletedTask;
        };
        var root = await RootOf(session);
        var about = Named(root, "About");
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            reads++;
            return Snapshot("@e4", node => node with { Rect = MovedTo(node, 120 + (reads * 10)) });
        });

        await session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None);
        var timeout = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                about,
                new LocatorAction.Tap(),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromMilliseconds(150),
                },
                CancellationToken.None
            )
        );

        Assert.Equal("OPERATION_TIMEOUT", timeout.Code);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Re_reads_a_control_before_a_node_swipe_too_so_the_swipe_starts_from_where_the_control_rests()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var scroller = Named(root, "Scroller");
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            reads++;
            return Snapshot("@e10", node => node with { Rect = MovedTo(node, 350) });
        });

        await session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None);
        await session.PerformAsync(scroller, Swipe(), OperationContext.Test, CancellationToken.None);

        // The control moved from y 320 to 350 after the gesture, then rested; the
        // third read is the swipe's own read of the keyboard-aware region.
        Assert.Equal(3, reads);
        JsonAssert.Args("""{"x":195,"y":650,"dx":0,"dy":-200,"durationMs":400}""", h.Fake.LastArgs("interactions.pan"));
    }

    private static JsonObject KeyboardSnapshot(JsonNode keyboard) =>
        FakeDeviceClient.SnapshotOf(
            SettingsNodes,
            ("viewport", new JsonObject { ["width"] = 390, ["height"] = 844 }),
            ("keyboard", keyboard)
        );

    [Fact]
    public async Task Swipes_a_node_inside_the_part_of_its_box_above_the_soft_keyboard()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        // The keyboard covers the screen from y 583, while the Scroller runs y 320..720.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => KeyboardSnapshot(
                new JsonObject
                {
                    ["kind"] = "visible",
                    ["frame"] = new JsonObject
                    {
                        ["x"] = 0,
                        ["y"] = 583,
                        ["width"] = 390,
                        ["height"] = 261,
                    },
                }
            ));
        var scroller = await Observed(session, "Scroller");

        await session.PerformAsync(scroller, Swipe(), OperationContext.Test, CancellationToken.None);

        // The swipe runs in the box cut off at the keyboard, y 320..583: both
        // ends of the drag stay above it.
        JsonAssert.Args(
            """{"x":195,"y":517.25,"dx":0,"dy":-131.5,"durationMs":400}""",
            h.Fake.LastArgs("interactions.pan")
        );
    }

    public static TheoryData<string, string, string> KeyboardSwipeRefusals =>
        new()
        {
            { "a keyboard that covers the whole node", "covers", "the soft keyboard covers node" },
            { "a keyboard that is up with no bounds", "unknown", "keyboard is up and its bounds are unknown" },
        };

    [Theory]
    [MemberData(nameof(KeyboardSwipeRefusals))]
    public async Task Refuses_a_node_swipe_with_x_and_sends_nothing(string name, string fact, string message)
    {
        Assert.NotEmpty(name);
        var h = Resting();
        var session = await OpenAttempt(h);
        JsonNode keyboard =
            fact == "covers"
                ? new JsonObject
                {
                    ["kind"] = "visible",
                    ["frame"] = new JsonObject
                    {
                        ["x"] = 0,
                        ["y"] = 300,
                        ["width"] = 390,
                        ["height"] = 544,
                    },
                }
                : new JsonObject { ["kind"] = "visibility-only", ["visible"] = true };
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => KeyboardSnapshot(keyboard.DeepClone()));
        var scroller = await Observed(session, "Scroller");

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(scroller, Swipe(), OperationContext.Test, CancellationToken.None)
        );

        Assert.Equal(EngineErrorCodes.NotActionable, failure.Code);
        Assert.Contains(message, failure.Message);
        Assert.DoesNotContain("interactions.swipe", h.Fake.Methods());
    }

    private static JsonObject OriginUnknownSnapshot()
    {
        var snapshot = FakeDeviceClient.SettingsSnapshot();
        snapshot["warnings"] = new JsonArray(DeviceErrors.OriginWarning);
        return snapshot;
    }

    private static readonly string OriginUnknownSwipe =
        $"perform swipe failed: the {DeviceErrors.OriginUnknownBounds} Nothing was sent. Swipe the screen with screen.swipe({{ direction }}), or between screen points with screen.swipe({{ from, to }}) not taken from those bounds.";

    private static async Task RefusesNodeSwipe(
        DeviceSession session,
        SemanticNode node,
        OperationContext context,
        LocatorAction? action = null
    )
    {
        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(node, action ?? Swipe(), context, CancellationToken.None)
        );
        Assert.Equal(EngineErrorCodes.NotActionable, refused.Code);
        Assert.False(refused.Retryable);
        Assert.Equal(OriginUnknownSwipe, refused.Message);
    }

    private static void SwipedWithin(Harness h, SemanticNode node, ScrollDirection direction)
    {
        var drag = DeviceSupport.SwipeDrags(
            new Rect(node.Rect!.X, node.Rect.Y, node.Rect.Width, node.Rect.Height),
            direction,
            0.5
        )[0];
        var sent = h.Fake.LastArgs("interactions.pan")!;
        Assert.Equal(drag.X, sent["x"]!.GetValue<double>());
        Assert.Equal(drag.Y, sent["y"]!.GetValue<double>());
        Assert.Equal(drag.Dx, sent["dx"]!.GetValue<double>());
        Assert.Equal(drag.Dy, sent["dy"]!.GetValue<double>());
    }

    [Fact]
    public async Task Refuses_a_node_swipe_aimed_from_a_capture_that_could_not_place_its_window_on_the_screen_and_sends_nothing()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => OriginUnknownSnapshot());
        var scroller = await Observed(session, "Scroller");

        await RefusesNodeSwipe(session, scroller, OperationContext.Test);
        // The swipe shape a locator-scoped scrollUntilVisible sends.
        await RefusesNodeSwipe(
            session,
            scroller,
            OperationContext.Test,
            new LocatorAction.Swipe(ScrollDirection.Down, 0.65, TimeSpan.FromMilliseconds(800))
        );
        Assert.DoesNotContain("interactions.swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_the_agent_node_swipe_on_a_capture_without_the_window_origin()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => OriginUnknownSnapshot());
        var scroller = await Observed(session, "Scroller");

        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(scroller, Swipe(), OperationContext.Agent, CancellationToken.None)
        );
        Assert.Equal(EngineErrorCodes.NotActionable, refused.Code);
        Assert.False(refused.Retryable);
        Assert.DoesNotContain("interactions.swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Sends_the_same_node_swipe_when_the_capture_carries_only_part_of_the_origin_warning()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var snapshot = FakeDeviceClient.SettingsSnapshot();
            snapshot["warnings"] = new JsonArray("This snapshot cannot establish the window origin on screen.");
            return snapshot;
        });
        var scroller = await Observed(session, "Scroller");

        await session.PerformAsync(scroller, Swipe(), OperationContext.Test, CancellationToken.None);
        SwipedWithin(h, scroller, ScrollDirection.Down);
    }

    [Fact]
    public async Task Refuses_a_node_swipe_when_only_the_re_read_that_supplied_its_bounds_lost_the_window_origin()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var scroller = Named(root, "Scroller");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => OriginUnknownSnapshot());

        await session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None);
        await RefusesNodeSwipe(session, scroller, OperationContext.Test);
        Assert.DoesNotContain("interactions.swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Swipes_a_node_again_once_a_later_capture_places_the_window()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var scroller = Named(root, "Scroller");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => OriginUnknownSnapshot());
        await session.PerformAsync(root, Swipe(), OperationContext.Test, CancellationToken.None);
        await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(scroller, Swipe(), OperationContext.Test, CancellationToken.None)
        );

        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        var placed = await Observed(session, "Scroller");
        await session.PerformAsync(placed, Swipe(), OperationContext.Test, CancellationToken.None);
        SwipedWithin(h, placed, ScrollDirection.Down);
    }

    [Fact]
    public async Task Leaves_a_screen_swipe_and_a_ref_tap_on_a_capture_without_the_window_origin_to_agent_device()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => OriginUnknownSnapshot());
        var root = await RootOf(session);
        var about = Named(root, "About");

        await session.PerformAsync(root, Swipe(), OperationContext.Agent, CancellationToken.None);
        var pan = h.Fake.LastArgs("interactions.pan");
        Assert.NotNull(pan);
        Assert.Equal(0, pan["dx"]!.GetValue<double>());
        Assert.Equal(400, pan["durationMs"]!.GetValue<double>());
        await session.PerformAsync(about, new LocatorAction.Tap(), OperationContext.Agent, CancellationToken.None);
        Assert.Equal("@e4", h.Fake.LastArgs("interactions.press")!["ref"]!.GetValue<string>());
        Assert.DoesNotContain("interactions.swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_re_read_a_control_after_a_gesture_when_the_agent_made_it()
    {
        var h = Resting();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var about = Named(root, "About");
        var before = Snapshots(h);

        await session.PerformAsync(root, Swipe(), OperationContext.Agent, CancellationToken.None);
        await session.PerformAsync(about, new LocatorAction.Tap(), OperationContext.Agent, CancellationToken.None);

        Assert.Equal(before, Snapshots(h));
    }
}
