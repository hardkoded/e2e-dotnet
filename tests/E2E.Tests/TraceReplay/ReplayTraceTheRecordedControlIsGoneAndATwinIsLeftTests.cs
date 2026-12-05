// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceReplay.TestHost;

namespace E2E.Tests.TraceReplay;

/// <summary>
/// <c>describe('replayTrace: the recorded control is gone and a twin is left')</c> of <c>trace-replay.test.ts</c>. Only the scroll case is ported:
/// the others need the twin hand-offs for point and drag ends and <c>placeWithin</c>'s whole recovery, which the port lacks (issues #2952 and #2830).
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
}
