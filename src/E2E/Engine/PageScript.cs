// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine.InPage;

namespace E2E.Engine;

internal static class PageScript
{
    // How much CSS zoom the frames above a document apply to it, which WebKit's elementFromPoint expects in its point (upstream's deepAt).
    // Upstream reads currentCSSZoom; WebKit does not have it, so there the zoom of the frame elements is read, as far as the page can.
    private const string InheritedZoom = """
          const inheritedZoom = (doc) => {
            const root = doc.documentElement;
            let zoom = 1;
            if (root !== null && root.currentCSSZoom !== undefined) {
              zoom = root.currentCSSZoom / (parseFloat(getComputedStyle(root).zoom) || 1);
            } else {
              for (let frame = doc.defaultView; frame?.frameElement; frame = frame.parent) {
                for (let at = frame.frameElement; at !== null; at = at.parentElement ?? at.getRootNode().host ?? null) {
                  zoom *= parseFloat(at.ownerDocument.defaultView.getComputedStyle(at).zoom) || 1;
                }
              }
            }
            return Number.isFinite(zoom) && zoom > 0 ? zoom : 1;
          };
        """;

    // Each element keeps its ref under a registry symbol for the life of the
    // document, so a ref the model saw stays valid in the next observation.
    // The host passes the next free number, so refs never repeat across
    // documents. The latest observation's elements are kept on the window for the trace. The
    // walk reads one document: it goes through open shadow roots and closed
    // ones the init script recorded, and lists an iframe as a boundary node
    // the host fills with that frame's own observation. When the document has
    // more nodes than the budget, every node that intersects the viewport is
    // kept first and the rest of the budget goes to the others in document
    // order, so scrolling brings the cut ones in. It says when it cut nodes.
    // The helpers that read one element (role, name, state, labels, hidden) are
    // ReadSemantics.Prelude, declared first; what follows is the tree reader:
    // the budget, the refs, the line text, and the walk that carries the
    // hidden state down.
    public const string Collect = $$"""
        ({ seed, max, testIdAttribute, publish }) => {
        {{ReadSemantics.EscapedAttributeKey}}
        {{ReadSemantics.Prelude}}
        {{ReadSemantics.NodeMode}}
        {{ReadSemantics.HiddenMode}}
          const refKey = Symbol.for("e2e.observation.ref");
          const elements = new Map();
          let next = seed;
          const stamp = (el) => {
            let id = el[refKey];
            if (id === undefined) {
              id = "e" + next;
              next++;
              el[refKey] = id;
            }
            elements.set(id, el);
            return id;
          };
          const leaves = new Set(["button", "link", "textbox", "checkbox", "radio", "searchbox", "heading", "status", "image", "tab",
            "option", "menuitem", "menuitemcheckbox", "menuitemradio", "switch", "slider", "spinbutton", "progressbar", "meter", "separator", "iframe"]);
          // Upstream reads a frameset's frame as it reads an iframe.
          const isFrameElement = (el) => tagOf(el) === "IFRAME" || tagOf(el) === "FRAME";
          // Port only: upstream has no leaf set, since its walk lists every child. An
          // editing host lists its children (the editor's document, and the editors nested in it).
          const isLeaf = (el, role) => !!role && leaves.has(role) && !isEditingHost(el);
          const maxSelectOptions = 60;
          const textLimit = treeTextLimit;
          let count = 0;
          let textCount = 0;
          let textCut = false;
          let full = false;
          let offBudget = max;
          let offCount = 0;
          // Upstream reads the focused element once per observation (focusedElement); this script's `focused` is that.
          const focused = focusedElementOf();
          // An option paints inside its select, so it is on screen when the select is.
          const inView = (el) => {
            const box = tagOf(el) === "OPTION" ? (elClosest(el, "select") ?? el) : el;
            const r = boundingRectOf(box);
            return r.bottom > 0 && r.right > 0 && r.top < innerHeight && r.left < innerWidth;
          };
          // An element's rendered text with each inline descendant's text in
          // place. Anything else in the line reads as a space, except a hidden
          // inline element (a <wbr>, a zero-size span), which shows nothing.
          const lineRunOf = (el) => {
            let out = "";
            for (const child of renderedChildrenOf(el)) {
              if (foldsChild(el, child)) continue;
              if (child.nodeType === 3) out += maskedTextOf(child, el, out);
              if (child.nodeType !== 1) continue;
              if (flowsInLine(child)) {
                out += lineRunOf(child);
                continue;
              }
              const style = styleOf(child);
              if (ariaHidden(child) || hidesSubtree(child, style)) continue;
              if (lineBreaking.has(tagOf(child).toUpperCase()) || !isInlineLevel(style) || !invisible(child, style)) out += " ";
            }
            return out;
          };
          // True when an element with no role still says it can be acted on:
          // focusable through tabindex, a click handler set as an attribute or
          // a property, or an <a> with no href, which an app wires up by
          // script. Such an element stays listed inside a line, so it keeps an
          // id to act on. A handler added with addEventListener leaves nothing
          // the page can read.
          // The isolated world's function that asks the main world whether an element has an onclick handler (DocumentScripts.HasOnclickKey).
          const hasMainOnclick = globalThis[Symbol.for("e2e.hasOnclick")];
          const offersAction = memoized((el) => {
            const tabindex = getAttr(el, "tabindex");
            if (tabindex !== null && /^\s*[-+]?\d/.test(tabindex)) return true;
            if (tagOf(el) === "A" || hasAttribute.call(el, "onclick")) return true;
            return isA(el, HTMLElement) && (el.onclick !== null || hasMainOnclick?.(el) === true);
          });
          // True when an element reads its own line: it has text of its own,
          // or it offers an action inside an ancestor's line, where its words
          // are what a person aims at.
          const ownsLine = (el) => directTextOf(el) !== "" || (isReadInLine(el) && offersAction(el));
          // The text an element owns, read as a person reads its line: its own
          // text with every inline descendant's text in place, so a link in a
          // sentence stays a node of its own while the sentence reads whole.
          // Block-level descendants are nodes of their own and only separate
          // words. An element with no text of its own owns none.
          const lineTextOf = memoized((el) => ownsLine(el) ? lineRunOf(el).replace(/\s+/g, " ").trim() : "");
          // True when an element's text is already read in an ancestor's line,
          // so the element has nothing to add on text alone. A line longer
          // than the text bound is cut, so its inline descendants stay listed
          // and nothing past the cut is lost.
          const isReadInLine = memoized((el) => {
            const parent = flatParentOf(el);
            if (parent === null || !flowsInLine(el)) return false;
            if (!ownsLine(parent)) return isReadInLine(parent);
            return lineTextOf(parent).length <= textLimit && !invisible(parent, styleOf(parent));
          });
          // As upstream's tree, an element is listed by its role, its test id,
          // or text of its own, so text inside a bare span, a strong or a label is a
          // node a text query can answer with. An SVG element has no innerText to
          // read, so it is not listed by text.
          const ownsText = (el) => isA(el, HTMLElement) &&
            (isReadInLine(el) && offersAction(el) ? lineTextOf(el) !== "" : directTextOf(el) !== "" && !isReadInLine(el));
          const hasRole = (role) => !!role && role !== "presentation" && role !== "none";
          // Upstream drops a checkbox or radio with no box from the tree unless a label of its own draws it (isDrawnByLabel); the port
          // lists every other box-less element, marked EmptyBox, so the rule is for these two controls only.
          const isBoxlessUndrawn = (el) => {
            if (!isA(el, HTMLInputElement) || (el.type !== "checkbox" && el.type !== "radio")) return false;
            const box = rectOf(el);
            return (box === null || box.width <= 0 || box.height <= 0) && !isDrawnByLabel(el, getComputedStyle(el));
          };
          // A checkbox or radio with no box that a label of its own draws: upstream lists it past its hidden state (drawnByLabel), so the walk keeps it.
          const isDrawnBoxless = (el) => {
            if (!isA(el, HTMLInputElement) || (el.type !== "checkbox" && el.type !== "radio")) return false;
            const box = rectOf(el);
            return (box === null || box.width <= 0 || box.height <= 0) && isDrawnByLabel(el, getComputedStyle(el));
          };
          // An iframe is a boundary node whatever its role: upstream emits it before any role check,
          // so <iframe role="none"> stays listed, with the role none.
          const listed = (el, role) => isFrameElement(el) || hasRole(role) || !!getAttr(el, testIdAttribute) || ownsText(el);
          // A node listed for its text alone. It draws on its own allowance, so
          // a page full of text cannot push controls out of the snapshot.
          const textOnly = (el, role) => !isFrameElement(el) && !hasRole(role) && !getAttr(el, testIdAttribute);
          // The inline elements read in the element's line that have no node of
          // their own, as bare nodes of text under it, so a text query still
          // finds a word the line carries, as Playwright's text engine does.
          // They carry their attributes, so a read of the match finds its id.
          // They stay out of the tree the agent reads.
          const inlineNodesOf = (parent, isHidden) => {
            const out = [];
            for (const child of renderedChildrenOf(parent)) {
              if (child.nodeType !== 1 || !flowsInLine(child) || listed(child, roleOf(child))) continue;
              const text = cut(lineRunOf(child), Infinity);
              if (text) out.push({ ref: stamp(child), text, domText: domTextOf(child, textLimit), hidden: isHidden, attributes: projectedAttributesOf(child, false, testIdAttribute), rect: rectOf(child), children: inlineNodesOf(child, isHidden) });
            }
            return out;
          };
          // How many nodes the walk would list, or only those on screen. Text-only nodes are not counted.
          // Upstream's modalOrder: the order the context's init script (ModalOrderInitScript) saw each modal dialog shown in.
          const modalOrder = globalThis[Symbol.for("e2e.modalDialogOrder")];
          // Upstream's isOpenModalDialog: dialog:modal, not :modal, which a fullscreen element matches too.
          const isOpenModalDialog = (el) => {
            if (localOf(el) !== "dialog") return false;
            try {
              return elMatches(el, "dialog:modal");
            } catch {
              return false;
            }
          };
          // Upstream's openModalDialogsIn: every open modal dialog under root, in tree order, through open and closed shadow roots.
          const openModalDialogsIn = (root, found = []) => {
            for (const el of Array.from(root.querySelectorAll("*"))) {
              if (isOpenModalDialog(el)) found.push(el);
              const shadow = shadowOf(el);
              if (shadow !== null) openModalDialogsIn(shadow, found);
            }
            return found;
          };
          const isInFlatTree = (el, container) => {
            for (let current = el; current !== null; current = flatParentOf(current)) {
              if (current === container) return true;
            }
            return false;
          };
          // Upstream's topModalOf: the innermost modal dialog holding focus, else the one shown last; none when the record never saw one.
          const topModalOf = (dialogs) => {
            if (dialogs.length <= 1) return dialogs[0];
            const open = new Set(dialogs);
            for (let current = focused; current !== null; current = flatParentOf(current)) {
              if (open.has(current)) return current;
            }
            let top;
            let topOrder = 0;
            for (const dialog of dialogs) {
              const order = modalOrder?.get(dialog);
              if (order === undefined) return undefined;
              if (order > topOrder) {
                top = dialog;
                topOrder = order;
              }
            }
            return top;
          };
          // Upstream's modalScopeOf: everything outside the modal dialog on top is inert. placeOf answers "inside" the dialog's flat tree,
          // an "ancestor" the dialog sits under (walked, never listed), or "outside". Undefined when no modal dialog is on top.
          const modalScopeOf = (doc) => {
            const dialog = topModalOf(openModalDialogsIn(doc));
            if (dialog === undefined) return undefined;
            const ancestors = new Set();
            for (let up = parentOrHostOf(dialog); up !== null; up = parentOrHostOf(up)) ancestors.add(up);
            return { placeOf: (el) => (ancestors.has(el) ? "ancestor" : isInFlatTree(el, dialog) ? "inside" : "outside") };
          };
          // Read before the walk: the page behind a modal dialog comes first in tree order and would spend the node budget the dialog needs.
          const modal = modalScopeOf(document);
          // A closed select has no option boxes; explicit exclusions still remove choices it does not offer.
          const isOfferedOption = (option) => {
            for (let current = option; current && tagOf(current) !== "SELECT"; current = parentOrHostOf(current)) {
              if (ariaHidden(current) || hidesSubtree(current, styleOf(current))) return false;
            }
            return true;
          };
          // Upstream's walked and emittedOptions: what aria-owns lists under its owner is not listed again where it sits.
          const walked = new Set();
          const emittedOptions = new Set();
          // Upstream's ownedTargetsOf.
          const ownedTargetsOf = (owner) => {
            const owned = [];
            for (const id of (getAttr(owner, "aria-owns") ?? "").trim().split(/\s+/)) {
              const target = id === "" ? null : referencedElementOf(owner, id);
              if (target !== null && owned.indexOf(target) === -1 && !isInFlatTree(document.documentElement, target)) owned.push(target);
            }
            return owned;
          };
          // Upstream's isDroppedAbove: an element under one the tree drops stays where it is. aria-hidden drops it here too.
          const isDroppedAbove = (target) => {
            for (let at = flatParentOf(target); at !== null && at !== document.documentElement; at = flatParentOf(at)) {
              const style = styleOf(at);
              if (ariaHidden(at)) return true;
              if (modal !== undefined && modal.placeOf(at) === "ancestor" ? hidesSubtreeOfModal(at, style) : hidesSubtree(at, style)) return true;
            }
            return false;
          };
          // Upstream's drawnByOwned: an owner with no box is listed, as shown, while something it owns is.
          const isDrawnByOwned = (el, style, isHidden, childrenHidden) => isHidden && !childrenHidden && !hiddenAbove(el) &&
            style.visibility === "visible" && ownedTargetsOf(el).some((target) => !hidden(target));
          // parentHidden is the verdict walk carries down: a hidden node is not listed, so it is not counted.
          const tally = (el, visible, parentHidden) => {
            // A datalist is display: none, so upstream's tree drops it with its options; Chrome has no node for them either.
            if (!el || skip.has(tagOf(el)) || tagOf(el) === "DATALIST" || (tagOf(el) === "OBJECT" && isUnreadTag(el)) || ariaHidden(el)) return 0;
            const place = modal === undefined ? "inside" : modal.placeOf(el);
            if (place === "outside") return 0;
            const style = getComputedStyle(el);
            const slotPath = slotPathOf(el, modal);
            if (slotPath.dropped || slotPath.ariaHidden) return 0;
            if (place !== "ancestor" && isInert(el, style)) return 0;
            if (isFrameElement(el) && (ariaHidden(el) || hidden(el))) return 0;
            let n = 0;
            if (tagOf(el) === "FRAMESET") {
              for (const child of childrenOf(el)) n += tally(child, visible, parentHidden);
              return n;
            }
            const isHidden = !!parentHidden || hidden(el) || hiddenAbove(el);
            // Upstream returns at a hidden select, so its options are neither listed nor counted.
            if (isHidden && tagOf(el) === "SELECT") return 0;
            const childrenHidden = !!parentHidden || skipsContents(el, style) || (place === "ancestor" ? hidesSubtreeOfModal(el, style) : hidesSubtree(el, style));
            const role = roleOf(el);
            if (place !== "ancestor" && listed(el, role) && !textOnly(el, role) && !isBoxlessUndrawn(el) && (!isHidden || isDrawnBoxless(el) || isDrawnByOwned(el, style, isHidden, childrenHidden))) {
              const counted = !visible || inView(el);
              if (counted) n++;
              if (tagOf(el) === "SELECT") {
                if (!counted) return n;
                let offered = 0;
                for (const option of el.options) {
                  if (offered >= maxSelectOptions && !selectedOf(option)) continue;
                  if (!isOfferedOption(option)) continue;
                  offered += 1;
                  for (const child of childrenOf(option)) n += tally(child, visible, isHidden);
                  const optionShadow = shadowOf(option);
                  if (optionShadow) for (const child of childrenOf(optionShadow)) n += tally(child, visible, isHidden);
                }
                return n + offered;
              }
            }
            // The element keeps its box, and nothing under it renders (skipsContents), so nothing under it is counted.
            if (skipsContents(el, style)) return n;
            for (const child of childrenOf(el)) n += tally(child, visible, childrenHidden);
            const shadow = shadowOf(el);
            if (shadow) for (const child of childrenOf(shadow)) n += tally(child, visible, childrenHidden);
            return n;
          };
          // A node under an ancestor that hides its subtree is hidden too.
          // parentHidden is that ancestor's verdict, not its own visibility.
          const walk = (el, into, parentHidden, offered) => {
            if (!el || full) return;
            // Each element is listed once; a select lists the options it offers even when an owner walked and dropped them.
            if (walked.has(el) && !offered) return;
            walked.add(el);
            // aria-hidden removes the node and everything under it from the tree, as upstream's walk does.
            if (skip.has(tagOf(el)) || tagOf(el) === "DATALIST" || (tagOf(el) === "OBJECT" && isUnreadTag(el)) || ariaHidden(el)) return;
            // Outside an open modal dialog everything is inert; the dialog's ancestors are walked to reach it, inert ones
            // too, and list nothing of their own.
            const place = modal === undefined ? "inside" : modal.placeOf(el);
            if (place === "outside") return;
            const style = getComputedStyle(el);
            // A control a slot draws under an element that drops or hides its subtree is off the tree with it.
            const slotPath = slotPathOf(el, modal);
            if (slotPath.dropped || slotPath.ariaHidden) return;
            if (place !== "ancestor" && isInert(el, style)) return;
            if (tagOf(el) === "FRAMESET") {
              if (!(place === "ancestor" ? hidesSubtreeOfModal(el, style) : hidesSubtree(el, style))) {
                for (const child of childrenOf(el)) walk(child, into, parentHidden);
              }
              return;
            }
            const isHidden = !!parentHidden || hidden(el) || hiddenAbove(el);
            const childrenHidden = !!parentHidden || skipsContents(el, style) || (place === "ancestor" ? hidesSubtreeOfModal(el, style) : hidesSubtree(el, style));
            const role = roleOf(el);
            const isFrame = isFrameElement(el);
            // A frame the page hides is no boundary of the tree.
            if (isFrame && isHidden) return;
            if (isBoxlessUndrawn(el)) return;
            // Upstream returns at a hidden iframe or select (the frame case is above).
            if (isHidden && tagOf(el) === "SELECT") return;
            const drawnByOwned = isDrawnByOwned(el, style, isHidden, childrenHidden);
            // Upstream's walk lists a node only when it is not hidden; a select's offered options are listed on purpose, so not "hidden".
            if (isHidden && !isFrame && !offered && !drawnByOwned && !isDrawnBoxless(el)) { walkChildren(el, into, childrenHidden); return; }
            if (place !== "ancestor" && listed(el, role)) {
              const textNode = textOnly(el, role);
              if (textNode ? textCount >= max : count >= max) {
                if (!textNode) {
                  full = true;
                  return;
                }
                textCut = true;
                walkChildren(el, into, childrenHidden);
                return;
              }
              if (!textNode && offBudget < max && !inView(el)) {
                if (offCount >= offBudget) {
                  if (tagOf(el) === "SELECT") return;
                  walkChildren(el, into, childrenHidden);
                  return;
                }
                offCount++;
              }
              if (textNode) textCount++;
              else count++;
              const ownsChildren = !isLeaf(el, role) && tagOf(el) !== "SELECT" && !isFrame;
              // What the element reports on its own is the reader's, shared with node mode; the walk adds its own fields.
              const fields = fieldsOf(el, role, { isHidden, focused, testIdAttribute, textLimit, skipText: ownsChildren });
              const secure = fields.secure;
              const node = {
                ref: stamp(el),
                ...fields,
                // A node that lists its children shows the snapshot only the
                // text it owns, read as a line: its inline words stay in place.
                // A select's options are nodes of their own, so it reads the same way, as upstream's tree read does.
                ownText: secure || !(ownsChildren || tagOf(el) === "SELECT") ? null : cut(lineTextOf(el), textLimit),
                // A leaf lists no children, but a text query still finds the words it holds in an inline element.
                inline: secure || isFrame || tagOf(el) === "SELECT" || lineTextOf(el) === "" ? null : inlineNodesOf(el, isHidden),
                children: []
              };
              if (drawnByOwned) node.hidden = false;
              // A select's offered choices carry no value: the select's own says which is chosen.
              if (offered) node.value = null;
              if (tagOf(el) === "OPTION") emittedOptions.add(el);
              into.push(node);
              if (tagOf(el) === "SELECT") {
                // A closed select paints none of its options; they are what it offers.
                let offered = 0;
                for (const option of el.options) {
                  if (offered >= maxSelectOptions && !selectedOf(option)) continue;
                  if (!isOfferedOption(option) || emittedOptions.has(option)) continue;
                  offered += 1;
                  const before = node.children.length;
                  walk(option, node.children, isHidden, true);
                  if (node.children.length > before) node.children[before].hidden = isHidden;
                }
                return;
              }
              // Upstream lists every child, so a leaf role lists the nodes it holds too.
              walkChildren(el, node.children, childrenHidden);
              return;
            }
            walkChildren(el, into, childrenHidden);
          };
          // Light children first, then the shadow tree. Slotted elements are
          // light children and the shadow tree holds only their slots, so
          // nothing is listed twice.
          const walkChildren = (el, into, parentHidden) => {
            // The element keeps its box, and nothing under it renders (skipsContents), so the walk stops at it.
            if (skipsContents(el, styleOf(el))) return;
            for (const child of childrenOf(el)) walk(child, into, parentHidden);
            const shadow = shadowOf(el);
            if (shadow) for (const child of childrenOf(shadow)) walk(child, into, parentHidden);
            // What aria-owns names follows the owner's own children; an owner that hides its subtree moves nothing, and upstream
            // returns at a frame or a select before reading it.
            if (parentHidden || isFrameElement(el) || tagOf(el) === "SELECT") return;
            for (const target of ownedTargetsOf(el)) {
              // A closed select's options and groups have no box: upstream reads them as hidden, so they stay with their select.
              if ((tagOf(target) === "OPTION" || tagOf(target) === "OPTGROUP") && boundingRectOf(target).height <= 0) continue;
              if (!walked.has(target) && !isDroppedAbove(target)) walk(target, into, false);
            }
          };
          // innerText applies CSS text-transform, but locators match the DOM
          // text, as Playwright's do. The walk runs with text-transform
          // turned off, so an uppercase-styled "Net worth" reads as written.
          const roots = [];
          const sheets = [...document.adoptedStyleSheets];
          const plain = new CSSStyleSheet();
          plain.replaceSync("* { text-transform: none !important; }");
          document.adoptedStyleSheets = [...sheets, plain];
          asPainted = (read) => {
            plain.disabled = true;
            try {
              return read();
            } finally {
              plain.disabled = false;
            }
          };
          let truncated;
          try {
            // Every child of the document element, as upstream's walk reads them: a script can append one beside the body.
            const rootInert = modal === undefined && isInert(document.documentElement, styleOf(document.documentElement));
            const tops = rootInert ? [] : childrenOf(document.documentElement).filter((top) => tagOf(top) !== "HEAD");
            truncated = tops.reduce((count, top) => count + tally(top, false), 0) > max;
            if (truncated) offBudget = Math.max(0, max - tops.reduce((count, top) => count + tally(top, true), 0));
            for (const top of tops) walk(top, roots, false, false);
          } finally {
            document.adoptedStyleSheets = sheets;
          }
          // A read for the trace leaves the elements the test and the model act on as the last real observation set them.
          if (publish) window[Symbol.for("e2e.observation.elements")] = elements;
          // The object itself, not JSON.stringify of it: the application may have replaced that, or added a toJSON.
          // href is the document this read walked (upstream's readDocumentSemanticsFunction): the host judges a child frame by it, not by the URL the frame showed before the read.
          const result = { next, count, truncated: truncated || full || textCut, viewport: { width: innerWidth, height: innerHeight }, roots, href: location.href };
          // The elements the walk read, in one array beside their ids (upstream's `elements` and `ids`): the host keeps the array behind
          // one handle and makes an element handle only when an action reaches for a node.
          if (publish) {
            result.ids = [...elements.keys()];
            result.elements = [...elements.values()];
          }
          return result;
        }
        """;

