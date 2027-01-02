// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Engine;

/// <summary>
/// The scripts a document runs before its own, for the reader: page code as source text, registered by each engine the way its
/// protocol does it (a context init script, a preload script, a script to evaluate on every new document). Upstream's
/// <c>dom/document-scripts.ts</c>; the web engine registers <see cref="ReaderInitScripts"/> on every context, and an engine without
/// element handles (the Electron engine, #3171) registers the same scripts through its own protocol.
/// </summary>
internal static class DocumentScripts
{
    /// <summary>
    /// Where <see cref="ClosedShadowRootsInitScript"/> records closed shadow roots, keyed by host, and where the in-page reader
    /// looks for them. The reader is serialized into the page and cannot import this constant, so the literal is repeated inside
    /// it; the two must agree, like <see cref="ReadNode.SecureFieldSelector"/>.
    /// </summary>
    public const string ClosedShadowRootsKey = "e2e.closedShadowRoots";

    /// <summary>
    /// Init script that keeps every closed shadow root reachable for the reader. A closed root hides its tree from
    /// <c>element.shadowRoot</c>, so a checkout button a third-party widget renders that way is on screen for a person yet absent
    /// from the walk. <c>attachShadow</c> is the one way a script creates such a root; wrapping it before any page script runs
    /// records host and root in a WeakMap under a well-known symbol, which the reader consults where it reads
    /// <c>shadowRoot</c>, and counts the roots attached so far. The map is keyed by the host element and never enumerated, so it
    /// holds nothing alive and changes nothing the page can observe about the root itself. Declarative
    /// <c>&lt;template shadowrootmode="closed"&gt;</c> roots are parsed rather than attached and stay out of reach. Upstream's
    /// <c>CLOSED_SHADOW_ROOTS_INIT_SCRIPT</c>.
    /// </summary>
    public const string ClosedShadowRootsInitScript = """
        (() => {
          const key = Symbol.for("e2e.closedShadowRoots");
          if (Object.prototype.hasOwnProperty.call(globalThis, key)) return;
          const roots = new WeakMap();
          Object.defineProperty(roots, "count", { value: 0, enumerable: false, configurable: false, writable: true });
          Object.defineProperty(globalThis, key, { value: roots, enumerable: false, configurable: false, writable: false });
          const attachShadow = Element.prototype.attachShadow;
          Element.prototype.attachShadow = function (init) {
            const root = attachShadow.call(this, init);
            if (root.mode === "closed") {
              roots.set(this, root);
              roots.count += 1;
            }
            return root;
          };
        })();
        """;

    /// <summary>
    /// The private event channel <see cref="ClosedShadowRootsBridgeInitScript"/> uses to tell Playwright's utility world, which
    /// holds the selector engines, about closed shadow roots. .NET-only: upstream's isolated world has its own copy of the record
    /// (e2e-inc/e2e#3954), and Playwright's utility world cannot read the main world's.
    /// </summary>
    public static readonly string ClosedShadowRootsBridgeChannel = Guid.NewGuid().ToString();

    /// <summary>
    /// The symbol <see cref="ClosedShadowRootsBridgeInitScript"/> defines in the page's main world: whether this process's closed-root
    /// bridge is installed. It is this process's own, so a document bridged to another process's channel reads as unbridged, and it
    /// does not spell the channel: the page can list its global symbols, and one that learned the channel could stop or forge its
    /// events and keep a closed-root field out of a screenshot mask. Its value is only <c>true</c>. .NET-only.
    /// </summary>
    public static readonly string ClosedShadowRootsBridgeKey = "e2e.closedRootsBridge:" + Guid.NewGuid();

    /// <summary>
    /// The object both worlds dispatch the closed-root bridge's events on. <c>document.open()</c> drops the listeners on the window,
    /// the document, and, in WebKit, <c>performance</c>, so the bridge uses <c>visualViewport</c>, which keeps them in every engine.
    /// <c>performance</c> stands in where there is no viewport object. .NET-only.
    /// </summary>
    internal const string ClosedShadowRootsBridgeTarget = "(globalThis.visualViewport ?? globalThis.performance)";

