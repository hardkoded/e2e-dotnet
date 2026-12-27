// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.TraceReplayPoints;
using static E2E.Tests.TraceReplay.TestHost;
using static E2E.Tests.TraceReplayPoints.PointFixtures;

namespace E2E.Tests.TraceReplay;

/// <summary>
/// <c>describe('replayTrace: the recorded control is gone and a twin is left')</c> of <c>trace-replay.test.ts</c>.
/// </summary>
public sealed class ReplayTraceTheRecordedControlIsGoneAndATwinIsLeftTests
{
    [Fact]
    public async Task Hands_off_a_scroll_on_a_list_that_filled_the_screen_when_one_of_its_twins_is_left_instead_of_scrolling_the_screen()
    {
        var list = new SemanticNode(
            new NodeRef("l2", "r1"),
            Role: "list",
            Name: "Ledger",
            Rect: new BoundingBox(0, 0, 1280, 500)
        );
        var host = MakeHost([list]);
        var scroll = new RecordedAction
        {
            Kind = "scroll",
            Summary = "scroll down",
            Direction = "down",
            Role = "list",
            Name = "Ledger",
            Position = new TracePosition { Index = 0, Of = 2 },
            Spans = 0.6,
        };

        var outcome = await Replay.ReplayTrace(host, [scroll]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task Never_falls_back_to_a_viewport_scroll_after_a_truncated_capture()
    {
        var calls = new List<string>();
        var host = MakeHost(onAction: (name, _) => calls.Add(name));
        host.Capture = () =>
        {
            host.TraceEligible = false;
            return Screen([]);
        };
        var scroll = new RecordedAction
        {
            Kind = "scroll",
            Summary = "scroll down",
            Direction = "down",
            Role = "list",
            Name = "Results",
            Spans = 0.8,
        };

        var outcome = await Replay.ReplayTrace(host, [scroll]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Empty(calls);
    }

    private static readonly RecordedTarget Placed = new()
    {
        Role = "button",
        Name = "Set up",
        Position = new TracePosition { Index = 0, Of = 2 },
    };

    private static RecordedTarget Flagged =>
        new()
        {
            Role = "button",
            Name = "Set up",
            TestId = "setup-primary",
            TwinsWithoutTestId = true,
        };

    private static RecordedAction TapOf(RecordedTarget target) =>
        new()
        {
            Kind = "tap",
            Summary = "tap button \"Set up\"",
            Role = target.Role,
            Name = target.Name,
            TestId = target.TestId,
            Position = target.Position,
            TwinsWithoutTestId = target.TwinsWithoutTestId,
        };

    private static RecordedAction DragOf(RecordedTarget source, RecordedTarget destination) =>
        new()
        {
            Kind = "drag",
            Summary = "drag",
            Role = source.Role,
            Name = source.Name,
            TestId = source.TestId,
            Position = source.Position,
            TwinsWithoutTestId = source.TwinsWithoutTestId,
            Text = source.Text,
            Destination = destination,
        };

    private static readonly RecordedTarget EmailTarget = new() { Role = "textbox", Name = "Email" };

    private static RecordedAction PointAt(RecordedTarget target, double fx, double fy) =>
        new()
        {
            Kind = "tapAt",
            Summary = "tap the point (300, 60)",
            Point = new Point(300, 60),
            Viewport = Viewport,
            Under = Within(target, fx, fy),
        };

    [Fact]
    public async Task Hands_off_a_point_tap_the_twin_now_sits_under_instead_of_tapping_it()
    {
        // The recording tapped (300, 60) inside the first button; the second one moved into its place.
        foreach (
            var (target, twin) in new[]
            {
                (Placed, SetUp("b", Rect(200, 0, 200, 200))),
                (Flagged, SetUp("b", Rect(200, 0, 200, 200), "setup-secondary")),
            }
        )
        {
            var host = MakeHost([twin]);

            var outcome = await Replay.ReplayTrace(host, [PointAt(target, 0.5, 0.3)]);

            Assert.False(outcome.Completed);
            Assert.Equal(0, outcome.Executed);
            Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
            Assert.Empty(host.Calls);
        }
    }

    [Fact]
    public async Task Still_taps_a_recorded_point_inside_an_unnamed_control_whose_one_look_alike_is_left_under_it_as_main_does()
    {
        var icon = Node("i2", "button", null, Rect(200, 0, 200, 200));
        var group = Node("g", "group", "Tools") with { Children = [icon] };
        var points = new List<object?>();
        var host = MakeHost([group], Collect(points, "tapAt"));
        var target = new RecordedTarget
        {
            Role = "button",
            Within = "Tools",
            Position = new TracePosition { Index = 0, Of = 2 },
        };

        var outcome = await Replay.ReplayTrace(host, [PointAt(target, 0.5, 0.3)]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { (300.0, 60.0) }, points);
    }

    [Fact]
    public async Task Still_scrolls_the_screen_for_a_list_that_filled_it_when_a_second_list_with_its_name_appears_as_main_does()
    {
        var targets = new List<object?>();
        var host = MakeHost(
            [
                Node("l1", "list", "Results", Rect(0, 0, 1280, 600)),
                Node("l2", "list", "Results", Rect(0, 600, 1280, 100)),
            ],
            Collect(targets, "scroll")
        );
        var scroll = new RecordedAction
        {
            Kind = "scroll",
            Summary = "scroll down",
            Direction = "down",
            Role = "list",
            Name = "Results",
            Spans = 0.8,
        };

        var outcome = await Replay.ReplayTrace(host, [scroll]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { (ScrollDirection.Down, (string?)null) }, targets);
    }

    [Fact]
    public async Task Waits_for_the_count_when_one_of_two_recorded_twins_without_test_ids_is_left_as_for_two_of_three_and_acts_on_the_recorded_place()
    {
        foreach (var index in new[] { 0, 1 })
        {
            var taps = new List<object?>();
            var host = Waiting(Collect(taps, "tap"));
            var captures = 0;
            host.Capture = () =>
            {
                captures++;
                // A form rendering in steps: the first button shows alone, its twin renders after it.
                return Screen(captures < 2 ? [SetUp("a")] : [SetUp("a"), SetUp("b")]);
            };
            var tap = TapOf(Placed);
            tap.Position = new TracePosition { Index = index, Of = 2 };

            var outcome = await Replay.ReplayTrace(host, [tap]);

            Assert.True(outcome.Completed, "index " + index);
            Assert.Equal(1, outcome.Executed);
            Assert.Equal(new object?[] { index == 0 ? "a" : "b" }, taps);
        }
    }

    [Fact]
    public async Task Hands_off_after_the_wait_when_one_of_two_recorded_twins_stays_alone_and_picks_by_order_when_a_twin_renders_ahead()
    {
        var alone = Waiting();
        alone.Capture = () => Screen([SetUp("a")]);

        var outcome = await Replay.ReplayTrace(alone, [TapOf(Placed)]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(alone.Calls);
        Assert.Equal(32, alone.Looks.Count);
        // The price of waiting: a twin that renders ahead of the recorded button takes its place, as for two of three.
        var taps = new List<object?>();
        var ahead = Waiting(Collect(taps, "tap"));
        var captures = 0;
        ahead.Capture = () =>
        {
            captures++;
            return Screen(captures < 2 ? [SetUp("a")] : [SetUp("b"), SetUp("a")]);
        };
        var picked = await Replay.ReplayTrace(ahead, [TapOf(Placed)]);
        Assert.True(picked.Completed);
        Assert.Equal(1, picked.Executed);
        Assert.Equal(new object?[] { "b" }, taps);
    }

    [Fact]
    public async Task Looks_again_for_a_drag_source_recorded_by_test_id_while_one_twin_of_it_is_on_screen()
    {
        var drops = new List<object?>();
        var host = Waiting(Collect(drops, "drag"));
        var captures = 0;
        host.Capture = () =>
        {
            captures++;
            var twin = SetUp("b", null, "setup-secondary");
            return Screen(captures < 3 ? [twin, Email] : [twin, SetUp("a", null, "setup-primary"), Email]);
        };

        var outcome = await Replay.ReplayTrace(host, [DragOf(Flagged, EmailTarget)]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { ("a", "n2") }, drops);
    }

    [Fact]
    public async Task Refuses_a_coordinate_drag_when_a_replacement_sits_under_the_recorded_source_point()
    {
        var twin = SetUp("b", Rect(0, 0, 200, 200), "setup-secondary");
        var destination = Email with { Rect = Rect(250, 0, 100, 200) };
        var host = Waiting();
        host.Capture = () => Screen(host.Looks.Count == 1 ? [twin] : [twin, destination]);
        var drag = new RecordedAction
        {
            Kind = "dragAt",
            Summary = "drag Set up to Email",
            From = new RecordedPointEnd { Point = new Point(100, 100), Under = Within(Flagged, 0.5, 0.5) },
            To = new RecordedPointEnd { Point = new Point(300, 100), Under = Within(EmailTarget, 0.5, 0.5) },
            Viewport = Viewport,
        };

        var outcome = await Replay.ReplayTrace(host, [drag]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
        // The refusal holds on the looks that show the destination, not only on the first.
        Assert.True(host.Looks.Count > 1);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("destination")]
    public async Task Keeps_a_drag_end_refused_while_it_looks_again_for_the_test_id_a_second_look_alike_does_not_end_the_wait(
        string end
    )
    {
        var drops = new List<object?>();
        var host = Waiting(Collect(drops, "drag"));
        var captures = 0;
        host.Capture = () =>
        {
            captures++;
            var twins = new List<SemanticNode> { SetUp("b", null, "setup-secondary") };
            if (captures >= 2)
            {
                twins.Add(SetUp("c", null, "setup-tertiary"));
            }

            if (captures >= 3)
            {
                twins.Add(SetUp("a", null, "setup-primary"));
            }

            return Screen([.. twins, Email]);
        };
        var drag = end == "source" ? DragOf(Flagged, EmailTarget) : DragOf(EmailTarget, Flagged);

        var outcome = await Replay.ReplayTrace(host, [drag]);

        Assert.True(outcome.Completed, end);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { end == "source" ? ("a", "n2") : ("n2", "a") }, drops);
    }

    [Fact]
    public async Task Waits_for_a_drag_source_still_loading_whatever_the_destination_shows_on_that_look()
    {
        SemanticNode Done(string id) => Node(id, "button", "Done");
        var handle = Node("h", "button", "Handle");
        var drops = new List<object?>();
        var host = Waiting(Collect(drops, "drag"));
        var captures = 0;
        host.Capture = () =>
        {
            captures++;
            // A transition shows the old and the new "Done" together for one look, before the handle renders.
            return Screen(captures < 2 ? [Done("old"), Done("new")] : [handle, Done("new")]);
        };
        var drag = DragOf(
            new RecordedTarget { Role = "button", Name = "Handle" },
            new RecordedTarget { Role = "button", Name = "Done" }
        );

        var outcome = await Replay.ReplayTrace(host, [drag]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { ("h", "new") }, drops);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("destination")]
    public async Task Stops_a_drag_with_target_ambiguous_while_an_end_refused_as_a_twin_is_still_missing_and_with_target_not_found_once_it_is_back(
        string end
    )
    {
        var drag = end == "source" ? DragOf(Flagged, EmailTarget) : DragOf(EmailTarget, Flagged);
        // The twin shows beside the other end, then neither end shows again.
        var empty = Waiting();
        var captures = 0;
        empty.Capture = () =>
        {
            captures++;
            return Screen(captures < 2 ? [SetUp("b", null, "setup-secondary"), Email] : []);
        };
        var gone = await Replay.ReplayTrace(empty, [drag]);
        Assert.False(gone.Completed, end);
        Assert.Equal(0, gone.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, gone.StopReason);
        Assert.Empty(empty.Calls);
        // The recorded test id comes back, and only the other end is missing.
        var back = Waiting();
        var looks = 0;
        back.Capture = () =>
        {
            looks++;
            return Screen(
                looks < 2 ? [SetUp("b", null, "setup-secondary"), Email] : [SetUp("a", null, "setup-primary")]
            );
        };
        var missing = await Replay.ReplayTrace(back, [drag]);
        Assert.False(missing.Completed, end);
        Assert.Equal(0, missing.Executed);
        Assert.Equal(ReplayHandOffReason.TargetNotFound, missing.StopReason);
        Assert.Empty(back.Calls);
    }

    [Fact]
    public async Task Keeps_waiting_for_a_drag_source_found_by_test_id_while_two_same_named_controls_without_it_replace_it()
    {
        // Recorded by test id with no twin, so only the look that found it tells the look-alikes apart from it.
        var source = new RecordedTarget
        {
            Role = "button",
            Name = "Set up",
            TestId = "setup-primary",
        };
        var drag = DragOf(source, EmailTarget);
        SemanticNode[] lookAlikes = [SetUp("b"), SetUp("c")];
        var primary = SetUp("a", null, "setup-primary");
        // The test id leaves while the destination loads and never comes back: the same stop, at the end of the wait.
        var gone = Waiting();
        gone.Capture = () => Screen(gone.Looks.Count == 1 ? [primary] : [.. lookAlikes, Email]);
        var stopped = await Replay.ReplayTrace(gone, [drag]);
        Assert.False(stopped.Completed);
        Assert.Equal(0, stopped.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, stopped.StopReason);
        Assert.Empty(gone.Calls);
        Assert.True(gone.Looks.Count > 3);
        // The test id comes back: the wait drags the recorded source.
        var drops = new List<object?>();
        var back = Waiting(Collect(drops, "drag"));
        back.Capture = () =>
            Screen(
                back.Looks.Count == 1 ? [primary]
                : back.Looks.Count == 2 ? [.. lookAlikes, Email]
                : [.. lookAlikes, primary, Email]
            );
        var outcome = await Replay.ReplayTrace(back, [drag]);
        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { ("a", "n2") }, drops);
    }

    [Fact]
    public async Task Holds_a_drop_target_to_its_test_id_once_a_look_found_it_never_dropping_on_a_look_alike_without_it()
    {
        var destination = new RecordedTarget
        {
            Role = "button",
            Name = "Set up",
            TestId = "setup-primary",
        };
        var drag = DragOf(EmailTarget, destination);
        SemanticNode[] lookAlikes = [SetUp("b"), SetUp("c")];
        var primary = SetUp("a", null, "setup-primary");
        // The test id leaves after the first look and never comes back: no drop, and the stop comes at the end of the wait.
        var gone = Waiting();
        gone.Capture = () => Screen(gone.Looks.Count == 1 ? [primary] : [.. lookAlikes, Email]);
        var stopped = await Replay.ReplayTrace(gone, [drag]);
        Assert.False(stopped.Completed);
        Assert.Equal(0, stopped.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, stopped.StopReason);
        Assert.Empty(gone.Calls);
        Assert.True(gone.Looks.Count > 3);
        // The test id comes back: the wait drops on the control that carries it.
        var drops = new List<object?>();
        var back = Waiting(Collect(drops, "drag"));
        back.Capture = () =>
            Screen(
                back.Looks.Count == 1 ? [primary]
                : back.Looks.Count == 2 ? [.. lookAlikes, Email]
                : [.. lookAlikes, primary, Email]
            );
        var outcome = await Replay.ReplayTrace(back, [drag]);
        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { ("n2", "a") }, drops);
    }

    [Fact]
    public async Task Holds_a_tap_to_the_test_id_a_look_showed_among_too_few_controls_never_tapping_a_look_alike_without_it()
    {
        var target = new RecordedTarget
        {
            Role = "button",
            Name = "Set up",
            TestId = "setup-primary",
            Position = new TracePosition { Index = 0, Of = 2 },
        };
        // The first look lists one of the two recorded controls; the next lists two same-named controls without the test id.
        var host = Waiting();
        host.Capture = () =>
            Screen(host.Looks.Count == 1 ? [SetUp("a", null, "setup-primary")] : [SetUp("b"), SetUp("c")]);

        var outcome = await Replay.ReplayTrace(host, [TapOf(target)]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
        Assert.True(host.Looks.Count > 2);
    }

    [Fact]
    public async Task Holds_a_drag_source_to_the_test_id_a_look_showed_among_too_few_controls_never_dragging_from_a_look_alike_without_it()
    {
        var source = new RecordedTarget
        {
            Role = "button",
            Name = "Set up",
            TestId = "setup-primary",
            Position = new TracePosition { Index = 0, Of = 2 },
        };
        // The first look lists one of the two recorded controls; the next lists two same-named controls without the test id.
        var host = Waiting();
        host.Capture = () =>
            Screen(host.Looks.Count == 1 ? [SetUp("a", null, "setup-primary")] : [SetUp("b"), SetUp("c"), Email]);

        var outcome = await Replay.ReplayTrace(host, [DragOf(source, EmailTarget)]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
        Assert.True(host.Looks.Count > 2);
    }

    [Fact]
    public async Task Still_hands_off_at_once_when_two_twins_of_a_target_recorded_by_test_id_are_on_screen()
    {
        var host = MakeHost([SetUp("b", null, "setup-secondary"), SetUp("c", null, "setup-tertiary")]);

        var outcome = await Replay.ReplayTrace(host, [TapOf(Flagged)]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
        Assert.True(host.Observations < 3);
    }

    [Fact]
    public async Task Taps_the_recorded_target_when_its_test_id_returns_after_a_twin_and_an_empty_look()
    {
        var taps = new List<object?>();
        var host = Waiting(Collect(taps, "tap"));
        var captures = 0;
        host.Capture = () =>
        {
            captures++;
            return captures switch
            {
                1 => Screen([SetUp("b", null, "setup-secondary")]),
                2 => Screen([]),
                _ => Screen([SetUp("b", null, "setup-secondary"), SetUp("a", null, "setup-primary")]),
            };
        };

        var outcome = await Replay.ReplayTrace(host, [TapOf(Flagged)]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { "a" }, taps);
    }

    [Fact]
    public async Task Waits_for_the_count_when_one_is_left_of_two_controls_that_shared_the_recorded_test_id_for_a_tap_and_a_drag()
    {
        // Recorded as the first of two "Set up" buttons sharing one test id: the test id never named it alone.
        var shared = new RecordedTarget
        {
            Role = "button",
            Name = "Set up",
            TestId = "setup",
            Position = new TracePosition { Index = 0, Of = 2 },
            TwinsWithoutTestId = true,
        };
        void Sequence(TestHost host)
        {
            var captures = 0;
            host.Capture = () =>
            {
                captures++;
                // One button shows alone first; the second renders after it with the same test id.
                return Screen(
                    captures < 2
                        ? [SetUp("a", null, "setup"), Email]
                        : [SetUp("a", null, "setup"), SetUp("b", null, "setup"), Email]
                );
            };
        }

        var taps = new List<object?>();
        var tapHost = Waiting(Collect(taps, "tap"));
        Sequence(tapHost);
        var tapped = await Replay.ReplayTrace(tapHost, [TapOf(shared)]);
        Assert.True(tapped.Completed);
        Assert.Equal(1, tapped.Executed);
        Assert.Equal(new object?[] { "a" }, taps);
        var drops = new List<object?>();
        var dragHost = Waiting(Collect(drops, "drag"));
        Sequence(dragHost);
        var dragged = await Replay.ReplayTrace(dragHost, [DragOf(shared, EmailTarget)]);
        Assert.True(dragged.Completed);
        Assert.Equal(1, dragged.Executed);
        Assert.Equal(new object?[] { ("a", "n2") }, drops);
    }

    [Fact]
    public async Task Keeps_a_twin_refused_while_it_looks_again_for_the_test_id_a_second_look_alike_under_the_recorded_point_is_not_tapped()
    {
        var host = Waiting();
        var captures = 0;
        host.Capture = () =>
        {
            captures++;
            // The recorded button is gone with its test id. One twin shows away from the point; a second then renders under it.
            var left = SetUp("b", Rect(0, 0, 200, 200), "setup-secondary");
            return Screen(captures < 2 ? [left] : [left, SetUp("c", Rect(200, 0, 200, 200), "setup-tertiary")]);
        };

        var outcome = await Replay.ReplayTrace(host, [PointAt(Flagged, 0.5, 0.3)]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
    }

    [Theory]
    [InlineData("another list appears")]
    [InlineData("the twin disappears")]
    public async Task Keeps_a_twin_refused_while_it_looks_again_for_the_test_id_when(string nextLook)
    {
        SemanticNode List(string id, string testId, double y, double height) =>
            Node(id, "list", "Ledger", Rect(0, y, 1280, height), testId: testId);
        var host = Waiting();
        var captures = 0;
        host.Capture = () =>
        {
            captures++;
            var twin = List("l2", "ledger-side", 0, 600);
            if (captures == 1)
            {
                return Screen([twin]);
            }

            return Screen(nextLook == "the twin disappears" ? [] : [twin, List("l3", "ledger-mini", 600, 100)]);
        };
        var scroll = new RecordedAction
        {
            Kind = "scroll",
            Summary = "scroll down",
            Direction = "down",
            Role = "list",
            Name = "Ledger",
            TestId = "ledger-main",
            TwinsWithoutTestId = true,
            Spans = 0.8,
        };

        var outcome = await Replay.ReplayTrace(host, [scroll]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
    }
}
