// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/snapshot.rs</c>.</summary>
public sealed class SnapshotTests
{
    private static readonly Rect Window = new(0.0, 0.0, 800.0, 600.0);

    [Fact]
    public void Spends_a_walk_at_the_node_budget_as_a_cut_read_and_at_the_deadline_as_a_late_one()
    {
        static Snapshot.Request Request(Instant deadline) => new(0, 8, false, false, deadline);
        var walk = Snapshot.Walk.FocusedOn(
            Request(Instant.After(TimeSpan.FromSeconds(60))),
            Home.StatusItems,
            null,
            false
        );
        Assert.False(walk.Spent());
        walk.NodesRead = Snapshot.MaxNodes - 1;
        Assert.False(walk.Spent());
        walk.NodesRead = Snapshot.MaxNodes;
        Assert.True(walk.Spent());
        Assert.True(walk.Truncated);
        Assert.False(walk.TimedOut);
        var late = Snapshot.Walk.FocusedOn(Request(Instant.Now), Home.StatusItems, null, false);
        Assert.True(late.Spent());
        Assert.True(late.TimedOut);
        Assert.False(late.Complete);
        Assert.False(late.Truncated);
    }

    [MacOsFact]
    public void Leaves_the_window_bare_and_unread_for_a_failed_root_read_that_is_not_a_closed_window()
    {
        var pid = Environment.ProcessId;
        Snapshot.Request Request() => new(pid, 8, false, false, Instant.After(TimeSpan.FromSeconds(60)));
        var window = Element.Application(pid);
        window.SetTimeout(0.05f);
        int[] errors =
        [
            AxError.CannotComplete,
            AxError.Failure,
            AxError.NoValue,
            AxError.AttributeUnsupported,
            AxError.NotImplemented,
        ];
        foreach (var error in errors)
        {
            var walk = Snapshot.Walk.FocusedOn(Request(), Home.InWindow(1), null, false);
            walk.Failed = error;
            var node = walk.Node(window, 1, true, null, false);
            Assert.True(node is not null, $"{error} left no window");
            Assert.Equal("window", node.Role);
            Assert.False(walk.Complete, $"{error}");
            Assert.True(walk.RootUnread, $"{error}");
        }

        var closed = Snapshot.Walk.FocusedOn(Request(), Home.InWindow(1), null, false);
        closed.Failed = AxError.InvalidElement;
        Assert.Null(closed.Node(window, 1, true, null, false));
        Assert.False(closed.RootUnread);
    }

    [Fact]
    public void Names_a_row_from_the_text_inside_it()
    {
        Assert.Equal("Item 1", Snapshot.ContentName(["Item 1"]));
        Assert.Equal("Invoice 42 Paid", Snapshot.ContentName(["Invoice 42", " ", "Paid "]));
        Assert.Null(Snapshot.ContentName([]));
        Assert.Null(Snapshot.ContentName(["  "]));
    }

    [Fact]
    public void Reads_a_heading_level_only_from_a_whole_number_from_one()
    {
        Assert.Equal(2, Snapshot.LevelOf(new AxValue.NumberValue(2.0)));
        AxValue?[] none =
        [
            new AxValue.NumberValue(0.0),
            new AxValue.NumberValue(1.5),
            new AxValue.NumberValue(-1.0),
            new AxValue.BoolValue(true),
            null,
        ];
        foreach (var value in none)
        {
            Assert.Null(Snapshot.LevelOf(value));
        }
    }

    [Fact]
    public void Reads_a_headings_number_as_its_level_and_not_its_text()
    {
        var level = new AxValue.NumberValue(2.0);
        Assert.Null(Snapshot.ShownValue("heading", level));
        Assert.Equal(2, Snapshot.LevelOf(level));
        Assert.Equal("Settings", Snapshot.ShownValue("heading", new AxValue.TextValue("Settings")));
        Assert.Equal("2", Snapshot.ShownValue("statictext", level));
        Assert.Equal("2", Snapshot.ShownValue("slider", level));
        Assert.Null(Snapshot.ShownValue("heading", null));
    }

    [Fact]
    public void Reads_a_node_past_the_clip_as_outside()
    {
        Assert.True(Snapshot.Outside(new Rect(0.0, 700.0, 100.0, 20.0), Window));
        Assert.False(Snapshot.Outside(new Rect(10.0, 10.0, 100.0, 20.0), Window));
    }

    [Fact]
    public void Leaves_out_the_content_of_a_scrolled_out_row_its_list_draws_none_of()
    {
        Assert.True(Snapshot.UndrawnRow("AXRow", true, () => AxResult<int>.Ok(0)));
        // On screen, drawn, or a row that cannot say: read whole.
        Assert.False(Snapshot.UndrawnRow("AXRow", false, () => AxResult<int>.Ok(0)));
        Assert.False(Snapshot.UndrawnRow("AXRow", true, () => AxResult<int>.Ok(1)));
        Assert.False(Snapshot.UndrawnRow("AXRow", true, () => AxResult<int>.Err(AxError.AttributeUnsupported)));
        Assert.False(Snapshot.UndrawnRow("AXRow", true, () => AxResult<int>.Err(AxError.CannotComplete)));
        // Only a row: a scrolled-out group keeps its content.
        Assert.False(Snapshot.UndrawnRow("AXGroup", true, () => AxResult<int>.Ok(0)));
        // An on-screen row is never asked.
        Assert.False(
            Snapshot.UndrawnRow("AXRow", false, () =>
                throw new InvalidOperationException("read AXVisibleChildren of a row on screen")
            )
        );
    }