    /// <summary>
    /// Init script that passes each closed shadow root the page attaches to Playwright's utility world (where the selector engines
    /// run), through an event on <see cref="ClosedShadowRootsBridgeTarget"/> whose <c>relatedTarget</c> is the root. The channel is
    /// unguessable so no page listens in. The hook keeps a weak reference to each root and replays them all whenever a utility world dispatches
    /// <c>:hooked</c>, so a world made after a root was attached, as by a reconnect, gets it too. Upstream's isolated-world hook
    /// (<c>ISOLATED_READER_SCRIPTS</c>) passes its closed roots the same way. .NET-only.
    /// </summary>
    public static readonly string ClosedShadowRootsBridgeInitScript = $$"""
        ((channel) => {
          const bridgeKey = Symbol.for("{{ClosedShadowRootsBridgeKey}}");
          if (bridgeKey in globalThis) return;
          Object.defineProperty(globalThis, bridgeKey, { value: true, enumerable: false, configurable: false, writable: false });
          const { FocusEvent, Event, EventTarget, ShadowRoot, Reflect, WeakRef } = globalThis;
          const bus = {{ClosedShadowRootsBridgeTarget}};
          const { apply } = Reflect;
          const { getOwnPropertyDescriptor } = Object;
          const { dispatchEvent, addEventListener } = EventTarget.prototype;
          const { deref } = WeakRef.prototype;
          const modeOf = getOwnPropertyDescriptor(ShadowRoot.prototype, "mode").get;
          let first;
          let last;
          const tell = (node) => {
            const event = new FocusEvent(channel + ":closed-root", { __proto__: null, relatedTarget: node });
            try { apply(dispatchEvent, bus, [event]); } catch {}
          };
          const replay = () => {
            let previous;
            for (let entry = first; entry !== undefined; entry = entry.next) {
              const root = apply(deref, entry.ref, []);
              if (root !== undefined) {
                tell(root);
                previous = entry;
                continue;
              }
              if (previous === undefined) first = entry.next;
              else previous.next = entry.next;
              if (last === entry) last = previous;
            }
            apply(dispatchEvent, bus, [new Event(channel + ":bridged")]);
          };
          const announce = (root) => {
            const entry = { __proto__: null, ref: new WeakRef(root), next: undefined };
            if (first === undefined) first = entry;
            else last.next = entry;
            last = entry;
            tell(root);
          };
          apply(addEventListener, bus, [channel + ":hooked", replay]);
          const attachShadow = Element.prototype.attachShadow;
          Element.prototype.attachShadow = function (init) {
            const root = apply(attachShadow, this, arguments);
            let mode;
            try { mode = apply(modeOf, root, []); } catch { mode = root.mode; }
            if (mode === "closed") announce(root);
            return root;
          };
        })({{System.Text.Json.JsonSerializer.Serialize(ClosedShadowRootsBridgeChannel)}});
        """;

    /// <summary>
    /// The window property <see cref="SecureFieldInitScript"/> defines, and the in-page reader calls. The reader repeats the literal,
    /// as it cannot import this constant.
    /// </summary>
    public const string SecureFieldKey = "__e2eIsSecureField";

    /// <summary>
    /// Init script that keeps the browser's own <c>matches</c> and <c>Reflect.apply</c>, before any page script runs, behind a test of
    /// <see cref="ReadNode.SecureFieldSelector"/> the page cannot redefine. The reader runs in the page's main world, so a page that
    /// replaced <c>getAttribute</c> or <c>toLowerCase</c> would otherwise hide a password field from it. .NET-only: upstream's Chromium
    /// engine reads from an isolated world (e2e-inc/e2e#3954), which Playwright for .NET cannot evaluate in.
    /// </summary>
    public const string SecureFieldInitScript = $$"""
        (() => {
          const key = "{{SecureFieldKey}}";
          if (Object.prototype.hasOwnProperty.call(window, key)) return;
          const apply = Reflect.apply;
          const matches = Element.prototype.matches;
          const selector = "{{ReadNode.SecureFieldSelector}}";
          Object.defineProperty(window, key, { value: (element) => apply(matches, element, [selector]), enumerable: false, configurable: false, writable: false });
        })();
        """;

