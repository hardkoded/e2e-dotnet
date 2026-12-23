// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceAnchors.AnchorFixtures;

namespace E2E.Tests.TraceAnchors;

/// <summary><c>deltaMismatch</c>: whether the recorded end state holds on a fresh screen.</summary>
public sealed class DeltaMismatchTests
{
    [Fact]
    public void Requires_every_recorded_field_text_included_unlike_target_relocation()
    {
        // Same named node, different text: the effect is missing, so the anchor is.
        var saved = Anchor("status", "Marker", text: "saved");

        Assert.False(Holds([saved], [Heading, EmptyMarker]));
        Assert.True(Holds([saved], [Heading, SavedMarker]));
    }

    [Fact]
    public void Is_presence_not_uniqueness()
    {
        Assert.True(
            Holds([Anchor("status", "Marker", text: "saved")], [SavedMarker, Node("status", "Marker", text: "saved")])
        );
    }

    [Fact]
    public void Requires_every_anchor()
    {
        var saved = Anchor("status", "Marker", text: "saved");
        var row = Anchor("link", "PB-Twin-Alpha");

        Assert.True(Holds([saved, row], [SavedMarker, Row]));
        Assert.False(Holds([saved, row], [SavedMarker]));
    }

    [Fact]
    public void Requires_every_vanished_node_to_be_gone_again()
    {
        var itemA = Node("listitem", "Item A");

        Assert.True(Holds([], [Heading], [Heading, itemA], [Anchor("listitem", "Item A")]));
        Assert.False(Holds([], [Heading, itemA], [Heading, itemA], [Anchor("listitem", "Item A")]));
    }

    [Fact]
    public void Requires_the_recorded_states_so_a_switch_that_stayed_off_is_not_the_switch_turned_on()
    {
        var on = Anchor("switch", "Email notifications", states: ["checked"]);

        Assert.True(
            Holds([on], [Node("switch", "Email notifications", states: new SemanticNodeStates(Checked: true))])
        );
        Assert.False(Holds([on], [Node("switch", "Email notifications")]));
        // An anchor recorded without a state does not match the control with one either.
        Assert.False(
            Holds(
                [Anchor("switch", "Email notifications")],
                [Node("switch", "Email notifications", states: new SemanticNodeStates(Checked: true))]
            )
        );
    }

    [Fact]
    public void Fails_on_an_alert_the_replay_raised_that_the_recording_never_saw_and_not_on_one_already_there()
    {
        var saved = Anchor("status", "Marker", text: "saved");
        var declined = Node("alert", text: "Card declined");

        Assert.False(Holds([saved], [SavedMarker, declined]));
        Assert.True(Holds([saved], [SavedMarker, declined], [declined]));
        Assert.True(Holds([saved, Anchor("alert", text: "Card declined")], [SavedMarker, declined]));

        var rollback = Node("status", text: "Save failed. Transaction rolled back.");
        List<ParamTemplate> inputs = [new("/name", "Beta123456789")];
        var failed = Node("status", text: "Failed to save Beta123456789");
        var mismatch = Anchors.Mismatch(
            new CacheEntry { Appeared = [saved] },
            NodeMap([SavedMarker, rollback, failed]),
            NodeMap([]),
            inputs
        );
        Assert.Equal(
            [("status", rollback.Text), ("status", failed.Text)],
            mismatch!.UnrecordedAlerts.Select(anchor => (anchor.Role, anchor.Text))
        );

        var created = Anchor("alert", text: "Created Beta123456789 at 12:04:31");
        var current = Node("alert", text: "Created Beta123456789 at 13:05:32");
        var stale = Node("alert", text: "Created Alpha12345678 at 13:05:32");
        var replaced = new CacheEntry { Appeared = [created], Gone = [Anchor("alert", text: stale.Text)] };
        Assert.Null(Anchors.Mismatch(replaced, NodeMap([current]), NodeMap([stale]), inputs));
        Assert.False(Anchors.Evidenced(replaced, NodeMap([current]), [], inputs));
        Assert.Equal(
            replaced.Gone,
            Anchors.Mismatch(replaced, NodeMap([current, stale]), NodeMap([stale]), inputs)!.Present
        );
        Assert.Equal(
            [created],
            Anchors.Mismatch(new CacheEntry { Appeared = [created] }, NodeMap([stale]), NodeMap([]), inputs)!.Missing
        );
    }

    [Fact]
    public void Reads_the_volatile_parts_of_an_alert_as_placeholders_both_for_the_recorded_one_and_for_one_already_there()
    {
        static SemanticNode Expiring(string at) => Node("alert", text: "Session expires at " + at);

        Assert.True(Holds([Anchor("alert", text: "Session expires at 17:42")], [Expiring("17:45")]));
        Assert.True(
            Holds([Anchor("status", "Marker", text: "saved")], [SavedMarker, Expiring("17:45")], [Expiring("17:44")])
        );
        Assert.False(
            Holds([Anchor("alert", text: "Session expires at 17:42")], [Node("alert", text: "Session expired")])
        );
    }

