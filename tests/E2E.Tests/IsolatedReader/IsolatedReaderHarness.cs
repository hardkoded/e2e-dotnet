// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.IsolatedReader;

/// <summary>
/// The scripted worlds of upstream's <c>packages/dom/tests/helpers/isolated-reader.ts</c> (e2e-inc/e2e#3954), run in a real Chromium
/// page: fake elements, events and a pausable performance object, with the port's isolated reader scripts evaluated in a main world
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
          class PausablePerformance extends EventTarget {
            paused = false;
            dispatchEvent(event) { return this.paused || super.dispatchEvent(event); }
          }
          const make = (page = {}) => {
            const performance = new PausablePerformance();
            const Element = class extends FakeElement {};
            const FocusEvent = class extends FakeFocusEvent {};
            Object.defineProperty(FocusEvent.prototype, "relatedTarget", Object.getOwnPropertyDescriptor(FakeFocusEvent.prototype, "relatedTarget"));
            const HTMLElement = class extends Element {
              #onclick = null;
              get onclick() { return this.#onclick; }
              set onclick(handler) { this.#onclick = typeof handler === "function" ? handler : null; }
            };
            const shared = { performance, FocusEvent, EventTarget: PausablePerformance, Element, HTMLElement, ShadowRoot: FakeShadowRoot, HTMLDialogElement: undefined, ...page };
            const main = { ...shared, Event, Reflect, Object };
            const isolated = { ...shared };
            const run = (target, source) => void new Function("globalThis", `with (globalThis) { ${source} }`)(target);
            const receive = () => run(isolated, scripts.receiver);
            const hook = () => run(main, scripts.hook);
            const replay = () => run(isolated, scripts.replay);
            return { isolated, main, performance, Element, HTMLElement, FocusEvent, channel: scripts.channel, receive, hook, install: () => { receive(); hook(); }, replay };
          };
          return (0, eval)(`(${body})`)({ make });
        }
        """;

    public static Task<T> RunAsync<T>(ChromiumPage chromium, string body) =>
        chromium.Page.EvaluateAsync<T>(
            World,
            new object[]
            {
                body,
                new
                {
                    receiver = DocumentScripts.IsolatedReaderReceiver,
                    hook = DocumentScripts.IsolatedReaderHook,
                    replay = DocumentScripts.IsolatedReaderReplay,
                    channel = DocumentScripts.IsolatedReaderChannel,
                },
            }
        );
}
