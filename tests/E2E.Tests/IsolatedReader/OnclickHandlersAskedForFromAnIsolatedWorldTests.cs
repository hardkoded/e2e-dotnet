// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.IsolatedReader;

/// <summary>
/// Upstream's <c>describe('onclick handlers asked for from an isolated world')</c>
/// (<c>packages/dom/tests/unit/isolated-reader.test.ts</c>, e2e-inc/e2e#3954): the isolated world asks the main-world hook whether an
/// element holds an <c>onclick</c> handler, through the browser's own property getter.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class OnclickHandlersAskedForFromAnIsolatedWorldTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Answers_from_the_property_as_it_is_now_and_hands_no_element_to_page_code_that_replaced_instanceof_onclick_or_relatedTarget()
    {
        var result = await IsolatedReaderHarness.RunAsync<string>(
            chromium,
            """
            ({ make }) => {
              const { isolated, HTMLElement, FocusEvent, install } = make();
              install();
              const hasOnclick = Reflect.get(isolated, Symbol.for("e2e.hasOnclick"));
              const el = new HTMLElement();
              const handed = [];
              const native = Object.getOwnPropertyDescriptor(HTMLElement.prototype, "onclick");
              Object.defineProperty(HTMLElement, Symbol.hasInstance, { value: (target) => handed.push(target) > 0 });
              Object.defineProperty(HTMLElement.prototype, "onclick", {
                ...native,
                get() { handed.push(this); return () => undefined; },
              });
              Object.defineProperty(FocusEvent.prototype, "relatedTarget", {
                get() { handed.push(this); return null; },
              });
              const answers = [];
              answers.push(hasOnclick(el));
              Reflect.set(el, "onclick", () => undefined);
              answers.push(hasOnclick(el));
              Reflect.set(el, "onclick", null);
              answers.push(hasOnclick(el));
              answers.push(hasOnclick({}));
              return JSON.stringify({ answers, handed: handed.length });
            }
            """
        );
        Assert.Equal("""{"answers":[false,true,false,false],"handed":0}""", result);
    }
}