    /// <summary>
    /// Init script that numbers each opening of a dialog that <c>showModal()</c> has shown: a WeakMap from dialog to the count of
    /// openings so far, under a well-known symbol, so the highest number among the open modal dialogs is the one on top. Such a
    /// dialog can open again without <c>showModal()</c> (a <c>show-modal</c> command), so the first <c>showModal()</c> call also
    /// listens for the dialog's <c>beforetoggle</c> to <c>open</c>, which every opening fires before it happens, and numbers it
    /// there; a browser that fires none on a dialog is numbered by the call itself. A call on a dialog already open records
    /// nothing: on a modal one it changes nothing, and on one shown without a modal it throws, as it does on a dialog that is not
    /// connected. A dialog no <c>showModal()</c> call has seen gets no number, and the reader reads the order as unknown. Keyed by
    /// the dialog and never enumerated, so it holds nothing alive. A browser without <c>showModal</c> gets no record, and the
    /// reader goes by focus alone. The order modal dialogs were shown in: a modal <c>&lt;dialog&gt;</c> makes everything outside
    /// it inert, and only the one shown last stays live when several are open, which neither tree order nor <c>:modal</c> tells
    /// apart. Upstream's <c>MODAL_ORDER_INIT_SCRIPT</c>.
    /// </summary>
    public const string ModalOrderInitScript = """
        (() => {
          const key = Symbol.for("e2e.modalDialogOrder");
          if (Object.prototype.hasOwnProperty.call(globalThis, key)) return;
          if (typeof HTMLDialogElement === "undefined" || typeof HTMLDialogElement.prototype.showModal !== "function") return;
          const order = new WeakMap();
          const watched = new WeakSet();
          const pending = [];
          let opened = 0;
          Object.defineProperty(globalThis, key, { value: order, enumerable: false, configurable: false, writable: false });
          const listen = EventTarget.prototype.addEventListener;
          const number = (dialog) => {
            opened += 1;
            order.set(dialog, opened);
          };
          const flushPending = () => {
            for (let i = 0; i < pending.length; ) {
              const dialog = pending[i];
              if (dialog.open) {
                pending.splice(i, 1);
                number(dialog);
              } else {
                i += 1;
              }
            }
          };
          const showModal = HTMLDialogElement.prototype.showModal;
          HTMLDialogElement.prototype.showModal = function () {
            const dialog = this;
            if (!watched.has(dialog)) {
              watched.add(dialog);
              listen.call(dialog, 'beforetoggle', (event) => {
                if (event.newState === 'open') {
                  flushPending();
                  if (!pending.includes(dialog)) number(dialog);
                }
              });
            }
            const opens = !dialog.open;
            flushPending();
            const tracked = opens && !pending.includes(dialog);
            if (tracked) pending.push(dialog);
            try {
              return showModal.call(dialog);
            } finally {
              flushPending();
              if (tracked) {
                const idx = pending.indexOf(dialog);
                if (idx !== -1) pending.splice(idx, 1);
              }
            }
          };
        })();
        """;

    /// <summary>Where <see cref="ModalOrderInitScript"/> and <see cref="IsolatedReaderReceiver"/> number the modal dialogs they saw shown. Upstream's <c>MODAL_ORDER_KEY</c>.</summary>
    public const string ModalOrderKey = "e2e.modalDialogOrder";

    /// <summary>The isolated-world function <see cref="IsolatedReaderReceiver"/> publishes that answers whether an element has an <c>onclick</c> handler its property holds. Upstream's <c>HAS_ONCLICK_KEY</c>.</summary>
    public const string HasOnclickKey = "e2e.hasOnclick";

