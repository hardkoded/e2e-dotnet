// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceReplay.TestHost;
using static E2E.Tests.TraceReplayPoints.PointFixtures;

namespace E2E.Tests.TraceReplayPoints;

/// <summary>
/// <c>describe('a drag between points whose destination is late')</c> inside <c>describe('replayTrace: bare-point drags')</c> of
/// <c>trace-replay-points.test.ts</c>: each row lists what every look shows and the drag or stop it expects.
/// </summary>
public sealed class ReplayTraceBarePointDragsADragBetweenPointsWhoseDestinationIsLateTests
{
    private static readonly SemanticNode Card = Node("c", "button", "Card", Rect(0, 0, 200, 100));
    private static readonly SemanticNode Lane = Node("l", "region", "Done", Rect(450, 0, 200, 100));
    private static readonly SemanticNode Twin = At(As(Card, "twin"), 220);
    private static readonly SemanticNode Third = At(As(Card, "third"), 700);

    /// <summary>The card 25 pixels to the right, where a drag from its middle starts at x 125.</summary>
    private static readonly SemanticNode Moved = At(Card, 25);

    /// <summary>The twin where the card was recorded, under the recorded point.</summary>
    private static readonly SemanticNode TwinInPlace = As(Card, "twin");

    private static readonly RecordedTarget FirstOfTwo = new()
    {
        Position = new TracePosition { Index = 0, Of = 2 },
    };
    private static readonly RecordedTarget Primary = new() { TestId = "card-primary" };

    private static RecordedTarget Flagged(RecordedTarget target) =>
        new() { TestId = target.TestId, TwinsWithoutTestId = true };

    /// <summary>One row of the table: what the recording kept, what each look shows, and the drag or stop it expects.</summary>
    public sealed record WaitCase(
        string Label,
        SemanticNode[][] Looks,
        RecordedTarget? Source = null,
        RecordedTarget? Destination = null,
        Point? DragsFrom = null,
        string? Stops = null,
        bool WaitsOut = false,
        SemanticNode[]? LaterLook = null
    )
    {
        public override string ToString() => Label;
    }

