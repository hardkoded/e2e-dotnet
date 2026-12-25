// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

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
              listen.call(dialog, 'beforetoggle', (event) => {
                if (event.newState === 'open') number(dialog);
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
        SecureFieldInitScript,
    ];
}