    // Resolves after the next rendered frame, or at once in a hidden document (upstream's nextRenderedFrame). It runs in the page's main
    // world, where Playwright's clock replaces the timers, so it takes the native ones the clock keeps: a paused clock would otherwise
    // hold every scroll until its timeout.
    public const string NextRenderedFrame = """
        () => {
          if (document.visibilityState === "hidden") return Promise.resolve();
          const native = window.__pwClock?.builtins ?? window;
          return new Promise((resolve) => native.requestAnimationFrame(() => native.setTimeout(resolve, 0)));
        }
        """;

    // The container a scroll toward args.edge moves (upstream's scrollContainer in scroll-to.ts): the element that scrolls along the edge's
    // axis from `start` (itself, or its nearest ancestor across slots and open and closed shadow roots), or for the screen the page, else what is
    // under the viewport's center; null when nothing does. Run with the :root element, a located node, or an element handle as `start`.
    public const string ScrollContainer = $$"""
        (start, args) => {
          {{InheritedZoom}}
          // A node out of the document has no ancestor that scrolls; the page is not its container.
          if (!start.isConnected) throw new Error(args.detached);
          const vertical = args.edge === "top" || args.edge === "bottom";
          const doc = start.ownerDocument;
          const view = doc.defaultView ?? window;
          const scrolling = doc.scrollingElement ?? doc.documentElement;
          const closedRoots = globalThis[Symbol.for("e2e.closedShadowRoots")];
          const overflowOf = (style) => (vertical ? style.overflowY : style.overflowX);
          // Any containment stops the body's overflow from reaching the viewport: `contain`, and a container type, which applies it without
          // showing in `contain`. Of the container types only `scroll-state` applies none, and an older browser has no `containerType`.
          const contained = (style) =>
            style.contain !== "none" || (style.containerType ?? "normal").split(" ").some((type) => type !== "normal" && type !== "scroll-state");

          // The viewport takes the root element's overflow, or the body's when the root's is visible on both axes and neither has
          // containment; the body then does not scroll itself.
          const rootStyle = view.getComputedStyle(doc.documentElement);
          const bodyStyle = doc.body === null ? undefined : view.getComputedStyle(doc.body);
          const bodyGivesOverflow = bodyStyle !== undefined && rootStyle.overflowX === "visible" && rootStyle.overflowY === "visible"
            && !contained(rootStyle) && !contained(bodyStyle);
          const viewportScrolls = () => {
            const overflow = overflowOf(bodyGivesOverflow && bodyStyle !== undefined ? bodyStyle : rootStyle);
            return overflow !== "hidden" && overflow !== "clip";
          };
          const scrolls = (element) => {
            const room = vertical ? element.scrollHeight - element.clientHeight : element.scrollWidth - element.clientWidth;
            if (room < 1) return false;
            if (element === scrolling) return viewportScrolls();
            if (element === doc.body && bodyGivesOverflow) return false;
            // Upstream's overflowScrolls (node-ops.ts): Firefox computes a textarea's default overflow as visible, and scrolls it all the same.
            const overflow = overflowOf(view.getComputedStyle(element));
            return overflow === "auto" || overflow === "scroll" || overflow === "overlay"
              || (element.localName === "textarea" && overflow !== "hidden" && overflow !== "clip");
          };
          // A closed shadow root hides its slots from `assignedSlot`; the registry of closed roots finds them.
          const slotOf = (element) => {
            if (element.assignedSlot !== null) return element.assignedSlot;
            const root = element.parentElement === null ? undefined : closedRoots?.get(element.parentElement);
            return root === undefined ? null : [...root.querySelectorAll("slot")].find((slot) => slot.assignedNodes().includes(element)) ?? null;
          };
          const parentOf = (element) => {
            const slot = slotOf(element);
            if (slot !== null) return slot;
            if (element.parentElement !== null) return element.parentElement;
            const parent = element.parentNode;
            // A shadow root by its node type: a page can replace the global `ShadowRoot`.
            return parent !== null && parent.nodeType === 11 && "host" in parent ? parent.host : null;
          };

          let from = start;
          // The screen is the page when the page scrolls along the axis, as a test migrated from `cy.scrollTo` expects; an inner pane that
          // happens to sit under the center is scrolled only through a locator.
          if (args.fromCenter && scrolls(scrolling)) return scrolling;
          if (args.fromCenter) {
            // The element under the viewport's center, inside open and closed shadow roots. A frame there is not entered: its document is not this one.
            const scale = inheritedZoom(doc);
            const x = (view.innerWidth / 2) * scale;
            const y = (view.innerHeight / 2) * scale;
            from = doc.elementFromPoint(x, y);
            while (from !== null) {
              const root = from.shadowRoot ?? closedRoots?.get(from);
              const inner = root?.elementFromPoint(x, y) ?? null;
              if (inner === null || inner === from) break;
              from = inner;
            }
          }
          for (let element = from; element !== null; element = parentOf(element)) {
            if (scrolls(element)) return element;
            if (element === scrolling) break;
          }
          return scrolls(scrolling) ? scrolling : null;
        }
        """;

    // One jump of a container toward an edge, then its position after the next rendered frame (upstream's jumpOnce in scroll-to.ts). A hidden
    // document renders no frames, so it reads at once; a frame that renders none while out of view (a cross-origin iframe) reads after 100 ms.
    // The waits use the native timers Playwright's clock keeps, as NextRenderedFrame does, so a paused clock holds none.
    public const string ScrollJump = """
        (container, edge) => {
          if (!container.isConnected) return Promise.resolve({ state: "detached", from: 0, extent: 0 });
          const vertical = edge === "top" || edge === "bottom";
          const view = container.ownerDocument.defaultView ?? window;
          const extentOf = () => (vertical ? container.scrollHeight : container.scrollWidth);
          const offsetOf = () => (vertical ? container.scrollTop : container.scrollLeft);
          const start = offsetOf();
          // Past the end on purpose: the browser clamps the offset, and the sign covers a container whose offsets run negative
          // (right-to-left, column-reverse).
          const far = extentOf();
          const offset = edge === "top" || edge === "left" ? -far : far;
          // `instant` overrides `scroll-behavior: smooth`, so the offset is read where it landed.
          container.scrollTo(vertical ? { top: offset, behavior: "instant" } : { left: offset, behavior: "instant" });
          const extent = extentOf();
          const landed = offsetOf();
          // Content that loads at the end grows the extent; a scroll handler that pulls the container back moves the offset. Either means the
          // end was not held.
          const read = () => ({
            state: landed === start && extentOf() === extent && offsetOf() === landed ? "settled" : "moved",
            from: far,
            extent: extentOf(),
          });
          if (container.ownerDocument.visibilityState === "hidden") return Promise.resolve(read());
          return new Promise((resolve) => {
            let done = false;
            const finish = () => {
              if (done) return;
              done = true;
              resolve(read());
            };
            const timers = view.__pwClock?.builtins ?? view;
            timers.requestAnimationFrame(() => timers.setTimeout(finish, 0));
            timers.setTimeout(finish, 100);
          });
        }
        """;

    /// <summary>
    /// Runs in the page and returns the client size along the swipe axis of the container a wheel event at <c>at</c> will scroll, and the part
    /// of that container's box the viewport shows. Walks up from the hit element to the nearest overflowing ancestor that scrolls on that
    /// axis. Skips containers within 1 px of their end in <c>direction</c> so fractional zoomed offsets don't block wheel chaining, unless
    /// <c>overscroll-behavior</c> stops the chain. Pierces open and closed shadow roots to find the hit element, and walks across slots and
    /// shadow hosts on the way up, matching <c>scrollTo</c>. Falls back to the viewport size, with no box, when nothing scrolls, when the target
    /// is inside an iframe, or when the viewport shows none of the container. With <c>touch</c>, it also picks where a touch swipe that scrolls
    /// <c>touch.share</c> of the extent starts, a finger that moves <c>touch.slop</c> further before the content follows: centred on the shown
    /// box (or the viewport), else the first point on the way back to <c>at</c> that lands on the same container, in the same frame, with a
    /// <c>touch-action</c> that pans in the swipe's direction. It falls back to <c>at</c>. With <c>page</c>, it measures the viewport whatever
    /// is under <c>at</c>, and picks a start in the page's own document, with no fallback. Upstream's <c>scrollExtent</c> in
    /// <c>web/src/support.ts</c>.
    /// </summary>
    public const string ScrollExtent = $$"""
        ({ direction, at, closedRootsKey, touch, page = false }) => {
          {{InheritedZoom}}
          const vertical = direction === "up" || direction === "down";
          const axis = vertical ? "overflowY" : "overflowX";
          const closedRoots = globalThis[Symbol.for(closedRootsKey)];
          const hitAt = (point) => {
            const scale = inheritedZoom(document);
            const x = point.x * scale;
            const y = point.y * scale;
            let node = document.elementFromPoint(x, y);
            while (node !== null) {
              const root = node.shadowRoot ?? closedRoots?.get(node);
              const inner = root?.elementFromPoint(x, y) ?? null;
              if (inner === null || inner === node) break;
              node = inner;
            }
            return node;
          };

          // The root element scrolls the viewport, and `body` does too unless the root sets non-`visible` overflow on either axis
          // (CSS Overflow 3, section 3.3) or either element has containment, which makes `body` scroll on its own. Any `containerType`
          // other than `normal` or `scroll-state` implies containment without appearing in `contain`, and older browsers lack
          // `containerType`.
          const contained = (style) =>
            style.contain !== "none" || (style.containerType ?? "normal").split(" ").some((type) => type !== "normal" && type !== "scroll-state");
          const rootStyle = getComputedStyle(document.documentElement);
          const bodyScrollsViewport = document.body !== null && rootStyle.overflowX === "visible" && rootStyle.overflowY === "visible"
            && !contained(rootStyle) && !contained(getComputedStyle(document.body));

          // Closed shadow roots hide slots from `assignedSlot`, so look them up in the closed-roots registry.
          const slotOf = (element) => {
            if (element.assignedSlot !== null) return element.assignedSlot;
            const root = element.parentElement === null ? undefined : closedRoots?.get(element.parentElement);
            return root === undefined ? null : [...root.querySelectorAll("slot")].find((slot) => slot.assignedNodes().includes(element)) ?? null;
          };
          const parentOf = (element) => {
            const slot = slotOf(element);
            if (slot !== null) return slot;
            if (element.parentElement !== null) return element.parentElement;
            const parent = element.parentNode;
            // Check nodeType instead of `instanceof ShadowRoot` because pages can overwrite the global.
            return parent !== null && parent.nodeType === 11 && "host" in parent ? parent.host : null;
          };

          // A container whose content starts at its far edge scrolls from 0 at that edge to negative values, and at 0 the offset
          // alone cannot tell it from a container at its start. `direction` and `row` flex directions act on the inline axis,
          // `-rl` writing modes and `column` flex directions on the block axis; the writing mode maps each to a physical axis.
          const reversed = (node, style) => {
            const position = vertical ? node.scrollTop : node.scrollLeft;
            if (position !== 0) return position < 0;
            const inline = vertical !== style.writingMode.startsWith("horizontal");
            const startsAtFarEdge = inline ? (style.direction === "rtl") !== (style.writingMode === "sideways-lr") : style.writingMode.endsWith("-rl");
            const flexDirection = style.display.includes("flex") ? style.flexDirection : "";
            return startsAtFarEdge !== (flexDirection === (inline ? "row-reverse" : "column-reverse"));
          };

          const containerOf = (start) => {
            for (let node = start; node !== null && node !== document.documentElement; node = parentOf(node)) {
              const clientExtent = vertical ? node.clientHeight : node.clientWidth;
              const scrollSize = vertical ? node.scrollHeight : node.scrollWidth;
              const style = getComputedStyle(node);
              const scrolls = !(node === document.body && bodyScrollsViewport) && /auto|scroll|overlay/.test(style[axis]);
              if (scrollSize > clientExtent && scrolls && clientExtent > 0) {
                const offset = Math.abs(vertical ? node.scrollTop : node.scrollLeft);
                const towardEnd = (direction === "down" || direction === "right") !== reversed(node, style);
                const room = towardEnd ? scrollSize - clientExtent - offset : offset;
                if (room > 1 || style[vertical ? "overscrollBehaviorY" : "overscrollBehaviorX"] !== "auto") return node;
              }
            }
            return null;
          };

          const centre = hitAt(at);
          const container = page ? null : containerOf(centre);
          const extent = container === null ? (vertical ? window.innerHeight : window.innerWidth) : vertical ? container.clientHeight : container.clientWidth;
          let box;
          if (container !== null) {
            const rect = container.getBoundingClientRect();
            const x = Math.max(0, rect.left);
            const y = Math.max(0, rect.top);
            const width = Math.max(0, Math.min(window.innerWidth, rect.right) - x);
            const height = Math.max(0, Math.min(window.innerHeight, rect.bottom) - y);
            if (width > 0 && height > 0) box = { x, y, width, height };
          }
          if (touch === undefined) return box === undefined ? { extent } : { extent, box };

          // A finger pans what it lands on only if every element from there up to the container lets it pan in the swipe's
          // direction: `pan-down` is a scroll down, which a finger moving up makes (Pointer Events 3, `touch-action`).
          const pans = (start) => {
            const limit = container ?? document.documentElement;
            for (let node = start; node !== null; node = parentOf(node)) {
              const tokens = getComputedStyle(node).touchAction.split(/\s+/);
              const allowed = tokens.includes("auto") || tokens.includes("manipulation") || tokens.includes(vertical ? "pan-y" : "pan-x") || tokens.includes(`pan-${direction}`);
              if (!allowed) return false;
              if (node === limit) return true;
            }
            return true;
          };
          // Content scrolls down as the finger moves up, so the finger starts on the far side of the area's centre.
          const area = box ?? { x: 0, y: 0, width: window.innerWidth, height: window.innerHeight };
          const travel = Math.max(1, Math.round(extent * touch.share)) + touch.slop;
          const [dx, dy] = direction === "down" ? [0, -1] : direction === "up" ? [0, 1] : direction === "right" ? [-1, 0] : [1, 0];
          const inside = (value, start, size) => Math.min(start + size - 1, Math.max(start + 1, value));
          const ideal = { x: inside(area.x + area.width / 2 - (dx * travel) / 2, area.x, area.width), y: inside(area.y + area.height / 2 - (dy * travel) / 2, area.y, area.height) };
          // A frame takes the touch for its own document, which the container was not measured in: a start must be in the
          // frame `at` is in, or out of every frame as it is.
          const frameOf = (hit) => (hit?.tagName === "IFRAME" ? hit : null);
          const centreFrame = page ? null : frameOf(centre);
          const inFrame = centreFrame === null ? {} : { inFrame: true };
          for (const share of [1, 0.75, 0.5, 0.25, 0]) {
            const candidate = { x: Math.round(at.x + (ideal.x - at.x) * share), y: Math.round(at.y + (ideal.y - at.y) * share) };
            const hit = hitAt(candidate);
            if (hit === null || containerOf(hit) !== container || !pans(hit) || frameOf(hit) !== centreFrame) continue;
            return { extent, ...(box === undefined ? {} : { box }), start: candidate, ...inFrame };
          }
          return { extent, ...(box === undefined ? {} : { box }), ...(page ? {} : { start: at }), ...inFrame };
        }
        """;

