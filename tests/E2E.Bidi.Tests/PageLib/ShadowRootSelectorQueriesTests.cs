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
}
