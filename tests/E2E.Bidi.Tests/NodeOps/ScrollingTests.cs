// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('scrolling')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class ScrollingTests
{
    /// <summary>A container 200 pixels wide over 1000 of content that scrolls sideways.</summary>
    private const string Sideways = """
        globalThis.sideways = () => {
          const scroller = new FakeBox(doc);
          scroller.computed = { ...scroller.computed, overflowX: 'auto', overflowY: 'hidden' };
          Object.assign(scroller, { clientWidth: 200, scrollWidth: 1000, clientHeight: 100, scrollHeight: 100 });
          return scroller;
        };
        """;

    private const string ClippingPanel = """
        globalThis.clippingPanel = () => {
          const panel = new FakeBox(doc);
          panel.computed = { ...panel.computed, overflowX: 'hidden', overflowY: 'auto' };
          Object.assign(panel, { rect: { left: 0, top: 0, width: 400, height: 200 }, clientWidth: 400, clientHeight: 200 });
          return panel;
        };
        """;

    [Fact]
    public void Reaches_both_edges_of_content_that_overflows_leftward()
    {
        using var page = FakeDom.Open();
        page.Run(Sideways);
        page.Run("globalThis.scroller = sideways();");

        // Right-to-left content: the scroll offset runs from -800 at the left edge to 0 at the right.
        page.Run("scroller.min = -800;");
        Assert.Equal("""{"atEdge":true}""", page.Json("nodeOp(scroller, 'scrollToEdge', ['left'])"));
        Assert.Equal("-800", page.Json("scroller.scrollLeft"));
        Assert.Equal("""{"atEdge":true}""", page.Json("nodeOp(scroller, 'scrollToEdge', ['right'])"));
        Assert.Equal("0", page.Json("scroller.scrollLeft"));
    }

    [Fact]
    public void Reaches_the_edge_of_a_smooth_scrolling_container_before_reading_it()
    {
        using var page = FakeDom.Open();
        page.Run(Sideways);
        page.Run("globalThis.scroller = sideways(); scroller.smooth = true;");
        Assert.Equal("""{"atEdge":true}""", page.Json("nodeOp(scroller, 'scrollToEdge', ['right'])"));
        Assert.Equal("800", page.Json("scroller.scrollLeft"));
    }

    [Fact]
    public void Scrolls_a_box_into_view_that_the_window_holds_but_its_scrolling_container_hides()
    {
        using var page = FakeDom.Open();
        page.Run(ClippingPanel);
        page.Run(
            """
            globalThis.scroller = clippingPanel();
            globalThis.row = new FakeBox(doc);
            row.parentElement = scroller;
            row.rect = { left: 0, top: 300, width: 100, height: 20 };
            """
        );
        page.Run("nodeOp(row, 'scrollIntoViewIfNeeded', [])");
        Assert.Equal("true", page.Json("row.scrolledIntoView"));
    }

    [Fact]
    public void Leaves_a_box_in_place_that_shows_whole()
    {
        using var page = FakeDom.Open();
        page.Run(ClippingPanel);
        page.Run(
            """
            globalThis.scroller = clippingPanel();
            globalThis.row = new FakeBox(doc);
            row.parentElement = scroller;
            row.rect = { left: 0, top: 50, width: 100, height: 20 };
            """
        );
        page.Run("nodeOp(row, 'scrollIntoViewIfNeeded', [])");
        Assert.Equal("false", page.Json("row.scrolledIntoView"));
    }

    [Fact]
    public void Scrolls_an_element_of_no_size_into_view_which_counts_as_laid_out()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.empty = new FakeBox(doc);
            empty.rect = { left: 0, top: 2020, width: 1280, height: 0 };
            """
        );
        Assert.Equal("true", page.Json("nodeOp(empty, 'scrollIntoViewIfNeeded', [])"));
        Assert.Equal("true", page.Json("empty.scrolledIntoView"));
    }

    [Fact]
    public void Scrolls_nothing_for_an_element_that_lays_out_no_box()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.hidden = new FakeBox(doc);
            hidden.rendered = false;
            hidden.rect = { left: 0, top: 2020, width: 0, height: 0 };
            """
        );
        Assert.Equal("false", page.Json("nodeOp(hidden, 'scrollIntoViewIfNeeded', [])"));
        Assert.Equal("false", page.Json("hidden.scrolledIntoView"));
    }

    [Fact]
    public void Scrolls_a_hidden_checkboxs_label_into_view_for_a_pointer_action()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.checkbox = new FakeCheckbox(doc);
            globalThis.label = new FakeLabel(doc);
            label.rect = { left: 100, top: 2050, width: 40, height: 20 };
            checkbox.labels = [label];
            """
        );
        Assert.Equal("true", page.Json("nodeOp(checkbox, 'scrollIntoViewIfNeeded', [true])"));
        Assert.Equal("true", page.Json("label.scrolledIntoView"));
    }

    [Fact]
    public void Leaves_a_hidden_checkboxs_label_in_place_when_it_is_fully_in_view()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.checkbox = new FakeCheckbox(doc);
            globalThis.label = new FakeLabel(doc);
            label.rect = { left: 100, top: 50, width: 40, height: 20 };
            checkbox.labels = [label];
            """
        );
        Assert.Equal("true", page.Json("nodeOp(checkbox, 'scrollIntoViewIfNeeded', [true])"));
        Assert.Equal("false", page.Json("label.scrolledIntoView"));
    }

    [Fact]
    public void Scrolls_a_hidden_checkboxs_label_into_view_when_a_scrollable_container_clips_it()
    {
        using var page = FakeDom.Open();
        page.Run(ClippingPanel);
        page.Run(
            """
            globalThis.panel = clippingPanel();
            globalThis.checkbox = new FakeCheckbox(doc);
            globalThis.label = new FakeLabel(doc);
            label.parentElement = panel;
            label.rect = { left: 0, top: 300, width: 40, height: 20 };
            checkbox.labels = [label];
            """
        );
        Assert.Equal("true", page.Json("nodeOp(checkbox, 'scrollIntoViewIfNeeded', [true])"));
        Assert.Equal("true", page.Json("label.scrolledIntoView"));
    }
}