    /// <summary>
    /// Runs in the page on a node (upstream's node ops in <c>web/src/chromium/in-page/node-ops.ts</c>, limited to what touch actions ask): checks
    /// the node is enabled and shown, scrolls it into view as the browser does, waits for its box to hold still, hit-tests its clipped centre,
    /// and for a swipe answers its box and the part of it its overflow-clipping ancestors and the viewport leave in view.
    /// </summary>
    public const string TouchProbe = $$"""
        async (element, args) => {
          {{InheritedZoom}}
          const op = args.op;
          const doc = element.ownerDocument;
          const view = doc.defaultView ?? window;
          // The frame's constructors, as kept before its page could replace them (window.Element = 1). .NET-only, see OwnBuiltins.
          const realm = view.{{OwnBuiltins.KeptKey}} ?? view;
          const closedRoots = args.closedRootsKey ? globalThis[Symbol.for(args.closedRootsKey)] : undefined;
          const rawActive = () => document.activeElement;
          const shadowOf = (el) => el.shadowRoot ?? closedRoots?.get(el) ?? null;
          const parentOf = (at) => {
            if (at.assignedSlot !== null) return at.assignedSlot;
            if (at.parentElement !== null) return at.parentElement;
            const parent = at.parentNode;
            return parent !== null && parent.nodeType === 11 && "host" in parent ? parent.host : null;
          };
          const matches = (el, selector) => {
            try { return el.matches(selector); } catch { return false; }
          };
          const closest = (el, selector) => {
            for (let at = el; at !== null; at = parentOf(at)) if (matches(at, selector)) return at;
            return null;
          };
          const tagOf = (el) => (el.localName ?? "").toLowerCase();
          const isSvgEl = (el) => el.namespaceURI === "http://www.w3.org/2000/svg";
          const idOf = (el) => el.getAttribute?.("id") ?? "";
          const rectOf = (el) => {
            const r = el.getBoundingClientRect();
            return { x: r.x, y: r.y, left: r.left, top: r.top, right: r.right, bottom: r.bottom, width: r.width, height: r.height };
          };
          const firstArea = (rects) => {
            for (const r of rects) if (r.width > 0 && r.height > 0) return { x: r.x, y: r.y, width: r.width, height: r.height };
            return null;
          };
        {{ContentArea}}
          // Upstream's firstContentArea, what its box() answers: in the viewport first. A display: contents element has none.
          const firstContentArea = (el) => {
            const width = view.innerWidth;
            const height = view.innerHeight;
            return contentArea(el, (rect) => rect.x < width && rect.y < height && rect.x + rect.width > 0 && rect.y + rect.height > 0) ?? contentArea(el, () => true);
          };
          const childNodesOf = (container) => {
            const assigned = container instanceof realm.HTMLSlotElement ? container.assignedNodes() : [];
            return assigned.length > 0 ? assigned : Array.from(Reflect.get(realm.Node.prototype, "childNodes", container));
          };
          // Upstream's firstRenderedContent: the first element with a box or text drawn under `root`, through shadow roots and slots.
          const firstRenderedContent = (root) => {
            const visit = (container, inheritedVisibility) => {
              for (const child of childNodesOf(container)) {
                if (child.nodeType === 3) {
                  if (inheritedVisibility !== "visible") continue;
                  const range = doc.createRange();
                  range.selectNode(child);
                  const box = firstArea(range.getClientRects());
                  if (box !== null) return { kind: "text", box };
                  continue;
                }
                if (!(child instanceof realm.Element)) continue;
                const style = view.getComputedStyle(child);
                if (style.display === "none") continue;
                const hasArea = firstArea(child.getClientRects()) !== null;
                if (style.visibility === "visible" && hasArea) return { kind: "element", element: child };
                const clipsContent = style.overflowX === "hidden" || style.overflowY === "hidden" || style.overflowX === "clip" || style.overflowY === "clip";
                if (style.display === "contents" || !clipsContent || hasArea) {
                  const nested = visit(child, style.visibility);
                  if (nested !== null) return nested;
                }
                const shadow = shadowOf(child);
                if (shadow !== null) {
                  const inShadow = visit(shadow, style.visibility);
                  if (inShadow !== null) return inShadow;
                }
              }
              return null;
            };
            return visit(shadowOf(root) ?? root, view.getComputedStyle(root).visibility);
          };
          // Upstream's contentsBox: the area a display: contents element's content is drawn in, else null.
          const contentsBox = (el) => {
            const style = view.getComputedStyle(el);
            if (el.getClientRects().length > 0 || style.display !== "contents") return null;
            if (shadowOf(el) === null && style.visibility === "visible") {
              const range = doc.createRange();
              range.selectNodeContents(el);
              const direct = firstArea(range.getClientRects());
              if (direct !== null) return direct;
            }
            const rendered = firstRenderedContent(el);
            if (rendered === null) return null;
            return rendered.kind === "text" ? rendered.box : firstArea(rendered.element.getClientRects());
          };
          // The shared reader's disabled state, built only for an element under aria-disabled.
          const readsDisabled = (subject) => (() => {
        {{ReadSemantics.PlainAttributeKey}}
        {{ReadSemantics.Prelude}}
        {{ReadSemantics.NodeMode}}
            return disabledOf(subject);
          })();
          const widgetRoleOf = (el) =>
            (el.getAttribute?.("role") ?? "").trim().split(/\s+/).map((token) => token.toLowerCase()).find((token) =>
              ["button", "checkbox", "link", "radio"].includes(token)) ?? "";
          // Upstream's widgetOf and labelled (node-ops.ts): the control a press on the target counts for.
          const widgetOf = (target) => {
            if (matches(target, "input, textarea, select") || target.isContentEditable === true) return target;
            for (let at = target; at !== null; at = parentOf(at)) {
              if (at.nodeType === 1 && (matches(at, "button") || ["button", "checkbox", "radio"].includes(widgetRoleOf(at)))) return at;
            }
            return target;
          };
          const labelled = (target) => {
            const element = widgetOf(target);
            if (matches(element, "a, input, textarea, button, select, option, optgroup") || widgetRoleOf(element) !== "" || element.isContentEditable === true) return element;
            const label = closest(element, "label");
            return label instanceof HTMLLabelElement ? (label.control ?? element) : element;
          };
          const isDisabled = (target) => {
            const widget = labelled(target);
            const control = closest(widget, "button, input, select, textarea, option, optgroup");
            if (control !== null && matches(control, ":disabled")) return true;
            // Upstream's isAriaDisabled: aria-disabled above the widget counts only where the reader reads its role as disabled.
            for (let at = widget; at !== null; at = parentOf(at)) {
              if ((at.getAttribute?.("aria-disabled") ?? "").toLowerCase() === "true") return readsDisabled(widget);
            }
            return false;
          };
          const isInert = (target) => {
            for (let at = target; at !== null; at = parentOf(at)) if (at.hasAttribute?.("inert")) return true;
            let modals = [];
            try { modals = [...doc.querySelectorAll("dialog:modal")]; } catch {}
            if (modals.length > 0) {
              const top = modals[modals.length - 1];
              if (!top.contains(target)) return true;
            }
            return false;
          };
          const visible = (el) => {
            const style = view.getComputedStyle(el);
            if (style.display === "contents") {
              const container = shadowOf(el) ?? el;
              for (const child of childNodesOf(container)) {
                if (child instanceof realm.Element && visible(child)) return true;
                if (child.nodeType !== 3 || style.visibility !== "visible") continue;
                const range = doc.createRange();
                range.selectNode(child);
                const box = range.getBoundingClientRect();
                if (box.width > 0 && box.height > 0) return true;
              }
              return false;
            }
            if (typeof el.checkVisibility === "function" ? !el.checkVisibility({ visibilityProperty: true }) : style.visibility !== "visible") return false;
            const box = el.getBoundingClientRect();
            return box.width > 0 && box.height > 0;
          };
          const deepAt = (clientX, clientY) => {
            if (typeof doc.elementFromPoint !== "function") return null;
            const scale = inheritedZoom(doc);
            const x = clientX * scale;
            const y = clientY * scale;
            let hit = doc.elementFromPoint(x, y);
            let depth = 0;
            while (hit !== null && depth < 32) {
              depth += 1;
              const shadow = shadowOf(hit);
              if (shadow === null) break;
              // A point over slotted text answers the host itself: the list of elements there goes on into the shadow tree.
              let inner = shadow.elementFromPoint?.(x, y) ?? null;
              if (inner === null || inner === hit) inner = shadow.elementsFromPoint?.(x, y)?.[0] ?? null;
              if (inner === null || inner === hit || inner.getRootNode() !== shadow) break;
              hit = inner;
            }
            return hit;
          };
          const hitTestFor = (target, x, y) => {
            const hit = deepAt(x, y);
            if (hit === null) return { ok: false, reason: "its centre is outside the window" };
            const isField = matches(target, "input, textarea, select") || target.isContentEditable === true;
            const control = isField ? target : (closest(target, "button, [role=button], a, [role=link]") ?? target);
            for (let at = hit; at !== null; at = parentOf(at)) {
              if (at === target || at === control) return { ok: true };
            }
            const INTERACTIVE = "a,button,input,select,textarea,summary,[contenteditable],[role=\"button\"],[role=\"link\"]";
            for (let at = hit; at !== null; at = parentOf(at)) {
              if (tagOf(at) === "label" && at.control) {
                if (at.control === target && target.namespaceURI === "http://www.w3.org/1999/xhtml" && target.localName === "input") {
                  const type = Reflect.get(HTMLInputElement.prototype, "type", target);
                  if (type === "checkbox" || type === "radio") return { ok: true };
                }
                break;
              }
              if (matches(at, INTERACTIVE)) break;
            }
            const id = idOf(hit);
            return { ok: false, reason: `another element (${tagOf(hit)}${id === "" ? "" : "#" + id}) would receive the click`, covered: true };
          };
          const isClippedHiddenCheckbox = (target) => {
            // Upstream's isInput: a MathML or SVG element named input has no HTML input's type to read.
            const isInput = target.namespaceURI === "http://www.w3.org/1999/xhtml" && target.localName === "input";
            const type = isInput ? Reflect.get(HTMLInputElement.prototype, "type", target) : undefined;
            if (type !== "checkbox" && type !== "radio") return false;
            const own = rectOf(target);
            if (own.width <= 0 || own.height <= 0) return true;
            const style = view.getComputedStyle(target);
            return (
              style.clip === "rect(0px, 0px, 0px, 0px)" ||
              style.clip === "rect(0px 0px 0px 0px)" ||
              /^inset\(\s*(?:50%|100%)\s*\)$/.test(style.clipPath ?? "") ||
              (own.width <= 1 && own.height <= 1 && (style.overflow === "hidden" || style.overflow === "clip" || style.overflowX === "hidden" || style.overflowX === "clip"))
            );
          };
          const visibleLabels = (target) => {
            const found = [];
            for (const label of target.labels ?? []) {
              if (typeof label.checkVisibility === "function" && !label.checkVisibility({ visibilityProperty: true })) continue;
              const box = label.getBoundingClientRect();
              if (box.width > 0 && box.height > 0) found.push(label);
            }
            return found;
          };
          const viewWidth = () => view.innerWidth;
          const viewHeight = () => view.innerHeight;
          const verifiedLabelPoint = (target, label) => {
            if (typeof doc.elementFromPoint !== "function") return null;
            const r = label.getBoundingClientRect();
            const left = Math.max(0, r.left);
            const top = Math.max(0, r.top);
            const right = Math.min(viewWidth(), r.right);
            const bottom = Math.min(viewHeight(), r.bottom);
            if (right <= left || bottom <= top) return null;
            const width = right - left;
            const height = bottom - top;
            const clampX = (value) => Math.min(Math.floor(right - 0.001), Math.max(Math.ceil(left), Math.round(value)));
            const clampY = (value) => Math.min(Math.floor(bottom - 0.001), Math.max(Math.ceil(top), Math.round(value)));
            const cx = clampX(left + width / 2);
            const cy = clampY(top + height / 2);
            const candidates = [
              [cx, cy],
              [clampX(left + width * 0.25), cy],
              [clampX(left + width * 0.75), cy],
              [clampX(left + 2), cy],
              [clampX(right - 2), cy],
              [cx, clampY(top + 2)],
              [cx, clampY(bottom - 2)],
            ];
            const seen = new Set();
            for (const [x, y] of candidates) {
              const key = `${x},${y}`;
              if (seen.has(key)) continue;
              seen.add(key);
              if (hitTestFor(target, x, y).ok) return { x, y };
            }
            return null;
          };
          const labelFallback = (target) => {
            const labels = visibleLabels(target);
            if (labels.length === 0) return null;
            for (const label of labels) {
              const point = verifiedLabelPoint(target, label);
              if (point !== null) return { label, point };
            }
            return { label: labels[0], point: null };
          };
          const ownPointReachable = (target, own) => {
            if (typeof doc.elementFromPoint !== "function") return false;
            const left = Math.max(0, own.x);
            const top = Math.max(0, own.y);
            const right = Math.min(viewWidth(), own.x + own.width);
            const bottom = Math.min(viewHeight(), own.y + own.height);
            if (right <= left || bottom <= top) return false;
            return hitTestFor(target, pixel(left, right), pixel(top, bottom)).ok;
          };
          const drawingLabel = (target) => {
            if (!isClippedHiddenCheckbox(target)) return null;
            const own = firstContentArea(target);
            if (own !== null && ownPointReachable(target, own)) return null;
            return labelFallback(target)?.label ?? null;
          };
          const pixel = (low, high) => {
            const middle = low + (high - low) / 2;
            const rounded = Math.round(middle);
            if (rounded >= low && rounded < high) return rounded;
            const floored = Math.floor(middle);
            return floored >= low ? floored : rounded;
          };
          const turnedOf = (target) => {
            let kind = "none";
            for (let at = target; at !== null; at = parentOf(at)) {
              const style = view.getComputedStyle(at);
              if (style.perspective && style.perspective !== "none") return "turned";
              if (style.rotate !== "none" || style.transform.startsWith("matrix3d")) return "turned";
              if (style.offsetPath !== "none" && style.offsetRotate !== "0deg") return "turned";
              const matrix = /^matrix\(([^,]+), ([^,]+), ([^,]+), ([^,]+),/.exec(style.transform);
              if (matrix !== null && (Number(matrix[2]) !== 0 || Number(matrix[3]) !== 0)) return "turned";
              const resized = matrix !== null && (Number(matrix[1]) !== 1 || Number(matrix[4]) !== 1);
              if (resized || (style.scale !== "none" && style.scale !== "1")) kind = "scaled";
            }
            return kind;
          };
          // The scrolling of upstream's scrollIntoViewIfNeeded (node-ops.ts), with its helpers.
          const cssZoomOf = (el) => {
            const zoom = el.currentCSSZoom;
            return typeof zoom === "number" && Number.isFinite(zoom) && zoom > 0 ? zoom : 1;
          };
          const contained = (style) =>
            style.contain !== "none" || (style.containerType ?? "normal").split(" ").some((type) => type !== "normal" && type !== "scroll-state");
          const bodyGivesOverflow = (rootStyle, bodyStyle) =>
            rootStyle.overflowX === "visible" && rootStyle.overflowY === "visible" && !contained(rootStyle) && !contained(bodyStyle);
          const holdsFixed = (style) => {
            const changes = style.willChange.split(",").map((change) => change.trim());
            if ([style.filter, style.backdropFilter].some((value) => value !== "none") || changes.some((change) => change === "filter" || change === "backdrop-filter")) return true;
            if (style.display === "inline") return false;
            return [style.transform, style.translate, style.rotate, style.scale, style.perspective].some((value) => value !== "none") ||
              /layout|paint|strict|content/.test(style.contain) ||
              changes.some((change) => ["transform", "translate", "rotate", "scale", "perspective"].includes(change)) ||
              style.contentVisibility !== "visible";
          };
          const containsFrom = (position, style) => (position === "fixed" ? holdsFixed(style) : position !== "absolute" || style.position !== "static");
          const inTopLayer = (el) => [":popover-open", ":modal", ":fullscreen"].some((selector) => matches(el, selector));
          const clippingAncestors = (target) => {
            const found = [];
            let position = view.getComputedStyle(target).position;
            for (let parent = inTopLayer(target) ? null : parentOf(target); parent !== null; parent = inTopLayer(parent) ? null : parentOf(parent)) {
              const style = view.getComputedStyle(parent);
              if (style.display === "contents" || !containsFrom(position, style)) continue;
              position = style.position;
              found.push([parent, style]);
            }
            return found;
          };
          const clippedRect = (target, box, within, padded = false) => {
            const inView = within === undefined || within === null;
            let left = inView ? Math.max(0, box.left) : box.left;
            let top = inView ? Math.max(0, box.top) : box.top;
            let right = inView ? Math.min(viewWidth(), box.right) : box.right;
            let bottom = inView ? Math.min(viewHeight(), box.bottom) : box.bottom;
            const clip = (parent, style, scroller = false) => {
              const viewportOwned = parent === doc.documentElement || (parent === doc.body && !scroller);
              if (viewportOwned || style.overflow === "visible" || style.display === "inline") return;
              if (parent.namespaceURI === "http://www.w3.org/2000/svg" && parent.ownerSVGElement !== null && tagOf(parent) !== "foreignobject") return;
              const inner = rectOf(parent);
              const zoom = cssZoomOf(parent);
              const transform = turnedOf(parent);
              const margin = style.getPropertyValue("overflow-clip-margin");
              const visualBox = /content-box|border-box/.exec(margin)?.[0];
              const outset = (Number(/(-?[\d.]+)px/.exec(margin)?.[1]) || 0) * zoom;
              const px = (value) => Math.round((Number.parseFloat(value) || 0) * zoom * 64) / 64;
              const visualOutset = (border, padding) => {
                if (visualBox === "border-box") return border + outset;
                if (visualBox === "content-box") return outset - padding;
                return outset;
              };
              const { offsetWidth, offsetHeight } = parent instanceof realm.HTMLElement ? parent : { offsetWidth: 0, offsetHeight: 0 };
              const span = (low, size, offset, client, clientLow, overflow, edges, snap) => {
                const [borderLow = 0, borderHigh = 0, paddingLow = 0, paddingHigh = 0] = edges.map(px);
                const scale = transform === "scaled" && offset > 0 ? size / (offset * zoom) : 1;
                const rotated = transform === "turned";
                const gutter = (offset - client) * zoom - borderLow - borderHigh;
                const lowGutter = clientLow * zoom - borderLow > zoom ? Math.min(gutter, clientLow * zoom - borderLow) : 0;
                const farGutter = gutter - lowGutter;
                const farInset = farGutter > zoom ? borderHigh + farGutter : borderHigh;
                const start = rotated ? low : low + (borderLow + lowGutter) * scale;
                const end = rotated ? low + size : low + size - farInset * scale;
                if (overflow === "clip") return [start - visualOutset(borderLow, paddingLow) * scale, end + visualOutset(borderHigh, paddingHigh) * scale];
                if (!padded) return [start, end];
                const [snapLow = 0, snapHigh = 0] = snap.map((value) => (value.endsWith("%") ? ((end - start) * Number.parseFloat(value)) / 100 : px(value) * scale));
                return [start + snapLow, end - snapHigh];
              };
              if (style.overflowX !== "visible") {
                const [start, end] = span(inner.left, inner.width, offsetWidth, parent.clientWidth, parent.clientLeft, style.overflowX, [style.borderLeftWidth, style.borderRightWidth, style.paddingLeft, style.paddingRight], [style.scrollPaddingLeft, style.scrollPaddingRight]);
                left = Math.max(left, start);
                right = Math.min(right, end);
              }
              if (style.overflowY !== "visible") {
                const [start, end] = span(inner.top, inner.height, offsetHeight, parent.clientHeight, parent.clientTop, style.overflowY, [style.borderTopWidth, style.borderBottomWidth, style.paddingTop, style.paddingBottom], [style.scrollPaddingTop, style.scrollPaddingBottom]);
                top = Math.max(top, start);
                bottom = Math.min(bottom, end);
              }
            };
            if (within !== undefined) {
              if (within !== null) clip(within, view.getComputedStyle(within), true);
              return { left, top, right, bottom };
            }
            for (const [parent, style] of clippingAncestors(target)) clip(parent, style);
            return { left, top, right, bottom };
          };
          const scrollChain = (target) => {
            const chain = [];
            const root = doc.scrollingElement;
            let position = view.getComputedStyle(target).position;
            for (let parent = inTopLayer(target) ? null : parentOf(target); parent !== null; parent = inTopLayer(parent) ? null : parentOf(parent)) {
              if (parent === doc.documentElement) break;
              const style = view.getComputedStyle(parent);
              if (style.display === "contents" || !containsFrom(position, style)) continue;
              position = style.position;
              if (parent === root || (parent === doc.body && bodyGivesOverflow(view.getComputedStyle(doc.documentElement), style))) continue;
              if ([style.overflowX, style.overflowY].some((overflow) => overflow !== "visible" && overflow !== "clip")) chain.push(parent);
            }
            return root === null ? chain : [...chain, root];
          };
          const smoothChain = (start) => {
            for (let at = start; at !== null; at = parentOf(at)) if (at.ownerDocument.defaultView?.getComputedStyle(at).scrollBehavior === "smooth") return true;
            return false;
          };
          const scrollsSmoothly = (target) => {
            if (smoothChain(target)) return true;
            for (let at = view; at !== at.parent; at = at.parent) {
              const owner = at.frameElement;
              if (owner === null || smoothChain(owner)) return true;
            }
            return false;
          };
          const scrollScale = (at, bounds) => {
            const zoom = cssZoomOf(at);
            const x = bounds !== null && at instanceof realm.HTMLElement && at.offsetWidth > 0 ? (bounds.right - bounds.left) / at.offsetWidth : zoom;
            const y = bounds !== null && at instanceof realm.HTMLElement && at.offsetHeight > 0 ? (bounds.bottom - bounds.top) / at.offsetHeight : zoom;
            return { x: x > 0 ? x : 1, y: y > 0 ? y : 1 };
          };
          const nativeTimers = () => Reflect.get(view, "__pwClock")?.builtins ?? view;
          const frame = () => {
            if (doc.visibilityState === "hidden") return Promise.resolve(false);
            return new Promise((resolve) => {
              const clock = nativeTimers();
              let done = false;
              const finish = (value) => {
                if (done) return;
                done = true;
                resolve(value);
              };
              const request = clock.requestAnimationFrame(() => {
                clock.clearTimeout(timer);
                finish(true);
              });
              const timer = clock.setTimeout(() => {
                try { clock.cancelAnimationFrame(request); } catch {}
                finish(false);
              }, 100);
            });
          };
          const paintOnly = new Set([
            "color", "backgroundColor", "background-color", "backgroundPosition", "background-position",
            "backgroundPositionX", "background-position-x", "backgroundPositionY", "background-position-y",
            "backgroundSize", "background-size", "borderColor", "border-color", "borderTopColor", "border-top-color",
            "borderRightColor", "border-right-color", "borderBottomColor", "border-bottom-color", "borderLeftColor",
            "border-left-color", "outlineColor", "outline-color", "boxShadow", "box-shadow", "textShadow", "text-shadow",
            "textDecorationColor", "text-decoration-color", "caretColor", "caret-color", "accentColor", "accent-color",
            "fillOpacity", "fill-opacity", "strokeOpacity", "stroke-opacity", "stopColor", "stop-color", "stopOpacity", "stop-opacity",
          ]);
          const mayAffectGeometry = (animation) => {
            try {
              const effect = animation.effect;
              if (effect === null || effect === undefined || typeof effect.getKeyframes !== "function") return true;
              const keyframes = effect.getKeyframes();
              if (!Array.isArray(keyframes) || keyframes.length === 0) return true;
              let sawProp = false;
              for (const frame of keyframes) {
                if (frame === null || typeof frame !== "object") return true;
                for (const prop of Object.getOwnPropertyNames(frame)) {
                  if (prop === "offset" || prop === "computedOffset" || prop === "easing" || prop === "composite") continue;
                  sawProp = true;
                  if (!paintOnly.has(prop)) return true;
                }
              }
              return !sawProp;
            } catch {
              return true;
            }
          };
          const animationsOf = (el) => (typeof el.getAnimations === "function" ? el.getAnimations() : []);
          const animated = (target) => {
            for (let at = target; at !== null; at = parentOf(at)) {
              if (animationsOf(at).some((animation) => (animation.pending || animation.playState === "running") && mayAffectGeometry(animation))) return true;
            }
            return false;
          };
          const pendingAnimation = (target) => {
            if (doc.visibilityState === "hidden") return false;
            for (let at = target; at !== null; at = parentOf(at)) {
              if (animationsOf(at).some((animation) => animation.playState === "running" && animation.pending && animation.timeline !== null && animation.timeline.currentTime !== null && mayAffectGeometry(animation))) return true;
            }
            return false;
          };
          const checkEnabled = (enabled) => {
            if (!element.isConnected) return { ok: false, detached: true, reason: "Node is detached from document" };
            if (enabled && isDisabled(element)) return { ok: false, reason: "it is disabled" };
            if (isInert(element)) return { ok: false, reason: "it is inert (a modal or the app blocks it)" };
            const style = view.getComputedStyle(element);
            if (style.visibility !== "visible" && (style.display !== "contents" || !visible(element))) return { ok: false, reason: "it is not visible" };
            return { ok: true };
          };
          let scrolled = false;
          // An element's own scroll methods may be the app's, so every scroll goes through Element.prototype, as upstream's raw and
          // isolated-world calls do.
          const scrollBy = (at, options) => realm.Element.prototype.scrollBy.call(at, options);
          const scrollTo = (at, options) => realm.Element.prototype.scrollTo.call(at, options);
          const scroll = (target, block, before = rectOf(target), inline = block, container = "all") => {
            realm.Element.prototype.scrollIntoView.call(target, { block, inline, behavior: "instant", container });
            const after = rectOf(target);
            scrolled = before.left !== after.left || before.top !== after.top;
          };
          // Upstream's scrollBoxIntoView: scrolls the scroll containers above `anchor` until the box of its text shows.
          const scrollBoxIntoView = (anchor, initial, block, force = false) => {
            let current = initial;
            const scrolling = doc.scrollingElement ?? doc.documentElement;
            const alignDelta = (pos, size, low, high) => {
              if (block === "start") return pos - low;
              if (block === "end") return pos + size - high;
              return pos + size / 2 - (low + (high - low) / 2);
            };
            const isViewportFixed = (el) => !(el instanceof realm.HTMLElement) || el.offsetParent === null;
            const anchorStyle = view.getComputedStyle(anchor);
            if (anchorStyle.display !== "contents" && anchorStyle.position === "fixed" && isViewportFixed(anchor)) return;
            for (let at = parentOf(anchor); at !== null; at = parentOf(at)) {
              const isRoot = at === scrolling;
              const style = view.getComputedStyle(at);
              const stopsAtFixed = style.display !== "contents" && style.position === "fixed" && isViewportFixed(at);
              const canY = (isRoot || (style.overflowY !== "visible" && style.overflowY !== "clip")) && at.scrollHeight > at.clientHeight;
              const canX = (isRoot || (style.overflowX !== "visible" && style.overflowX !== "clip")) && at.scrollWidth > at.clientWidth;
              if (!canX && !canY) {
                if (isRoot || stopsAtFixed) break;
                continue;
              }
              const bounds = isRoot ? { left: 0, top: 0, right: viewWidth(), bottom: viewHeight() } : rectOf(at);
              const needY = canY && (force || current.y < bounds.top || current.y + current.height > bounds.bottom);
              const needX = canX && (force || current.x < bounds.left || current.x + current.width > bounds.right);
              if (needX || needY) {
                const div = scrollScale(at, isRoot ? null : bounds);
                const beforeX = at.scrollLeft;
                const beforeY = at.scrollTop;
                scrollBy(at, {
                  left: needX ? alignDelta(current.x, current.width, bounds.left, bounds.right) / div.x : 0,
                  top: needY ? alignDelta(current.y, current.height, bounds.top, bounds.bottom) / div.y : 0,
                  behavior: "instant",
                });
                if (at.scrollLeft !== beforeX || at.scrollTop !== beforeY) {
                  scrolled = true;
                  const updated = contentsBox(anchor);
                  if (updated !== null) current = updated;
                }
              }
              if (isRoot || stopsAtFixed) break;
            }
          };
          // Upstream's laidOut: what stands for a display: contents element, its first rendered element or else a laid-out ancestor.
          const laidOut = (target) => {
            if (target.getClientRects().length > 0 || view.getComputedStyle(target).display !== "contents") return target;
            const first = firstRenderedContent(target);
            if (first?.kind === "element") return first.element;
            for (let at = parentOf(target); at !== null; at = parentOf(at)) if (at.getClientRects().length > 0) return at;
            return target;
          };
          // Upstream's scrollIntoView op.
          const scrollIntoView = (block) => {
            const subject = drawingLabel(element) ?? element;
            if (subject.getClientRects().length === 0 && view.getComputedStyle(subject).display === "contents") {
              const first = firstRenderedContent(subject);
              if (first?.kind === "text") return scrollBoxIntoView(subject, first.box, block, true);
            }
            scroll(laidOut(subject), block);
          };
          // Upstream's scrollIntoViewIfNeeded op: a scroll container that already shows the whole target keeps its offset.
          const scrollIntoViewIfNeeded = () => {
            const subject = drawingLabel(element) ?? element;
            if (subject.getClientRects().length === 0 && view.getComputedStyle(subject).display === "contents") {
              const first = firstRenderedContent(subject);
              if (first?.kind === "text") return scrollBoxIntoView(subject, first.box, "center");
            }
            const target = laidOut(subject);
            if (target.getClientRects().length === 0) return;
            const rect = rectOf(target);
            const native = realm.Element.prototype.scrollIntoViewIfNeeded;
            if (typeof native === "function" && !scrollsSmoothly(target)) {
              native.call(target, true);
              const after = rectOf(target);
              scrolled = rect.left !== after.left || rect.top !== after.top;
              return;
            }
            const horizontal = view.getComputedStyle(target).writingMode.startsWith("horizontal");
            const aligns = (box, within) => {
              const shown = clippedRect(target, box, within, true);
              const across = shown.right > shown.left;
              const down = shown.bottom > shown.top;
              const [block, inline] = horizontal ? [down, across] : [across, down];
              return [block ? "nearest" : "center", inline ? "nearest" : "center"];
            };
            const chain = scrollChain(target);
            const root = doc.scrollingElement;
            const port = (at) => at === undefined || at === root ? null : at;
            const [block, inline] = aligns(rect, port(chain[0]));
            scroll(target, block, rect, inline, "nearest");
            for (const [at, style] of clippingAncestors(target)) {
              if (at === root) break;
              if (!(at instanceof realm.HTMLElement) || at.offsetWidth === 0 || at.offsetHeight === 0) continue;
              const outer = rectOf(at);
              const shown = rectOf(target);
              const scaleX = outer.width / at.offsetWidth;
              const scaleY = outer.height / at.offsetHeight;
              const offset = (overflow, range, low, high, start, size) =>
                /hidden|auto|scroll|overlay/.test(overflow) && range > 0 && (high <= start || low >= start + size) ? (low + high - size) / 2 - start : 0;
              const dx = offset(style.overflowX, at.scrollWidth - at.clientWidth, shown.left, shown.right, outer.left + at.clientLeft * scaleX, at.clientWidth * scaleX);
              const dy = offset(style.overflowY, at.scrollHeight - at.clientHeight, shown.top, shown.bottom, outer.top + at.clientTop * scaleY, at.clientHeight * scaleY);
              if (dx !== 0 || dy !== 0) scrollBy(at, { left: dx / scaleX, top: dy / scaleY, behavior: "instant" });
            }
            const settled = rectOf(target);
            const [outerBlock, outerInline] = aligns(settled);
            const holds = chain.map((at) => {
              const shown = clippedRect(target, settled, port(at), true);
              return {
                x: shown.left <= settled.left && shown.right >= settled.right,
                y: shown.top <= settled.top && shown.bottom >= settled.bottom,
                left: at.scrollLeft,
                top: at.scrollTop,
              };
            });
            scroll(target, outerBlock, rect, outerInline);
            const placed = rectOf(target);
            const extent = () => {
              const shown = clippedRect(target, rectOf(target));
              return { x: Math.max(0, shown.right - shown.left), y: Math.max(0, shown.bottom - shown.top) };
            };
            const shownAt = extent();
            const offsets = chain.map((at) => ({ left: at.scrollLeft, top: at.scrollTop }));
            const restored = chain.findIndex((at, index) => {
              const hold = holds[index];
              return (hold.x && at.scrollLeft !== hold.left) || (hold.y && at.scrollTop !== hold.top);
            });
            if (restored !== -1) {
              chain.forEach((at, index) => {
                const hold = holds[index];
                if (hold.x || hold.y) scrollTo(at, { left: hold.x ? hold.left : at.scrollLeft, top: hold.y ? hold.top : at.scrollTop, behavior: "instant" });
              });
              chain.slice(restored + 1).forEach((at, index) => {
                const hold = holds[restored + 1 + index];
                const now = rectOf(target);
                const div = scrollScale(at, at === root ? null : rectOf(at));
                scrollBy(at, { left: hold.x ? 0 : (now.left - placed.left) / div.x, top: hold.y ? 0 : (now.top - placed.top) / div.y, behavior: "instant" });
              });
              const shown = extent();
              if (shown.x < shownAt.x - 1 || shown.y < shownAt.y - 1) chain.forEach((at, index) => scrollTo(at, { ...offsets[index], behavior: "instant" }));
              const after = rectOf(target);
              scrolled = rect.left !== after.left || rect.top !== after.top;
            }
          };
          const stableBox = async (wait = true) => {
            // A button's content may move inside a still button, as upstream's steady element.
            const steady = matches(element, "input, textarea, select") || element.isContentEditable
              ? element
              : closest(element, "button, [role=button], [role=checkbox], [role=radio]") ?? element;
            const read = () => {
              const ownBox = firstContentArea(element) ?? contentsBox(element);
              if (!isClippedHiddenCheckbox(element)) {
                if (ownBox === null) return null;
                const r = rectOf(steady);
                return { own: ownBox, point: null, left: r.left, top: r.top, width: r.width, height: r.height };
              }
              if (ownBox !== null && ownPointReachable(element, ownBox)) {
                const r = rectOf(element);
                return { own: ownBox, point: null, left: r.left, top: r.top, width: r.width, height: r.height };
              }
              const fallback = labelFallback(element);
              if (fallback !== null) {
                const r = rectOf(fallback.label);
                return { own: null, point: fallback.point, left: r.left, top: r.top, width: r.width, height: r.height };
              }
              if (ownBox === null) return null;
              const r = rectOf(element);
              return { own: ownBox, point: null, left: r.left, top: r.top, width: r.width, height: r.height };
            };
            const initial = read();
            if (initial === null) return { box: null, moving: false };
            const boxOf = (at, moving) => {
              if (at.own !== null) return { box: at.own, moving };
              const aimX = at.point?.x ?? Math.round(at.left + at.width / 2);
              const aimY = at.point?.y ?? Math.round(at.top + at.height / 2);
              return { box: { x: aimX - 0.5, y: aimY - 0.5, width: 1, height: 1 }, moving };
            };
            if (!wait) return boxOf(initial, false);
            const changed = (before, after) =>
              before === null || after === null ||
              before.left !== after.left || before.top !== after.top || before.width !== after.width || before.height !== after.height ||
              steady === element && (
                ((before.width === 0 || before.height === 0) && (
                  before.own?.x !== after.own?.x || before.own?.y !== after.own?.y ||
                  before.own?.width !== after.own?.width || before.own?.height !== after.own?.height
                )) ||
                before.point?.x !== after.point?.x || before.point?.y !== after.point?.y
              );
            await frame();
            let after = read();
            let moving = false;
            if (scrolled || initial.own === null || changed(initial, after) || animated(steady)) {
              const before = after;
              const hadPending = pendingAnimation(steady);
              const rendered = await frame();
              after = read();
              moving = changed(before, after) || (rendered && (hadPending || pendingAnimation(steady)));
            }
            if (after === null) return { box: null, moving: false };
            return boxOf(after, moving);
          };
          const aim = (box, within = { left: 0, top: 0, right: viewWidth(), bottom: viewHeight() }) => {
            const left = Math.max(within.left, box.x);
            const top = Math.max(within.top, box.y);
            const right = Math.min(within.right, box.x + box.width);
            const bottom = Math.min(within.bottom, box.y + box.height);
            if (right <= left || bottom <= top) return { ok: false, reason: "it is outside the viewport", outside: true };
            let centre = { x: left + (right - left) / 2, y: top + (bottom - top) / 2 };
            if (args.at != null) {
              // The caller's point, measured from the padding box as Playwright's `position` is: checked and pressed there.
              const rect = rectOf(element);
              const style = view.getComputedStyle(element);
              centre = {
                x: rect.left + (parseInt(style.borderLeftWidth, 10) || 0) + args.at.x,
                y: rect.top + (parseInt(style.borderTopWidth, 10) || 0) + args.at.y,
              };
            }
            const hit = hitTestFor(element, centre.x, centre.y);
            if (!hit.ok) {
              return {
                ok: false,
                reason: hit.reason,
                covered: true,
                ...(isSvgEl(element) || turnedOf(element) === "turned"
                  ? { turned: { width: viewWidth(), height: viewHeight() } }
                  : {}),
              };
            }
            return { ok: true, point: centre, box: firstContentArea(element) };
          };
          // Upstream's scrollsAlong and wheelAim (node-ops.ts): a point of the element's box a wheel reaches. Only an element that itself
          // scrolls along the swipe's axis, and whose aim is covered by a scroll container inside it, needs them.
          const scrollsAlong = (at, vertical) => {
            const range = vertical ? at.scrollHeight - at.clientHeight : at.scrollWidth - at.clientWidth;
            if (range < 1) return false;
            const style = view.getComputedStyle(at);
            const overflow = vertical ? style.overflowY : style.overflowX;
            return /auto|scroll|overlay/.test(overflow) || (at.localName === "textarea" && overflow !== "hidden" && overflow !== "clip");
          };
          const wheelAim = (aimed, box, vertical) => {
            if (element === doc.scrollingElement || !scrollsAlong(element, vertical)) return aimed;
            const reaches = (x, y) => {
              if (!hitTestFor(element, x, y).ok) return false;
              for (let at = deepAt(x, y); at !== null && at !== element; at = parentOf(at)) {
                if (scrollsAlong(at, vertical)) return false;
              }
              return true;
            };
            if (reaches(aimed.point.x, aimed.point.y)) return aimed;
            const left = Math.max(0, box.x);
            const top = Math.max(0, box.y);
            const right = Math.min(viewWidth(), box.x + box.width);
            const bottom = Math.min(viewHeight(), box.y + box.height);
            const along = (low, high) => {
              const span = high - low;
              const inset = Math.min(2, span / 2);
              return [...[0.5, 0.25, 0.75, 0.05, 0.95].map((share) => low + span * share), low + inset, high - 1 - inset].map(Math.floor);
            };
            const offCentre = (x, y) => Math.hypot((x - (left + right) / 2) / (right - left), (y - (top + bottom) / 2) / (bottom - top));
            const candidates = along(left, right).flatMap((x) => along(top, bottom).map((y) => ({ x, y })))
              .sort((a, b) => offCentre(a.x, a.y) - offCentre(b.x, b.y));
            for (const point of candidates) {
              if (reaches(point.x, point.y)) return { ...aimed, point };
            }
            return aimed;
          };

          const pressGuards = () => {
            const key = Symbol.for("e2e.pressGuards");
            const known = Reflect.get(globalThis, key);
            if (known !== undefined) return known;
            const created = new WeakMap();
            Reflect.set(globalThis, key, created);
            return created;
          };
          const pointerWatches = () => {
            const key = Symbol.for("e2e.pointerWatches");
            const known = Reflect.get(globalThis, key);
            if (known !== undefined) return known;
            const created = new WeakMap();
            Reflect.set(globalThis, key, created);
            return created;
          };
          // Upstream's watchPointer and pointerReached: whether a trusted pointer event reached the element.
          if (op === "watchPointer") {
            if (!element.isConnected) return { ok: false, detached: true };
            pointerWatches().get(element)?.stop();
            const listen = EventTarget.prototype.addEventListener;
            const forget = EventTarget.prototype.removeEventListener;
            const types = ["pointerover", "pointermove"];
            const label = drawingLabel(element);
            const subjects = label === null ? [element] : [element, label];
            const watch = {
              reached: false,
              stop: () => { for (const subject of subjects) for (const type of types) forget.call(subject, type, record, true); },
            };
            const record = (event) => {
              if (!event.isTrusted) return;
              watch.reached = true;
              watch.stop();
            };
            for (const subject of subjects) for (const type of types) listen.call(subject, type, record, true);
            pointerWatches().set(element, watch);
            return { ok: true };
          }
          if (op === "pointerReached") {
            const watch = pointerWatches().get(element);
            watch?.stop();
            pointerWatches().delete(element);
            return { ok: watch?.reached === true, detached: !element.isConnected };
          }
          if (op === "pressGuarded") {
            const guards = pressGuards();
            const guard = guards.get(element);
            guard?.stop();
            guards.delete(element);
            return { ok: guard?.verdict?.ok ?? true, reason: guard?.verdict?.reason ?? "", blocked: guard?.blocked ?? 0 };
          }
          const guardPress = () => {
            // Upstream's guardPress (node-ops.ts): judges the first press event this document gets and keeps a missed press from
            // the app. `blocked` counts only the events at the press point, so another input elsewhere is not counted as this press's.
            const types = ["pointerdown", "mousedown", "pointerup", "mouseup", "click", "auxclick", "dblclick", "contextmenu"];
            const moves = ["pointermove", "mousemove"];
            const listen = EventTarget.prototype.addEventListener;
            const forget = EventTarget.prototype.removeEventListener;
            const readiness = () => {
              const control = closest(labelled(element), "button, input, select, textarea, option, optgroup");
              return control !== null && matches(control, ":disabled") ? { ok: false, reason: "it is disabled" } : checkEnabled(false);
            };
            let enabled = readiness();
            if (args.x != null) {
              // Upstream's checkPressable, in the same call as the guard: a page that re-renders its list on the next frames gets
              // the press before it does.
              const still = checkEnabled(true);
              const under = still.ok ? hitTestFor(element, args.x, args.y) : still;
              if (!under.ok) return under.reason;
            }
            pressGuards().get(element)?.stop();
            const guard = { verdict: undefined, blocked: 0, stop: () => {
              for (const target of [view, element]) for (const type of moves) forget.call(target, type, approach);
              for (const type of types) forget.call(view, type, judge, true);
            } };
            const approach = (event) => {
              if (event.isTrusted && guard.verdict === undefined && element.isConnected) enabled = readiness();
            };
            const judge = (event) => {
              if (!event.isTrusted) return;
              if (guard.verdict === undefined) {
                const ready = element.isConnected ? enabled : { ok: false, reason: "it left the document" };
                guard.verdict = ready.ok && !event.composedPath().includes(element) ? hitTestFor(element, event.clientX, event.clientY) : ready;
              }
              if (guard.verdict.ok) return;
              if (event.type === "pointerdown" || event.type === "pointerup") guard.blocked += 1;
              event.preventDefault();
              event.stopImmediatePropagation();
            };
            for (const target of [view, element]) for (const type of moves) listen.call(target, type, approach);
            for (const type of types) listen.call(view, type, judge, true);
            pressGuards().set(element, guard);
            return "";
          };
          if (op === "guardPress") return guardPress();
          if (op === "visible") return { ok: element.isConnected && visible(element), detached: !element.isConnected };
          if (op === "enabled") return checkEnabled(args.enabled === true);
          if (op === "box") return element.isConnected ? firstContentArea(element) : null;
          if (op === "hitTest") return element.isConnected ? hitTestFor(element, args.x, args.y) : { ok: false, detached: true, reason: "Node is detached from document" };
          if (op === "aimWithin") {
            const box = firstContentArea(element);
            if (box === null) return { ok: false, reason: "it has no box on screen (hidden, or empty)" };
            if (args.pageOnly === true) {
              return aim(box, { left: args.left, top: args.top, right: args.right, bottom: args.bottom });
            }
            return aim(box, {
              left: Math.max(0, args.left),
              top: Math.max(0, args.top),
              right: Math.min(viewWidth(), args.right),
              bottom: Math.min(viewHeight(), args.bottom),
            });
          }
          if (op === "swipeBox") {
            const ready = checkEnabled(false);
            if (!ready.ok) return ready;
            if (args.align) scrollIntoView(args.align);
            else scrollIntoViewIfNeeded();
            const box = firstContentArea(element);
            if (box !== null) {
              const aimed = aim(box);
              return aimed.ok ? wheelAim(aimed, box, args.vertical === true) : aimed;
            }
            return view.getComputedStyle(element).display === "contents"
              ? { ok: false, reason: "it has no box on screen to swipe", final: true }
              : { ok: false, reason: "it has no box on screen to swipe" };
          }
          if (op === "swipeArea") {
            const ready = checkEnabled(false);
            if (!ready.ok) return ready;
            if (args.align) scrollIntoView(args.align);
            const stable = await stableBox();
            if (stable.box === null) return { ok: false, reason: "it has no box on screen to swipe" };
            if (stable.moving) return { ok: false, reason: "it is still moving" };
            const shown = doc.visibilityState === "hidden" ? null : await new Promise((resolve) => {
              const clock = nativeTimers();
              const observer = new IntersectionObserver(([entry]) => {
                clock.clearTimeout(timer);
                observer.disconnect();
                const rect = entry?.isIntersecting === true ? entry.intersectionRect : null;
                resolve(rect !== null && rect.width > 0 && rect.height > 0 ? { x: rect.x, y: rect.y, width: rect.width, height: rect.height } : null);
              });
              const timer = clock.setTimeout(() => {
                observer.disconnect();
                resolve(null);
              }, 100);
              observer.observe(element);
            });
            return shown === null ? { ok: false, reason: "it is outside the viewport" } : { ok: true, box: stable.box, shown };
          }
          if (op === "stableBox") {
            if (!element.isConnected) return { ok: false, detached: true, reason: "Node is detached from document" };
            const still = await stableBox();
            return still.box === null
              ? { ok: false, reason: "it has no box on screen (hidden, or empty)" }
              : still.moving ? { ok: false, reason: "it is still moving" } : { ok: true };
          }
          // probe (actionableTarget)
          const ready = checkEnabled(args.enabled !== false);
          if (!ready.ok) return ready;
          if (args.align) {
            scrollIntoView(args.align);
          } else if (args.scroll !== false) {
            scrollIntoViewIfNeeded();
          }
          const stable = await stableBox(false);
          if (stable.box === null) return { ok: false, reason: "it has no box on screen (hidden, or empty)" };
          const settled = checkEnabled(args.enabled !== false);
          if (!settled.ok) return settled;
          const aimed = aim(stable.box);
          if (aimed.ok && turnedOf(element) === "turned" && drawingLabel(element) === null) {
            return { ...aimed, turned: { width: viewWidth(), height: viewHeight() } };
          }
          // The guard starts in the call that found the point, so no frame passes between the two.
          return aimed.ok && args.guard === true ? { ...aimed, guarded: guardPress() === "" } : aimed;
        }
        """;

