// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceReplay.TestHost;
using static E2E.Tests.TraceReplayPoints.PointFixtures;

namespace E2E.Tests.TraceReplayPoints;

/// <summary>
/// <c>describe('a target found by test id without a place, beside a same-named control without one')</c> inside
/// <c>describe('replayTrace: bare-point taps')</c> of <c>trace-replay-points.test.ts</c>. No twins were recorded: the same-named control did not
/// exist when the step was recorded.
/// </summary>
public sealed class ReplayTraceBarePointTapsATargetFoundByTestIdWithoutAPlaceBesideASameNamedControlWithoutOneTests
{
    private static readonly SemanticNode Main = Node("m", "img", "Map", Rect(200, 0, 200, 120), testId: "map-main");
    private static readonly SemanticNode Boxless = Main with { Rect = null };
    private static readonly SemanticNode Gone = Hidden(Main);
    private static readonly SemanticNode Away = Main with { Rect = Rect(200, 900, 200, 120) };
    private static readonly SemanticNode Other = Node("o", "img", "Map", Rect(800, 0, 200, 120));

    private static async Task<(
        RecordedAction Action,
        ReplayOutcome Outcome,
        List<object?> Points,
        TraceReplay.TestHost Host
    )> Play(string verb, SemanticNode[][] looks)
    {
        var points = new List<object?>();
        var host = Waiting(Collect(points, verb));
        host.Capture = () => Screen(looks[Math.Min(host.Looks.Count, looks.Length) - 1]);
        var action = Pin(verb);
        action.Under = Within(
            new RecordedTarget
            {
                Role = "img",
                Name = "Map",
                TestId = "map-main",
            },
            0.5,
            0.5
        );
        return (action, await Replay.ReplayTrace(host, [action]), points, host);
    }

    [Theory]
    [InlineData("tapAt", "with no box")]
    [InlineData("hoverAt", "with no box")]
    [InlineData("tapAt", "hidden with its box")]
    [InlineData("tapAt", "out of view")]
    public async Task Never_acts_on_the_other_control_once_the_test_id_leaves(string verb, string found)
    {
        var first = found switch
        {
            "with no box" => Boxless,
            "hidden with its box" => Gone,
            _ => Away,
        };

        var (_, outcome, points, host) = await Play(
            verb,
            [
                [first, Other],
                [Other],
            ]
        );

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(points);
        // It keeps looking for the test id until the wait runs out.
        Assert.True(host.Looks.Count > 3);
    }

    [Fact]
    public async Task Acts_on_it_when_the_test_id_comes_back_with_a_box()
    {
        var (_, outcome, points, _) = await Play(
            "tapAt",
            [
                [Boxless, Other],
                [Other],
                [Main, Other],
            ]
        );

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { (300.0, 60.0) }, points);
    }

    [Fact]
    public async Task Never_acts_on_the_other_control_once_a_later_look_shows_the_test_id_after_a_look_found_only_that_control()
    {
        var unboxed = Other with { Rect = null };

        var (_, outcome, points, host) = await Play(
            "tapAt",
            [
                [unboxed],
                [unboxed, Boxless],
                [Other],
            ]
        );

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(points);
        Assert.True(host.Looks.Count > 3);
    }

    [Fact]
    public async Task Keeps_looking_for_the_test_id_while_two_same_named_controls_without_it_are_left()
    {
        var second = Node("s", "img", "Map", Rect(500, 0, 200, 120));

        var (_, outcome, points, host) = await Play(
            "tapAt",
            [
                [Boxless, Other, second],
                [Other, second],
                [Main, Other, second],
            ]
        );

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { (300.0, 60.0) }, points);
        Assert.Equal(3, host.Looks.Count);
    }

    [Fact]
    public async Task Still_taps_a_same_named_control_no_look_showed_the_test_id_beside_once_it_has_a_box()
    {
        var unboxed = Other with { Rect = null };

        var (_, outcome, points, _) = await Play(
            "tapAt",
            [
                [unboxed],
                [Other],
            ]
        );

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { (900.0, 60.0) }, points);
    }
}
