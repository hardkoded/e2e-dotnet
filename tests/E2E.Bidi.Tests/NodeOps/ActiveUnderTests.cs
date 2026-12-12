// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('activeUnder')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class ActiveUnderTests
{
    [Fact]
    public void Follows_focus_into_a_closed_shadow_root_the_preload_recorded()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.host = new FakeHTMLElement('X-FIELD', doc);
            globalThis.inner = new FakeInput(doc);
            globalThis.root = new FakeShadowRoot();
            root.activeElement = inner;
            doc.activeElement = host;
            globalThis.closed = new WeakMap([[host, root]]);
            """
        );
        Assert.Equal("true", page.Json("activeUnder(doc, closed) === inner"));
    }
}