    /// <summary>
    /// True when a press on the element at <c>x</c>/<c>y</c> starts an HTML5 drag instead of a pointer drag, upstream's
    /// <c>startsHtmlDrag</c> in <c>web/src/chromium/in-page/node-ops.ts</c>: an element under the point (or above it) is draggable or has
    /// <c>-webkit-user-drag: element</c>, or it holds a selection that is not collapsed. Runs on the drag's source element.
    /// </summary>
    public const string StartsHtmlDrag = $$"""
        (element, args) => {
          {{InheritedZoom}}
          const doc = element.ownerDocument;
          const view = doc.defaultView ?? window;
          const closedRoots = args.closedRootsKey ? globalThis[Symbol.for(args.closedRootsKey)] : undefined;
          const shadowOf = (el) => el.shadowRoot ?? closedRoots?.get(el) ?? null;
          const parentOf = (at) => {
            if (at.assignedSlot !== null) return at.assignedSlot;
            if (at.parentElement !== null) return at.parentElement;
            const parent = at.parentNode;
            return parent !== null && parent.nodeType === 11 && "host" in parent ? parent.host : null;
          };
          const deepAt = (clientX, clientY) => {
            if (typeof doc.elementFromPoint !== "function") return null;
            const scale = inheritedZoom(doc);
            const x = clientX * scale;
            const y = clientY * scale;
            let hit = doc.elementFromPoint(x, y);
            let depth = 0;
            while (hit !== null && depth < 32) {
              depth += 1;
              const shadow = shadowOf(hit);
              if (shadow === null) break;
              // A point over slotted text answers the host itself: the list of elements there goes on into the shadow tree.
              let inner = shadow.elementFromPoint?.(x, y) ?? null;
              if (inner === null || inner === hit) inner = shadow.elementsFromPoint?.(x, y)?.[0] ?? null;
              if (inner === null || inner === hit || inner.getRootNode() !== shadow) break;
              hit = inner;
            }
            return hit;
          };
          const hit = deepAt(args.x, args.y) ?? element;
          for (let at = hit; at !== null; at = parentOf(at)) {
            const drag = view.getComputedStyle(at).getPropertyValue("-webkit-user-drag");
            if (drag === "element" || (drag !== "none" && at.draggable === true)) return true;
          }
          const selection = doc.getSelection();
          return selection !== null && !selection.isCollapsed && selection.containsNode(hit, true);
        }
        """;

