// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Bidi.Tests.PageLib;

/// <summary>
/// Ported from <c>describe('shadow root selector queries')</c> in upstream's <c>packages/bidi/tests/unit/page-lib.test.ts</c>. Upstream
/// runs the sent source in <c>node:vm</c>; here it runs in <see cref="JsPage"/>.
/// </summary>
public sealed class ShadowRootSelectorQueriesTests
{
    [Fact]
    public void Collects_nested_shadow_roots_when_ShadowRoot_lacks_getElementsByTagName()
    {
        using var page = new JsPage();
        page.Run(
            $$"""
            globalThis.queried = [];
            globalThis.inner = { tagName: 'SPAN', shadowRoot: null };
            globalThis.innerShadow = {
              querySelectorAll: (css) => {
                queried.push(css);
                return css === '*' ? [inner] : css === 'span' ? [inner] : [];
              },
            };
            globalThis.host = { tagName: 'DIV', shadowRoot: innerShadow };
            globalThis.Node = { DOCUMENT_POSITION_FOLLOWING: 4 };
            globalThis.document = {
              documentElement: host,
              title: '',
              baseURI: 'http://app/',
              getElementsByTagName: () => [host],
              querySelectorAll: () => [],
            };
            globalThis.location = { href: 'http://app/' };
            globalThis.innerWidth = 800;
            globalThis.innerHeight = 600;
            globalThis.call = ({{E2E.Bidi.PageLib.LibraryCall}});
            """
        );
        page.Settle(
            """
            call('read', JSON.stringify([{ testIdAttribute: 'data-testid', secureFieldSelector: 'input', mode: { kind: 'all', maxNodes: 10, idSeed: 1 } }, ['span'], false])).catch(() => undefined)
            """
        );
        Assert.Equal("""["*","span"]""", page.Json("queried"));
    }

    [Fact]
    public void Finds_an_iframe_in_a_shadow_root_when_a_form_control_shadows_children()
    {
        using var page = new JsPage();
        page.Run(
            $$"""
            class Element {
              constructor(tagName, childNodes = []) {
                this.tagName = tagName;
                this.childNodes = childNodes;
              }
              get children() { return this.childNodes; }
            }
            const input = Object.assign(new Element('INPUT'), { name: 'children' });
            const frame = Object.assign(new Element('IFRAME'), { clientLeft: 0, clientTop: 0, getBoundingClientRect: () => ({ left: 12, top: 34 }) });
            const form = new Element('FORM', [input, frame]);
            Object.defineProperty(form, input.name, { value: input });
            const host = { shadowRoot: { children: [form] } };
            globalThis.Element = Element;
            globalThis.document = { querySelector: (selector) => selector === '#host' ? host : null };
            globalThis.getComputedStyle = () => ({ paddingLeft: '0px', paddingTop: '0px' });
            globalThis.call = ({{E2E.Bidi.PageLib.LibraryCall}});
            """
        );
        Assert.Equal(
            """{"x":12,"y":34,"hit":true}""",
            page.Settle(
                "call('frameBox', JSON.stringify(['#host >>> form:nth-child(1) > iframe:nth-child(2)'])).then((box) => JSON.parse(box))"
            )
        );
    }
}
