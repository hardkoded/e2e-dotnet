// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceReplay.TestHost;
using static E2E.Tests.TraceReplayPoints.PointFixtures;

namespace E2E.Tests.TraceReplayPoints;

/// <summary>
/// <c>describe('a target recorded by test id beside a twin without one, found hidden')</c> inside <c>describe('replayTrace: bare-point taps')</c>
/// of <c>trace-replay-points.test.ts</c>.
/// </summary>
public sealed class ReplayTraceBarePointTapsATargetRecordedByTestIdBesideATwinWithoutOneFoundHiddenTests
{
    private static readonly SemanticNode Main = Node("m", "img", "Map", Rect(200, 0, 200, 120), testId: "map-main");
    private static readonly SemanticNode Gone = Hidden(Main);
    private static readonly SemanticNode Twin = Node("twin", "img", "Map", Rect(500, 0, 200, 120));
    private static readonly SemanticNode Second = Node("second", "img", "Map", Rect(800, 0, 200, 120));

    [Theory]
    [InlineData("tapAt", 0)]
    [InlineData("hoverAt", 0)]
    [InlineData("tapAt", 1)]
    public async Task Keeps_looking_for_it(string verb, int scenario)
    {
        // 0: after it leaves for a look; 1: when a second twin shows before it is back.
        SemanticNode[][] looks =
            scenario == 0
                ?
                [
                    [Gone, Twin],
                    [Twin],
                    [Main, Twin],
                ]
                :
                [
                    [Gone, Twin],
                    [Twin],
                    [Twin, Second],
                    [Main, Twin, Second],
                ];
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
                TwinsWithoutTestId = true,
            },
            0.5,
            0.5
        );

        var outcome = await Replay.ReplayTrace(host, [action]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { (300.0, 60.0) }, points);
        Assert.Equal(looks.Length, host.Looks.Count);
    }
}