    /// <summary>The isolated-world function <see cref="IsolatedReaderReceiver"/> publishes that answers whether an element or its class defines its own <c>focus()</c>. Upstream's <c>HAS_CUSTOM_FOCUS_KEY</c>.</summary>
    public const string HasCustomFocusKey = "e2e.hasCustomFocus";

    /// <summary>The isolated-world Set that records the channels an installed receiver answers. Upstream's <c>ISOLATED_READER_KEY</c>.</summary>
    public const string IsolatedReaderKey = "e2e.isolatedReader";

    /// <summary>
    /// The unguessable event channel <see cref="IsolatedReaderHook"/> and <see cref="IsolatedReaderReceiver"/> talk over, so no page
    /// listens in (upstream's <c>READER_CHANNEL</c>, <c>e2e:</c> plus a random UUID). .NET-only static: one per process, as upstream's
    /// module constant is.
    /// </summary>
    public static readonly string IsolatedReaderChannel = "e2e:" + Guid.NewGuid();

    /// <summary>
    /// Upstream's <c>isolatedReaderScripts(channel).receiver</c>: runs in the engine's isolated world (on Chromium, Playwright's utility
    /// world) and keeps the closed shadow root and modal show-order records there, where page scripts cannot reach them. The page calls
    /// <c>attachShadow</c> and <c>showModal</c> in its own world, so <see cref="IsolatedReaderHook"/> wraps them there and announces each
    /// closed root and each <c>showModal()</c> call, and the receiver keeps the records under the same well-known symbols. It also
    /// publishes <see cref="HasOnclickKey"/> and <see cref="HasCustomFocusKey"/> functions that ask the hook whether an element has one,
    /// since a handler the page assigns to <c>onclick</c> reads as <c>null</c> from another world and a custom <c>focus()</c> the page
    /// defines is hidden from it.
    /// </summary>
    public static readonly string IsolatedReaderReceiver = IsolatedReaderForChannel(IsolatedReaderChannel).Receiver;

    /// <summary>Upstream's <c>isolatedReaderScripts(channel)</c>: the receiver, hook and replay of one channel.</summary>
    internal static (string Receiver, string Hook, string Replay) IsolatedReaderForChannel(string channel) =>
        (ReceiverFor(channel), HookFor(channel, ClosedShadowRootsBridgeChannel), ReplayFor(channel));