    [Fact]
    public void Counts_only_a_stall_as_a_hole_in_the_read()
    {
        Assert.True(Snapshot.Missed(AxError.CannotComplete));
        foreach (
            var error in new[]
            {
                AxError.InvalidElement,
                AxError.NoValue,
                AxError.AttributeUnsupported,
                AxError.Failure,
                AxError.NotImplemented,
            }
        )
        {
            Assert.False(Snapshot.Missed(error), error.ToString());
        }
    }

    [Fact]
    public void Reads_a_disclosure_triangle_by_its_value_and_no_menu_item_as_selected()
    {
        Assert.True(Snapshot.Expanded("disclosure", null, null, 1));
        Assert.False(Snapshot.Expanded("disclosure", null, null, 0));
        Assert.False(Snapshot.Expanded("checkbox", null, null, 1));
        Assert.True(Snapshot.Expanded("treeitem", true, null, null));
        // An outline row has no AXExpanded and says it shows its children as AXDisclosing.
        Assert.True(Snapshot.Expanded("treeitem", null, true, null));
        Assert.False(Snapshot.Expanded("treeitem", null, false, null));
        Assert.False(Snapshot.Expanded("treeitem", false, true, null));
        Assert.True(Snapshot.CanExpand("treeitem", false, name => name == "AXDisclosing"));
        Assert.False(Snapshot.CanExpand("treeitem", false, _ => false));
        Assert.False(Snapshot.Selected("menuitem", true, null));
        Assert.True(Snapshot.Selected("row", true, null));

        // An AppKit tab is the active one by its value, and no other role is selected by it.
        Assert.True(Snapshot.Selected("tab", null, 1));
        Assert.False(Snapshot.Selected("tab", null, 0));
        Assert.False(Snapshot.Selected("radiobutton", null, 1));
    }

    [Fact]
    public void CanExpand_short_circuits_before_probing_AX_attributes()
    {
        var probed = new List<string>();
        Assert.False(Snapshot.CanExpand("button", true, name =>
            {
                probed.Add(name);
                return true;
            }));
        Assert.Empty(probed);

        Assert.True(Snapshot.CanExpand("disclosure", true, name =>
            {
                probed.Add(name);
                return false;
            }));
        Assert.Empty(probed);

        Assert.True(Snapshot.CanExpand("combobox", false, name =>
            {
                probed.Add(name);
                return name == "AXExpanded";
            }));
        Assert.Equal(["AXExpanded"], probed);

        probed.Clear();
        Assert.True(Snapshot.CanExpand("treeitem", false, name =>
            {
                probed.Add(name);
                return name == "AXDisclosing";
            }));
        Assert.Equal(["AXExpanded", "AXDisclosing"], probed);

        probed.Clear();
        Assert.False(Snapshot.CanExpand("treeitem", false, name =>
            {
                probed.Add(name);
                return false;
            }));
        Assert.Equal(["AXExpanded", "AXDisclosing"], probed);
    }

    [Fact]
    public void Leaves_a_popover_or_menu_past_the_window_unclipped()
    {
        // A SwiftUI popover hangs off its window: its text sits above the window's top edge.
        var above = new Rect(10.0, -37.0, 100.0, 20.0);
        Assert.True(Snapshot.Outside(above, Snapshot.InnerClip("group", null, Window)!.Value));
        Assert.Null(Snapshot.InnerClip("popover", null, Window));
        Assert.Null(Snapshot.InnerClip("menu", null, Window));
    }

    [Fact]
    public void Reads_a_box_state_from_a_number_a_boolean_or_a_word()
    {
        Assert.Equal((byte)1, Snapshot.ParseToggle(new AxValue.TextValue("on")));
        Assert.Equal((byte)0, Snapshot.ParseToggle(new AxValue.TextValue("off")));
        Assert.Equal((byte)2, Snapshot.ParseToggle(new AxValue.TextValue("mixed")));
        Assert.Equal((byte)1, Snapshot.ParseToggle(new AxValue.NumberValue(1.0)));
        Assert.Equal((byte)0, Snapshot.ParseToggle(new AxValue.BoolValue(false)));
        Assert.Null(Snapshot.ParseToggle(new AxValue.TextValue("maybe")));
    }

    [Fact]
    public void Never_reads_a_zero_size_node_as_outside()
    {
        // An open context menu on macOS 27: its `AXMenu` is 0x0 at the screen's corner, its items are in the window.
        Assert.False(Snapshot.Outside(new Rect(0.0, 1080.0, 0.0, 0.0), Window));
    }
}