    /// <summary>
    /// Watches whether this frame is in a non-cancelled HTML5 drag, so a drag given up after its press can cancel the drag instead of
    /// letting the release drop it, as upstream's intercepted <c>dragData</c> in <c>web/src/chromium/cdp/input.ts</c> tells. Installs
    /// listeners on the frame's window (upstream's Playwright drag manager listens for <c>dragstart</c> the same way): reads active,
    /// stops the watch, or installs a fresh one.
    /// </summary>
    public const string DragWatch = """
        (args) => {
          const op = args.op;
          const key = Symbol.for("e2e.dragWatch");
          const known = Reflect.get(globalThis, key);
          if (op === "active") return known?.active() ?? false;
          if (op === "stop") {
            known?.stop();
            if (known !== undefined) Reflect.set(globalThis, key, undefined);
            return known?.active() ?? false;
          }
          known?.stop();
          const view = window;
          const listen = EventTarget.prototype.addEventListener;
          const forget = EventTarget.prototype.removeEventListener;
          const state = { start: null };
          const onStart = (event) => { if (event.isTrusted) state.start = event; };
          const onEnd = (event) => { if (event.isTrusted) state.start = null; };
          listen.call(view, "dragstart", onStart, true);
          listen.call(view, "dragend", onEnd, true);
          listen.call(view, "drop", onEnd, true);
          Reflect.set(globalThis, key, {
            active: () => state.start !== null && !state.start.defaultPrevented,
            stop: () => {
              forget.call(view, "dragstart", onStart, true);
              forget.call(view, "dragend", onEnd, true);
              forget.call(view, "drop", onEnd, true);
            },
          });
          return true;
        }
        """;

    /// <summary>
    /// Puts (<c>op: "cover"</c>) or removes an invisible layer over the whole frame, so a button released there clicks no element of the
    /// app. .NET-only, for Firefox and WebKit, which have no CDP release off the page (<c>WebEngine.ReleaseGivenUpPressAsync</c>). The
    /// layer is a manual popover, above the page's own layers, and a child of the modal dialog that holds the press, when one does: a
    /// layer outside it would be inert.
    /// </summary>
    public const string ReleaseCover = """
        (args) => {
          const name = "e2e-release-cover";
          const key = Symbol.for("e2e.releaseCover");
          Reflect.get(globalThis, key)?.();
          Reflect.set(globalThis, key, undefined);
          if (args.op !== "cover") return true;
          let pressed = null;
          for (let root = document; root !== null && root !== undefined; root = pressed.shadowRoot) {
            const active = root.querySelectorAll(":active");
            if (active.length === 0) break;
            pressed = active[active.length - 1];
          }
          let host = pressed;
          while (host !== null && !host.matches(":modal")) host = host.parentElement ?? host.getRootNode().host ?? null;
          const modals = document.querySelectorAll(":modal");
          const cover = document.createElement(name);
          // `all` first: a page rule that clips, moves or shrinks popovers or unknown elements must not leave a part uncovered.
          const style = {
            all: "initial",
            position: "fixed", left: "0", top: "0", width: "100vw", height: "100vh", "max-width": "none", "max-height": "none",
            margin: "0", padding: "0", border: "0", opacity: "0", display: "block", visibility: "visible",
            "pointer-events": "auto", "z-index": "2147483647",
          };
          for (const [property, value] of Object.entries(style)) cover.style.setProperty(property, value, "important");
          const parent = host ?? modals[modals.length - 1] ?? document.documentElement;
          // A click on a modal dialog itself is how a page hears its backdrop: the release must not close it.
          const swallow = (event) => {
            if (parent === document.documentElement || event.composedPath()[0] !== parent) return;
            event.preventDefault();
            event.stopImmediatePropagation();
          };
          EventTarget.prototype.addEventListener.call(window, "click", swallow, true);
          Reflect.set(globalThis, key, () => {
            EventTarget.prototype.removeEventListener.call(window, "click", swallow, true);
            cover.remove();
          });
          parent.appendChild(cover);
          if (typeof cover.showPopover === "function") {
            cover.popover = "manual";
            cover.showPopover();
          }
          // A frame with no viewport takes no release. Elsewhere the layer must be what the pointer hits: a modal it is outside of leaves it inert.
          return window.innerWidth <= 0 || window.innerHeight <= 0
            || cover.getRootNode().elementFromPoint(window.innerWidth / 2, window.innerHeight / 2) === cover;
        }
        """;

    /// <summary>
    /// The box of a drag's source or drop target in its own frame, and how much of it is in view, upstream's <c>dragTargetPreview</c> in
    /// <c>web/src/chromium/in-page/node-ops.ts</c>. A <c>display: contents</c> element has no box of its own: its contents' box stands
    /// for it, and its first rendered element, or else its parent, is what the viewport is measured on.
    /// </summary>
    public const string DragTargetPreview = """
        (element) => {
          const view = element.ownerDocument.defaultView ?? window;
          const sized = (rect) => rect.width > 0 && rect.height > 0;
          let rect = [...element.getClientRects()].find(sized);
          let anchor = element;
          if (rect === undefined && view.getComputedStyle(element).display === "contents") {
            const range = element.ownerDocument.createRange();
            range.selectNodeContents(element);
            const contents = range.getBoundingClientRect();
            if (sized(contents)) rect = contents;
            anchor = [...element.querySelectorAll("*")].find((child) => [...child.getClientRects()].some(sized)) ?? element.parentElement ?? element;
          }
          if (rect === undefined) return { box: null, ratio: 0 };
          const box = { x: rect.x, y: rect.y, width: rect.width, height: rect.height };
          if (typeof view.IntersectionObserver !== "function") return { box, ratio: 1 };
          return new Promise((resolve) => {
            const observer = new view.IntersectionObserver((entries) => {
              observer.disconnect();
              resolve({ box, ratio: Math.min(1, entries.at(-1)?.intersectionRatio ?? 0) });
            });
            observer.observe(anchor);
            // The native frame: under Playwright's clock, the page's own would queue a timer in the page's fake clock.
            (view.__pwClock?.builtins ?? view).requestAnimationFrame(() => {});
          });
        }
        """;

    /// <summary>
    /// Reports where a point of an iframe's document lands in the viewport of its parent document, whether the iframe is hit there, whether
    /// it or an ancestor is animating, and can scroll it into view on an alignment. Upstream's <c>FRAME_BOX</c> in <c>web/src/chromium/page.ts</c>.
    /// Runs on the iframe element handle in its parent document.
    /// </summary>
    public const string FramePoint = $$"""
        (el, args) => {
          {{InheritedZoom}}
          const x = args.x;
          const y = args.y;
          const hitTest = args.hitTest === true;
          const scrollAlign = args.align ?? null;
          const closedRoots = args.closedRootsKey ? globalThis[Symbol.for(args.closedRootsKey)] : undefined;
          const paintOnly = new Set([
            "color", "backgroundColor", "background-color", "backgroundPosition", "background-position",
            "backgroundPositionX", "background-position-x", "backgroundPositionY", "background-position-y",
            "backgroundSize", "background-size", "borderColor", "border-color", "borderTopColor", "border-top-color",
            "borderRightColor", "border-right-color", "borderBottomColor", "border-bottom-color", "borderLeftColor",
            "border-left-color", "outlineColor", "outline-color", "boxShadow", "box-shadow", "textShadow", "text-shadow",
            "textDecorationColor", "text-decoration-color", "caretColor", "caret-color", "accentColor", "accent-color",
            "fillOpacity", "fill-opacity", "strokeOpacity", "stroke-opacity", "stopColor", "stop-color", "stopOpacity", "stop-opacity",
          ]);
          const mayAffectGeometry = (animation) => {
            try {
              const effect = animation.effect;
              if (effect === null || effect === undefined || typeof effect.getKeyframes !== "function") return true;
              const keyframes = effect.getKeyframes();
              if (!Array.isArray(keyframes) || keyframes.length === 0) return true;
              let sawProp = false;
              for (const frame of keyframes) {
                if (frame === null || typeof frame !== "object") return true;
                for (const prop of Object.getOwnPropertyNames(frame)) {
                  if (prop === "offset" || prop === "computedOffset" || prop === "easing" || prop === "composite") continue;
                  sawProp = true;
                  if (!paintOnly.has(prop)) return true;
                }
              }
              return !sawProp;
            } catch {
              return true;
            }
          };
          const translationOf = (style, element) => {
            if (!style.translate || style.translate === "none") return undefined;
            const found = [];
            let current = "";
            let depth = 0;
            for (const char of style.translate) {
              if (char === "(") depth += 1;
              else if (char === ")") depth -= 1;
              if (char === " " && depth === 0) {
                found.push(current);
                current = "";
              } else {
                current += char;
              }
            }
            const [tx, ty = "0px", tz = "0px"] = [...found, current];
            const resolve = (value, size) => value.replace(/(-?[0-9.]+)%/g, (_, share) => (parseFloat(share) * size) / 100 + "px");
            return "translate3d(" + resolve(tx, element.offsetWidth ?? 0) + "," + resolve(ty, element.offsetHeight ?? 0) + "," + tz + ")";
          };
          const matrixOf = (style, element) => {
            if (typeof DOMMatrix !== "function") return undefined;
            const parts = [];
            const translation = translationOf(style, element);
            if (translation !== undefined) parts.push(translation);
            if (style.rotate && style.rotate !== "none") {
              const turn = style.rotate.split(" ");
              parts.push(turn.length === 1 ? "rotate(" + turn[0] + ")" : turn.length === 2 ? "rotate" + turn[0].toUpperCase() + "(" + turn[1] + ")" : "rotate3d(" + turn.join(",") + ")");
            }
            if (style.scale && style.scale !== "none") {
              const [sx, sy = sx, sz = "1"] = style.scale.split(" ");
              parts.push("scale3d(" + sx + "," + sy + "," + sz + ")");
            }
            if (style.transform && style.transform !== "none") parts.push(style.transform);
            if (parts.length === 0) return undefined;
            try {
              return new DOMMatrix(parts.join(" "));
            } catch (cause) {
              if (translation === undefined) throw cause;
              return parts.length === 1 ? undefined : new DOMMatrix(parts.slice(1).join(" "));
            }
          };
          const zoomOf = (computed) => {
            const value = parseFloat(computed.zoom);
            return Number.isFinite(value) && value > 0 ? value : 1;
          };
          const above = (element) => element.assignedSlot ?? element.parentElement ?? (element.getRootNode().host ?? null);
          const topSelector = [":modal", ":popover-open", ":fullscreen"].filter((selector) => {
            try {
              Element.prototype.matches.call(el, selector);
              return true;
            } catch {
              return false;
            }
          }).join(", ");
          const onTop = (element) => topSelector !== "" && Element.prototype.matches.call(element, topSelector);
          const drawsTransform = (element, computed) =>
            computed.display !== "contents" && (computed.display !== "inline" || element === el || element instanceof SVGElement);
          const laidAt = (element) => {
            let left = 0;
            let top = 0;
            for (let at = element; at instanceof HTMLElement; at = at.offsetParent) {
              left += at.offsetLeft;
              top += at.offsetTop;
              const parent = at.offsetParent;
              if (parent instanceof HTMLElement) {
                left += parent.clientLeft - parent.scrollLeft;
                top += parent.clientTop - parent.scrollTop;
              }
            }
            return { x: left, y: top };
          };
          const levelOf = (element, computed) => {
            const origin = computed.transformOrigin.split(" ").map((part) => parseFloat(part) || 0);
            const perspective = parseFloat(computed.perspective);
            const perspectiveOrigin = computed.perspectiveOrigin.split(" ").map((part) => parseFloat(part) || 0);
            return { element, matrix: matrixOf(computed, element), origin, perspective: perspective > 0 ? perspective : undefined, perspectiveOrigin };
          };
          const measure = () => {
            const style = getComputedStyle(el);
            const width = el.offsetWidth;
            const height = el.offsetHeight;
            let zoom = zoomOf(style);
            const levels = [levelOf(el, style)];
            const hasGeoAnim = (node) => Element.prototype.getAnimations?.call(node).some((animation) => (animation.pending || animation.playState === "running") && mayAffectGeometry(animation)) ?? false;
            let animated = hasGeoAnim(el);
            let layered = onTop(el);
            for (let at = above(el); at !== null; at = above(at)) {
              const atStyle = getComputedStyle(at);
              zoom *= zoomOf(atStyle);
              if (layered) continue;
              if (!animated && hasGeoAnim(at)) animated = true;
              layered = onTop(at);
              if (!drawsTransform(at, atStyle)) continue;
              const level = levelOf(at, atStyle);
              if (level.matrix !== undefined || level.perspective !== undefined) levels.push(level);
            }
            const offsets = levels.map((level, index) => {
              const next = levels[index + 1];
              if (next === undefined) return { x: 0, y: 0 };
              const inner = laidAt(level.element);
              const outer = laidAt(next.element);
              return { x: inner.x - outer.x, y: inner.y - outer.y };
            });
            const map = (px, py) => {
              let point = { x: px, y: py };
              for (let index = 0; index < levels.length; index += 1) {
                const { element: levelElement, matrix, origin } = levels[index];
                const next = levels[index + 1];
                const offset = offsets[index];
                const deep = next?.perspective !== undefined && next.element === above(levelElement) && typeof DOMMatrix === "function";
                if (matrix === undefined && !deep) {
                  point = { x: point.x + offset.x, y: point.y + offset.y };
                  continue;
                }
                let step = new DOMMatrix();
                if (deep) {
                  const [ox = 0, oy = 0] = next.perspectiveOrigin;
                  step = step.translate(ox, oy).multiply(new DOMMatrix("perspective(" + next.perspective + "px)")).translate(-ox, -oy);
                }
                step = step.translate(offset.x, offset.y);
                if (matrix !== undefined) {
                  step = step
                    .translate(origin[0] ?? 0, origin[1] ?? 0, origin[2] ?? 0)
                    .multiply(matrix)
                    .translate(-(origin[0] ?? 0), -(origin[1] ?? 0), -(origin[2] ?? 0));
                }
                const at = step.transformPoint({ x: point.x, y: point.y, z: 0, w: 1 });
                const w = at.w === 0 ? 1 : at.w;
                point = { x: at.x / w, y: at.y / w };
              }
              return { x: point.x * zoom, y: point.y * zoom };
            };
            const corners = [map(0, 0), map(width, 0), map(0, height), map(width, height)];
            const zero = corners[0];
            const unitX = map(1, 0);
            const unitY = map(0, 1);
            const scaled = [unitX.x - zero.x - 1, unitX.y - zero.y, unitY.x - zero.x, unitY.y - zero.y - 1].some((delta) => Math.abs(delta) > 1e-6);
            const bounds = el.getBoundingClientRect();
            const left = bounds.left - Math.min(...corners.map((corner) => corner.x));
            const top = bounds.top - Math.min(...corners.map((corner) => corner.y));
            const inner = map(el.clientLeft + (parseFloat(style.paddingLeft) || 0) + x, el.clientTop + (parseFloat(style.paddingTop) || 0) + y);
            return {
              point: { x: left + inner.x, y: top + inner.y },
              box: { left: bounds.left, top: bounds.top, width: bounds.width, height: bounds.height },
              animated,
              scaled,
            };
          };
          const checkHit = (point) => {
            if (typeof el.checkVisibility === "function" && !el.checkVisibility({ visibilityProperty: true })) return false;
            const scale = inheritedZoom(document);
            const x = point.x * scale;
            const y = point.y * scale;
            let at = document.elementFromPoint(x, y);
            for (let depth = 0; at !== null && depth < 32; depth += 1) {
              const shadow = at.shadowRoot ?? closedRoots?.get(at);
              const found = shadow?.elementFromPoint(x, y) ?? null;
              if (found === null || found === at) break;
              at = found;
            }
            return at === el;
          };
          let measured = measure();
          if (scrollAlign !== undefined && scrollAlign !== null && !checkHit(measured.point)) {
            el.scrollIntoView({ block: scrollAlign, inline: scrollAlign, behavior: "instant" });
            measured = measure();
            const aim = (size) => scrollAlign === "start" ? Math.min(16, size / 2) : scrollAlign === "end" ? Math.max(size - 16, size / 2) : size / 2;
            const scrolling = document.scrollingElement ?? document.documentElement;
            for (let box = above(el); box !== null; box = above(box)) {
              if (box === scrolling) continue;
              const flow = getComputedStyle(box);
              const scrollsX = flow.overflowX !== "visible" && flow.overflowX !== "clip" && box.scrollWidth > box.clientWidth;
              const scrollsY = flow.overflowY !== "visible" && flow.overflowY !== "clip" && box.scrollHeight > box.clientHeight;
              if (!scrollsX && !scrollsY) continue;
              const rect = box.getBoundingClientRect();
              const boxLeft = rect.left + box.clientLeft;
              const boxTop = rect.top + box.clientTop;
              const outX = scrollsX && (measured.point.x < boxLeft || measured.point.x >= boxLeft + box.clientWidth);
              const outY = scrollsY && (measured.point.y < boxTop || measured.point.y >= boxTop + box.clientHeight);
              if (!outX && !outY) continue;
              box.scrollBy({
                left: outX ? measured.point.x - boxLeft - aim(box.clientWidth) : 0,
                top: outY ? measured.point.y - boxTop - aim(box.clientHeight) : 0,
                behavior: "instant",
              });
              measured = measure();
            }
            const viewW = scrolling?.clientWidth ?? innerWidth;
            const viewH = scrolling?.clientHeight ?? innerHeight;
            const outX = measured.point.x < 0 || measured.point.x >= viewW;
            const outY = measured.point.y < 0 || measured.point.y >= viewH;
            if (outX || outY) {
              window.scrollBy({
                left: outX ? measured.point.x - aim(viewW) : 0,
                top: outY ? measured.point.y - aim(viewH) : 0,
                behavior: "instant",
              });
              measured = measure();
            }
          }
          const { point, box, animated, scaled } = measured;
          return { x: point.x, y: point.y, hit: hitTest ? checkHit(point) : true, box, animated, scaled };
        }
        """;

