// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('Shadow DOM hitTest')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class ShadowDomHitTestTests
{
    private const string FakeHitElement = """
        class FakeHitElement extends FakeHTMLElement {
          id = '';
          parentNode = null;
          constructor(tag, owner, root = owner) {
            super(tag, owner);
            this.root = root;
          }
          getRootNode() {
            return this.root;
          }
          matches() {
            return false;
          }
          closest() {
            return null;
          }
        }
        globalThis.FakeHitElement = FakeHitElement;
        """;

    [Fact]
    public void Reports_a_light_DOM_overlay_covering_a_shadow_host_even_when_shadowRoot_elementFromPoint_returns_the_shadow_element()
    {
        using var page = FakeDom.Open();
        page.Run(FakeHitElement);
        page.Run(
            """
            globalThis.host = new FakeHitElement('DIV', doc);
            globalThis.shadow = new FakeShadowRoot();
            Object.assign(shadow, { host, elementFromPoint: () => button });
            host.shadowRoot = shadow;
            globalThis.button = new FakeHitElement('BUTTON', doc, shadow);
            button.parentNode = shadow;
            globalThis.overlay = new FakeHitElement('DIV', doc);
            overlay.id = 'shield';
            Object.assign(doc, { elementFromPoint: () => overlay });
            """
        );
        Assert.Equal(
            """{"ok":false,"reason":"another element (div#shield) would receive the click"}""",
            page.Json("nodeOp(button, 'hitTest', [10, 10])")
        );

        page.Run("Object.assign(doc, { elementFromPoint: () => host });");
        Assert.Equal("""{"ok":true}""", page.Json("nodeOp(button, 'hitTest', [10, 10])"));
    }

    [Fact]
    public void Follows_closed_shadow_slots_in_hitTest_when_a_slotted_element_sits_over_a_shadow_button()
    {
        using var page = FakeDom.Open();
        page.Run(FakeHitElement);
        page.Run(
            """
            globalThis.host = new FakeHitElement('X-BUTTON', doc);
            globalThis.shadow = new FakeShadowRoot();
            globalThis.button = new FakeHitElement('BUTTON', doc, shadow);
            globalThis.slot = new FakeSlotElement(doc);
            slot.parentElement = button;
            Object.assign(shadow, { host, slotAssignment: 'named', querySelectorAll: () => [slot], elementFromPoint: () => null });
            globalThis.labelSpan = new FakeHitElement('SPAN', doc);
            labelSpan.parentElement = host;
            Object.assign(doc, { elementFromPoint: () => labelSpan });
            globalThis.closedKey = Symbol.for('e2e.closedShadowRoots');
            globalThis[closedKey] = new WeakMap([[host, shadow]]);
            """
        );
        try
        {
            Assert.Equal("""{"ok":true}""", page.Json("nodeOp(button, 'hitTest', [10, 10])"));
        }
        finally
        {
            page.Run("delete globalThis[closedKey];");
        }
    }

    [Fact]
    public void Activates_a_control_through_its_label_when_a_shadow_root_icon_is_at_the_click_point_but_rejects_interactive_shadow_descendants()
    {
        using var page = FakeDom.Open();
        page.Run(FakeHitElement);
        page.Run(
            """
            globalThis.checkbox = new FakeInput(doc);
            checkbox.type = 'checkbox';
            Object.assign(checkbox, { matches: (selector) => selector.includes('input') });
            globalThis.label = new FakeLabelElement(doc);
            label.control = checkbox;
            globalThis.iconHost = new FakeHitElement('X-ICON', doc);
            iconHost.parentElement = label;
            globalThis.iconShadow = new FakeShadowRoot();
            globalThis.svgPath = new FakeHitElement('PATH', doc, iconShadow);
            Object.assign(iconShadow, { host: iconHost, elementFromPoint: () => svgPath });
            iconHost.shadowRoot = iconShadow;
            Object.assign(doc, { elementFromPoint: () => iconHost });
            """
        );
        Assert.Equal("""{"ok":true}""", page.Json("nodeOp(checkbox, 'hitTest', [10, 10])"));

        page.Run(
            """
            globalThis.shadowLink = new FakeHitElement('A', doc, iconShadow);
            Object.assign(shadowLink, { matches: (selector) => selector.split(',').includes('a') });
            Object.assign(iconShadow, { elementFromPoint: () => shadowLink });
            """
        );
        Assert.Equal("false", page.Json("nodeOp(checkbox, 'hitTest', [10, 10]).ok"));
    }
}
