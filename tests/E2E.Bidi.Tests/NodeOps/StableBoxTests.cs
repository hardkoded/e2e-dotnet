// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('stableBox')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class StableBoxTests
{
    private const string Checkbox = """
        globalThis.checkbox = new FakeCheckbox(doc);
        globalThis.label = new FakeLabel(doc);
        label.rect = { left: 100, top: 50, width: 40, height: 20 };
        checkbox.labels = [label];
        """;

    [Fact]
    public void Answers_moving_when_the_box_is_elsewhere_in_the_next_frame()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.box = new FakeBox(doc);
            box.rect = { left: 0, top: 0, width: 100, height: 20 };
            frames(() => {
              box.rect = { ...box.rect, left: box.rect.left + 10 };
            });
            """
        );
        Assert.Contains("\"moving\":true", page.Settle("nodeOp(box, 'stableBox', [])"), StringComparison.Ordinal);
    }

    [Fact]
    public void Answers_moving_when_the_box_changes_only_in_the_second_frame()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.box = new FakeBox(doc);
            box.rect = { left: 0, top: 0, width: 100, height: 20 };
            globalThis.frame = 0;
            frames(() => {
              frame += 1;
              if (frame === 2) box.rect = { ...box.rect, top: box.rect.top + 10 };
            });
            """
        );
        Assert.Contains("\"moving\":true", page.Settle("nodeOp(box, 'stableBox', [])"), StringComparison.Ordinal);
    }

    [Fact]
    public void Answers_still_when_the_box_is_the_same_in_both_frames()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.box = new FakeBox(doc);
            box.rect = { left: 0, top: 0, width: 100, height: 20 };
            frames();
            """
        );
        Assert.Contains("\"moving\":false", page.Settle("nodeOp(box, 'stableBox', [])"), StringComparison.Ordinal);
    }

    [Fact]
    public void Answers_moving_when_only_the_second_line_of_a_wrapped_link_changes()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.link = new FakeWrappedLink(doc);
            link.rect = { left: 0, top: 0, width: 100, height: 40 };
            frames(() => {
              link.rect = { ...link.rect, width: link.rect.width + 0.5 };
            });
            """
        );
        Assert.Contains("\"moving\":true", page.Settle("nodeOp(link, 'stableBox', [])"), StringComparison.Ordinal);
    }

    [Fact]
    public void Answers_moving_when_the_first_line_of_a_wrapped_link_moves_inside_a_bounding_rect_that_holds_still()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.link = new FakeWrappedLink(doc);
            link.rect = { left: 0, top: 0, width: 100, height: 40 };
            frames(() => {
              link.line = { ...link.line, x: link.line.x + 10, width: link.line.width - 10 };
            });
            """
        );
        Assert.Contains("\"moving\":true", page.Settle("nodeOp(link, 'stableBox', [])"), StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_at_once_in_a_hidden_document_which_renders_no_frame()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            Object.assign(doc, { visibilityState: 'hidden' });
            globalThis.box = new FakeBox(doc);
            box.rect = { left: 0, top: 0, width: 100, height: 20 };
            frames();
            """
        );
        Assert.Contains("\"moving\":false", page.Settle("nodeOp(box, 'stableBox', [])"), StringComparison.Ordinal);
        Assert.Equal("0", page.Json("globalThis.__requested"));
    }

    [Fact]
    public void Answers_after_100_ms_per_missing_frame()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.requestAnimationFrame = () => 1;
            globalThis.cancelAnimationFrame = () => undefined;
            globalThis.box = new FakeBox(doc);
            box.rect = { left: 0, top: 0, width: 100, height: 20 };
            """
        );
        page.Start("nodeOp(box, 'stableBox', [])");
        page.Advance(199);
        Assert.False(page.Settled);
        page.Advance(1);
        Assert.True(page.Settled);
        Assert.Contains("\"moving\":false", page.Result, StringComparison.Ordinal);
    }

    [Fact]
    public void Aims_at_the_center_of_a_zero_size_checkboxs_label_without_scrolling()
    {
        using var page = FakeDom.Open();
        page.Run(Checkbox);
        page.Run("frames();");
        Assert.Equal(
            """{"box":{"x":119.5,"y":59.5,"width":1,"height":1},"moving":false}""",
            page.Settle("nodeOp(checkbox, 'stableBox', [])")
        );
        Assert.Equal("false", page.Json("label.scrolledIntoView"));
    }

    [Fact]
    public void Answers_moving_when_the_label_widens_around_a_fixed_center()
    {
        using var page = FakeDom.Open();
        page.Run(Checkbox);
        page.Run(
            """
            frames(() => {
              label.rect = { ...label.rect, left: label.rect.left - 5, width: label.rect.width + 10 };
            });
            """
        );
        Assert.Contains("\"moving\":true", page.Settle("nodeOp(checkbox, 'stableBox', [])"), StringComparison.Ordinal);
    }

    [Fact]
    public void Answers_no_box_when_the_checkboxs_label_disappears_by_the_second_frame()
    {
        using var page = FakeDom.Open();
        page.Run(Checkbox);
        page.Run(
            """
            globalThis.frame = 0;
            frames(() => {
              frame += 1;
              if (frame === 2) label.visible = false;
            });
            """
        );
        Assert.Equal("""{"box":null,"moving":false}""", page.Settle("nodeOp(checkbox, 'stableBox', [])"));
    }

    [Fact]
    public void Answers_no_box_without_a_frame_when_an_element_has_no_box_or_label()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.hidden = new FakeBox(doc);
            hidden.rendered = false;
            frames();
            """
        );
        Assert.Equal("""{"box":null,"moving":false}""", page.Settle("nodeOp(hidden, 'stableBox', [])"));
        Assert.Equal("0", page.Json("globalThis.__requested"));
    }
}