    private static string ReceiverFor(string channel) =>
        $$"""
            ((channel) => {
              const publish = (key, value) => Object.defineProperty(globalThis, Symbol.for(key), { value, enumerable: false, configurable: false, writable: false });
              const on = (kind, receive) => visualViewport.addEventListener(channel + kind, (event) => {
                event.preventDefault();
                receive?.(event.relatedTarget);
              });
              const channels = globalThis[Symbol.for({{JsonSerializer.Serialize(IsolatedReaderKey)}})];
              if (channels !== undefined) {
                if (!channels.has(channel)) on(':hooked');
                channels.add(channel);
                return;
              }
              publish({{JsonSerializer.Serialize(IsolatedReaderKey)}}, new Set([channel]));
              const closedKey = Symbol.for({{JsonSerializer.Serialize(ClosedShadowRootsKey)}});
              const existing = globalThis[closedKey];
              const roots = existing !== undefined ? existing : new WeakMap();
              if (existing === undefined) {
                Object.defineProperty(roots, 'count', { value: 0, enumerable: false, configurable: false, writable: true });
              }
              // This record is the document's own engine-world copy, filled by the main-world hook, not a bridge's receiver.
              if (!('hooked' in roots)) {
                Object.defineProperty(roots, 'hooked', { value: true, enumerable: false, configurable: false, writable: false });
              }
              on(':closed-root', (root) => {
                if (!(root instanceof ShadowRoot)) return;
                // A re-announcement from the hook (a recovered page's new isolated world) keeps each root counted once.
                if (roots.get(root.host) === root) return;
                roots.set(root.host, root);
                roots.count += 1;
              });
              const order = new WeakMap();
              const pending = [];
              const calls = [];
              let opened = 0;
              const number = (dialog) => {
                opened += 1;
                order.set(dialog, opened);
              };
              const flushPending = () => {
                for (let i = 0; i < pending.length; ) {
                  const dialog = pending[i];
                  if (dialog.open) {
                    pending.splice(i, 1);
                    number(dialog);
                  } else {
                    i += 1;
                  }
                }
              };
              on(':show-modal', (dialog) => {
                if (!(dialog instanceof HTMLDialogElement)) return;
                const opens = !dialog.open;
                flushPending();
                const tracked = opens && !pending.includes(dialog);
                if (tracked) pending.push(dialog);
                calls.push(tracked);
              });
              on(':modal-shown', (dialog) => {
                if (!(dialog instanceof HTMLDialogElement)) return;
                flushPending();
                if (calls.pop() === true && pending.includes(dialog)) pending.splice(pending.indexOf(dialog), 1);
              });
              on(':modal-opened', (dialog) => {
                if (!(dialog instanceof HTMLDialogElement)) return;
                number(dialog);
              });
              const hasOnclick = (el) => !visualViewport.dispatchEvent(new FocusEvent(channel + ':onclick', { cancelable: true, relatedTarget: el }));
              const hasCustomFocus = (el) => !visualViewport.dispatchEvent(new FocusEvent(channel + ':custom-focus', { cancelable: true, relatedTarget: el }));
              on(':ready', () => {
                if (!(closedKey in globalThis)) publish({{JsonSerializer.Serialize(ClosedShadowRootsKey)}}, roots);
                publish({{JsonSerializer.Serialize(HasOnclickKey)}}, hasOnclick);
                publish({{JsonSerializer.Serialize(HasCustomFocusKey)}}, hasCustomFocus);
                if (typeof HTMLDialogElement === 'function' && typeof HTMLDialogElement.prototype.showModal === 'function') {
                  publish({{JsonSerializer.Serialize(ModalOrderKey)}}, order);
                }
              });
            })({{JsonSerializer.Serialize(channel)}});
            """;

    /// <summary>
    /// Upstream's <c>isolatedReaderScripts(channel).hook</c>: runs in the page's main world before its own scripts, and tells
    /// <see cref="IsolatedReaderReceiver"/> what the page does there. A page paused at its start runs scripts but no event listeners,
    /// so the hook keeps each announcement the receiver did not acknowledge and <see cref="IsolatedReaderReplay"/> has them sent again.
    /// It also answers the receiver's <c>onclick</c> and custom <c>focus</c> questions through the browser's own getters, so an
    /// accessor the page put in their place never runs and is never handed an element of a closed root.
    /// </summary>
    public static readonly string IsolatedReaderHook = IsolatedReaderForChannel(IsolatedReaderChannel).Hook;