    public static IEnumerable<object[]> Cases()
    {
        var cases = new List<WaitCase>
        {
            new(
                "waits for the destination when the source point resolves same-named candidates",
                [
                    [Card, Twin],
                    [Moved, Twin, Lane],
                ],
                DragsFrom: new Point(125, 50)
            ),
            new(
                "stops when same-named sources overlap at the recorded point",
                [
                    [Card, At(Twin, 25)],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "refuses the remaining twin when the source leaves while waiting for the destination",
                [
                    [Card, Twin],
                    [Twin, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "refuses a twin that moves into the recorded point",
                [
                    [Card, Twin],
                    [TwinInPlace, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when only the unrelated twin leaves",
                [
                    [Card, Twin],
                    [Moved, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when the source count drops from three to two",
                [
                    [Card, Twin, Third],
                    [Moved, Twin, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "drags a positioned source once the group settles to its recorded count while the destination loads",
                [
                    [Card, Twin, Third],
                    [Moved, Twin, Lane],
                ],
                Source: FirstOfTwo,
                DragsFrom: new Point(125, 50)
            ),
            new(
                "picks a positioned source by order, whichever control left",
                [
                    [Card, Twin, Third],
                    [TwinInPlace, Third, Lane],
                ],
                Source: FirstOfTwo,
                DragsFrom: new Point(100, 50)
            ),
            new(
                "stops when the source group grows to three",
                [
                    [Card, Twin],
                    [Card, Twin, Third],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when a unique source gains a look-alike under the recorded point and moves away while the destination loads",
                [
                    [Card],
                    [At(Card, 700), TwinInPlace, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops on the look that look-alike shows, before the destination does",
                [
                    [Card],
                    [At(Card, 700), TwinInPlace],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when a unique source gains a look-alike anywhere while the destination loads, as nothing tells the two apart",
                [
                    [Card],
                    [Card, Twin, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when the source group grows to three with the newcomer under the recorded point",
                [
                    [Card, Twin],
                    [At(Card, 700), Twin, As(Card, "new"), Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when the dispatched pixel lands where a sibling look-alike overlaps the source the point picks",
                [
                    [Card, Twin],
                    [At(Card, 60), At(Twin, 150), Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when a visible drop target gains a look-alike under its recorded point while the source loads",
                [
                    [Hidden(Card), Lane],
                    [Card, At(Lane, 900), As(Lane, "other")],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when a unique source goes hidden and a look-alike shows under the recorded point",
                [
                    [Card],
                    [Hidden(Card), TwinInPlace, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "keeps waiting for a unique source that leaves for a look while the destination loads",
                [
                    [Card],
                    [],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "keeps waiting for a unique source that is hidden for a look while the destination loads",
                [
                    [Card],
                    [Hidden(Card)],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "keeps waiting for a unique source that scrolls out of view for a look while the destination loads",
                [
                    [Card],
                    [At(Card, 1300)],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "keeps waiting for a unique drop target that leaves for a look while the source loads",
                [
                    [Hidden(Card), Lane],
                    [Hidden(Card)],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "stops when a twin stays listed but goes hidden",
                [
                    [Card, Twin],
                    [Moved, Hidden(Twin), Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "drags the control under the recorded point when the source and its twin swap places",
                [
                    [Card, Twin],
                    [At(As(Card, "twin"), 0), At(As(Card, "c"), 220), Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "keeps waiting for a positioned source when its destination is already visible",
                [
                    [Card, Twin, Third, Lane],
                    [Moved, Twin, Lane],
                ],
                Source: FirstOfTwo,
                DragsFrom: new Point(125, 50)
            ),
            new(
                "waits for a positioned source to be identifiable again after it was found hidden",
                [
                    [Hidden(Card), Twin, Lane],
                    [Hidden(Card), Twin, Third, Lane],
                    [Card, Twin, Lane],
                ],
                Source: FirstOfTwo,
                DragsFrom: new Point(100, 50)
            ),
            new(
                "refuses a look-alike under the point while a positioned source found hidden stays ambiguous",
                [
                    [Hidden(Card), Twin, Lane],
                    [Hidden(Card), TwinInPlace, Third, Lane],
                ],
                Source: FirstOfTwo,
                Stops: "target-ambiguous",
                WaitsOut: true
            ),
            new(
                "uses a recovered test ID when the same source group remains",
                [
                    [Card, Twin],
                    [WithTestId(Moved, "card-primary"), Twin, Lane],
                ],
                Source: Primary,
                DragsFrom: new Point(125, 50)
            ),
            new(
                "stops when the source no longer shares the originally matched test ID",
                [
                    [WithTestId(Card, "card-primary"), WithTestId(Twin, "card-primary")],
                    [WithTestId(Moved, "updated-card-id"), WithTestId(Twin, "card-primary"), Lane],
                ],
                Source: Primary,
                Stops: "target-ambiguous"
            ),
            new(
                "drags when the originally matched test ID group stays intact",
                [
                    [WithTestId(Card, "card-primary"), WithTestId(Twin, "card-primary")],
                    [WithTestId(Moved, "card-primary"), WithTestId(Twin, "card-primary"), Lane],
                ],
                Source: Primary,
                DragsFrom: new Point(125, 50)
            ),
            new(
                "waits for a late destination that appears hidden and then shows",
                [
                    [Card, Twin],
                    [Moved, Twin, Hidden(Lane)],
                    [Moved, Twin, Lane],
                ],
                DragsFrom: new Point(125, 50)
            ),
            new(
                "waits for a destination that is hidden on the first look",
                [
                    [Card, Twin, Hidden(At(Lane, 900))],
                    [Card, Twin, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "waits for a hidden destination when the source has no twin",
                [
                    [Card],
                    [Card, Hidden(At(Lane, 900))],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "waits for a source that is listed but hidden",
                [
                    [Hidden(At(Card, 300)), Lane],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "waits for a destination that lies outside the viewport",
                [
                    [Card, At(Lane, 1300)],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "keeps dragging the visible source when an offscreen twin unmounts",
                [
                    [Card, Twin, At(Third, 1400)],
                    [Card, Twin, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "refuses a twin under the source point after the original scrolls out of view",
                [
                    [Card, Twin],
                    [At(Card, 1300), TwinInPlace, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "refuses the surviving drop target while the source gains a box",
                [
                    [Hidden(Card), Lane, At(As(Lane, "other"), 750)],
                    [Card, At(As(Lane, "other"), 750)],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "refuses a new drop target under the point while the original remains hidden",
                [
                    [Card, Hidden(Lane)],
                    [Card, Hidden(Lane), As(Lane, "other")],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when a hidden drop target gains a twin while the source is absent",
                [
                    [Hidden(Lane)],
                    [Hidden(Lane), As(Lane, "other")],
                ],
                Stops: "target-ambiguous",
                LaterLook: [Card, As(Lane, "other")]
            ),
            new(
                "stops without a drag when the destination stays outside the viewport",
                [
                    [Card, Twin, At(Lane, 1300)],
                ],
                Stops: "target-not-found",
                WaitsOut: true
            ),
            new(
                "waits for a source that lies outside the viewport",
                [
                    [At(Card, 1300), Lane],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "stops without a drag when the source stays hidden",
                [
                    [Hidden(Card), Lane],
                ],
                Stops: "target-not-found",
                WaitsOut: true
            ),
            new(
                "stops without a drag when the destination stays hidden",
                [
                    [Card, Twin],
                    [Moved, Twin, Hidden(Lane)],
                ],
                Stops: "target-not-found",
                WaitsOut: true
            ),
            new(
                "refuses a recovered test ID on a hidden source",
                [
                    [Card, Twin],
                    [Card, Twin, Hidden(WithTestId(Third, "card-primary")), Lane],
                ],
                Source: Primary,
                Stops: "target-ambiguous"
            ),
            new(
                "stops when a hidden source gains a visible twin under the point",
                [
                    [Hidden(Card), Lane],
                    [Hidden(Card), TwinInPlace, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when the source becomes hidden and its twin moves into the point",
                [
                    [Card, Twin],
                    [Hidden(Card), TwinInPlace, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "stops when the source loses its box and its twin moves into the point",
                [
                    [Card, Twin],
                    [Card with { Rect = null }, TwinInPlace, Lane],
                ],
                Stops: "target-ambiguous"
            ),
            new(
                "keeps looking for a hidden source recorded by test ID after it leaves beside a twin without one",
                [
                    [Hidden(WithTestId(Card, "card-primary")), Twin],
                    [Twin, Lane],
                    [WithTestId(Card, "card-primary"), Twin, Lane],
                ],
                Source: Flagged(Primary),
                DragsFrom: new Point(100, 50)
            ),
            new(
                "keeps that refusal when a second twin shows before the source is back",
                [
                    [Hidden(WithTestId(Card, "card-primary")), Twin],
                    [Twin, Lane],
                    [Twin, Third, Lane],
                    [WithTestId(Card, "card-primary"), Twin, Third, Lane],
                ],
                Source: Flagged(Primary),
                DragsFrom: new Point(100, 50)
            ),
            new(
                "never drags from the twin under the point when that hidden source stays away",
                [
                    [Hidden(WithTestId(Card, "card-primary")), Twin],
                    [TwinInPlace, Lane],
                ],
                Source: Flagged(Primary),
                Stops: "target-ambiguous",
                WaitsOut: true
            ),
            new(
                "keeps looking for a source recorded by test ID that was found alone, after it leaves beside a twin without one",
                [
                    [WithTestId(Card, "card-primary"), Twin],
                    [Twin],
                    [WithTestId(Card, "card-primary"), Twin, Lane],
                ],
                Source: Flagged(Primary),
                DragsFrom: new Point(100, 50)
            ),
            new(
                "stops when a listed source without a place waits on a drop point two overlapping look-alikes leave unsettled",
                [
                    [Hidden(Card), Lane, At(As(Lane, "other"), 500)],
                ],
                Stops: "target-ambiguous",
                LaterLook: [Card, At(As(Lane, "other"), 900)]
            ),
            new(
                "still waits for an unlisted source whatever the drop targets show, as main does",
                [
                    [Lane, At(As(Lane, "other"), 500)],
                    [Card, Lane],
                ],
                DragsFrom: new Point(100, 50)
            ),
            new(
                "never drags from a control that took the place of a source found by test ID while the drop target loads",
                [
                    [WithTestId(Card, "card-primary"), Hidden(Lane)],
                    [TwinInPlace, Lane],
                ],
                Source: Primary,
                Stops: "target-ambiguous",
                WaitsOut: true
            ),
            new(
                "never drops on a look-alike once a drop target found by test ID without a place leaves",
                [
                    [Card, Hidden(WithTestId(Lane, "lane-done")), At(As(Lane, "other"), 800)],
                    [Card, At(As(Lane, "other"), 800)],
                ],
                Destination: new RecordedTarget { TestId = "lane-done" },
                Stops: "target-ambiguous",
                WaitsOut: true
            ),
            new(
                "refuses three same-named sources without the test ID that replace a positioned source found by it",
                [
                    [WithTestId(Card, "card-primary"), WithTestId(Twin, "card-primary")],
                    [Card, Twin, Third, Lane],
                ],
                Source: new RecordedTarget { TestId = "card-primary", Position = FirstOfTwo.Position },
                Stops: "target-ambiguous",
                WaitsOut: true
            ),
            new(
                "refuses a source without the test ID once a later look showed the test ID, after a look found only that source",
                [
                    [Hidden(Card)],
                    [Hidden(Card), Hidden(WithTestId(As(Card, "recorded"), "card-primary"))],
                    [Card, Lane],
                ],
                Source: Primary,
                Stops: "target-ambiguous",
                WaitsOut: true
            ),
            new(
                "keeps looking for a hidden drop target recorded by test ID after it leaves beside a twin without one",
                [
                    [Card, Hidden(WithTestId(Lane, "lane-done")), At(As(Lane, "other"), 800)],
                    [Card, At(As(Lane, "other"), 800)],
                    [Card, WithTestId(Lane, "lane-done"), At(As(Lane, "other"), 800)],
                ],
                Destination: new RecordedTarget { TestId = "lane-done", TwinsWithoutTestId = true },
                DragsFrom: new Point(100, 50)
            ),
        };
        return cases.Select(c => new object[] { c });
    }

    private static RecordedTarget With(RecordedTarget target, RecordedTarget? extra) =>
        extra is null
            ? target
            : new RecordedTarget
            {
                Role = target.Role,
                Name = target.Name,
                Position = extra.Position,
                TestId = extra.TestId,
                TwinsWithoutTestId = extra.TwinsWithoutTestId,
            };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Waits_for_a_late_destination_or_stops(WaitCase row)
    {
        var drag = new RecordedAction
        {
            Kind = "dragAt",
            Summary = "drag Card to Done",
            From = new RecordedPointEnd
            {
                Point = new Point(100, 50),
                Under = Within(With(new RecordedTarget { Role = "button", Name = "Card" }, row.Source), 0.5, 0.5),
            },
            To = new RecordedPointEnd
            {
                Point = new Point(550, 50),
                Under = Within(With(new RecordedTarget { Role = "region", Name = "Done" }, row.Destination), 0.5, 0.5),
            },
            Viewport = Viewport,
        };
        var drags = new List<object?>();
        var host = Waiting(
            (name, detail) =>
            {
                if (name == "dragAt")
                {
                    drags.Add(detail);
                }
            }
        );
        host.Capture = () =>
            Screen(
                host.Looks.Count > row.Looks.Length && row.LaterLook is not null
                    ? row.LaterLook
                    : row.Looks[Math.Min(host.Looks.Count, row.Looks.Length) - 1]
            );

        var outcome = await Replay.ReplayTrace(host, [drag]);

        if (row.Stops is null)
        {
            Assert.True(outcome.Completed, row.Label);
            Assert.Equal(1, outcome.Executed);
            Assert.Equal(new object?[] { (row.DragsFrom!.Value.X, row.DragsFrom.Value.Y, 550.0, 50.0) }, drags);
        }
        else
        {
            Assert.False(outcome.Completed, row.Label);
            Assert.Equal(0, outcome.Executed);
            Assert.Equal(
                row.Stops == "target-ambiguous"
                    ? ReplayHandOffReason.TargetAmbiguous
                    : ReplayHandOffReason.TargetNotFound,
                outcome.StopReason
            );
            Assert.Empty(drags);
        }

        // A case ends on the last look it lists, unless it waits that look out.
        if (row.WaitsOut)
        {
            Assert.True(host.Looks.Count > row.Looks.Length + 1, row.Label);
        }
        else
        {
            Assert.Equal([SettleMode.HeldStill, .. row.Looks.Skip(1).Select(_ => SettleMode.Raw)], host.Looks);
        }
    }
}