    [Fact]
    public void Reads_an_ISO_8601_instant_in_an_alert_as_one_placeholder_whatever_precision_or_offset_it_has()
    {
        static SemanticNode Saved(string at) => Node("alert", text: $"Saved at {at}");
        List<RecordedTarget> recorded = [Anchor("alert", text: "Saved at 2026-10-24T15:41:27.955Z")];

        Assert.True(Holds(recorded, [Saved("2026-10-24T15:45:03.120Z")]));
        Assert.True(Holds(recorded, [Saved("2026-10-24T15:30:00Z")]));
        Assert.True(Holds(recorded, [Saved("2026-10-24T15:30+02:00")]));
        Assert.True(
            Holds([Anchor("alert", text: "Saved at 2026-10-24T15:30:00Z")], [Saved("2026-10-24T15:30:00.250Z")])
        );
        Assert.False(Holds(recorded, [Node("alert", text: "Save failed")]));
    }

    [Fact]
    public void Reads_a_date_with_an_ordinal_suffix_in_an_alert_as_a_placeholder_in_either_order()
    {
        static SemanticNode Due(string text) => Node("alert", text: text);

        Assert.True(Holds([Anchor("alert", text: "Due October 26th")], [Due("Due October 3rd")]));
        Assert.True(Holds([Anchor("alert", text: "Due October 3rd, 2026")], [Due("Due October 4th, 2027")]));
        Assert.True(Holds([Anchor("alert", text: "Due 3rd October")], [Due("Due 22nd October")]));
        Assert.False(Holds([Anchor("alert", text: "Due October 26th")], [Due("Overdue")]));
    }

    [Fact]
    public void Reads_a_clock_time_with_am_or_pm_written_against_it_as_volatile_as_it_does_one_with_a_space()
    {
        foreach (var time in new[] { "5:42pm", "5:42PM", "5:42:07am", "5:42p.m.", "5:42 PM" })
        {
            SemanticNode[] after = [Heading, Node("status", text: "Profile saved"), Node(text: "Last saved " + time)];

            var delta = Describe([Heading], after);

            Assert.Equal(["status|~Profile saved"], Shapes(delta.Appeared));
            Assert.Empty(delta.Gone);
        }

        static SemanticNode Expiring(string at) => Node("alert", text: "Session expires at " + at);

        Assert.True(Holds([Anchor("alert", text: "Session expires at 5:42pm")], [Expiring("5:45pm")]));
        Assert.False(
            Holds([Anchor("alert", text: "Session expires at 5:42pm")], [Node("alert", text: "Session expired")])
        );
        foreach (var text in new[] { "Ratio 16:10amp", "Build 5:42pmx" })
        {
            SemanticNode[] after = [Heading, Node("status", text: "Profile saved"), Node(text: text)];

            Assert.Equal(2, Describe([Heading], after).Appeared.Count);
        }
    }

    [Fact]
    public void Skips_a_date_with_an_ordinal_suffix_as_volatile_when_the_step_has_a_stable_result()
    {
        SemanticNode[] after = [Heading, Node("status", text: "Task created"), Node(text: "Due October 26th")];

        Assert.Equal(["status|~Task created"], Shapes(Describe([Heading], after).Appeared));
    }

    [Fact]
    public void Forgives_a_churned_test_id_when_the_other_fields_still_identify_the_node()
    {
        var rerendered = Node("link", "PB-Twin-Alpha", testId: "row-9f8e");

        Assert.True(Holds([Anchor("link", "PB-Twin-Alpha", testId: "row-1a2b")], [rerendered]));
        Assert.False(Holds([Anchor("listitem", testId: "row-1a2b")], [rerendered]));
    }

    [Fact]
    public void Reads_a_minted_test_id_by_its_shape_when_nothing_else_identifies_the_node()
    {
        const string mintedA = "rf__node-3f9c2a1b-7d4e-4c1a-9b2e-0a1b2c3d4e5f";
        const string mintedB = "rf__node-8e21d0c4-5b6a-4f3e-8d2c-1a0b9c8d7e6f";
        var anchor = Anchor("box", testId: mintedA);

        Assert.True(Holds([anchor], [Node("box", testId: mintedB)]));
        Assert.False(Holds([anchor], [Node("box", testId: "rf__edge-8e21d0c4-5b6a-4f3e-8d2c-1a0b9c8d7e6f")]));
        Assert.False(Holds([anchor], [Node("button", "Delete", testId: mintedB)]));
        // A vanished one stays exact: an older entry recorded it beside siblings of its shape.
        Assert.True(
            Holds([], [Heading, Node("box", testId: mintedB)], [Heading, Node("box", testId: mintedA)], [anchor])
        );
        Assert.False(
            Holds([], [Heading, Node("box", testId: mintedA)], [Heading, Node("box", testId: mintedA)], [anchor])
        );
    }
}
