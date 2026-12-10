// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// The scripts a document runs before its own, for the reader: page code as source text, registered by each engine the way its protocol
/// does it (a context init script, a preload script, a script to evaluate on every new document). Upstream's <c>dom/src/document-scripts.ts</c>.
/// </summary>
internal static class DocumentScripts
{
    /// <summary>
    /// Where <see cref="ClosedShadowRootsInitScript"/> records closed shadow roots, keyed by host, and where the in-page reader looks for
    /// them (a <c>Symbol.for</c> key). The reader is serialized into the page and cannot read this constant, so the literal is repeated
    /// inside it; the two must agree.
    /// </summary>
    public const string ClosedShadowRootsKey = "e2e.closedShadowRoots";

    // Context init script that keeps closed shadow roots reachable for
    // Collect. attachShadow is the one way a script makes such a root;
    // declarative closed roots are parsed, not attached, and stay out of reach.
    // The record is a WeakMap from host to root with one own property beside the
    // map: count, the number of closed roots the document has attached. It lets
    // the mask engine answer for a document without closed roots without walking it.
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

    // Upstream's MODAL_ORDER_INIT_SCRIPT (modal-dialogs.ts): numbers each opening of a dialog showModal() has shown, in a WeakMap under
    // Symbol.for("e2e.modalDialogOrder"), so the highest number among the open modal dialogs is the one on top. A dialog a show-modal
    // command reopens is numbered from its beforetoggle; a browser that fires none is numbered by the call. A call on a dialog already
    // open records nothing.
    public const string ModalOrderInitScript = """
        (() => {
          const key = Symbol.for("e2e.modalDialogOrder");
          if (Object.prototype.hasOwnProperty.call(globalThis, key)) return;
          if (typeof HTMLDialogElement === "undefined" || typeof HTMLDialogElement.prototype.showModal !== "function") return;
          const order = new WeakMap();
          const watched = new WeakSet();
          let opened = 0;
          Object.defineProperty(globalThis, key, { value: order, enumerable: false, configurable: false, writable: false });
          const listen = EventTarget.prototype.addEventListener;
          const number = (dialog) => {
            opened += 1;
            order.set(dialog, opened);
          };
          const showModal = HTMLDialogElement.prototype.showModal;
          HTMLDialogElement.prototype.showModal = function () {
            const dialog = this;
            if (!watched.has(dialog)) {
              watched.add(dialog);
              listen.call(dialog, "beforetoggle", (event) => {
                if (event.newState === "open") number(dialog);
              });
            }
            const opens = !dialog.open;
            const before = order.get(dialog);
            const result = showModal.call(dialog);
            if (opens && order.get(dialog) === before) number(dialog);
            return result;
          };
        })();
        """;

    /// <summary>Every script the reader depends on, in the order a document runs them. Upstream's <c>READER_INIT_SCRIPTS</c>.</summary>
    public static readonly IReadOnlyList<string> ReaderInitScripts =
    [
        ClosedShadowRootsInitScript,
        ModalOrderInitScript,
    ];
}
