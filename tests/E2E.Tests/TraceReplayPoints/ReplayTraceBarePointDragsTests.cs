// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.TraceReplay;
using static E2E.Tests.TraceReplay.TestHost;
using static E2E.Tests.TraceReplayPoints.PointFixtures;

namespace E2E.Tests.TraceReplayPoints;

/// <summary><c>describe('replayTrace: bare-point drags')</c> of <c>trace-replay-points.test.ts</c>.</summary>
public sealed class ReplayTraceBarePointDragsTests
{
    private static void CollectDrags(List<object?> drags, string name, object? detail)
    {
        if (name == "dragAt")
        {
            drags.Add(detail);
        }
    }

    [Fact]
    public async Task Replays_a_bare_point_drag_with_both_points_as_recorded_on_the_recorded_viewport_only()
    {
        var shape = new RecordedAction
        {
            Kind = "dragAt",
            From = new RecordedPointEnd { Point = new Point(100, 100) },
            To = new RecordedPointEnd { Point = new Point(300, 100) },
            Viewport = Viewport,
        };
        var drags = new List<object?>();
        var host = MakeHost(onAction: (name, detail) => CollectDrags(drags, name, detail));

        var outcome = await Replay.ReplayTrace(host, [shape]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { (100.0, 100.0, 300.0, 100.0) }, drags);
        var resized = MakeHost(viewport: new TraceViewport(390, 844));
        var changed = await Replay.ReplayTrace(resized, [shape]);
        Assert.False(changed.Completed);
        Assert.Equal(0, changed.Executed);
        Assert.Equal(ReplayHandOffReason.ViewportChanged, changed.StopReason);
        Assert.Empty(resized.Calls);
    }

