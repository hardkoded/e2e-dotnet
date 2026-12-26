// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.IsolatedReader;

/// <summary>
/// Upstream's <c>describe('focus() overrides asked for from an isolated world')</c>
/// (<c>packages/dom/tests/unit/isolated-reader.test.ts</c>, e2e-inc/e2e#3954): the isolated world asks the main-world hook whether an
/// element or its class defines its own <c>focus()</c>, without running any getter.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class FocusOverridesAskedForFromAnIsolatedWorldTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Finds_one_on_the_element_its_class_or_a_parent_class_and_runs_no_getter()
    {
        var result = await IsolatedReaderHarness.RunAsync<string>(
            chromium,
            """
            ({ make }) => {
              const { isolated, HTMLElement, install } = make();
              Object.defineProperty(HTMLElement.prototype, "focus", { value: () => undefined, configurable: true, writable: true });
              install();
              const hasCustomFocus = Reflect.get(isolated, Symbol.for("e2e.hasCustomFocus"));
              const Plain = class extends HTMLElement {};
              const Field = class extends HTMLElement { focus() {} };
              const EmailField = class extends Field {};
              const read = [];
              const Spying = class extends HTMLElement { get focus() { read.push(this); return () => undefined; } };
              Object.defineProperty(HTMLElement, Symbol.hasInstance, { value: (target) => read.push(target) > 0 });
              const own = new HTMLElement();
              const before = hasCustomFocus(own);
              Reflect.set(own, "focus", () => undefined);
              const answers = [own, new Plain(), new Field(), new EmailField(), new Spying()].map(hasCustomFocus);
              return JSON.stringify({ before, answers, read: read.length });
            }
            """
        );
        Assert.Equal("""{"before":false,"answers":[true,false,true,true,true],"read":0}""", result);
    }
}