    // The quads of the element's border box as drawn in its own document, each a flat list of four x/y corner pairs, upstream's
    // `contentQuads` of `web/src/chromium/page.ts`. .NET-only: Playwright exposes no content quads, so this computes them from the
    // computed transforms (translation, rotate, scale, transform and perspective), anchored to the element's bounding rect, as FramePoint.
    public const string ContentQuads = """
        (element) => {
          const width = element.offsetWidth;
          const height = element.offsetHeight;
          if (!(width > 0 && height > 0)) {
            const bounds = element.getBoundingClientRect();
            if (!(bounds.width > 0 && bounds.height > 0)) return [];
            return [[bounds.left, bounds.top, bounds.right, bounds.top, bounds.right, bounds.bottom, bounds.left, bounds.bottom]];
          }
          const translationOf = (style, el) => {
            if (!style.translate || style.translate === "none") return undefined;
            const found = [];
            let current = "";
            let depth = 0;
            for (const char of style.translate) {
              if (char === "(") depth += 1;
              else if (char === ")") depth -= 1;
              if (char === " " && depth === 0) {
                found.push(current);
                current = "";
              } else {
                current += char;
              }
            }
            const [tx, ty = "0px", tz = "0px"] = [...found, current];
            const resolve = (value, size) => value.replace(/(-?[0-9.]+)%/g, (_, share) => (parseFloat(share) * size) / 100 + "px");
            return "translate3d(" + resolve(tx, el.offsetWidth ?? 0) + "," + resolve(ty, el.offsetHeight ?? 0) + "," + tz + ")";
          };
          const matrixOf = (style, el) => {
            if (typeof DOMMatrix !== "function") return undefined;
            const parts = [];
            const translation = translationOf(style, el);
            if (translation !== undefined) parts.push(translation);
            if (style.rotate && style.rotate !== "none") {
              const turn = style.rotate.split(" ");
              parts.push(turn.length === 1 ? "rotate(" + turn[0] + ")" : turn.length === 2 ? "rotate" + turn[0].toUpperCase() + "(" + turn[1] + ")" : "rotate3d(" + turn.join(",") + ")");
            }
            if (style.scale && style.scale !== "none") {
              const [sx, sy = sx, sz = "1"] = style.scale.split(" ");
              parts.push("scale3d(" + sx + "," + sy + "," + sz + ")");
            }
            if (style.transform && style.transform !== "none") parts.push(style.transform);
            if (parts.length === 0) return undefined;
            try {
              return new DOMMatrix(parts.join(" "));
            } catch (cause) {
              if (translation === undefined) throw cause;
              return parts.length === 1 ? undefined : new DOMMatrix(parts.slice(1).join(" "));
            }
          };
          const zoomOf = (computed) => {
            const value = parseFloat(computed.zoom);
            return Number.isFinite(value) && value > 0 ? value : 1;
          };
          const above = (el) => el.assignedSlot ?? el.parentElement ?? (el.getRootNode().host ?? null);
          const drawsTransform = (el, computed) =>
            computed.display !== "contents" && (computed.display !== "inline" || el === element || el instanceof SVGElement);
          const laidAt = (el) => {
            let x = 0;
            let y = 0;
            for (let at = el; at instanceof HTMLElement; at = at.offsetParent) {
              x += at.offsetLeft;
              y += at.offsetTop;
              const parent = at.offsetParent;
              if (parent instanceof HTMLElement) {
                x += parent.clientLeft - parent.scrollLeft;
                y += parent.clientTop - parent.scrollTop;
              }
            }
            return { x, y };
          };
          const levelOf = (el, computed) => {
            const origin = computed.transformOrigin.split(" ").map((part) => parseFloat(part) || 0);
            const perspective = parseFloat(computed.perspective);
            const perspectiveOrigin = computed.perspectiveOrigin.split(" ").map((part) => parseFloat(part) || 0);
            return { element: el, matrix: matrixOf(computed, el), origin, perspective: perspective > 0 ? perspective : undefined, perspectiveOrigin };
          };
          const style = getComputedStyle(element);
          let zoom = zoomOf(style);
          const levels = [levelOf(element, style)];
          for (let at = above(element); at !== null; at = above(at)) {
            const atStyle = getComputedStyle(at);
            zoom *= zoomOf(atStyle);
            if (!drawsTransform(at, atStyle)) continue;
            const level = levelOf(at, atStyle);
            if (level.matrix !== undefined || level.perspective !== undefined) levels.push(level);
          }
          const offsets = levels.map((level, index) => {
            const next = levels[index + 1];
            if (next === undefined) return { x: 0, y: 0 };
            const inner = laidAt(level.element);
            const outer = laidAt(next.element);
            return { x: inner.x - outer.x, y: inner.y - outer.y };
          });
          const map = (px, py) => {
            let mapped = { x: px, y: py };
            for (let index = 0; index < levels.length; index += 1) {
              const { element: levelElement, matrix, origin } = levels[index];
              const next = levels[index + 1];
              const offset = offsets[index];
              const deep = next?.perspective !== undefined && next.element === above(levelElement) && typeof DOMMatrix === "function";
              if (matrix === undefined && !deep) {
                mapped = { x: mapped.x + offset.x, y: mapped.y + offset.y };
                continue;
              }
              let step = new DOMMatrix();
              if (deep) {
                const [ox = 0, oy = 0] = next.perspectiveOrigin;
                step = step.translate(ox, oy).multiply(new DOMMatrix("perspective(" + next.perspective + "px)")).translate(-ox, -oy);
              }
              step = step.translate(offset.x, offset.y);
              if (matrix !== undefined) {
                step = step
                  .translate(origin[0] ?? 0, origin[1] ?? 0, origin[2] ?? 0)
                  .multiply(matrix)
                  .translate(-(origin[0] ?? 0), -(origin[1] ?? 0), -(origin[2] ?? 0));
              }
              const at = step.transformPoint({ x: mapped.x, y: mapped.y, z: 0, w: 1 });
              const w = at.w === 0 ? 1 : at.w;
              mapped = { x: at.x / w, y: at.y / w };
            }
            return { x: mapped.x * zoom, y: mapped.y * zoom };
          };
          const corners = [map(0, 0), map(width, 0), map(width, height), map(0, height)];
          const bounds = element.getBoundingClientRect();
          const left = bounds.left - Math.min(...corners.map((corner) => corner.x));
          const top = bounds.top - Math.min(...corners.map((corner) => corner.y));
          return [corners.flatMap((corner) => [left + corner.x, top + corner.y])];
        }
        """;

    // The state of a check or uncheck's control (upstream's checkedState, actions.ts): "detached" once it left the DOM, "uncheckable" when it is no
    // checkbox, switch, or radio, else its checked state and which kind of radio it is, if any. A native radio can be selected but never cleared
    // by a click. An ARIA radio is clicked like any control, as Playwright does: its script decides what a click does. A custom control reads
    // its own aria-checked, never the native box of its label.
    public const string CheckedState = """
        (control) => {
          if (!control.isConnected) return "detached";
          const type = control instanceof HTMLInputElement ? Reflect.get(HTMLInputElement.prototype, "type", control) : undefined;
          if (type === "checkbox" || type === "radio") {
            return { checked: Reflect.get(HTMLInputElement.prototype, "checked", control) === true, radio: type === "radio" ? "native" : null };
          }
          const attr = (element, name) => Element.prototype.getAttribute.call(element, name);
          const role = (attr(control, "role") ?? "").trim().split(/\s+/).map((token) => token.toLowerCase()).find((token) =>
            ["checkbox", "menuitemcheckbox", "menuitemradio", "option", "radio", "switch", "treeitem"].includes(token)) ??
            (control instanceof HTMLOptionElement ? "option" : "");
          if (role === "") return "uncheckable";
          const aria = (attr(control, "aria-checked") ?? "").toLowerCase();
          const radio = role === "radio" ? "aria" : null;
          // A role that states neither leaves the state to the accessibility tree, which knows one set through ElementInternals.
          return { checked: aria === "true", radio, unstated: !["true", "false", "mixed"].includes(aria) };
        }
        """;

    // The control a check or uncheck acts on (upstream's checkControl, actions.ts): the node itself for a form control, else its nearest button or
    // checkbox-like ancestor, else the control of its label.
    public const string CheckControl = """
        (node) => {
          const matches = (element, selector) => Element.prototype.matches.call(element, selector);
          const attr = (element, name) => Element.prototype.getAttribute.call(element, name);
          const closest = (element, selector) => Element.prototype.closest.call(element, selector);
          const role = (element) =>
            (attr(element, "role") ?? "").trim().split(/\s+/).map((token) => token.toLowerCase()).find((token) =>
              ["button", "checkbox", "link", "radio", "switch"].includes(token)) ?? "";
          const editable = (element) => element instanceof HTMLElement && element.isContentEditable;
          const parentGetter = Object.getOwnPropertyDescriptor(Node.prototype, "parentElement")?.get;
          const parentOf = (element) => (parentGetter === undefined ? element.parentElement : parentGetter.call(element));
          let control = node;
          if (!matches(control, "input, textarea, select") && !editable(control)) {
            for (let at = control; at !== null; at = parentOf(at)) {
              if (matches(at, "button") || ["button", "checkbox", "radio"].includes(role(at))) {
                control = at;
                break;
              }
            }
          }
          if (matches(control, "a, input, textarea, button, select, option, optgroup") || editable(control)) return control;
          if (["link", "button", "checkbox", "radio"].includes(role(control))) return control;
          const label = closest(control, "label");
          return label instanceof HTMLLabelElement ? (label.control ?? control) : control;
        }
        """;

    // Reports the state a native checkbox or radio ends in, before its page closes (upstream's reportChecked, node-ops.ts). Returns null for
    // any other control. The entry's promise resolves with the box's checked state, or null at `ms` or when stopped. Only the change of a
    // trusted click that reached the box while its page was open counts, and the box is read after the app's own change listeners: the
    // report listener moves behind them as the event arrives, so an app that reverts the box is seen. The timers are the ones the page's
    // clock keeps.
    public const string WatchChange = """
        (control, ms) => {
          if (!(control instanceof HTMLInputElement)) return null;
          const input = control;
          const root = input.getRootNode();
          const last = root instanceof ShadowRoot ? root : window;
          const timers = window.__pwClock?.builtins ?? window;
          let resolve = () => undefined;
          const promise = new Promise((r) => {
            resolve = r;
          });
          let landedOpen = false;
          let timer;
          const done = (state) => {
            timers.clearTimeout(timer);
            window.removeEventListener("click", clicked, true);
            input.removeEventListener("click", clicked, true);
            last.removeEventListener("change", arriving, true);
            last.removeEventListener("change", changed);
            resolve(state);
          };
          const clicked = (event) => {
            if (event.composedPath().includes(input)) landedOpen = event.isTrusted && !window.closed;
          };
          const changed = (event) => {
            if (!landedOpen || !event.isTrusted || event.target !== input) return;
            done(Reflect.get(HTMLInputElement.prototype, "checked", input) === true);
          };
          const arriving = (event) => {
            if (!event.isTrusted || event.target !== input) return;
            last.removeEventListener("change", changed);
            last.addEventListener("change", changed);
          };
          window.addEventListener("click", clicked, true);
          input.addEventListener("click", clicked, true);
          last.addEventListener("change", arriving, true);
          timer = timers.setTimeout(() => done(null), Math.min(Math.max(1, ms), 2 ** 31 - 1));
          return { promise, stop: () => done(null) };
        }
        """;

    // The caret half of upstream's focus (node-ops.ts) that runs before it: a text field or textarea that does not hold focus gets its caret
    // at the end, so typing appends and a focus handler that selects the content still wins. Answers whether it held focus already.
    public const string CaretToEndBeforeFocus = """
        (target) => {
          const root = Node.prototype.getRootNode.call(target);
          if ((root instanceof Document || root instanceof ShadowRoot) && root.activeElement === target) return true;
          if ((target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement) && target.selectionStart !== null) {
            const end = target.value.length;
            if (target.selectionStart !== end || target.selectionEnd !== end) target.setSelectionRange(end, end);
          }
          return false;
        }
        """;

    // The half that runs after it: a contenteditable element that took focus gets its caret after its last editable content, unless the app
    // selected some of it.
    public const string CaretToEndAfterFocus = """
        (target) => {
          const root = Node.prototype.getRootNode.call(target);
          if (!(root instanceof Document || root instanceof ShadowRoot) || root.activeElement !== target) return;
          if (!(target instanceof HTMLElement && target.isContentEditable) || target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement) return;
          const doc = target.ownerDocument;
          const selection = doc.getSelection();
          const anchor = selection?.anchorNode ?? null;
          if (selection === null || (!selection.isCollapsed && anchor !== null && target.contains(anchor))) return;
          const walker = doc.createTreeWalker(target, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
            acceptNode: (at) => {
              if (at.parentElement?.isContentEditable !== true) return NodeFilter.FILTER_REJECT;
              if (at.nodeType === Node.TEXT_NODE) return /\S/.test(at.data) ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
              return at.tagName === "BR" || !at.isContentEditable ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
            },
          });
          let last = null;
          for (let at = walker.nextNode(); at !== null; at = walker.nextNode()) last = at;
          const parent = last?.parentNode ?? null;
          if (last === null || parent === null) {
            selection.selectAllChildren(target);
            selection.collapseToEnd();
          } else if (last.nodeType === Node.TEXT_NODE) {
            selection.collapse(last, last.data.length);
          } else {
            const index = [...parent.childNodes].indexOf(last);
            selection.collapse(parent, last.tagName === "BR" ? index : index + 1);
          }
        }
        """;

    // Upstream's replacedTags and contentArea (node-ops.ts): the first piece of an inline element's own content that `keep` takes. Needs
    // `view`, `shadowOf` and `firstArea` in scope.
    private const string ContentArea = """
          const replacedTags = new Set(['img', 'video', 'audio', 'canvas', 'iframe', 'embed', 'object', 'input', 'textarea', 'select', 'button', 'meter', 'progress']);
          const contentArea = (el, keep) => {
            const own = () => firstArea(Array.from(el.getClientRects()).filter(keep));
            if (!(el instanceof realm.HTMLElement) || replacedTags.has(el.tagName.toLowerCase()) || view.getComputedStyle(el).display !== 'inline') return own();
            const visit = (container) => {
              const assigned = container instanceof realm.HTMLSlotElement ? container.assignedNodes() : [];
              const nodes = assigned.length > 0 ? assigned : Array.from(Reflect.get(realm.Node.prototype, 'childNodes', container));
              for (const child of nodes) {
                if (child.nodeType === 3) {
                  const parent = child.assignedSlot ?? child.parentElement;
                  if (parent !== null && view.getComputedStyle(parent).visibility !== 'visible') continue;
                  const range = el.ownerDocument.createRange();
                  range.selectNode(child);
                  const box = firstArea(Array.from(range.getClientRects()).filter(keep));
                  if (box !== null) return box;
                  continue;
                }
                if (!(child instanceof realm.Element)) continue;
                const style = view.getComputedStyle(child);
                if (style.display === 'none' || style.float !== 'none' || style.position === 'absolute' || style.position === 'fixed') continue;
                const box = style.display === 'contents' || style.visibility !== 'visible' ? visit(shadowOf(child) ?? child) : contentArea(child, keep);
                if (box !== null) return box;
              }
              return null;
            };
            return visit(shadowOf(el) ?? el) ?? own();
          };
        """;