    [Fact]
    public async Task Places_each_end_of_a_bare_point_drag_inside_the_live_box_of_the_node_it_sat_in_and_hands_off_when_one_is_gone()
    {
        var board = new SemanticNode(
            new NodeRef("b", ""),
            Role: "img",
            Name: "Board",
            Rect: new BoundingBox(100, 200, 400, 200)
        );
        RecordedPointPlace Place(string name, double fx, double fy) =>
            new()
            {
                Target = new RecordedTarget { Role = "img", Name = name },
                Fx = fx,
                Fy = fy,
            };
        RecordedAction Moved(RecordedPointPlace to) =>
            new()
            {
                Kind = "dragAt",
                From = new RecordedPointEnd { Point = new Point(100, 50), Under = Place("Board", 0.25, 0.25) },
                To = new RecordedPointEnd { Point = new Point(300, 150), Under = to },
                Viewport = Viewport,
            };
        var drags = new List<object?>();
        var host = MakeHost([board, Email], (name, detail) => CollectDrags(drags, name, detail));

        var outcome = await Replay.ReplayTrace(host, [Moved(Place("Board", 0.75, 0.75))]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        // The recording had the board at (0, 0); the live board moved to (100, 200), and both ends move with it.
        Assert.Equal(new object?[] { (200.0, 250.0, 400.0, 350.0) }, drags);
        var gone = MakeHost([board, Email]);
        var lost = await Replay.ReplayTrace(gone, [Moved(Place("Tray", 0.5, 0.5))]);
        Assert.False(lost.Completed);
        Assert.Equal(0, lost.Executed);
        Assert.Equal(ReplayHandOffReason.TargetNotFound, lost.StopReason);
        Assert.DoesNotContain("dragAt", gone.Calls);
    }

    [Fact]
    public async Task Replays_a_bare_point_swipe_from_where_its_start_landed_keeping_its_path_whatever_sits_under_the_end()
    {
        var row = new SemanticNode(
            new NodeRef("r", "r1"),
            Role: "button",
            Name: "Invoice 7",
            Rect: new BoundingBox(0, 300, 400, 100)
        );
        var swipe = new RecordedAction
        {
            Kind = "swipeAt",
            Summary = "swipe from the point (300, 50) on button \"Invoice 7\" to the point (100, 50)",
            From = new RecordedPointEnd
            {
                Point = new Point(300, 50),
                Under = new RecordedPointPlace
                {
                    Target = new RecordedTarget { Role = "button", Name = "Invoice 7" },
                    Fx = 0.75,
                    Fy = 0.5,
                },
            },
            // An end recorded inside a node that is gone is not looked for: only the start is placed.
            To = new RecordedPointEnd
            {
                Point = new Point(100, 50),
                Under = new RecordedPointPlace
                {
                    Target = new RecordedTarget { Role = "img", Name = "Tray" },
                    Fx = 0.5,
                    Fy = 0.5,
                },
            },
            Viewport = Viewport,
        };
        var swipes = new List<object?>();
        var host = MakeHost([row, Email], (name, detail) =>
        {
            if (name == "swipeAt")
            {
                swipes.Add(detail);
            }
        });

        var outcome = await Replay.ReplayTrace(host, [swipe]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        // The recording had the row at the top; the live row sits 300 lower, and the path moves with it.
        Assert.Equal(new object?[] { (300.0, 350.0, 100.0, 350.0) }, swipes);
        Assert.DoesNotContain("dragAt", host.Calls);
        var gone = MakeHost([Email]);
        var lost = await Replay.ReplayTrace(gone, [swipe]);
        Assert.False(lost.Completed);
        Assert.Equal(0, lost.Executed);
        Assert.Equal(ReplayHandOffReason.TargetNotFound, lost.StopReason);
        var bare = new RecordedAction
        {
            Kind = "swipeAt",
            From = new RecordedPointEnd { Point = new Point(300, 50) },
            To = new RecordedPointEnd { Point = new Point(100, 50) },
            Viewport = Viewport,
        };
        var resized = MakeHost(viewport: new TraceViewport(390, 844));
        var changed = await Replay.ReplayTrace(resized, [bare]);
        Assert.False(changed.Completed);
        Assert.Equal(0, changed.Executed);
        Assert.Equal(ReplayHandOffReason.ViewportChanged, changed.StopReason);
    }

    private static RecordedPointEnd EndOf(Point point, string role, string name, RecordedTarget? target = null) =>
        new() { Point = point, Under = Within(target ?? new RecordedTarget { Role = role, Name = name }, 0.5, 0.5) };

    [Fact]
    public async Task Places_both_ends_of_a_bare_point_drag_on_the_same_look_when_one_end_waits_and_the_other_moves()
    {
        SemanticNode Card(double y) => Node("c", "button", "Card", Rect(0, y, 200, 100));
        var lane = Node("l", "region", "Done", Rect(400, 0, 200, 400));
        var drag = new RecordedAction
        {
            Kind = "dragAt",
            Summary = "drag from the point (100, 50) on button \"Card\" to the point (500, 200) on region \"Done\"",
            From = EndOf(new Point(100, 50), "button", "Card"),
            To = EndOf(new Point(500, 200), "region", "Done"),
            Viewport = Viewport,
        };
        foreach (var waits in new[] { "destination", "source" })
        {
            var drags = new List<object?>();
            var host = Waiting((name, detail) => CollectDrags(drags, name, detail));
            var captures = 0;
            host.Capture = () =>
            {
                captures++;
                // On the first look one end has not rendered and the other sits at the top; by the next look it moved down.
                return captures < 2 ? Screen(waits == "destination" ? [Card(0)] : [lane]) : Screen([Card(300), lane]);
            };

            var outcome = await Replay.ReplayTrace(host, [drag]);

            Assert.True(outcome.Completed, waits);
            Assert.Equal(1, outcome.Executed);
            Assert.Equal(new object?[] { (100.0, 350.0, 500.0, 200.0) }, drags);
        }
    }

    [Fact]
    public async Task Uses_the_current_observation_when_both_drag_points_already_identify_a_control()
    {
        SemanticNode Of(string id, string role, string name, double x) => Node(id, role, name, Rect(x, 0, 150, 100));
        var card = Of("card", "button", "Card", 25);
        var twin = Of("twin", "button", "Card", 225);
        var lane = Of("lane", "region", "Done", 425);
        var other = Of("other", "region", "Done", 645);
        var extra = Of("extra", "region", "Done", 865);
        var drag = new RecordedAction
        {
            Kind = "dragAt",
            Summary = "drag Card to Done",
            From = EndOf(new Point(100, 50), "button", "Card"),
            To = EndOf(
                new Point(500, 50),
                "region",
                "Done",
                new RecordedTarget
                {
                    Role = "region",
                    Name = "Done",
                    Position = new TracePosition { Index = 0, Of = 2 },
                }
            ),
            Viewport = Viewport,
        };
        var drags = new List<object?>();
        var host = Waiting((name, detail) => CollectDrags(drags, name, detail));
        host.Capture = () =>
            host.Looks.Count == 1 ? Screen([card, twin, lane, other, extra]) : Screen([card, twin, other, extra]);

        var outcome = await Replay.ReplayTrace(host, [drag]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { (100.0, 50.0, 500.0, 50.0) }, drags);
    }
}