    private static string HookFor(string channel, string bridgeChannel) =>
        $$"""
            ((channel, bridgeChannel) => {
              const { visualViewport, FocusEvent, Element, ShadowRoot, HTMLElement, HTMLDialogElement, EventTarget, Event, Reflect, Object } = globalThis;
              // Main-world marker (.NET-only): an engine Playwright also builds in the main world must not install a record there.
              const hookKey = Symbol.for('closed-root-hook');
              if (!(hookKey in globalThis)) {
                Object.defineProperty(globalThis, hookKey, { value: true, enumerable: false, configurable: false, writable: false });
              }
              const { apply, getPrototypeOf } = Reflect;
              const { getOwnPropertyDescriptor } = Object;
              const { addEventListener, dispatchEvent } = EventTarget.prototype;
              const { preventDefault } = Event.prototype;
              const relatedTargetOf = getOwnPropertyDescriptor(FocusEvent.prototype, 'relatedTarget').get;
              const bridge = {{ClosedShadowRootsBridgeTarget}};
              const htmlProto = HTMLElement.prototype;
              const onclickOf = getOwnPropertyDescriptor(htmlProto, 'onclick').get;
              const heard = (kind, relatedTarget) =>
                !apply(dispatchEvent, visualViewport, [new FocusEvent(channel + kind, { __proto__: null, cancelable: true, relatedTarget })]);
              if (heard(':hooked', null)) return;
              let first;
              let last;
              let delivered = false;
              const remembered = [];
              const drain = () => {
                while (first !== undefined && heard(first.kind, first.node)) {
                  if (first.kind === ':ready') delivered = true;
                  first = first.next;
                }
                if (first === undefined) last = undefined;
              };
              const heardInOrder = (kind, node) => {
                drain();
                if (first !== undefined) return false;
                const ok = heard(kind, node);
                if (ok && kind === ':ready') delivered = true;
                return ok;
              };
              const announce = (kind, node = null) => {
                if (heardInOrder(kind, node)) return;
                const missed = { __proto__: null, kind, node, next: undefined };
                if (first === undefined) first = missed;
                else last.next = missed;
                last = missed;
              };
              // Tells a utility-world bridge receiver (a content-script engine built before the receiver) about a closed root.
              const tellBridge = (root) => {
                try {
                  apply(dispatchEvent, bridge, [new FocusEvent(bridgeChannel + ':closed-root', { __proto__: null, relatedTarget: root })]);
                } catch {}
              };
              apply(addEventListener, visualViewport, [channel + ':hooked', (event) => {
                apply(preventDefault, event, []);
                const wasDelivered = delivered;
                drain();
                if (!wasDelivered || !delivered || first !== undefined) return;
                // A recovered page gets a new isolated world: replay what this hook wrapped into it, and its ready record.
                // Playwright's utility world takes a new name per page, where upstream's fixed world keeps the receiver.
                for (let i = 0; i < remembered.length; ) {
                  const root = remembered[i].deref();
                  if (root === undefined) {
                    remembered.splice(i, 1);
                    continue;
                  }
                  announce(':closed-root', root);
                  tellBridge(root);
                  i += 1;
                }
                announce(':ready');
              }]);
              apply(addEventListener, bridge, [bridgeChannel + ':hooked', (event) => {
                apply(preventDefault, event, []);
                for (let i = 0; i < remembered.length; ) {
                  const root = remembered[i].deref();
                  if (root === undefined) {
                    remembered.splice(i, 1);
                    continue;
                  }
                  tellBridge(root);
                  i += 1;
                }
              }]);
              apply(addEventListener, visualViewport, [channel + ':onclick', (event) => {
                const target = apply(relatedTargetOf, event, []);
                try {
                  if (apply(onclickOf, target, []) !== null) apply(preventDefault, event, []);
                } catch {}
              }]);
              apply(addEventListener, visualViewport, [channel + ':custom-focus', (event) => {
                const target = apply(relatedTargetOf, event, []);
                if (target === null) return;
                try {
                  for (let obj = target; obj !== null && obj !== htmlProto; obj = getPrototypeOf(obj)) {
                    if (getOwnPropertyDescriptor(obj, 'focus') !== undefined) {
                      apply(preventDefault, event, []);
                      return;
                    }
                  }
                } catch {}
              }]);
              const { attachShadow } = Element.prototype;
              const modeOf = getOwnPropertyDescriptor(ShadowRoot.prototype, 'mode').get;
              Element.prototype.attachShadow = function (init) {
                const root = apply(attachShadow, this, arguments);
                if (apply(modeOf, root, []) === 'closed') {
                  if (typeof WeakRef === 'function') remembered.push(new WeakRef(root));
                  announce(':closed-root', root);
                  tellBridge(root);
                }
                return root;
              };
              if (typeof HTMLDialogElement === 'function' && typeof HTMLDialogElement.prototype.showModal === 'function') {
                const { showModal } = HTMLDialogElement.prototype;
                const openOf = getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'open').get;
                const isOpen = (dialog) => apply(openOf, dialog, []);
                let opening;
                let calling = 0;
                const watchedDialogs = new WeakSet();
                const announceOpened = (call) => {
                  if (call === undefined) return;
                  announceOpened(call.outer);
                  if (call.announced || !isOpen(call.dialog)) return;
                  call.announced = true;
                  announce(':modal-opened', call.dialog);
                };
                const watchDialog = (dialog) => {
                  if (watchedDialogs.has(dialog)) return;
                  watchedDialogs.add(dialog);
                  const opened = (event) => {
                    if (calling > 0) return;
                    let state;
                    try {
                      state = event?.newState;
                    } catch {
                      return;
                    }
                    if (state === 'open') announce(':modal-opened', dialog);
                  };
                  try {
                    apply(addEventListener, dialog, ['beforetoggle', opened]);
                  } catch {
                    try {
                      dialog.addEventListener('beforetoggle', opened);
                    } catch {}
                  }
                };
                HTMLDialogElement.prototype.showModal = function () {
                  let wasOpen;
                  try {
                    wasOpen = isOpen(this);
                  } catch {
                    return apply(showModal, this, arguments);
                  }
                  watchDialog(this);
                  calling += 1;
                  try {
                    if (heardInOrder(':show-modal', this)) {
                      try {
                        return apply(showModal, this, arguments);
                      } finally {
                        announce(':modal-shown', this);
                      }
                    }
                    announceOpened(opening);
                    const outer = opening;
                    opening = { __proto__: null, dialog: this, outer, announced: wasOpen };
                    try {
                      return apply(showModal, this, arguments);
                    } finally {
                      announceOpened(opening);
                      opening = outer;
                    }
                  } finally {
                    calling -= 1;
                  }
                };
              }
              announce(':ready');
            })({{JsonSerializer.Serialize(channel)}}, {{JsonSerializer.Serialize(bridgeChannel)}});
            """;

