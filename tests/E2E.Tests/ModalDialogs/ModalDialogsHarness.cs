// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ModalDialogs;

/// <summary>
/// The scripted dialog class, the isolated reader helper and the install helpers of upstream's <c>modal-dialogs.test.ts</c>
/// (e2e-inc/e2e#3954), run in a real Chromium page: the body runs with them in scope, in the page or across the page and its
/// isolated world.
/// </summary>
internal static class ModalDialogsHarness
{
    private const string World = """
        ([body, world, scripts]) => {
          const KEY = Symbol.for("e2e.modalDialogOrder");
          const modalScript = scripts.modal;
          class FakeEventTarget {
            listeners = [];
            addEventListener(type, listener) { if (type === "beforetoggle") this.listeners.push(listener); }
          }
          class FakeDialog extends FakeEventTarget {
            #open = false; modal = false; firesToggle = true;
            get open() { return this.#open; }
            show() { this.#open = true; }
            showModal() {
              if (this.open && this.modal) return;
              if (this.open) throw new Error("InvalidStateError: the dialog is already open");
              this.openModal();
            }
            openByCommand() { if (!this.open) this.openModal(); }
            close() { this.#open = false; this.modal = false; }
            openModal() {
              if (this.firesToggle) for (const listener of this.listeners) listener({ newState: "open" });
              this.#open = true; this.modal = true;
              this.onAutoFocus?.();
            }
          }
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
          const isolatedReader = (page = {}) => {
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
            return { isolated, main, performance, Element, HTMLElement, FocusEvent, receive, hook, install: () => { receive(); hook(); }, replay };
          };
          const newDialogClass = () => {
            const Dialog = class extends FakeDialog {};
            Object.defineProperty(Dialog.prototype, "open", Object.getOwnPropertyDescriptor(FakeDialog.prototype, "open"));
            return Dialog;
          };
          const inOneWorld = (dialogClass) => {
            const record = {};
            const run = new Function("globalThis", "HTMLDialogElement", "EventTarget", modalScript);
            const again = () => void run(record, dialogClass, FakeEventTarget);
            again();
            return { record, again };
          };
          const acrossWorlds = (dialogClass) => {
            const { isolated, install } = isolatedReader({ HTMLDialogElement: dialogClass });
            install();
            return { record: isolated, again: install };
          };
          // A scripted world's wrappers run non-strict, so a null receiver becomes the page window: hide the page's own open()
          // (which a non-dialog scripted object would otherwise answer to) for the duration of the run.
          const savedOpen = Object.getOwnPropertyDescriptor(globalThis, "open");
          Object.defineProperty(globalThis, "open", { value: undefined, configurable: true, writable: true });
          try {
            return (0, eval)(`(${body})`)({ KEY, world, FakeDialog, newDialogClass, inOneWorld, acrossWorlds, isolatedReader });
          } finally {
            if (savedOpen) Object.defineProperty(globalThis, "open", savedOpen);
          }
        }
        """;

    private static Task<T> RunAsync<T>(ChromiumPage chromium, string world, string body) =>
        chromium.Page.EvaluateAsync<T>(
            World,
            new object[]
            {
                body,
                world,
                new
                {
                    modal = PageScript.ModalOrderInitScript,
                    receiver = DocumentScripts.IsolatedReaderReceiver,
                    hook = DocumentScripts.IsolatedReaderHook,
                    replay = DocumentScripts.IsolatedReaderReplay,
                },
            }
        );

    /// <summary>Runs the body of one <c>describe.each(['in the page', 'in an isolated world'])</c> case with its world and helpers.</summary>
    public static Task<T> RunInAsync<T>(ChromiumPage chromium, string world, string body) =>
        RunAsync<T>(
            chromium,
            world,
            "(args) => { const { world, KEY, newDialogClass, inOneWorld, acrossWorlds } = args;\n"
                + """
                const install = world === "in the page" ? inOneWorld : acrossWorlds;
                const recorded = () => {
                  const Dialog = newDialogClass();
                  const { record, again } = install(Dialog);
                  return { order: Reflect.get(record, KEY), Dialog, record, again };
                };
                """
                + body
                + "\n}"
        );

    /// <summary>Runs a test outside any describe with the helpers in scope.</summary>
    public static Task<T> RunAsync<T>(ChromiumPage chromium, string body) =>
        RunAsync<T>(chromium, "in an isolated world", body);
}