    // The point inside the first piece of the element's own content that is in the viewport, relative to its padding box, or null. Runs in
    // the page (upstream's firstContentArea and firstArea of box(), node-ops.ts): a label whose first content is its checkbox is clicked
    // there, not on a link it ends with or on a floated or hidden leading child.
    public const string FirstContentPoint = $$"""
        (element) => {
          const view = element.ownerDocument.defaultView;
          // The frame's constructors, as kept before its page could replace them (window.Element = 1). .NET-only, see OwnBuiltins.
          const realm = view.{{OwnBuiltins.KeptKey}} ?? view;
          const shadowOf = (el) => el.shadowRoot;
          const ownStyle = view.getComputedStyle(element);
          if (ownStyle.display !== 'inline') return null;
          for (let at = element; at !== null; at = at.parentElement) {
            const style = at === element ? ownStyle : view.getComputedStyle(at);
            if (style.transform !== 'none') return null;
          }
          const firstArea = (rects) => {
            for (const rect of rects) {
              if (rect.width > 0 && rect.height > 0) return { x: rect.x, y: rect.y, width: rect.width, height: rect.height };
            }
            return null;
          };
        {{ContentArea}}
          const width = view.innerWidth;
          const height = view.innerHeight;
          const visible = contentArea(element, (rect) => rect.x < width && rect.y < height && rect.x + rect.width > 0 && rect.y + rect.height > 0);
          const area = visible === null
            ? contentArea(element, () => true)
            : (() => {
                const left = Math.max(0, visible.x);
                const top = Math.max(0, visible.y);
                const right = Math.min(width, visible.x + visible.width);
                const bottom = Math.min(height, visible.y + visible.height);
                return { x: left, y: top, width: Math.max(0, right - left), height: Math.max(0, bottom - top) };
              })();
          if (area === null) return null;
          const outer = element.getBoundingClientRect();
          const borderLeft = Number.parseInt(ownStyle.borderLeftWidth || '', 10) || 0;
          const borderTop = Number.parseInt(ownStyle.borderTopWidth || '', 10) || 0;
          return { x: area.x + area.width / 2 - outer.x - borderLeft, y: area.y + area.height / 2 - outer.y - borderTop };
        }
        """;

    // Whether the node is a part inside a contenteditable editing host, not the host itself (upstream's `whole` in fill, negated).
    public const string IsEditorPart = """
        (target) => {
          if (!(target instanceof HTMLElement && target.isContentEditable) || target.matches("input, textarea, select")) return false;
          const root = target.ownerDocument.documentElement;
          return target.parentElement?.isContentEditable === true && target.parentElement !== root;
        }
        """;

    // Focuses a contenteditable editing host, then the target, and answers whether the input stays with the host: focus on an
    // editable element of the same host counts, a non-editable control or a field, frame or shadow host does not (upstream's
    // editingHost, focusInHost and takesOwnInput in node-ops.ts). An element that is not ready is left to the fill, which waits
    // for it, and so is a display: contents host, which takes no focus, and a host that gets no focus event.
    public const string FocusInHost = """
        async (target) => {
          const editable = (el) => el instanceof HTMLElement && el.isContentEditable;
          const editingHost = (el) => {
            let host = el;
            const root = el.ownerDocument.documentElement;
            for (let parent = host.parentElement; parent?.isContentEditable === true && parent !== root; parent = host.parentElement) host = parent;
            return host;
          };
          if (!editable(target) || target.matches("input, textarea, select")) return true;
          if (!target.checkVisibility({ visibilityProperty: true })) return true;
          // A shadow host's inert, disabled or read-only state covers what it holds, which closest() does not reach.
          for (let at = target; at !== null; at = at.assignedSlot ?? at.parentElement ?? at.getRootNode().host ?? null) {
            if (at.matches('[inert], [aria-disabled="true" i], [aria-readonly="true" i]')) return true;
          }
          const host = editingHost(target);
          if (getComputedStyle(host).display === "contents") return true;
          let took = false;
          const onFocus = () => { took = true; };
          host.addEventListener("focus", onFocus, { once: true });
          HTMLElement.prototype.focus.call(host);
          if (target !== host) HTMLElement.prototype.focus.call(target);
          host.removeEventListener("focus", onFocus);
          // A focus handler may move focus a few microtasks later.
          for (let turn = 0; turn < 5; turn++) await null;
          if (!took || !host.isConnected) return true;
          const active = host.getRootNode().activeElement;
          if (active === host) return true;
          const roots = globalThis[Symbol.for("e2e.closedShadowRoots")];
          if (active === null || !editable(active) || active.matches("input, textarea, iframe, frame, webview")) return false;
          if ((active.shadowRoot ?? roots?.get(active))?.activeElement) return false;
          return editingHost(active) === host;
        }
        """;

    // Watches whether the app replaces the element as it takes focus, before any input is committed: the focus listener runs after the
    // page's own and a focusin on a focused replacement catches a microtask upgrade. Pair with StopFocusWatch. .NET-only.
    public const string StartFocusWatch = """
        (el, token) => {
          const stopKey = Symbol.for("e2e.focusWatchStop:" + token);
          const replacedKey = Symbol.for("e2e.focusReplaced:" + token);
          const doc = el.ownerDocument;
          const root = el.getRootNode();
          const roots = globalThis[Symbol.for("e2e.closedShadowRoots")];
          const activeOf = () => {
            let active = root?.activeElement ?? doc?.activeElement ?? null;
            while (active !== null && active !== undefined) {
              const leaf = (active.shadowRoot ?? roots?.get(active))?.activeElement;
              if (leaf === null || leaf === undefined) break;
              active = leaf;
            }
            return active;
          };
          const stop = () => {
            el.removeEventListener("focus", check);
            doc?.removeEventListener("focusin", check, true);
            root?.removeEventListener("input", stopOnOwnInput, true);
            root?.removeEventListener("keydown", stopOnOwnInput, true);
          };
          const stopOnOwnInput = (event) => {
            const path = event.composedPath ? event.composedPath() : [event.target];
            if (path.includes(el)) stop();
          };
          const check = () => {
            if (el.isConnected) return;
            const active = activeOf();
            if (active !== null && active !== undefined && active !== doc.body) {
              el[replacedKey] = true;
              stop();
            }
          };
          el.addEventListener("focus", check);
          doc?.addEventListener("focusin", check, true);
          root?.addEventListener("input", stopOnOwnInput, true);
          root?.addEventListener("keydown", stopOnOwnInput, true);
          el[stopKey] = stop;
          return true;
        }
        """;

    /// <summary>Stops <see cref="StartFocusWatch"/> and answers whether it saw the element replaced as focus arrived. .NET-only.</summary>
    public const string StopFocusWatch = """
        (el, token) => {
          const stopKey = Symbol.for("e2e.focusWatchStop:" + token);
          const replacedKey = Symbol.for("e2e.focusReplaced:" + token);
          if (typeof el[stopKey] === "function") el[stopKey]();
          delete el[stopKey];
          const replaced = el[replacedKey] === true;
          delete el[replacedKey];
          return replaced;
        }
        """;

    // Runs in the page (upstream's pickStandIn, actions.ts). A component library (Element Plus) hides a native checkbox or radio under its
    // label's styled spans with z-index: -1, or gives it no box at all, so Playwright refuses the input itself though a user's click there
    // reaches it through the label. Returns that label, or null to click the control itself. The choice reads the control and its labels
    // only, past anything else on top (a loading mask, a modal): Playwright's checks on the label wait that out, or fail on it. Throws the
    // argument, UNRENDERED, while none of them is rendered (a dialog not open yet), since nothing tells the two apart then.
    public const string PickStandIn = $$"""
        (node, unrendered) => {
          {{InheritedZoom}}
          const type = node instanceof HTMLInputElement ? Reflect.get(HTMLInputElement.prototype, "type", node) : undefined;
          if (!(node instanceof HTMLInputElement) || (type !== "checkbox" && type !== "radio") || node.matches(":disabled")) {
            return null;
          }
          const labels = [...(node.labels ?? [])];
          const root = node.getRootNode();
          if (labels.length === 0 || (!(root instanceof Document) && !(root instanceof ShadowRoot))) return null;
          const INTERACTIVE = 'a,button,input,select,textarea,summary,[contenteditable],[role="button"],[role="link"]';
          const hasBox = ({ width, height }) => width > 0 && height > 0;
          const centre = ({ left, top, width, height }) => [left + width / 2, top + height / 2];
          const topmost = (x, y) => root.elementsFromPoint(x, y).find((hit) => hit === node || labels.some((label) => label.contains(hit)));
          const pressesInteractive = (label, hit) => label.contains(hit?.closest(INTERACTIVE) ?? null);
          const pointKey = Symbol.for("e2e.standInPoint");
          for (const label of labels) delete label[pointKey];
          const doc = node.ownerDocument;
          const view = doc.defaultView;
          const parentOf = (at) => at.assignedSlot ?? at.parentElement ?? (at.parentNode instanceof ShadowRoot ? at.parentNode.host : null);
          const deepAt = (clientX, clientY) => {
            if (typeof doc.elementFromPoint !== "function") return null;
            const scale = inheritedZoom(doc);
            const x = clientX * scale;
            const y = clientY * scale;
            let hit = doc.elementFromPoint(x, y);
            let depth = 0;
            while (hit !== null && depth < 32) {
              depth += 1;
              const shadow = hit.shadowRoot;
              if (shadow === null) break;
              // A point over slotted text answers the host itself: the list of elements there goes on into the shadow tree.
              let inner = shadow.elementFromPoint?.(x, y) ?? null;
              if (inner === null || inner === hit) inner = shadow.elementsFromPoint?.(x, y)?.[0] ?? null;
              if (inner === null || inner === hit || inner.getRootNode() !== shadow) break;
              hit = inner;
            }
            return hit;
          };
          const hitTestFor = (x, y) => {
            const hit = deepAt(x, y);
            if (hit === null) return false;
            const control = node.matches("input, textarea, select") ? node : (node.closest("button, [role=button], a, [role=link]") ?? node);
            for (let at = hit; at !== null; at = parentOf(at)) if (at === node || at === control) return true;
            for (let at = hit; at !== null; at = parentOf(at)) {
              if (at instanceof HTMLLabelElement) {
                if (at.control === node) return true;
                break;
              }
              let interactive = false;
              try { interactive = at.matches(INTERACTIVE); } catch {}
              if (interactive) break;
            }
            return false;
          };
          const isClippedHiddenCheckbox = () => {
            const own = node.getBoundingClientRect();
            if (own.width <= 0 || own.height <= 0) return true;
            const style = view.getComputedStyle(node);
            return (
              style.clip === "rect(0px, 0px, 0px, 0px)" ||
              style.clip === "rect(0px 0px 0px 0px)" ||
              /^inset\(\s*(?:50%|100%)\s*\)$/.test(style.clipPath ?? "") ||
              (own.width <= 1 && own.height <= 1 && (style.overflow === "hidden" || style.overflow === "clip" || style.overflowX === "hidden" || style.overflowX === "clip"))
            );
          };
          const visibleLabels = () => {
            const found = [];
            for (const label of labels) {
              if (!label.checkVisibility({ visibilityProperty: true })) continue;
              const box = label.getBoundingClientRect();
              if (box.width > 0 && box.height > 0) found.push(label);
            }
            return found;
          };
          const verifiedLabelPoint = (label) => {
            if (typeof doc.elementFromPoint !== "function") return null;
            const r = label.getBoundingClientRect();
            const left = Math.max(0, r.left);
            const top = Math.max(0, r.top);
            const right = Math.min(view.innerWidth, r.right);
            const bottom = Math.min(view.innerHeight, r.bottom);
            if (right <= left || bottom <= top) return null;
            const width = right - left;
            const height = bottom - top;
            const clampX = (value) => Math.min(Math.floor(right - 0.001), Math.max(Math.ceil(left), Math.round(value)));
            const clampY = (value) => Math.min(Math.floor(bottom - 0.001), Math.max(Math.ceil(top), Math.round(value)));
            const cx = clampX(left + width / 2);
            const cy = clampY(top + height / 2);
            const candidates = [
              [cx, cy],
              [clampX(left + width * 0.25), cy],
              [clampX(left + width * 0.75), cy],
              [clampX(left + 2), cy],
              [clampX(right - 2), cy],
              [cx, clampY(top + 2)],
              [cx, clampY(bottom - 2)],
            ];
            const seen = new Set();
            for (const [x, y] of candidates) {
              const key = `${x},${y}`;
              if (seen.has(key)) continue;
              seen.add(key);
              if (hitTestFor(x, y)) return { x, y };
            }
            return null;
          };
          const labelFallback = () => {
            const shown = visibleLabels();
            if (shown.length === 0) return null;
            for (const label of shown) {
              const point = verifiedLabelPoint(label);
              if (point !== null) return { label, point };
            }
            return { label: shown[0], point: null };
          };
          node.scrollIntoView({ block: "nearest", inline: "nearest" });
          const box = node.getBoundingClientRect();
          if (!hasBox(box)) {
            const shown = labels.filter((label) => hasBox(label.getBoundingClientRect()) && label.checkVisibility({ visibilityProperty: true }));
            if (shown.length === 0) throw new Error(unrendered);
            return (
              shown.find((label) => {
                label.scrollIntoView({ block: "nearest", inline: "nearest" });
                return !pressesInteractive(label, topmost(...centre(label.getBoundingClientRect())));
              }) ?? null
            );
          }
          const [x, y] = centre(box);
          const hit = topmost(x, y);
          if (hit === undefined) {
            if (!isClippedHiddenCheckbox()) throw new Error(unrendered);
            const fallback = labelFallback();
            if (fallback === null) throw new Error(unrendered);
            fallback.label[pointKey] = fallback.point;
            return fallback.label;
          }
          const label = labels.find((own) => own.contains(hit));
          if (label === undefined || pressesInteractive(label, hit)) return null;
          const outer = label.getBoundingClientRect();
          return x >= outer.left && x <= outer.right && y >= outer.top && y <= outer.bottom ? label : null;
        }
        """;

    // Runs in the page (upstream's controlPoint): where a click on the label lands, the centre of its control relative to the label, or
    // null for a control with no box, which takes the label's centre. For a clipped checkbox its label draws (upstream's labelFallback),
    // PickStandIn leaves the verified point of the label, or null for the label's centre.
    public const string ControlPoint = """
        (label) => {
          const pointKey = Symbol.for("e2e.standInPoint");
          const fallback = label[pointKey];
          if (fallback !== undefined) {
            delete label[pointKey];
            if (fallback === null) return null;
            const outer = label.getBoundingClientRect();
            return { x: fallback.x - outer.left, y: fallback.y - outer.top };
          }
          const box = label.control?.getBoundingClientRect();
          if (box === undefined || box.width === 0 || box.height === 0) return null;
          const outer = label.getBoundingClientRect();
          return { x: box.left + box.width / 2 - outer.left, y: box.top + box.height / 2 - outer.top };
        }
        """;

    // The border width Playwright's injected <c>getElementBorderWidth</c> reads, in whole CSS pixels: how far the padding box sits inside the
    // border box a click position is measured from.
    public const string BorderWidth = """
        (node) => {
          if (node.nodeType !== 1 || !node.ownerDocument || !node.ownerDocument.defaultView) return { left: 0, top: 0 };
          const style = node.ownerDocument.defaultView.getComputedStyle(node);
          return { left: parseInt(style.borderLeftWidth || "", 10) || 0, top: parseInt(style.borderTopWidth || "", 10) || 0 };
        }
        """;

    // Whether an element is a file input, or labels one, so setInputFiles can take it directly (upstream's isFileInput).
    public const string IsFileInput = """
        (node) => {
          const control = node instanceof HTMLInputElement ? node : node.closest("label")?.control;
          return control instanceof HTMLInputElement && control.type === "file";
        }
        """;

    // Why an upload cannot set the file input yet, or null: upstream's shared checkFileInput (node-ops.ts).
    public static readonly string FileInputBlocked = $$"""
        (node) => {
          const checked = ({{NodeOps.NodeOp}})(node, "{{NodeOps.CheckFileInput}}", []);
          return checked.ok ? null : checked.reason;
        }
        """;

    // Whether the node is a part of the focused editor that cannot take focus itself: upstream's focus op leaves focus on the editor
    // for one (node-ops.ts), where Playwright's focus blurs it. A node that takes focus, such as a button, gets it here.
    public const string IsPartOfFocusedEditor = """
        (node) => {
          if (!node.isContentEditable) return false;
          let host = node;
          while (host.parentElement?.isContentEditable === true) host = host.parentElement;
          if (host === node || host.getRootNode().activeElement !== host) return false;
          node.focus();
          return host.getRootNode().activeElement === host;
        }
        """;

    // The file input an upload sets: the node itself, else the control of the label around it.
    public const string FileInputOf = """
        (node) => node instanceof HTMLInputElement ? node : (node.closest("label")?.control ?? null)
        """;

    // What a file input takes (upstream's fileInputKind, node-ops.ts).
    public const string FileInputKind = """
        (input) => ({ directory: input.webkitdirectory === true, multiple: input.multiple === true })
        """;

    // Empties a file input and fires what a picker fires (upstream's clearFiles and fileInput, node-ops.ts). An input behind a
    // file chooser need not be in the document: inDocument false takes it detached.
    public const string ClearFiles = """
        (input, inDocument) => {
          const fileInput = () => {
            if (inDocument !== false && !input.isConnected) throw new Error("Node is detached: it is no longer in the document");
            if (input instanceof HTMLInputElement && input.type === "file") return;
            const description = input instanceof HTMLInputElement ? `a ${input.type} input` : `a <${input.localName}>`;
            throw new Error(`the input no longer takes files: it is ${description}`);
          };
          fileInput();
          input.files = new DataTransfer().files;
          input.dispatchEvent(new Event("input", { bubbles: true, composed: true }));
          input.dispatchEvent(new Event("change", { bubbles: true }));
        }
        """;

    // Sets a file input to files carried as contents, then fires what a picker fires unless the caller stamps relative paths
    // first (upstream's setFiles, node-ops.ts). With fireEvents false it answers the files' metadata for SET_RELATIVE_PATHS and
    // leaves the pending selection for FireInputEvents.
    public const string SetFiles = """
        (input, { files, fireEvents = true, inDocument = true }) => {
          const fileInput = () => {
            if (inDocument !== false && !input.isConnected) throw new Error("Node is detached: it is no longer in the document");
            if (input instanceof HTMLInputElement && input.type === "file") return;
            const description = input instanceof HTMLInputElement ? `a ${input.type} input` : `a <${input.localName}>`;
            throw new Error(`the input no longer takes files: it is ${description}`);
          };
          fileInput();
          if (files.length > 1 && !input.multiple && !input.webkitdirectory) throw new Error("Non-multiple file input can only accept single file");
          const weakMap = (name) => {
            const key = Symbol.for(name);
            const known = globalThis[key];
            if (known !== undefined) return known;
            const created = new WeakMap();
            globalThis[key] = created;
            return created;
          };
          const pendingUploads = () => weakMap("e2e.pendingUploadFiles");
          const retainedUploads = () => weakMap("e2e.retainedUploadFiles");
          const transfer = new DataTransfer();
          const attached = [];
          const stamped = [];
          for (const file of files) {
            const bytes = Uint8Array.from(atob(file.base64), (character) => character.charCodeAt(0));
            const entry = new File([bytes], file.name, {
              type: file.mimeType,
              ...(file.lastModified == null ? {} : { lastModified: file.lastModified }),
            });
            if (fireEvents && file.relativePath != null) {
              Object.defineProperty(entry, "webkitRelativePath", { value: file.relativePath, enumerable: true, configurable: true });
              stamped.push(entry);
            }
            transfer.items.add(entry);
            attached.push({ name: entry.name, size: entry.size, type: entry.type, lastModified: entry.lastModified, relativePath: file.relativePath ?? "" });
          }
          const selection = transfer.files;
          input.files = selection;
          if (!fireEvents) {
            pendingUploads().set(input, { files: selection, length: selection.length });
            return attached;
          }
          if (stamped.length > 0) retainedUploads().set(selection, stamped).set(input, selection);
          input.dispatchEvent(new Event("input", { bubbles: true, composed: true }));
          input.dispatchEvent(new Event("change", { bubbles: true }));
          return undefined;
        }
        """;