    /// <summary>
    /// Upstream's <c>isolatedReaderScripts(channel).replay</c>: runs in the isolated world so the hook sends again what the receiver
    /// could not hear, such as a page that was paused at its start.
    /// </summary>
    public static readonly string IsolatedReaderReplay = IsolatedReaderForChannel(IsolatedReaderChannel).Replay;

    private static string ReplayFor(string channel) =>
        "visualViewport.dispatchEvent(new Event("
        + JsonSerializer.Serialize(channel + ":hooked")
        + ", { cancelable: true }));";

    /// <summary>
    /// The unguessable event channel the engine's frame waits talk to the page's clock over (upstream's <c>FRAME_CHANNEL</c>,
    /// <c>e2e:</c> plus a random UUID): while the clock runs, the engine's <c>nextFrame</c> waits for a clock frame, not a real one
    /// (e2e-inc/e2e#3954).
    /// </summary>
    public static readonly string FrameChannel = "e2e:" + Guid.NewGuid();

    /// <summary>
    /// Upstream's clock-side listener of the frame channel (<c>clockControl</c>'s <c>frameChannel</c>): runs in the page's main world,
    /// before its own scripts, and answers each <c>frame</c> request with one frame of the page clock while the clock runs (Playwright's
    /// clock or the engine's own). The page may have replaced <c>Event</c> or its <c>preventDefault</c>, so it keeps the native ones.
    /// </summary>
    public static readonly string FrameChannelListener = $$"""
        ((channel) => {
          const { performance, EventTarget, Event, Reflect, Object } = globalThis;
          const { apply, getPrototypeOf } = Reflect;
          const { addEventListener, dispatchEvent } = EventTarget.prototype;
          const pagePrototype = Event?.prototype;
          const nativePreventDefault = pagePrototype?.preventDefault;
          const NativeEvent = Event;
          let pending = false;
          const listen = (kind, listener) => {
            try { apply(addEventListener, performance, [channel + ":" + kind, listener]); } catch {}
          };
          listen("frame", (event) => {
            const clock = globalThis.__pwClock;
            if (clock === undefined) return;
            const controller = clock.controller;
            const running = typeof controller.running === "function" ? controller.running() : controller._realTime !== undefined;
            if (!running) return;
            try {
              const nativePrototype = getPrototypeOf(event);
              if (nativePrototype === pagePrototype && typeof nativePreventDefault === "function") apply(nativePreventDefault, event, []);
              else if (typeof nativePrototype?.preventDefault === "function") apply(nativePrototype.preventDefault, event, []);
            } catch {}
            if (pending) return;
            pending = true;
            const raf = globalThis.requestAnimationFrame;
            if (typeof raf !== "function") { pending = false; return; }
            try {
              raf.call(globalThis, () => {
                pending = false;
                apply(dispatchEvent, performance, [new NativeEvent(channel + ":framed", { cancelable: true })]);
              });
            } catch { pending = false; }
          });
          listen("cancel", () => { pending = false; });
        })({{JsonSerializer.Serialize(FrameChannel)}});
        """;

