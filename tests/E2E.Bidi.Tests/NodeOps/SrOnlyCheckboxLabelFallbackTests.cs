// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('sr-only checkbox label fallback')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class SrOnlyCheckboxLabelFallbackTests
{
    private const string ClippedStyle = """
        globalThis.getComputedStyle = (element) =>
          element === checkbox
            ? { position: 'absolute', overflow: 'hidden', overflowX: 'hidden', overflowY: 'hidden', clip: 'rect(0px, 0px, 0px, 0px)', clipPath: 'none', pointerEvents: 'auto' }
            : { position: 'static', overflowX: 'visible', overflowY: 'visible' };
        """;

    [Fact]
    public void Aims_at_the_associated_label_for_a_1x1_clipped_sr_only_checkbox_whose_own_point_does_not_hit_the_input_or_label()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.checkbox = new FakeInput(doc);
            checkbox.type = 'checkbox';
            Object.assign(checkbox, { matches: (selector) => selector.includes('input') });
            globalThis.label = new FakeLabelElement(doc);
            label.control = checkbox;
            label.rect = { left: 120, top: 60, width: 80, height: 24 };
            Object.assign(label, { checkVisibility: () => true });
            globalThis.unrelated = new FakeHTMLElement('DIV', doc);
            Object.assign(unrelated, { matches: () => false });
            Object.assign(checkbox, {
              labels: [label],
              getBoundingClientRect: () => ({ left: 0, top: 0, right: 1, bottom: 1, width: 1, height: 1 }),
              getClientRects: () => [{ x: 0, y: 0, width: 1, height: 1 }],
            });
            Object.assign(doc, {
              visibilityState: 'hidden',
              elementFromPoint: (x, y) => (x >= 120 && x < 200 && y >= 60 && y < 84 ? label : unrelated),
            });
            """
        );
        page.Run(ClippedStyle);
        Assert.Equal(
            """{"box":{"x":159.5,"y":71.5,"width":1,"height":1},"moving":false}""",
            page.Settle("nodeOp(checkbox, 'stableBox', [])")
        );
    }

    [Fact]
    public void Keeps_a_clipped_checkbox_own_box_when_its_own_center_already_hits_the_wrapping_label()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.checkbox = new FakeInput(doc);
            checkbox.type = 'checkbox';
            Object.assign(checkbox, { matches: (selector) => selector.includes('input') });
            globalThis.label = new FakeLabelElement(doc);
            label.control = checkbox;
            label.rect = { left: 10, top: 10, width: 200, height: 24 };
            Object.assign(label, { checkVisibility: () => true });
            globalThis.link = new FakeHTMLElement('A', doc);
            link.parentElement = label;
            Object.assign(link, { matches: (selector) => selector.split(',').includes('a') });
            Object.assign(checkbox, {
              labels: [label],
              getBoundingClientRect: () => ({ left: 12, top: 12, right: 13, bottom: 13, width: 1, height: 1 }),
              getClientRects: () => [{ x: 12, y: 12, width: 1, height: 1 }],
            });
            Object.assign(doc, {
              visibilityState: 'hidden',
              // Own point (13, 13) hits the label, while label center (110, 22) hits a link inside the label.
              elementFromPoint: (x) => (x > 80 ? link : label),
            });
            """
        );
        page.Run(ClippedStyle);
        Assert.Equal(
            """{"box":{"x":12,"y":12,"width":1,"height":1},"moving":false}""",
            page.Settle("nodeOp(checkbox, 'stableBox', [])")
        );
    }

    [Fact]
    public void Avoids_a_shadow_hosted_link_at_the_label_center_and_picks_a_verified_non_interactive_point_on_the_label()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.checkbox = new FakeInput(doc);
            checkbox.type = 'checkbox';
            Object.assign(checkbox, { matches: (selector) => selector.includes('input') });
            globalThis.label = new FakeLabelElement(doc);
            label.control = checkbox;
            label.rect = { left: 100, top: 40, width: 200, height: 24 };
            Object.assign(label, { checkVisibility: () => true });
            globalThis.linkHost = new FakeHTMLElement('X-LINK', doc);
            linkHost.parentElement = label;
            Object.assign(linkHost, { matches: () => false });
            globalThis.linkShadow = new FakeShadowRoot();
            globalThis.shadowAnchor = new FakeHTMLElement('A', doc);
            shadowAnchor.getRootNode = () => linkShadow;
            Object.assign(shadowAnchor, { matches: (selector) => selector.split(',').includes('a') });
            Object.assign(linkShadow, { host: linkHost, elementFromPoint: () => shadowAnchor });
            linkHost.shadowRoot = linkShadow;
            globalThis.unrelated = new FakeHTMLElement('DIV', doc);
            Object.assign(unrelated, { matches: () => false });
            Object.assign(checkbox, {
              labels: [label],
              getBoundingClientRect: () => ({ left: 0, top: 0, right: 1, bottom: 1, width: 1, height: 1 }),
              getClientRects: () => [{ x: 0, y: 0, width: 1, height: 1 }],
            });
            Object.assign(doc, {
              visibilityState: 'hidden',
              // Center (200, 52) hits the shadow-hosted link; left quarter (150, 52) hits the label text.
              elementFromPoint: (x, y) => {
                if (y < 40 || y >= 64 || x < 100 || x >= 300) return unrelated;
                return x >= 170 && x <= 230 ? linkHost : label;
              },
            });
            """
        );
        page.Run(ClippedStyle);
        // Center is rejected because of the shadow-hosted <a>, so stableBox picks the verified quarter point (150, 52).
        Assert.Equal(
            """{"box":{"x":149.5,"y":51.5,"width":1,"height":1},"moving":false}""",
            page.Settle("nodeOp(checkbox, 'stableBox', [])")
        );
        Assert.Contains("\"ok\":false", page.Json("nodeOp(checkbox, 'hitTest', [200, 52])"), StringComparison.Ordinal);
        Assert.Equal("""{"ok":true}""", page.Json("nodeOp(checkbox, 'hitTest', [150, 52])"));
    }

    [Fact]
    public void Does_not_redirect_a_full_size_checkbox_with_pointer_events_none_to_its_label()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.checkbox = new FakeInput(doc);
            checkbox.type = 'checkbox';
            globalThis.label = new FakeLabelElement(doc);
            label.control = checkbox;
            label.rect = { left: 120, top: 60, width: 80, height: 24 };
            Object.assign(label, { checkVisibility: () => true });
            Object.assign(checkbox, {
              labels: [label],
              getBoundingClientRect: () => ({ left: 10, top: 10, right: 30, bottom: 30, width: 20, height: 20 }),
              getClientRects: () => [{ x: 10, y: 10, width: 20, height: 20 }],
            });
            Object.assign(doc, { visibilityState: 'hidden' });
            globalThis.getComputedStyle = (element) =>
              element === checkbox
                ? { position: 'static', overflow: 'visible', overflowX: 'visible', overflowY: 'visible', clip: 'auto', clipPath: 'none', pointerEvents: 'none' }
                : { position: 'static', overflowX: 'visible', overflowY: 'visible' };
            """
        );
        Assert.Equal(
            """{"box":{"x":10,"y":10,"width":20,"height":20},"moving":false}""",
            page.Settle("nodeOp(checkbox, 'stableBox', [])")
        );
    }

    [Fact]
    public void Hit_tests_targets_nested_deeper_than_32_shadow_roots_without_truncating_traversal()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            let outermost;
            let parentShadow;
            for (let depth = 0; depth < 35; depth += 1) {
              const host = new FakeHTMLElement('X-WRAP', doc);
              if (parentShadow !== undefined) {
                const hostShadow = parentShadow;
                host.getRootNode = () => hostShadow;
                Object.assign(hostShadow, { elementFromPoint: () => host });
              } else {
                outermost = host;
              }
              const shadow = new FakeShadowRoot();
              Object.assign(shadow, { host });
              host.shadowRoot = shadow;
              parentShadow = shadow;
            }
            globalThis.deepButton = new FakeHTMLElement('BUTTON', doc);
            deepButton.getRootNode = () => parentShadow;
            Object.assign(deepButton, { matches: () => false, closest: () => deepButton });
            Object.assign(parentShadow, { elementFromPoint: () => deepButton });
            Object.assign(doc, { elementFromPoint: () => outermost });
            """
        );
        Assert.Equal("""{"ok":true}""", page.Json("nodeOp(deepButton, 'hitTest', [10, 10])"));
    }
}