    // Fires what a picker fires for a selection SetFiles left pending, answering false when the input changed since (upstream's
    // fireInputEvents, node-ops.ts).
    public const string FireInputEvents = """
        (input, inDocument) => {
          const key = Symbol.for("e2e.pendingUploadFiles");
          const pending = globalThis[key];
          try {
            if (inDocument !== false && !input.isConnected) throw new Error("Node is detached before action: it is no longer in the document");
            const expected = pending?.get(input);
            if (expected === undefined || input.files !== expected.files || expected.files.length !== expected.length) return false;
            input.dispatchEvent(new Event("input", { bubbles: true, composed: true }));
            input.dispatchEvent(new Event("change", { bubbles: true }));
            return true;
          } finally {
            pending?.delete(input);
          }
        }
        """;

    // Stamps each file's relative path where the page reads it, in the main world, even after the page deleted or stubbed
    // Reflect.defineProperty (upstream's SET_RELATIVE_PATHS, actions.ts).
    public const string SetRelativePaths = """
        (input, expected) => {
          const files = input.files;
          if (!files || files.length !== expected.length) return false;
          for (let i = 0; i < expected.length; i += 1) {
            const file = files[i];
            const { name, size, type, lastModified } = expected[i];
            if (file.name !== name || file.size !== size || file.type !== type || file.lastModified !== lastModified) return false;
          }
          for (let i = 0; i < expected.length; i += 1) {
            const file = files[i];
            const { relativePath } = expected[i];
            const descriptor = { __proto__: null, value: relativePath, enumerable: true, configurable: true };
            try { globalThis.Reflect?.defineProperty?.(file, "webkitRelativePath", descriptor); } catch {}
            if (file.webkitRelativePath === relativePath) continue;
            try { globalThis.Object?.defineProperty?.(file, "webkitRelativePath", descriptor); } catch {}
            if (file.webkitRelativePath !== relativePath) return false;
          }
          return true;
        }
        """;

    // Resolves at the event a file input fires once a directory set on it was listed.
    public const string WatchFileInput = """
        (input) => {
          const events = ["input", "change", "cancel"];
          let stop = () => {};
          const promise = new Promise((resolve) => {
            const done = () => { stop(); resolve(true); };
            stop = () => { for (const type of events) input.removeEventListener(type, done, true); };
            for (const type of events) input.addEventListener(type, done, true);
          });
          return { promise, stop };
        }
        """;

    // Removes focus from the node and answers whether it is still attached (upstream's blur dispatch in actions.ts). The prototype's blur
    // is called on the node, so an override on the instance is bypassed; an override on the prototype still applies in the page world.
    public const string Blur = """
        (node) => {
          const view = node.ownerDocument.defaultView;
          if (!node.isConnected || view === null) return false;
          if (node instanceof view.HTMLElement) view.HTMLElement.prototype.blur.call(node);
          else if (node instanceof view.SVGElement) view.SVGElement.prototype.blur.call(node);
          else if (typeof view.MathMLElement === "function" && node instanceof view.MathMLElement) {
            view.MathMLElement.prototype.blur.call(node);
          }
          return true;
        }
        """;

    // Whether the focused element of this document, followed into shadow roots, takes keystrokes (upstream's requireEditableFocus): a text
    // field, a contenteditable host, or any other focusable element the app made focusable. The body (unless it is editable, as an iframe
    // editor's is), a frame, and a disabled or read-only field discard them. A button, a link, a select, and a non-text input take keys
    // but hold no text, so typing that replaces the text (`replacing`) refuses them too.
    public const string HasEditableFocus = """
        (replacing) => {
          const roots = globalThis[Symbol.for("e2e.closedShadowRoots")];
          let active = document.activeElement;
          while (active !== null) {
            const root = active.shadowRoot ?? roots?.get(active);
            const leaf = root?.activeElement;
            if (leaf === undefined || leaf === null) break;
            active = leaf;
          }
          if (active === null) return false;
          // Keys to the page itself are lost, unless the page is being edited: the body of an iframe editor is its editing host.
          // A frame focus never entered, or has left, keeps its body as its active element, so the body counts only while
          // the frame's document holds focus.
          if (active === document.body || active === document.documentElement) return active instanceof HTMLElement && active.isContentEditable && document.hasFocus();
          // The native getters, so a page's own `type` or `readOnly` on the field does not decide.
          const native = (of, name) => Object.getOwnPropertyDescriptor(of.prototype, name).get.call(active);
          if (active instanceof HTMLInputElement) {
            return !active.disabled && !native(HTMLInputElement, "readOnly") && (!replacing || !["button", "submit", "reset", "checkbox", "radio", "file", "image", "range", "color"].includes(native(HTMLInputElement, "type")));
          }
          if (active instanceof HTMLTextAreaElement) return !active.disabled && !native(HTMLTextAreaElement, "readOnly");
          if (active instanceof HTMLSelectElement || active instanceof HTMLButtonElement || active instanceof HTMLAnchorElement) return !replacing;
          if (active instanceof HTMLIFrameElement || active instanceof HTMLFrameElement) return false;
          return true;
        }
        """;

    // The in-page half of viewportIntersection (upstream's measureViewportIntersection in web/src/surface.ts): one IntersectionObserver
    // callback, which reports the element's first intersection right after it is observed. The empty animation frame makes Firefox deliver
    // it. The callback's own entry decides: an element the page replaced before it fired is stale, and its box and ratio come from that one
    // frame, since a zero-area target that intersects reports a ratio of 1.
    public const string MeasureViewportIntersection = """
        (element) => {
          if (!element.isConnected) return Promise.resolve("detached");
          if (element.getClientRects().length === 0) return Promise.resolve({ intersects: false, ratio: 0 });
          const view = element.ownerDocument.defaultView;
          if (view === null || typeof view.IntersectionObserver !== "function") return Promise.resolve("unsupported");
          return new Promise((resolve) => {
            const observer = new view.IntersectionObserver((entries) => {
              observer.disconnect();
              if (!element.isConnected) {
                resolve("detached");
                return;
              }
              const entry = entries.at(-1);
              const box = entry?.boundingClientRect;
              if (entry === undefined || box === undefined || box.width <= 0 || box.height <= 0) {
                resolve({ intersects: false, ratio: 0 });
                return;
              }
              // Clamped: a browser can round a fully visible box a hair past 1.
              const ratio = Math.min(1, Math.max(0, entry.intersectionRatio));
              resolve({ intersects: ratio > 0, ratio });
            });
            observer.observe(element);
            // The native frame: under Playwright's clock, the page's own would queue a timer in the page's fake clock.
            (view.__pwClock?.builtins ?? view).requestAnimationFrame(() => {});
          });
        }
        """;

    // Waits for the async scripts a document is still starting after DOMContentLoaded (upstream's settleScripts of chromium/page.ts):
    // none, a hidden page, or a document with no external async script settles at once; otherwise a frame and idle after load, or 150 ms.
    public const string SettleScripts = """
        () => {
          if (document.hidden || !document.querySelector('script[async][src]')) return undefined;
          return new Promise((resolve) => {
            const finish = () => {
              clearTimeout(timer);
              window.removeEventListener('load', loaded);
              resolve();
            };
            const loaded = () => {
              requestAnimationFrame(() => requestIdleCallback(finish));
            };
            const timer = setTimeout(finish, 150);
            if (document.readyState === 'complete') loaded();
            else window.addEventListener('load', loaded, { once: true });
          });
        }
        """;

    // Runs in a frame: the time its page clock reads, or undefined before the clock is installed there (upstream's readClockNow).
    public const string ReadClockNow = """
        () => globalThis.__pwClock?.controller.now()
        """;

    // The mark and measure part of upstream's clockControl (web/src/chromium/in-page/clock.ts, e2e-inc/e2e#4130), over
    // Playwright's clock, whose fake performance answers them with stubs: they go back to the native timeline, timed on the
    // fake clock. getEntries and its variants stay Playwright's empty ones. Runs after Playwright's clock script, once per document.
    public const string ClockControl = """
        () => {
          const clock = globalThis.__pwClock;
          const native = clock?.builtins.performance;
          const fake = globalThis.performance;
          const applied = Symbol.for('e2e.clock.performance');
          if (native === undefined || fake === native || fake[applied]) return;
          fake[applied] = true;
          const { mark, measure, clearMarks, clearMeasures } = native;
          const elapsed = () => clock.controller.performanceNow();
          const replace = (name, value) => Object.defineProperty(fake, name, { value, writable: true, configurable: true });
          replace('mark', (name, options) => mark.call(native, name, { ...options, startTime: options?.startTime ?? elapsed() }));
          replace('measure', (name, start, end) => {
            const options = typeof start === 'object' && start !== null
              ? { ...start }
              : { ...(start === undefined || start === null ? {} : { start }), ...(end === undefined ? {} : { end }) };
            if (options.end === undefined && options.duration === undefined) options.end = elapsed();
            return measure.call(native, name, options);
          });
          replace('clearMarks', clearMarks.bind(native));
          replace('clearMeasures', clearMeasures.bind(native));
        }
        """;

    // The ref an iframe element carries, so the host can hang that frame's
    // observation under the iframe node.
    public const string RefOf = """
        (el) => el[Symbol.for("e2e.observation.ref")] ?? null
        """;

    // Whether an element is a frame, the only element a frame locator can enter.
    public const string IsFrameElement = """
        (el) => el.tagName.toUpperCase() === "IFRAME" || el.tagName.toUpperCase() === "FRAME"
        """;

    // The selector of one iframe (upstream's frameSelectorOf over read-semantics.ts pathTo): an anchored path where something
    // names the element, else positional from body. It can be positional or local to a shadow root, so a recorder must verify it against
    // the observed frame before using it in a test. Takes the test id attribute, which names an element like name does. A selector
    // stops at a shadow root, so an iframe inside one is found through its host: the host's path in the document, then the positions
    // from that root down, joined by " >>> ".
    public const string FrameSelector = """
        (el, testIdAttribute) => {
          // A form answers `children` with its control of that name, so the walks ask the prototype's own getter.
          const elementChildren = Object.getOwnPropertyDescriptor(Element.prototype, "children")?.get;
          const childrenOf = (parent) =>
            Array.from(parent instanceof Element && elementChildren !== undefined ? elementChildren.call(parent) : parent.children);
          const namedSelectorOf = (e) => {
            for (const attribute of [testIdAttribute, "name"]) {
              const value = e.getAttribute(attribute);
              if (value === null || value === "") continue;
              const selector = `[${attribute}="${value.replace(/["\\]/g, "\\$&")}"]`;
              let unique;
              try {
                unique = e.ownerDocument.querySelectorAll(selector).length === 1;
              } catch {
                continue;
              }
              if (unique) return selector;
            }
            return null;
          };
          const pathTo = (el) => {
            const named = namedSelectorOf(el);
            if (named !== null) return named;
            const parts = [];
            let current = el;
            while (current !== null && current.tagName.toLowerCase() !== "html") {
              const parent = current.parentElement;
              if (parent === null) break;
              const index = childrenOf(parent).indexOf(current) + 1;
              parts.unshift(`${current.tagName.toLowerCase()}:nth-child(${index})`);
              const anchor = namedSelectorOf(parent);
              if (anchor !== null) return `${anchor} > ${parts.join(" > ")}`;
              current = parent;
            }
            return parts.join(" > ");
          };
          if (typeof registry === "undefined") return pathTo(el);
          const segments = [];
          let at = el;
          for (let root = at.getRootNode(); root instanceof ShadowRoot; root = at.getRootNode()) {
            const steps = [];
            for (let current = at; current !== null; current = current.parentElement) {
              const siblings = current.parentElement === null ? childrenOf(root) : childrenOf(current.parentElement);
              steps.unshift(`${current.tagName.toLowerCase()}:nth-child(${siblings.indexOf(current) + 1})`);
            }
            segments.unshift(steps.join(" > "));
            at = root.host;
          }
          segments.unshift(pathTo(at));
          return segments.join(" >>> ");
        }
        """;

    // The reader's document scripts live in DocumentScripts (upstream's dom/document-scripts.ts), so every engine registers the
    // same ones; these names stay for the callers that register them one by one.
    public const string RecordClosedShadowRoots = DocumentScripts.ClosedShadowRootsInitScript;

    public const string ModalOrderInitScript = DocumentScripts.ModalOrderInitScript;

    // Playwright selector engine name; e2e-closed=<css> matches inside recorded closed shadow roots.
    public const string ClosedShadowSelectorEngine = "e2e-closed";

    // Playwright selector engine name for the roots a semantic query searches (upstream's SEARCH_ROOTS_SELECTOR_ENGINE). e2e-roots= (an
    // empty body) resolves to the query root followed by every closed shadow root recorded under it, so the Playwright query part that
    // follows (internal:role, internal:text, internal:label, ...) runs its own matching in each of them; e2e-roots=<css> resolves to the
    // elements the CSS selector matches in the query root and in every closed root under it.
    public const string SearchRootsSelectorEngine = "e2e-roots";

    // The in-page helpers the selector engines below and the label engine (LabelSelector) are built on (upstream's
    // CLOSED_SHADOW_HELPERS_SOURCE): the closed roots the init script recorded under a query root (the root's own, when it is a closed
    // host, and every one below through open and closed roots alike), and the elements a CSS selector matches in one tree and the open
    // roots below it. A closed root is searched only as an entry of the first list, never by recursion from the tree above it, so each
    // element is reached from exactly one root. A document that has attached no closed root has none to find, and the walk over every
    // element is skipped: every locator resolution runs this, so a page without closed roots must pay nothing for the reach. The record
    // counts as present when the init script defined it on the global, checked with in because it calls nothing the page can replace:
    // instanceof WeakMap reads the page's own WeakMap, which a polyfill may swap out.
    public const string ClosedShadowHelpersSource = """
          const key = Symbol.for("e2e.closedShadowRoots");
          const roots = globalThis[key];
          // A utility world's bridge receiver (IsolatedClosedShadowRootsSource) is no proof that this document recorded its roots; the
          // engine's own isolated reader (hooked) is (e2e-inc/e2e#3954).
          const tracked = roots !== undefined && (roots.receiver !== true || roots.hooked === true || roots.bridged === true);
          const closedRootsUnder = (root, out) => {
            if (roots === undefined || roots.count === 0) return out;
            const scan = (el) => {
              const closed = roots.get(el);
              if (closed !== undefined) out.push(closed);
              const nested = el.shadowRoot ?? closed;
              if (nested !== undefined && nested !== null) closedRootsUnder(nested, out);
            };
            if (root.nodeType === 1) scan(root);
            for (const el of root.querySelectorAll("*")) scan(el);
            return out;
          };
          const matchesIn = (root, selector, out) => {
            for (const el of root.querySelectorAll(selector)) out.push(el);
            if (root.nodeType === 1 && root.shadowRoot !== null) matchesIn(root.shadowRoot, selector, out);
            for (const el of root.querySelectorAll("*")) {
              if (el.shadowRoot !== null) matchesIn(el.shadowRoot, selector, out);
            }
            return out;
          };
        """;

    // The receiver a selector engine in Playwright's utility world installs before looking for closed roots: its own WeakMap under
    // the same well-known symbol, filled from the main world's bridge events (DocumentScripts.ClosedShadowRootsBridgeInitScript),
    // and a :hooked event that has the bridge replay the roots attached before the listener. A world that already holds the main
    // world's record (or the bridge marker) keeps it. .NET-only: upstream's isolated world receives the same events.
    private static readonly string IsolatedClosedShadowRootsSource = $$"""
          {
            const key = Symbol.for("{{DocumentScripts.ClosedShadowRootsKey}}");
            const bridgeKey = Symbol.for("{{DocumentScripts.ClosedShadowRootsBridgeKey}}");
            // The main-world hook marker means Playwright builds this engine in the page's main world, where it must not install a
            // record of its own (the engine world's receiver holds the records there) (e2e-inc/e2e#3954).
            const hookKey = Symbol.for("closed-root-hook");
            if (!(hookKey in globalThis) && !(key in globalThis) && !(bridgeKey in globalThis)) {
              const channel = {{System.Text.Json.JsonSerializer.Serialize(
            DocumentScripts.ClosedShadowRootsBridgeChannel
        )}};
              const roots = new WeakMap();
              Object.defineProperty(roots, "count", { value: 0, enumerable: false, configurable: false, writable: true });
              // Playwright also builds an engine in the main world, where this record must not pass for the document's own.
              Object.defineProperty(roots, "receiver", { value: true, enumerable: false, configurable: false, writable: false });
              Object.defineProperty(globalThis, key, { value: roots, enumerable: false, configurable: false, writable: false });
              const { FocusEvent, EventTarget, Event, ShadowRoot, Reflect } = globalThis;
              const bus = {{DocumentScripts.ClosedShadowRootsBridgeTarget}};
              const { apply } = Reflect;
              const { getOwnPropertyDescriptor } = Object;
              const { dispatchEvent, addEventListener } = EventTarget.prototype;
              const relatedTargetOf = getOwnPropertyDescriptor(FocusEvent.prototype, "relatedTarget").get;
              // The main world's bridge answers :hooked, after it replayed its roots: the proof this record holds them all.
              Object.defineProperty(roots, "bridged", { value: false, enumerable: false, configurable: false, writable: true });
              apply(addEventListener, bus, [channel + ":bridged", () => { roots.bridged = true; }]);
              apply(addEventListener, bus, [channel + ":closed-root", (event) => {
                const root = apply(relatedTargetOf, event, []);
                if (root instanceof ShadowRoot) {
                  roots.set(root.host, root);
                  roots.count += 1;
                }
              }]);
              apply(dispatchEvent, bus, [new Event(channel + ":hooked")]);
            }
          }
        """;

    // <see cref="ClosedShadowHelpersSource"/> with the isolated world receiver above, for an engine that may run in Playwright's
    // utility world. .NET-only.
    public static readonly string IsolatedClosedShadowHelpersSource =
        IsolatedClosedShadowRootsSource + ClosedShadowHelpersSource;

    // The engine behind e2e-closed=<css>: every element matching the CSS selector inside a closed shadow root
    // the init script recorded, reached from the query root through light DOM and open roots, and through roots
    // of either kind nested below a closed one. Playwright's own selectors stop at a closed root, so this is what
    // lets a screenshot mask cover a secure field there. It runs in Playwright's utility world (a content script),
    // which a built-in the page replaced does not reach, and takes the roots from the closed-root bridge on Firefox
    // and WebKit (#4669). A document without a record, or a bridge that did not answer, is refused: a mask that
    // cannot prove its coverage must fail closed.
    public static readonly string ClosedShadowSelectorEngineSource = $$"""
        () => {
        {{IsolatedClosedShadowHelpersSource}}
          const queryAll = (root, selector) => {
            if (!tracked) throw new Error("closed-shadow root tracking is unavailable for this document");
            const out = [];
            for (const closed of closedRootsUnder(root, [])) matchesIn(closed, selector, out);
            return out;
          };
          return { queryAll, query: (root, selector) => queryAll(root, selector)[0] ?? null };
        }
        """;

    // The engine behind e2e-roots=: the roots a semantic query searches, or the elements a CSS selector matches across them.
    // Playwright's own query engines accept a shadow root as their root and never cross a closed boundary downward, so listing
    // every closed root as a root of its own lets them match inside with the same role, name, text, label, and attribute rules
    // they apply outside, and finds each element exactly once. A CSS selector list is matched here rather than by Playwright's
    // CSS engine, which sorts a list's matches in DOM order through shadowRoot and so drops the direct children of a closed
    // root; the matches of one root keep their document order and roots follow in the order they were found. A document without
    // the record answers as Playwright alone would, so a locator never fails where it used to work.
    public static readonly string SearchRootsSelectorEngineSource = $$"""
        () => {
        {{IsolatedClosedShadowHelpersSource}}
          const queryAll = (root, selector) => {
            if (selector === "") return [root, ...closedRootsUnder(root, [])];
            const out = matchesIn(root, selector, []);
            for (const closed of closedRootsUnder(root, [])) matchesIn(closed, selector, out);
            return out;
          };
          return { queryAll, query: (root, selector) => queryAll(root, selector)[0] ?? null };
        }
        """;

    // Whether a document ran RecordClosedShadowRoots.
    public const string TracksClosedShadowRoots = """
        () => {
          const roots = globalThis[Symbol.for("e2e.closedShadowRoots")];
          // A bridge receiver in Playwright's utility world is no proof of the document's records; the engine's isolated reader
          // (filled by the main-world hook) is (e2e-inc/e2e#3954).
          return roots !== undefined && (roots.receiver !== true || roots.hooked === true);
        }
        """;
}