    /// <summary>
    /// The engine world's side of the frame channel: runs in the isolated utility world before Playwright builds its in-page script
    /// there, so the engine's and Playwright's frame waits ask the page clock's listener for a clock frame while it runs, and fall back
    /// to the world's own <c>requestAnimationFrame</c> when no clock does (upstream's <c>nextFrame</c> frame channel).
    /// </summary>
    public static readonly string FrameChannelPatch = $$"""
        ((channel) => {
          if (globalThis.__e2eFramePatch === true) return;
          Object.defineProperty(globalThis, "__e2eFramePatch", { value: true, enumerable: false, configurable: false, writable: false });
          const nativeRaf = globalThis.requestAnimationFrame;
          const nativeCancel = globalThis.cancelAnimationFrame;
          let nextId = 1;
          const pending = new Map();
          const cleanup = (state) => {
            if (state.listener !== null) {
              try { performance.removeEventListener(channel + ":framed", state.listener); } catch {}
              state.listener = null;
            }
            if (state.timer !== 0) {
              clearTimeout(state.timer);
              state.timer = 0;
            }
          };
          globalThis.requestAnimationFrame = (callback) => {
            const id = nextId++;
            const state = { cancelled: false, nativeId: 0, timer: 0, listener: null };
            pending.set(id, state);
            let finished = false;
            const finish = (time) => {
              if (finished) return;
              finished = true;
              pending.delete(id);
              cleanup(state);
              if (!state.cancelled && typeof callback === "function") callback(time);
            };
            state.listener = () => finish(performance.now());
            let heard = false;
            try {
              heard = !performance.dispatchEvent(new Event(channel + ":frame", { cancelable: true }));
              if (heard) performance.addEventListener(channel + ":framed", state.listener);
            } catch {
              heard = false;
            }
            if (heard) {
              state.timer = setTimeout(() => finish(performance.now()), 100);
            } else {
              state.nativeId = nativeRaf.call(globalThis, (time) => finish(time));
            }
            return id;
          };
          globalThis.cancelAnimationFrame = (id) => {
            const state = pending.get(id);
            if (state !== undefined) {
              state.cancelled = true;
              pending.delete(id);
              cleanup(state);
              if (state.nativeId !== 0) nativeCancel.call(globalThis, state.nativeId);
              return;
            }
            nativeCancel.call(globalThis, id);
          };
        })({{JsonSerializer.Serialize(FrameChannel)}});
        """;

    /// <summary>Every script the reader depends on, in the order a document runs them. Upstream's <c>READER_INIT_SCRIPTS</c>.</summary>
    public static readonly IReadOnlyList<string> ReaderInitScripts =
    [
        ClosedShadowRootsInitScript,
        ModalOrderInitScript,
        SecureFieldInitScript,
    ];
}
