// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('slotted Shadow DOM intersection and scrolling')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class SlottedShadowDomIntersectionAndScrollingTests
{
    private const string Scroller = """
        globalThis.host = new FakeBox(doc);
        host.rect = { left: 0, top: 0, width: 300, height: 100 };
        globalThis.scroller = new FakeBox(doc);
        scroller.rect = { left: 0, top: 0, width: 300, height: 100 };
        scroller.clientWidth = 300;
        scroller.clientHeight = 100;
        scroller.scrollWidth = 300;
        scroller.scrollHeight = 500;
        scroller.computed = { position: 'static', overflowX: 'visible', overflowY: 'auto' };
        """;

    [Fact]
    public void Clips_viewportIntersection_and_resolves_scrollToEdge_through_assignedSlot_into_a_shadow_scroller()
    {
        using var page = FakeDom.Open();
        page.Run(Scroller);
        page.Run(
            """
            globalThis.slot = new FakeBox(doc);
            slot.rect = { left: 0, top: 0, width: 300, height: 100 };
            slot.parentElement = scroller;
            globalThis.slottedItem = new FakeBox(doc);
            slottedItem.rect = { left: 10, top: 250, width: 100, height: 30 };
            slottedItem.parentElement = host;
            Object.assign(slottedItem, { assignedSlot: slot });
            """
        );

        Assert.Equal(
            """{"intersects":false,"ratio":0}""",
            page.Json("nodeOp(slottedItem, 'viewportIntersection', [])")
        );
        Assert.Equal("""{"atEdge":true}""", page.Json("nodeOp(slottedItem, 'scrollToEdge', ['bottom'])"));
        Assert.Equal("400", page.Json("scroller.scrollTop"));
    }

    [Fact]
    public void Ignores_non_HTMLSlotElement_svg_slot_nodes_in_closed_shadow_roots_and_skips_clipping_for_display_contents_slots()
    {
        using var page = FakeDom.Open();
        page.Run(Scroller);
        page.Run(
            """
            globalThis.svgSlot = new FakeSVGElement('slot', doc);
            globalThis.realSlot = new FakeSlotElement(doc);
            realSlot.rect = { left: 0, top: 0, width: 0, height: 0 };
            realSlot.computed = { position: 'static', overflowX: 'hidden', overflowY: 'hidden', display: 'contents' };
            realSlot.parentElement = scroller;
            globalThis.slottedItem = new FakeBox(doc);
            slottedItem.rect = { left: 10, top: 10, width: 100, height: 30 };
            slottedItem.parentElement = host;
            realSlot.assigned = [slottedItem];
            globalThis.shadow = new FakeShadowRoot();
            Object.assign(shadow, { host, slotAssignment: 'manual', querySelectorAll: () => [svgSlot, realSlot] });
            globalThis.closedKey = Symbol.for('e2e.closedShadowRoots');
            globalThis[closedKey] = new WeakMap([[host, shadow]]);
            """
        );
        try
        {
            Assert.Equal(
                """{"intersects":true,"ratio":1}""",
                page.Json("nodeOp(slottedItem, 'viewportIntersection', [])")
            );

            // A `display: contents; position: fixed` slot generates no box, so it must not stop clipping at the outer scroller.
            page.Run(
                """
                realSlot.computed = { position: 'fixed', overflowX: 'hidden', overflowY: 'hidden', display: 'contents' };
                slottedItem.rect = { left: 10, top: 250, width: 100, height: 30 };
                """
            );
            Assert.Equal(
                """{"intersects":false,"ratio":0}""",
                page.Json("nodeOp(slottedItem, 'viewportIntersection', [])")
            );
        }
        finally
        {
            page.Run("delete globalThis[closedKey];");
        }
    }
}
