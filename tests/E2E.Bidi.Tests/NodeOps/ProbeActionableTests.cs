// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('probeActionable')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class ProbeActionableTests
{
    /// <summary>Upstream's <c>FakeActionable</c> and <c>stubFrames</c>, as the test's own JavaScript.</summary>
    private const string Actionable = """
        class FakeActionable extends FakeBox {
          disabled = false;
          onScroll = undefined;
          constructor(owner) {
            super(owner);
            Object.assign(this.computed, { display: 'block', visibility: 'visible' });
          }
          closest(selector) {
            return selector.includes('button') ? this : null;
          }
          hasAttribute(name) {
            return this.attributes.has(name);
          }
          matches(selector) {
            return selector === ':disabled' ? this.disabled : false;
          }
          contains(other) {
            return other === this;
          }
          checkVisibility() {
            return true;
          }
          getClientRects() {
            const rect = this.getBoundingClientRect();
            return this.rendered ? [{ x: rect.left, y: rect.top, ...rect }] : [];
          }
          scrollIntoView() {
            super.scrollIntoView();
            this.onScroll?.();
          }
        }
        globalThis.requestAnimationFrame = (callback) => setTimeout(callback, 0);
        globalThis.cancelAnimationFrame = (id) => clearTimeout(id);
        """;

    [Fact]
    public void Does_not_scroll_a_disabled_element()
    {
        using var page = FakeDom.Open();
        page.Run(Actionable);
        page.Run(
            """
            globalThis.button = new FakeActionable(doc);
            button.disabled = true;
            button.rect = { left: 100, top: 2000, width: 40, height: 20 };
            """
        );
        Assert.Equal(
            """{"ok":false,"reason":"it is disabled"}""",
            page.Settle("nodeOp(button, 'probeActionable', [true, false])")
        );
        Assert.Equal("false", page.Json("button.scrolledIntoView"));
    }

    [Fact]
    public void Re_checks_enabled_state_after_scroll_and_stability_settle()
    {
        using var page = FakeDom.Open();
        page.Run(Actionable);
        page.Run(
            """
            globalThis.button = new FakeActionable(doc);
            button.rect = { left: 100, top: 2000, width: 40, height: 20 };
            button.onScroll = () => {
              button.rect = { left: 100, top: 200, width: 40, height: 20 };
              button.disabled = true;
            };
            """
        );
        Assert.Equal(
            """{"ok":false,"reason":"it is disabled"}""",
            page.Settle("nodeOp(button, 'probeActionable', [true, false])")
        );
        Assert.Equal("true", page.Json("button.scrolledIntoView"));
    }

    [Fact]
    public void Clips_an_oversized_element_box_to_the_document_viewport_before_hit_testing()
    {
        using var page = FakeDom.Open();
        page.Run(Actionable);
        page.Run(
            """
            globalThis.innerWidth = 200;
            globalThis.innerHeight = 100;
            globalThis.button = new FakeActionable(doc);
            button.rect = { left: 0, top: 0, width: 200, height: 420 };
            globalThis.hitPoints = [];
            Object.assign(doc, {
              elementFromPoint: (x, y) => {
                hitPoints.push([x, y]);
                return button;
              },
            });
            """
        );
        Assert.Equal(
            """{"ok":true,"point":{"x":100,"y":50},"ownBox":{"x":0,"y":0,"width":200,"height":420}}""",
            page.Settle("nodeOp(button, 'probeActionable', [true, false])")
        );
        Assert.Equal("[[100,50]]", page.Json("hitPoints"));
    }

    [Fact]
    public void Returns_ownBox_null_when_a_zero_size_checkbox_is_drawn_only_by_its_label()
    {
        using var page = FakeDom.Open();
        page.Run(Actionable);
        page.Run(
            """
            globalThis.checkbox = new FakeCheckbox(doc);
            Object.assign(checkbox, {
              closest: () => null,
              hasAttribute: () => false,
              matches: (selector) => selector.includes('input'),
              contains: () => false,
              checkVisibility: () => true,
            });
            globalThis.label = new FakeLabelElement(doc);
            label.control = checkbox;
            label.rect = { left: 100, top: 50, width: 40, height: 20 };
            Object.assign(label, {
              assignedSlot: null,
              parentNode: null,
              checkVisibility: () => true,
              closest: (selector) => (selector === 'label' ? label : null),
              contains: () => false,
            });
            checkbox.labels = [label];
            globalThis.getComputedStyle = () => ({ display: 'block', visibility: 'visible', position: 'static', overflowX: 'visible', overflowY: 'visible' });
            Object.assign(doc, { elementFromPoint: () => label });
            """
        );
        Assert.Equal(
            """{"ok":true,"point":{"x":120,"y":60},"ownBox":null}""",
            page.Settle("nodeOp(checkbox, 'probeActionable', [true, false])")
        );
    }
}
