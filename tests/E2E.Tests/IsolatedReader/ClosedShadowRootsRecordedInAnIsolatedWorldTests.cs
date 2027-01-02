// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.IsolatedReader;

/// <summary>
/// Upstream's <c>describe('closed shadow roots recorded in an isolated world')</c> (<c>packages/dom/tests/unit/isolated-reader.test.ts</c>,
/// e2e-inc/e2e#3954): the reader's closed-root record kept in the engine's isolated world, fed by the main-world hook over the event
/// channel.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ClosedShadowRootsRecordedInAnIsolatedWorldTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Records_each_closed_root_once_under_its_host_however_often_the_scripts_run()
    {
        var result = await IsolatedReaderHarness.RunAsync<string>(
            chromium,
            """
            ({ make }) => {
              const { isolated, Element, install } = make();
              const recordIn = (world) => Reflect.get(world, Symbol.for("e2e.closedShadowRoots"));
              install();
              const before = new Element();
              const beforeRoot = before.attachShadow({ mode: "closed" });
              const record = recordIn(isolated);
              install();
              const after = new Element();
              const afterRoot = after.attachShadow({ mode: "closed" });
              const open = new Element();
              open.attachShadow({ mode: "open" });
              return JSON.stringify({
                same: recordIn(isolated) === record,
                count: recordIn(isolated).count,
                before: recordIn(isolated).get(before) === beforeRoot,
                after: recordIn(isolated).get(after) === afterRoot,
                open: recordIn(isolated).get(open) === undefined,
              });
            }
            """
        );
        Assert.Equal("""{"same":true,"count":2,"before":true,"after":true,"open":true}""", result);
    }

    [Fact]
    public async Task Keeps_one_record_when_its_script_runs_again_before_the_hook_and_when_another_channel_installs_both()
    {
        var result = await IsolatedReaderHarness.RunAsync<string>(
            chromium,
            """
            ({ make }) => {
              const { isolated, Element, receive, install } = make();
              receive();
              install();
              const recordBefore = Reflect.get(isolated, Symbol.for("e2e.closedShadowRoots"));
              const first = new Element();
              const firstRoot = first.attachShadow({ mode: "closed" });
              const { attachShadow } = Element.prototype;
              // A second channel installs its receiver and hook beside the first, keeping the same wrapper, record and root.
              install("other");
              const host = new Element();
              const root = host.attachShadow({ mode: "closed" });
              const record = Reflect.get(isolated, Symbol.for("e2e.closedShadowRoots"));
              return JSON.stringify({
                wrapped: Element.prototype.attachShadow === attachShadow,
                same: record === recordBefore,
                first: record.get(first) === firstRoot,
                root: record.get(host) === root,
                count: record.count,
              });
            }
            """
        );
        Assert.Equal("""{"wrapped":true,"same":true,"first":true,"root":true,"count":2}""", result);
    }

    [Fact]
    public async Task Ignores_an_announcement_that_carries_no_shadow_root()
    {
        var result = await IsolatedReaderHarness.RunAsync<string>(
            chromium,
            """
            ({ make }) => {
              const { isolated, visualViewport, FocusEvent, install, channel } = make();
              install();
              const host = {};
              visualViewport.dispatchEvent(new FocusEvent(channel + ":closed-root", { relatedTarget: { host } }));
              const record = Reflect.get(isolated, Symbol.for("e2e.closedShadowRoots"));
              return JSON.stringify({ has: record.has(host), count: record.count });
            }
            """
        );
        Assert.Equal("""{"has":false,"count":0}""", result);
    }

    [Fact]
    public async Task Has_no_record_while_a_paused_page_drops_events_and_a_complete_one_after_the_replay()
    {
        var result = await IsolatedReaderHarness.RunAsync<string>(
            chromium,
            """
            ({ make }) => {
              const { isolated, visualViewport, Element, install, replay } = make();
              visualViewport.paused = true;
              install();
              const host = new Element();
              const root = host.attachShadow({ mode: "closed" });
              replay();
              const whilePaused = Reflect.get(isolated, Symbol.for("e2e.closedShadowRoots")) === undefined;
              visualViewport.paused = false;
              replay();
              replay();
              const record = Reflect.get(isolated, Symbol.for("e2e.closedShadowRoots"));
              return JSON.stringify({ whilePaused, root: record.get(host) === root, count: record.count });
            }
            """
        );
        Assert.Equal("""{"whilePaused":true,"root":true,"count":1}""", result);
    }
}
