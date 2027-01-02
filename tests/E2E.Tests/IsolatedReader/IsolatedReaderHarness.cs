// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.IsolatedReader;

/// <summary>
/// The scripted worlds of upstream's <c>packages/dom/tests/helpers/isolated-reader.ts</c> (e2e-inc/e2e#3954), run in a real Chromium
/// page: fake elements, events and a pausable visual viewport object, with the port's isolated reader scripts evaluated in a main world
/// object and an isolated world object the way a browser keeps them apart.
/// </summary>
internal static class IsolatedReaderHarness
{
    private const string World = """
        ([body, scripts]) => {
          class FakeShadowRoot extends EventTarget {
            #mode;
            constructor(host, mode) { super(); this.host = host; this.#mode = mode; }
            get mode() { return this.#mode; }
          }
          class FakeElement extends EventTarget {
            attachShadow(init) { return new FakeShadowRoot(this, init.mode); }
          }
          class FakeFocusEvent extends Event {
            #relatedTarget;
            constructor(type, init) { super(type, init); this.#relatedTarget = init.relatedTarget; }
            get relatedTarget() { return this.#relatedTarget; }
          }
          class PausableViewport extends EventTarget {
            paused = false;
            dispatchEvent(event) { return this.paused || super.dispatchEvent(event); }
          }
          const make = (page = {}) => {
            const visualViewport = new PausableViewport();
            const Element = class extends FakeElement {};
            const FocusEvent = class extends FakeFocusEvent {};
            Object.defineProperty(FocusEvent.prototype, "relatedTarget", Object.getOwnPropertyDescriptor(FakeFocusEvent.prototype, "relatedTarget"));
            const HTMLElement = class extends Element {
              #onclick = null;
              get onclick() { return this.#onclick; }
              set onclick(handler) { this.#onclick = typeof handler === "function" ? handler : null; }
            };
            const shared = { visualViewport, FocusEvent, EventTarget: PausableViewport, Element, HTMLElement, ShadowRoot: FakeShadowRoot, HTMLDialogElement: undefined, ...page };
            const main = { ...shared, Event, Reflect, Object };
            const isolated = { ...shared };
            const run = (target, source) => void new Function("globalThis", `with (globalThis) { ${source} }`)(target);
            const receive = (which = "main") => run(isolated, scripts[which].receiver);
            const hook = (which = "main") => run(main, scripts[which].hook);
            const replay = (which = "main") => run(isolated, scripts[which].replay);
            return { isolated, main, visualViewport, Element, HTMLElement, FocusEvent, channel: scripts.main.channel, receive, hook, install: (which = "main") => { receive(which); hook(which); }, replay };
          };
          return (0, eval)(`(${body})`)({ make });
        }
        """;

    private static object Scripts(string channel)
    {
        var (receiver, hook, replay) = DocumentScripts.IsolatedReaderForChannel(channel);
        return new
        {
            receiver,
            hook,
            replay,
            channel,
        };
    }

    public static Task<T> RunAsync<T>(ChromiumPage chromium, string body) =>
        chromium.Page.EvaluateAsync<T>(
            World,
            new object[]
            {
                body,
                new { main = Scripts(DocumentScripts.IsolatedReaderChannel), other = Scripts("e2e:other-channel") },
            }
        );
}
