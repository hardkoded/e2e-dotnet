// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

internal static class PageScript
{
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
            const box = el.tagName === "OPTION" ? (el.closest("select") ?? el) : el;
            const r = box.getBoundingClientRect();
            return r.bottom > 0 && r.right > 0 && r.top < innerHeight && r.left < innerWidth;
          };
          // Elements whose content is not text in a line: a form control's
          // options or value, a picture, a frame, a drawn surface. Like a line
          // break, each separates the words around it.
          const lineBreaking = new Set(["SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE", "SVG", "MATH", "CANVAS", "VIDEO", "AUDIO",
            "IFRAME", "IMG", "INPUT", "SELECT", "TEXTAREA", "BR"]);
          // Render visibility as the walk reads it: hidden, or a box with no
          // size, which shows no words.
          const invisible = (el, style) => {
            if (hidden(el)) return true;
            if (style.display === "contents") return false;
            const box = el.getBoundingClientRect();
            return !(box.width > 0 && box.height > 0);
          };
          // True for a box laid out in its parent's line, or for display:
          // contents, which lays out none of its own.
          const isInlineLevel = (style) =>
            style.display.startsWith("inline") || style.display.startsWith("ruby") || style.display === "contents";
          // True when an element's text flows in its parent's line: a visible
          // inline-level box. A slot has no box and shows the nodes assigned to
          // it, so only its visibility counts: a hidden one hides the text they
          // inherit it with, and a child that shows itself again is listed on
          // its own.
          const flowsInLine = memoized((el) => {
            if (lineBreaking.has(el.tagName.toUpperCase()) || isEditingHost(el)) return false;
            const style = styleOf(el);
            if (ariaHidden(el) || isInert(el) || hidesSubtree(el, style)) return false;
            if (el instanceof HTMLSlotElement ? style.visibility !== "visible" : invisible(el, style)) return false;
            return isInlineLevel(style);
          });
          // An element's rendered text with each inline descendant's text in
          // place. Anything else in the line reads as a space, except a hidden
          // inline element (a <wbr>, a zero-size span), which shows nothing.
          const lineRunOf = (el) => {
            let out = "";
            for (const child of renderedChildrenOf(el)) {
              if (child.nodeType === 3) out += child.nodeValue ?? "";
              if (child.nodeType !== 1) continue;
              if (flowsInLine(child)) {
                out += lineRunOf(child);
                continue;
              }
              const style = styleOf(child);
              if (ariaHidden(child) || isInert(child) || hidesSubtree(child, style)) continue;
              if (lineBreaking.has(child.tagName.toUpperCase()) || !isInlineLevel(style) || !invisible(child, style)) out += " ";
            }
            return out;
          };
          // True when an element with no role still says it can be acted on:
          // focusable through tabindex, a click handler set as an attribute or
          // a property, or an <a> with no href, which an app wires up by
          // script. Such an element stays listed inside a line, so it keeps an
          // id to act on. A handler added with addEventListener leaves nothing
          // the page can read.
          const offersAction = memoized((el) => {
            const tabindex = el.getAttribute("tabindex");
            if (tabindex !== null && /^\s*[-+]?\d/.test(tabindex)) return true;
            if (el.tagName === "A" || hasAttribute.call(el, "onclick")) return true;
            return el instanceof HTMLElement && el.onclick !== null;
          });
          // True when an element reads its own line: it has text of its own,
          // or it offers an action inside an ancestor's line, where its words
          // are what a person aims at.
          const ownsLine = (el) => directTextOf(el) !== "" || (offersAction(el) && isReadInLine(el));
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
            const parent = el.assignedSlot ?? parentOrHostOf(el);
            if (parent === null || !flowsInLine(el)) return false;
            if (!ownsLine(parent)) return isReadInLine(parent);
            return lineTextOf(parent).length <= textLimit && !invisible(parent, styleOf(parent));
          });
          // As upstream's tree, an element is listed by its role, its test id,
          // or text of its own, so text inside a bare span, a strong or a label is a
          // node a text query can answer with. An SVG element has no innerText to
          // read, so it is not listed by text.
          const ownsText = (el) => el instanceof HTMLElement &&
            (offersAction(el) && isReadInLine(el) ? lineTextOf(el) !== "" : directTextOf(el) !== "" && !isReadInLine(el));
          const hasRole = (role) => !!role && role !== "presentation" && role !== "none";
          // Upstream drops a checkbox or radio with no box from the tree unless a label of its own draws it (isDrawnByLabel); the port
          // lists every other box-less element, marked EmptyBox, so the rule is for these two controls only.
          const isBoxlessUndrawn = (el) => {
            if (!(el instanceof HTMLInputElement) || (el.type !== "checkbox" && el.type !== "radio")) return false;
            const box = rectOf(el);
            return (box === null || box.width <= 0 || box.height <= 0) && !isDrawnByLabel(el, getComputedStyle(el));
          };
          // A checkbox or radio with no box that a label of its own draws: upstream lists it past its hidden state (drawnByLabel), so the walk keeps it.
          const isDrawnBoxless = (el) => {
            if (!(el instanceof HTMLInputElement) || (el.type !== "checkbox" && el.type !== "radio")) return false;
            const box = rectOf(el);
            return (box === null || box.width <= 0 || box.height <= 0) && isDrawnByLabel(el, getComputedStyle(el));
          };
          // An iframe is a boundary node whatever its role: upstream emits it before any role check,
          // so <iframe role="none"> stays listed, with the role none.
          const listed = (el, role) => el.tagName === "IFRAME" || hasRole(role) || !!el.getAttribute(testIdAttribute) || ownsText(el);
          // A node listed for its text alone. It draws on its own allowance, so
          // a page full of text cannot push controls out of the snapshot.
          const textOnly = (el, role) => el.tagName !== "IFRAME" && !hasRole(role) && !el.getAttribute(testIdAttribute);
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
              if (text) out.push({ ref: stamp(child), text, domText: domTextOf(child, textLimit), hidden: isHidden, attributes: attributesOf(child, false, testIdAttribute), rect: rectOf(child), children: inlineNodesOf(child, isHidden) });
            }
            return out;
          };
          // How many nodes the walk would list, or only those on screen. Text-only nodes are not counted.
          // Chrome drops an inert subtree from its accessibility tree, and so does the walk. A slotted
          // element is inert when a shadow ancestor of its slot is, which a closed root hides from assignedSlot.
          const isInert = (el) => {
            if (el.inert || styleOf(el).getPropertyValue("interactivity") === "inert") return true;
            const shadow = el.parentElement && shadowOf(el.parentElement);
            const name = el.getAttribute("slot");
            const slot = shadow?.querySelector(name ? `slot[name="${CSS.escape(name)}"]` : "slot:not([name])");
            for (let node = slot; node && node !== shadow; node = node.parentNode) if (node.inert) return true;
            return false;
          };
          // Upstream's modalOrder: the order the context's init script (ModalOrderInitScript) saw each modal dialog shown in.
          const modalOrder = globalThis[Symbol.for("e2e.modalDialogOrder")];
          // Upstream's isOpenModalDialog: dialog:modal, not :modal, which a fullscreen element matches too.
          const isOpenModalDialog = (el) => {
            if (el.localName !== "dialog") return false;
            try {
              return el.matches("dialog:modal");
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
            for (let current = option; current && current.tagName !== "SELECT"; current = parentOrHostOf(current)) {
              const style = styleOf(current);
              if (ariaHidden(current) || isInert(current) || hidesSubtree(current, style)) return false;
            }
            return true;
          };
          // parentHidden is the verdict walk carries down: a hidden node is not listed, so it is not counted.
          const tally = (el, visible, parentHidden) => {
            // A datalist is display: none, so upstream's tree drops it with its options; Chrome has no node for them either.
            if (!el || skip.has(el.tagName) || el.tagName === "DATALIST" || ariaHidden(el) || isInert(el)) return 0;
            const slotPath = slotPathOf(el);
            if (slotPath.dropped || slotPath.ariaHidden) return 0;
            const place = modal === undefined ? "inside" : modal.placeOf(el);
            if (place === "outside") return 0;
            if (el.tagName === "IFRAME" && (ariaHidden(el) || hidden(el))) return 0;
            let n = 0;
            const style = getComputedStyle(el);
            const isHidden = !!parentHidden || hidden(el) || hiddenAbove(el);
            // Upstream returns at a hidden select, so its options are neither listed nor counted.
            if (isHidden && el.tagName === "SELECT") return 0;
            const childrenHidden = !!parentHidden || hidesSubtree(el, style);
            const role = roleOf(el);
            if (place !== "ancestor" && listed(el, role) && !textOnly(el, role) && !isBoxlessUndrawn(el) && (!isHidden || isDrawnBoxless(el))) {
              const counted = !visible || inView(el);
              if (counted) n++;
              if (el.tagName === "SELECT") {
                if (!counted) return n;
                let offered = 0;
                for (const option of el.options) {
                  if (offered >= maxSelectOptions) break;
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
            // aria-hidden removes the node and everything under it from the tree, as upstream's walk does.
            if (!el || skip.has(el.tagName) || el.tagName === "DATALIST" || ariaHidden(el) || isInert(el) || full) return;
            // A control a slot draws under an element that drops or hides its subtree is off the tree with it.
            const slotPath = slotPathOf(el);
            if (slotPath.dropped || slotPath.ariaHidden) return;
            // Outside an open modal dialog everything is inert; the dialog's ancestors are walked to reach it and list nothing.
            const place = modal === undefined ? "inside" : modal.placeOf(el);
            if (place === "outside") return;
            const style = getComputedStyle(el);
            const isHidden = !!parentHidden || hidden(el) || hiddenAbove(el);
            const childrenHidden = !!parentHidden || hidesSubtree(el, style);
            const role = roleOf(el);
            const isFrame = el.tagName === "IFRAME";
            // A frame the page hides is no boundary of the tree.
            if (isFrame && isHidden) return;
            if (isBoxlessUndrawn(el)) return;
            // Upstream returns at a hidden iframe or select (the frame case is above).
            if (isHidden && el.tagName === "SELECT") return;
            // Upstream's walk lists a node only when it is not hidden; a select's offered options are listed on purpose, so not "hidden".
            if (isHidden && !isFrame && !offered && !isDrawnBoxless(el)) { walkChildren(el, into, childrenHidden); return; }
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
                  if (el.tagName === "SELECT") return;
                  walkChildren(el, into, childrenHidden);
                  return;
                }
                offCount++;
              }
              if (textNode) textCount++;
              else count++;
              // What the element reports on its own is the reader's, shared with node mode; the walk adds its own fields.
              const fields = fieldsOf(el, role, { isHidden, focused, testIdAttribute, textLimit });
              const secure = fields.secure;
              const ownsChildren = !isLeaf(el, role) && el.tagName !== "SELECT" && !isFrame;
              const node = {
                ref: stamp(el),
                ...fields,
                // A node that lists its children shows the snapshot only the
                // text it owns, read as a line: its inline words stay in place.
                ownText: secure || !ownsChildren ? null : cut(lineTextOf(el), textLimit),
                // A leaf lists no children, but a text query still finds the words it holds in an inline element.
                inline: secure || isFrame || el.tagName === "SELECT" || lineTextOf(el) === "" ? null : inlineNodesOf(el, isHidden),
                children: []
              };
              into.push(node);
              if (el.tagName === "SELECT") {
                // A closed select paints none of its options; they are what it offers.
                let offered = 0;
                for (const option of el.options) {
                  if (offered >= maxSelectOptions) break;
                  if (!isOfferedOption(option)) continue;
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
          };
          // innerText applies CSS text-transform, but locators match the DOM
          // text, as Playwright's do. The walk runs with text-transform
          // turned off, so an uppercase-styled "Net worth" reads as written.
          const roots = [];
          const sheets = [...document.adoptedStyleSheets];
          const plain = new CSSStyleSheet();
          plain.replaceSync("* { text-transform: none !important; }");
          document.adoptedStyleSheets = [...sheets, plain];
          let truncated;
          try {
            // Every child of the document element, as upstream's walk reads them: a script can append one beside the body.
            const tops = document.documentElement.inert ? [] : childrenOf(document.documentElement).filter((top) => top.tagName !== "HEAD");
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
    public const string ScrollContainer = """
        (start, args) => {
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
            const overflow = overflowOf(view.getComputedStyle(element));
            return overflow === "auto" || overflow === "scroll" || overflow === "overlay";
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
            const x = view.innerWidth / 2;
            const y = view.innerHeight / 2;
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

    // Where a wheel reaches an element in a top-level document, and the box it read when it was not blocked (upstream's wheelAim).
    public const string WheelAim = """
        (element) => {
          if (window !== window.top || element.getClientRects().length === 0) return { aim: "blocked" };
          const rect = element.getBoundingClientRect();
          const box = { x: rect.x, y: rect.y, width: rect.width, height: rect.height };
          if (element.matches(":hover")) return { aim: "pointer", box };
          const hit = document.elementFromPoint(rect.x + rect.width / 2, rect.y + rect.height / 2);
          return hit !== null && element.contains(hit) ? { aim: "centre", box } : { aim: "blocked" };
        }
        """;

    /// <summary>
    /// Returns the client size along the swipe axis of the container a wheel event at <c>at</c> will scroll (upstream's
    /// <c>scrollExtent</c> in <c>web/src/support.ts</c>). Walks up from the hit element to the nearest overflowing ancestor that scrolls on that
    /// axis, skipping containers within 1 px of their end in the direction so fractional zoomed offsets don't block wheel chaining unless
    /// <c>overscroll-behavior</c> stops the chain. Pierces open and closed shadow roots and walks across slots and shadow hosts, matching
    /// <c>scrollTo</c>; falls back to the viewport size when nothing scrolls or when the target is inside an iframe.
    /// </summary>
    public const string ScrollExtent = """
        ({ direction, at, closedRootsKey }) => {
          const vertical = direction === "up" || direction === "down";
          const axis = vertical ? "overflowY" : "overflowX";
          const closedRoots = globalThis[Symbol.for(closedRootsKey)];
          let node = document.elementFromPoint(at.x, at.y);
          while (node !== null) {
            const root = node.shadowRoot ?? closedRoots?.get(node);
            const inner = root?.elementFromPoint(at.x, at.y) ?? null;
            if (inner === null || inner === node) break;
            node = inner;
          }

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

          while (node !== null && node !== document.documentElement) {
            const clientExtent = vertical ? node.clientHeight : node.clientWidth;
            const scrollSize = vertical ? node.scrollHeight : node.scrollWidth;
            const style = getComputedStyle(node);
            const scrolls = !(node === document.body && bodyScrollsViewport) && /auto|scroll|overlay/.test(style[axis]);
            if (scrollSize > clientExtent && scrolls && clientExtent > 0) {
              // A right-to-left container's `scrollLeft` runs from 0 at its right edge to negative values, so its end is to the left.
              const offset = Math.abs(vertical ? node.scrollTop : node.scrollLeft);
              const towardEnd = (direction === "down" || direction === "right") !== (!vertical && style.direction === "rtl");
              const room = towardEnd ? scrollSize - clientExtent - offset : offset;
              if (room > 1 || style[vertical ? "overscrollBehaviorY" : "overscrollBehaviorX"] !== "auto") return clientExtent;
            }
            node = parentOf(node);
          }
          return vertical ? window.innerHeight : window.innerWidth;
        }
        """;

    // Which kind of radio a checkable element is, if any (upstream's radioKind). A native radio can be selected but never cleared by a click.
    // An ARIA radio is clicked like any control, as Playwright does: its script decides what a click does.
    public const string RadioKind = """
        (node) => {
          if (node instanceof HTMLInputElement && node.type === "radio") return "native";
          return node.getAttribute("role") === "radio" ? "aria" : null;
        }
        """;

    // Runs in the page (upstream's pickStandIn, actions.ts). A component library (Element Plus) hides a native checkbox or radio under its
    // label's styled spans with z-index: -1, or gives it no box at all, so Playwright refuses the input itself though a user's click there
    // reaches it through the label. Returns that label, or null to click the control itself. The choice reads the control and its labels
    // only, past anything else on top (a loading mask, a modal): Playwright's checks on the label wait that out, or fail on it. Throws the
    // argument, UNRENDERED, while none of them is rendered (a dialog not open yet), since nothing tells the two apart then.
    public const string PickStandIn = """
        (node, unrendered) => {
          if (!(node instanceof HTMLInputElement) || (node.type !== "checkbox" && node.type !== "radio") || node.matches(":disabled")) {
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
          if (hit === undefined) throw new Error(unrendered);
          const label = labels.find((own) => own.contains(hit));
          if (label === undefined || pressesInteractive(label, hit)) return null;
          const outer = label.getBoundingClientRect();
          return x >= outer.left && x <= outer.right && y >= outer.top && y <= outer.bottom ? label : null;
        }
        """;

    // Runs in the page (upstream's controlPoint): where a click on the label lands, the centre of its control relative to the label, or
    // null for a control with no box, which takes the label's centre.
    public const string ControlPoint = """
        (label) => {
          const box = label.control?.getBoundingClientRect();
          if (box === undefined || box.width === 0 || box.height === 0) return null;
          const outer = label.getBoundingClientRect();
          return { x: box.left + box.width / 2 - outer.left, y: box.top + box.height / 2 - outer.top };
        }
        """;

    // Whether an element is a file input, or labels one, so setInputFiles can take it directly (upstream's isFileInput).
    public const string IsFileInput = """
        (node) => {
          const control = node instanceof HTMLInputElement ? node : node.closest("label")?.control;
          return control instanceof HTMLInputElement && control.type === "file";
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
    // field, a contenteditable host, or any other focusable element the app made focusable. The body, a button, a link, a select, a
    // frame, and a non-text input discard them.
    public const string HasEditableFocus = """
        () => {
          const roots = globalThis[Symbol.for("e2e.closedShadowRoots")];
          let active = document.activeElement;
          while (active !== null) {
            const root = active.shadowRoot ?? roots?.get(active);
            const leaf = root?.activeElement;
            if (leaf === undefined || leaf === null) break;
            active = leaf;
          }
          if (active === null || active === document.body || active === document.documentElement) return false;
          if (active instanceof HTMLInputElement) {
            return !active.disabled && !active.readOnly && !["button", "submit", "reset", "checkbox", "radio", "file", "image", "range", "color"].includes(active.type);
          }
          if (active instanceof HTMLTextAreaElement) return !active.disabled && !active.readOnly;
          if (active instanceof HTMLSelectElement || active instanceof HTMLButtonElement || active instanceof HTMLAnchorElement ||
              active instanceof HTMLIFrameElement || active instanceof HTMLFrameElement) {
            return false;
          }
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

    // Runs in a frame: the time its page clock reads, or undefined before the clock is installed there (upstream's readClockNow).
    public const string ReadClockNow = """
        () => globalThis.__pwClock?.controller.now()
        """;

    // Runs in a frame: clears a fixed time on the page clock without moving it, so pauseAt at a later time advances it
    // (Playwright 1.65's in-page clock keeps isFixedTime across pauseAt; upstream's in-page clock clears it, e2e-inc/e2e#3286).
    public const string ClearClockFixedTime = """
        () => {
          const controller = globalThis.__pwClock?.controller;
          if (controller !== undefined) controller.setSystemTime(controller.now());
        }
        """;

    // The ref an iframe element carries, so the host can hang that frame's
    // observation under the iframe node.
    public const string RefOf = """
        (el) => el[Symbol.for("e2e.observation.ref")] ?? null
        """;

    // Whether each element is a frame, the only element a frame locator can enter. An element gone since the count lists nothing.
    public const string AreFrameElements = """
        (els) => els.map((el) => el.tagName === "IFRAME" || el.tagName === "FRAME")
        """;

    // Where an iframe element's content box, the box its document's viewport
    // fills, sits inside its border box: past the border and the padding.
    public const string FrameInset = """
        (el) => {
          const style = getComputedStyle(el);
          const left = Number.parseFloat(style.paddingLeft) || 0;
          const top = Number.parseFloat(style.paddingTop) || 0;
          const right = Number.parseFloat(style.paddingRight) || 0;
          const bottom = Number.parseFloat(style.paddingBottom) || 0;
          return {
            x: el.clientLeft + left,
            y: el.clientTop + top,
            width: Math.max(0, el.clientWidth - left - right),
            height: Math.max(0, el.clientHeight - top - bottom),
          };
        }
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
          const tracked = key in globalThis;
          const roots = globalThis[key];
          const closedRootsUnder = (root, out) => {
            if (!tracked || roots.count === 0) return out;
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

    // The engine behind e2e-closed=<css>: every element matching the CSS selector inside a closed shadow root
    // the init script recorded, reached from the query root through light DOM and open roots, and through roots
    // of either kind nested below a closed one. Playwright's own selectors stop at a closed root, so this is what
    // lets a screenshot mask cover a secure field there. It runs in the page's main world
    // (not as a content script) because that is where the record lives. A document without the
    // record is refused: a mask that cannot prove its coverage must fail closed.
    public const string ClosedShadowSelectorEngineSource = $$"""
        () => {
        {{ClosedShadowHelpersSource}}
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
    public const string SearchRootsSelectorEngineSource = $$"""
        () => {
        {{ClosedShadowHelpersSource}}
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
        () => Symbol.for("e2e.closedShadowRoots") in globalThis
        """;
}
