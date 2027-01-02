// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

// Upstream's in-page/read-semantics.ts, the part that reads one element on its own: role, accessible name, state,
// labels, DOM text, attributes and rect. It is a fragment of function-body declarations, not a function of its own, so
// the tree reader (PageScript.Collect) and the selector engines embed it first (upstream's e2e-label and e2e-shown embed
// readSemanticsFunction and call it in mode node and hidden: here LabelSelector calls labelsOf and ShownSelector calls
// shownInTree); each embedding has its own memo caches. A helper here reads the element it is given
// and no walk state: it closes over nothing the walk owns, and takes what the walk keeps as arguments (domTextOf its
// text limit, attributesOf the test id attribute). Function below assembles the fragments into upstream's one shared
// reader, with its tree and all modes, for an engine that holds no element handles to call as a whole.
internal static class ReadSemantics
{
    /// <summary>
    /// The name an attribute is read under, for the web engine only (.NET-only): Playwright for .NET tags each object it returns with a
    /// <c>$id</c> reference tag, so a <c>$</c>-leading name gains one more <c>$</c> to stay apart from it, and
    /// <c>WebEngineAdapter.DropReferenceTags</c> takes it back after deserializing. The shared reader (<see cref="Function"/>) keeps the name.
    /// </summary>
    public const string EscapedAttributeKey = """
          const attributeKey = (name) => (name.startsWith("$") ? "$" + name : name);
        """;

    /// <summary>The name an attribute is read under everywhere but the web engine's tree reader: as the page spells it.</summary>
    public const string PlainAttributeKey = """
          const attributeKey = (name) => name;
        """;

    public const string Prelude = """
          // A named form control can shadow a method or property on its <form>.
          const hasAttribute = Element.prototype.hasAttribute;
          const rawGetAttribute = Element.prototype.getAttribute;
          const rawGetBoundingClientRect = Element.prototype.getBoundingClientRect;
          const rawGetClientRects = Element.prototype.getClientRects;
          const rawClosest = Element.prototype.closest;
          const elementGetter = (name) => Object.getOwnPropertyDescriptor(Element.prototype, name)?.get;
          const rawShadowRoot = elementGetter("shadowRoot");
          const rawAssignedSlot = elementGetter("assignedSlot");
          const rawFirstElementChild = elementGetter("firstElementChild");
          const rawNextElementSibling = elementGetter("nextElementSibling");
          const rawAttributes = elementGetter("attributes");
          const rawCurrentCSSZoom = elementGetter("currentCSSZoom");
          const rawTagName = elementGetter("tagName");
          const rawLabelledByElements = elementGetter("ariaLabelledByElements");
          const rawInnerText = Object.getOwnPropertyDescriptor(HTMLElement.prototype, "innerText")?.get;
          const rawLocalName = elementGetter("localName");
          const rawNamespaceURI = elementGetter("namespaceURI");
          // Walk to Node.prototype through Element.prototype so pages that delete window.Node still resolve the native getter.
          const nodeProto = Object.getPrototypeOf(Element.prototype);
          const nodeProtoObject = nodeProto !== null && typeof nodeProto === "object" ? nodeProto : undefined;
          const nodeGetter = (name) => nodeProtoObject === undefined ? undefined : Object.getOwnPropertyDescriptor(nodeProtoObject, name)?.get;
          const rawNodeName = nodeGetter("nodeName");
          const rawParentElement = nodeGetter("parentElement");
          const rawFirstChild = nodeGetter("firstChild");
          const rawNextSibling = nodeGetter("nextSibling");
          const rawChildNodes = nodeGetter("childNodes");
          const rawTextContent = nodeGetter("textContent");
          const rawOwnerDocument = nodeGetter("ownerDocument");
          const rawNodeType = nodeGetter("nodeType");
          const valueGetter = (prototype) => Object.getOwnPropertyDescriptor(prototype, "value")?.get;
          const rawValues = new Map([
            ["input", valueGetter(HTMLInputElement.prototype)],
            ["textarea", valueGetter(HTMLTextAreaElement.prototype)],
            ["select", valueGetter(HTMLSelectElement.prototype)],
            ["option", valueGetter(HTMLOptionElement.prototype)],
          ]);
          const rawChecked = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "checked")?.get;
          const rawSelected = Object.getOwnPropertyDescriptor(HTMLOptionElement.prototype, "selected")?.get;
          // Upstream's valueOf, checkedOf, and selectedOf: a control's state through the native getters, past ones the page defines on it.
          const valueOf = (el) => {
            const read = rawValues.get(el.localName);
            return read !== undefined ? read.call(el) : el.value;
          };
          const checkedOf = (el) => (rawChecked !== undefined ? rawChecked.call(el) : el.checked);
          const selectedOf = (el) => (rawSelected !== undefined ? rawSelected.call(el) : el.selected);
          const rawGetRootNode = nodeProtoObject === undefined ? undefined : Object.getOwnPropertyDescriptor(nodeProtoObject, "getRootNode")?.value;
          const rawMatches = Element.prototype.matches;
          const rawGetScreenCTM = typeof SVGGraphicsElement === "function" ? SVGGraphicsElement.prototype.getScreenCTM : undefined;
          const rawGetCTM = typeof SVGGraphicsElement === "function" ? SVGGraphicsElement.prototype.getCTM : undefined;
          const rawGetBBox = typeof SVGGraphicsElement === "function" ? SVGGraphicsElement.prototype.getBBox : undefined;
          const rawComputedStyleMap = typeof Element.prototype.computedStyleMap === "function" ? Element.prototype.computedStyleMap : undefined;
          const rawGetBoxQuads = Element.prototype.getBoxQuads;
          const tagOf = (el) => (rawTagName !== undefined ? rawTagName.call(el) : el.tagName).toUpperCase();
          const localOf = (el) => (rawLocalName !== undefined ? rawLocalName.call(el) : el.localName);
          const namespaceOf = (el) => (rawNamespaceURI !== undefined ? rawNamespaceURI.call(el) : el.namespaceURI);
          const nodeNameOf = (node) => (rawNodeName !== undefined ? rawNodeName.call(node) : node.nodeName);
          // Upstream's isA: an element moved into a frame after a read keeps a wrapper of the realm it left, or takes one of the
          // realm it joined, so `instanceof` against this realm answers no; its prototype chain still carries the type's tag.
          const ownTagOf = (proto) => Object.getOwnPropertyDescriptor(proto, Symbol.toStringTag)?.value;
          const isA = (value, type) => {
            if (value instanceof type) return true;
            if (value === null || typeof value !== "object" || nodeProtoObject?.isPrototypeOf(value) === true) return false;
            const tag = ownTagOf(type.prototype);
            for (let proto = Object.getPrototypeOf(value); proto !== null && typeof proto === "object"; proto = Object.getPrototypeOf(proto)) {
              if (ownTagOf(proto) === tag) return true;
            }
            return false;
          };
          const isTreeRoot = (node) => {
            const type = rawNodeType !== undefined ? rawNodeType.call(node) : node.nodeType;
            return type === 9 || type === 11;
          };
          const parentElOf = (node) => (rawParentElement !== undefined ? rawParentElement.call(node) : node.parentElement);
          const assignedSlotOf = (el) => (rawAssignedSlot !== undefined ? rawAssignedSlot.call(el) : el.assignedSlot);
          const firstElChild = (el) => (rawFirstElementChild !== undefined ? rawFirstElementChild.call(el) : el.firstElementChild);
          const nextElSibling = (el) => (rawNextElementSibling !== undefined ? rawNextElementSibling.call(el) : el.nextElementSibling);
          const firstChildOf = (node) => (rawFirstChild !== undefined ? rawFirstChild.call(node) : node.firstChild);
          const nextSiblingOf = (node) => (rawNextSibling !== undefined ? rawNextSibling.call(node) : node.nextSibling);
          const childNodesOf = (node) => (rawChildNodes !== undefined ? rawChildNodes.call(node) : node.childNodes);
          const attributesOf = (el) => (rawAttributes !== undefined ? rawAttributes.call(el) : el.attributes);
          const clientRectsOf = (el) => rawGetClientRects.call(el);
          const cssZoomOf = (el) => {
            const value = rawCurrentCSSZoom !== undefined ? rawCurrentCSSZoom.call(el) : el.currentCSSZoom;
            return typeof value === "number" && Number.isFinite(value) && value > 0 ? value : 1;
          };
          const elClosest = (el, selector) => rawClosest.call(el, selector);
          const textContentOf = (node) => (rawTextContent !== undefined ? rawTextContent.call(node) : node.textContent) ?? "";
          const ownerDocOf = (node) => (rawOwnerDocument !== undefined ? rawOwnerDocument.call(node) : node.ownerDocument);
          const openShadowOf = (el) => (rawShadowRoot !== undefined ? rawShadowRoot.call(el) : el.shadowRoot);
          const getAttr = (el, name) => rawGetAttribute.call(el, name);
          const rootNodeOf = (node) => (typeof rawGetRootNode === "function" ? rawGetRootNode.call(node) : node.getRootNode());
          const elMatches = (el, selector) => rawMatches.call(el, selector);
          // Named as upstream's SKIP_TAGS in read-semantics.ts, which also lists next-route-announcer: Next.js App
          // Router's route announcer echoes the title on a hydration schedule of its own, which an observation must
          // not read as an alert.
          const skip = new Set(["SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE", "NEXT-ROUTE-ANNOUNCER"]);
          // One answer per element, kept for the life of the reader (upstream's memoized).
          const memoized = (read) => {
            const answers = new Map();
            return (el) => {
              if (!answers.has(el)) answers.set(el, read(el));
              return answers.get(el);
            };
          };
          // Upstream's memoizedUp: memoized for an answer that asks the same of a parent. The ancestors with no answer yet are
          // answered from the top down, so the call for a parent is always a kept one and a deep page cannot overflow the stack.
          const memoizedUp = (parentOf, read) => {
            const answers = new Map();
            return (el) => {
              if (answers.has(el)) return answers.get(el);
              const chain = [el];
              for (let up = parentOf(el); up !== null && !answers.has(up); up = parentOf(up)) chain.push(up);
              for (let index = chain.length - 1; index >= 0; index -= 1) answers.set(chain[index], read(chain[index]));
              return answers.get(el);
            };
          };
          const closedRoots = globalThis[Symbol.for("e2e.closedShadowRoots")];
          const shadowOf = (el) => openShadowOf(el) ?? closedRoots?.get(el) ?? null;
          const hasOwnName = (el) => ["aria-label", "aria-labelledby", "title"].some((attribute) => (getAttr(el, attribute) || "").trim() !== "");
          // Upstream's hasLandmarkName: a section or form is a landmark when it carries a naming attribute, even a blank one.
          const hasLandmarkName = (el) => hasAttribute.call(el, "aria-label") || hasAttribute.call(el, "aria-labelledby") || hasOwnName(el);
          // A shadow tree sits inside its host's sections, so the scope goes up through the hosts.
          const SECTIONING_TAGS = ["article", "aside", "main", "nav", "section"];
          const SECTIONING_ROLES = ["article", "complementary", "main", "navigation", "region"];
          // Upstream's isSectioning: the first recognized role of a sectioning kind, else, with no recognized role, a sectioning tag.
          const isSectioning = (el) => {
            const role = explicitRole(el);
            return role !== null ? SECTIONING_ROLES.indexOf(role) !== -1 : SECTIONING_TAGS.indexOf(tagOf(el).toLowerCase()) !== -1;
          };
          const pageLevel = (el) => {
            for (let current = el; current; ) {
              if (isSectioning(current)) return false;
              const parent = parentElOf(current);
              if (parent !== null) {
                current = parent;
                continue;
              }
              const root = rootNodeOf(current);
              current = isA(root, ShadowRoot) ? root.host : null;
            }
            return true;
          };
          // Tags a contenteditable never makes an editing host: a drawn or embedded
          // surface, a void element, and a native control with a value of its own.
          // Named and shaped as upstream's OPAQUE_TAGS and NON_HOST_TAGS in read-semantics.ts.
          const OPAQUE_TAGS = ["svg", "math", "canvas", "video", "audio"];
          const NON_HOST_TAGS = [...OPAQUE_TAGS, "iframe", "img", "hr", "br", "wbr", "area", "a", "button", "input", "textarea", "select"];
          // Upstream's isEditable: through the native getter, past a form control named isContentEditable.
          const rawIsContentEditable = Object.getOwnPropertyDescriptor(HTMLElement.prototype, "isContentEditable")?.get;
          const isEditable = (el) => isHtml(el) && (rawIsContentEditable !== undefined ? rawIsContentEditable.call(el) : el.isContentEditable);
          const isEditingHost = (el) => isEditable(el) && NON_HOST_TAGS.indexOf(tagOf(el).toLowerCase()) === -1
            && !(parentElOf(el) !== null && isEditable(parentElOf(el)))
            // Port only: a document in designMode makes <html> editable, and the page is not a control.
            && el !== ownerDocOf(el).documentElement;
          // The text selected inside a focused field: the slice between a field's
          // selection ends, or the document selection inside an editing host.
          // Null for a collapsed caret.
          const selectedTextOf = (el) => {
            if (isA(el, HTMLInputElement) || isA(el, HTMLTextAreaElement)) {
              const start = el.selectionStart;
              const end = el.selectionEnd;
              if (start === null || end === null || start === end) return null;
              return valueOf(el).slice(Math.min(start, end), Math.max(start, end));
            }
            if (!isEditingHost(el)) return null;
            const selection = ownerDocOf(el).getSelection();
            if (selection === null || selection.rangeCount === 0) return null;
            const roots = [];
            for (let root = rootNodeOf(el); isA(root, ShadowRoot); root = rootNodeOf(root.host)) roots.push(root);
            if (roots.length === 0) {
              if (selection.isCollapsed || !el.contains(selection.getRangeAt(0).commonAncestorContainer)) return null;
            } else {
              // The document's range is retargeted to the outermost host, where it reads collapsed; a composed range given
              // the shadow roots on the way keeps its ends inside the editor.
              let range;
              try {
                range = selection.getComposedRanges({ shadowRoots: roots })[0];
              } catch {
                // A browser without `getComposedRanges`, or with its older form that takes the roots as arguments.
                return null;
              }
              if (range === undefined || !el.contains(range.startContainer) || !el.contains(range.endContainer)) return null;
            }
            const text = selection.toString();
            return text === "" ? null : text;
          };
          const cut = (value, limit) => {
            const text = (value || "").replace(/\s+/g, " ").trim();
            return text.length > limit ? text.slice(0, limit) : text;
          };
          // Upstream's BOXES_THAT_SKIP_NOTHING: display values on which content-visibility: hidden skips nothing (checked against
          // checkVisibility() in Chromium).
          const BOXES_THAT_SKIP_NOTHING = new Set(["contents", "inline", "inline list-item", "table", "inline-table", "table-row", "table-row-group", "table-header-group", "table-footer-group", "ruby", "ruby-text"]);
          // Upstream's isHtml: an HTML element; an SVG slot or a foreign summary does nothing. Known by namespace, not
          // `instanceof`: an element adopted from another frame or window keeps that realm's prototype.
          const isHtml = (node) => namespaceOf(node) === "http://www.w3.org/1999/xhtml";
          // Upstream's skipsContents: whether an element with this style renders nothing under it. In SVG only an outermost svg, one whose
          // parent is not SVG or is a foreignObject, has a box for content-visibility to act on, and as a replaced element it skips whatever
          // its display. An HTML button or fieldset also makes a box of its own short of display: contents.
          const skipsContents = (el, style) => {
            if (style?.getPropertyValue("content-visibility") !== "hidden") return false;
            const svg = "http://www.w3.org/2000/svg";
            if (namespaceOf(el) === svg) {
              const parent = parentElOf(el);
              return localOf(el) === "svg" && (parent === null || namespaceOf(parent) !== svg || localOf(parent) === "foreignObject");
            }
            if (!BOXES_THAT_SKIP_NOTHING.has(style.display)) return true;
            return (localOf(el) === "button" || localOf(el) === "fieldset") && namespaceOf(el) === "http://www.w3.org/1999/xhtml" && style.display !== "contents";
          };
          // True when an ancestor in the flat tree skips its contents (skipsContents), slotted and shadow content included.
          const isSkippedContent = memoizedUp((el) => flatParentOf(el), (el) => {
            const parent = flatParentOf(el);
            if (parent === null) return false;
            return skipsContents(parent, styleOf(parent)) || isSkippedContent(parent);
          });
          // Upstream's closedSlots: a tracked closed root's HTML slots, read once per root in a read: by name, the first slot of each name in
          // tree order, as named assignment picks it; in a root that assigns by hand, by each element a slot holds. A named lookup never lists
          // what a slot holds, so a locator's read of one match costs one pass over the root's slots.
          const closedSlots = new Map();
          // Upstream's slotOf: assignedSlot, which a closed root hides from the outside, else the tracked closed root's slot for the element.
          const slotOf = (el) => {
            if (assignedSlotOf(el) !== null) return assignedSlotOf(el);
            const host = parentElOf(el);
            const shadow = host === null ? undefined : closedRoots?.get(host);
            if (shadow === undefined) return null;
            const manual = shadow.slotAssignment === "manual";
            let slots = closedSlots.get(shadow);
            if (slots === undefined) {
              slots = new Map();
              for (const slot of Array.from(shadow.querySelectorAll("slot"))) {
                if (!isHtml(slot)) continue;
                if (manual) {
                  for (const assigned of slot.assignedElements()) slots.set(assigned, slot);
                  continue;
                }
                const name = slot.getAttributeNS(null, "name") ?? "";
                if (!slots.has(name)) slots.set(name, slot);
              }
              closedSlots.set(shadow, slots);
            }
            return slots.get(manual ? el : (el.getAttributeNS(null, "slot") ?? "")) ?? null;
          };
          // Upstream's flatParentOf: an element's parent in the flat tree: its slot, the tree parent, or the host at a shadow root.
          const flatParentOf = memoized((el) => slotOf(el) ?? parentOrHostOf(el));
          // Non-atomic inline boxes, which CSS transforms skip unless the element is replaced.
          const INLINE_BOX_DISPLAYS = new Set(["inline", "ruby", "ruby-text"]);
          // Replaced / atomic-inline elements that CSS transforms still apply to when display: inline.
          const TRANSFORMABLE_INLINE_TAGS = new Set(["img", "svg", "video", "canvas", "iframe", "input", "select", "textarea", "button", "object", "embed", "audio"]);
          // The CSS transform function equal to a computed rotate value: <angle>, <axis> <angle>, or <x> <y> <z> <angle>.
          const rotateFunctionOf = (turn) => {
            if (turn.length === 1) return `rotate(${turn[0]})`;
            if (turn.length === 2) return `rotate${turn[0].toUpperCase()}(${turn[1]})`;
            return `rotate3d(${turn.join(",")})`;
          };
          // Whether el is promoted to the CSS top layer (:modal or :popover-open), where ancestor transforms do not apply.
          const isTopLayer = (el) => {
            try {
              if (elMatches(el, ":modal")) return true;
            } catch {
              // Browser without :modal selector support.
            }
            try {
              if (elMatches(el, ":popover-open")) return true;
            } catch {
              // Browser without :popover-open selector support.
            }
            return false;
          };
          // Cumulative 2x2 linear transform matrix [a, b, c, d] for el through its flat-tree ancestors, memoized per read.
          // Null when a 3D rendering context or a perspective makes the map to the viewport non-affine, so no 2x2 matrix fits.
          const transformMatrixOf = memoizedUp((el) => (isTopLayer(el) ? null : flatParentOf(el)), (el) => {
            const parent = isTopLayer(el) ? null : flatParentOf(el);
            const isSvg = namespaceOf(el) === "http://www.w3.org/2000/svg";
            // Inside an SVG viewport (everything except an outermost <svg>, whose own CSS border sits outside its viewBox),
            // getScreenCTM() composes enclosing HTML transforms, <svg> viewBox/preserveAspectRatio, and SVG/CSS transforms.
            const isOuterSvg = localOf(el) === "svg" && (parent === null || namespaceOf(parent) !== "http://www.w3.org/2000/svg" || localOf(parent) === "foreignObject");
            if (isSvg && !isOuterSvg) {
              const ctm = rawGetScreenCTM !== undefined && isA(el, SVGGraphicsElement) ? rawGetScreenCTM.call(el) : null;
              if (ctm !== null && [ctm.a, ctm.b, ctm.c, ctm.d].every(Number.isFinite)) {
                const screenCTMOmitsZoom = globalThis.CSS.supports("-moz-appearance", "none");
                const z = screenCTMOmitsZoom ? 1 : cssZoomOf(el);
                return [ctm.a / z, ctm.b / z, ctm.c / z, ctm.d / z];
              }
            }
            const inherited = parent === null ? [1, 0, 0, 1] : transformMatrixOf(parent);
            if (inherited === null) return null;
            // A parent that keeps its children in 3D, or puts them in perspective, composes their transforms with depth.
            const parentStyle = parent === null ? undefined : styleOf(parent);
            if (parentStyle !== undefined && (parentStyle.transformStyle === "preserve-3d" || parentStyle.perspective !== "none")) return null;
            let [a, b, c, d] = inherited;
            const atStyle = styleOf(el);
            if (atStyle === undefined) return [a, b, c, d];
            if (atStyle.display === "contents" || (!isSvg && INLINE_BOX_DISPLAYS.has(atStyle.display) && !TRANSFORMABLE_INLINE_TAGS.has(localOf(el)))) return [a, b, c, d];
            if (typeof DOMMatrix === "function") {
              const parts = [];
              const cssRotate = atStyle.getPropertyValue("rotate").trim();
              if (cssRotate !== "" && cssRotate !== "none") {
                parts.push(rotateFunctionOf(cssRotate.split(/\s+/)));
              }
              const cssScale = atStyle.getPropertyValue("scale").trim();
              if (cssScale !== "" && cssScale !== "none") {
                const [sx, sy = sx, sz = "1"] = cssScale.split(/\s+/);
                parts.push(`scale3d(${sx},${sy},${sz})`);
              }
              const transform = atStyle.transform;
              if (transform !== "" && transform !== "none") parts.push(transform);
              if (parts.length > 0) {
                try {
                  const m = new DOMMatrix(parts.join(" "));
                  // The element's own plane has z = 0 (after transform-origin), so its perspective divide w is uniform
                  // unless x or y feed it; a uniform w only rescales the plane, and anything else has no 2x2 matrix.
                  if (m.m14 !== 0 || m.m24 !== 0) return null;
                  const originZ = Number.parseFloat(atStyle.transformOrigin.split(/\s+/)[2] ?? "") || 0;
                  const w = m.m44 - m.m34 * originZ;
                  if (!(w > 0)) return null;
                  const ma = m.m11 / w;
                  const mb = m.m12 / w;
                  const mc = m.m21 / w;
                  const md = m.m22 / w;
                  if (Number.isFinite(ma) && Number.isFinite(mb) && Number.isFinite(mc) && Number.isFinite(md)) {
                    const na = a * ma + c * mb;
                    const nb = b * ma + d * mb;
                    const nc = a * mc + c * md;
                    const nd = b * mc + d * md;
                    a = na;
                    b = nb;
                    c = nc;
                    d = nd;
                  }
                } catch {
                  // Malformed or unsupported CSS transform function leaves the accumulated matrix intact.
                }
              }
            }
            return [a, b, c, d];
          });
          // Upstream's firstSummaryOf: a details element's summary, its first HTML summary child.
          const firstSummaryOf = memoized((details) => {
            // One read of the children, not a step per sibling, so a wide details costs one pass for the whole read.
            for (const child of childrenOf(details)) {
              if (localOf(child) === "summary" && isHtml(child)) return child;
            }
            return null;
          });
          // Upstream's foldsBody: whether a details element hides its body: its ::details-content skips its contents (skipsContents), so page
          // CSS can show a closed body. Without that pseudo element, the open attribute decides.
          const foldsBody = memoized((details) => {
            const style = ownerDocOf(details).defaultView?.getComputedStyle(details, "::details-content");
            const skip = style?.getPropertyValue("content-visibility") ?? "";
            return skip === "" ? !hasAttribute.call(details, "open") : skipsContents(details, style);
          });
          // Upstream's foldsChild: whether parent is a closed details that folds child away, any child but its summary.
          const foldsChild = (parent, child) => localOf(parent) === "details" && isHtml(parent) && foldsBody(parent) && firstSummaryOf(parent) !== child;
          // Upstream's isInClosedDetails: content a closed details folds away: anything under it in the flat tree, slotted and shadow content
          // included, outside its summary. Every details on the way up is asked. Known by name, not instanceof, so one adopted from another
          // frame still counts.
          const isInClosedDetails = memoizedUp((el) => flatParentOf(el), (el) => {
            const parent = flatParentOf(el);
            if (parent === null) return false;
            return foldsChild(parent, el) || isInClosedDetails(parent);
          });
          // Upstream's isFoldedAway: an element its flat-tree parent keeps from rendering, by skipping its contents or folding it.
          const isFoldedAway = (el) => {
            const parent = flatParentOf(el);
            return parent !== null && (skipsContents(parent, styleOf(parent)) || foldsChild(parent, el));
          };
          // Whether an element hides its subtree for the walk: display: none, which no descendant can undo, or content it skips.
          // Port only: the ancestors of one element, read up the flat tree and kept once per element.
          const hiddenAbove = memoizedUp((el) => flatParentOf(el), (el) => {
            const parent = flatParentOf(el);
            if (parent === null) return false;
            const style = styleOf(parent);
            return style.display === "none" || skipsContents(parent, style) || hiddenAbove(parent);
          });
          // A text node that lays out to a box a person can see.
          const visibleText = (node) => {
            const range = document.createRange();
            range.selectNode(node);
            const box = range.getBoundingClientRect();
            return box.width > 0 && box.height > 0;
          };
          // Render visibility, as Playwright reads it: display: none, a
          // visibility other than visible, and content a closed details folds
          // away. A display: contents element has no box; it is shown when a
          // child element or its own text is. Two parts are not in it, since
          // role queries and the agent read the same hidden state as the
          // accessibility tree: a box with no size, which an empty landmark
          // has, and aria-hidden, which the node carries apart from this
          // since it still paints.
          const hidden = memoized((el) => {
            const style = styleOf(el);
            if (isInClosedDetails(el)) return true;
            // A slot's own children are fallback content, which shows only while nothing is assigned to it.
            if (style.display === "contents") return !showsAny(isA(el, HTMLSlotElement) ? Array.from(childNodesOf(el)) : renderedChildrenOf(el), style);
            return style.display === "none" || style.visibility !== "visible";
          });
          // True when one of these nodes, rendered in place of a display: contents element with style, shows. A display:
          // contents slot among them shows what it renders: the nodes assigned to it, else its fallback children.
          const showsAny = (nodes, style) => {
            for (const child of nodes) {
              if (isA(child, Element)) {
                const slotStyle = isA(child, HTMLSlotElement) ? styleOf(child) : undefined;
                if (slotStyle?.display === "contents" ? showsAny(renderedChildrenOf(child), slotStyle) : !hidden(child)) return true;
              } else if (child.nodeType === 3 && style.visibility === "visible" && visibleText(child)) {
                return true;
              }
            }
            return false;
          };
          // Tags the reads do not walk, as upstream's SKIP_TAGS: an element under one is still one a CSS selector or a test id
          // names, and is listed when a locator asks for it (keep, or testIdAttribute).
          const unreadTags = new Set(["SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE", "HEAD", "META", "LINK", "TITLE", "BASE", "PARAM",
            "SOURCE", "TRACK", "COL", "COLGROUP", "FRAME", "FRAMESET", "OBJECT", "EMBED", "NEXT-ROUTE-ANNOUNCER"]);
          // Upstream's isUnreadTag: an object is read while it renders its fallback content, which it does once its resource fails.
          const isUnreadTag = (el) => {
            const tag = tagOf(el);
            if (!unreadTags.has(tag)) return false;
            if (tag !== "OBJECT") return true;
            const style = styleOf(el);
            if (style === undefined) return true;
            return !Array.from(childNodesOf(el)).some((child) => paintsFallback(child, style));
          };
          // Whether a fallback node of an object has a box, or is a display: contents element that holds one. The content of an
          // object that shows its resource has no box, which the port's `hidden` alone does not say.
          const paintsFallback = (node, style) => {
            if (node.nodeType === 3) return style.visibility === "visible" && visibleText(node);
            if (!isA(node, Element)) return false;
            if (rawCheckVisibility?.call(node) === true) return true;
            const own = styleOf(node);
            return own?.display === "contents" && Array.from(childNodesOf(node)).some((child) => paintsFallback(child, own));
          };
          const ariaHidden = (el) => (getAttr(el, "aria-hidden") || "").toLowerCase() === "true";
          // Upstream's isOutOfAriaTree: a child no slot takes, or an element display: none or aria-hidden takes out, or one above it.
          const isOutOfAriaTree = memoizedUp((el) => parentOrHostOf(el), (el) => {
            const parent = parentElOf(el);
            if (parent !== null && shadowOf(parent) !== null && slotOf(el) === null) return true;
            const style = styleOf(el);
            if (style === undefined || style.display === "none" || ariaHidden(el)) return true;
            const above = parentOrHostOf(el);
            return above !== null && isOutOfAriaTree(above);
          });
          // Upstream's isHiddenForAria: whether the accessibility tree leaves an element out, as Playwright reads it.
          const isHiddenForAria = memoized((el) => {
            const tag = localOf(el);
            if (tag === "style" || tag === "script" || tag === "noscript" || tag === "template") return true;
            const style = styleOf(el);
            if (style === undefined) return true;
            const isSlot = tag === "slot";
            if (style.display === "contents" && !isSlot) {
              for (const child of childNodesOf(el)) {
                if (isA(child, Element) && !isHiddenForAria(child)) return false;
                if (child.nodeType === 3 && visibleText(child)) return false;
              }
              return true;
            }
            if (isOutOfAriaTree(el)) return true;
            if (isSlot || (tag === "option" && elClosest(el, "select") !== null)) return false;
            if (style.visibility !== "visible") return true;
            return typeof rawCheckVisibility === "function" ? !checksVisible(el) : isSkippedContent(el) || isInClosedDetails(el);
          });
          // What stops the element and everything under it from rendering:
          // display: none, which no descendant can undo, and content-visibility:
          // hidden, which keeps the element's own box and renders nothing under
          // it. visibility is not in it, since a child may set visibility:
          // visible and paint again; nor is aria-hidden, which only the
          // accessibility tree drops. A closed details body is in it too: no
          // descendant can undo the fold.
          const isInert = (el, style) => hasAttribute.call(el, "inert") || style?.getPropertyValue("interactivity") === "inert";
          // What takes the element and everything under it out of the tree walk when an open modal dialog sits under it:
          // hidesSubtree short of inertness, which a modal dialog escapes, so an app that makes the page inert around a
          // dialog it renders inside still shows the dialog.
          const hidesSubtreeOfModal = (el, style) =>
            style === undefined || style.display === "none" || isInClosedDetails(el);
          // What hides an element from the screen up the flat tree: the modal part and content-visibility: hidden.
          const hidesSubtreeForVisibility = (el, style) => hidesSubtreeOfModal(el, style) || skipsContents(el, style);
          const hidesSubtree = (el, style) => isInert(el, style) || hidesSubtreeForVisibility(el, style);
          // A form answers `children` with its control of that name, so the walks ask the prototype's own getter.
          const elementChildren = Object.getOwnPropertyDescriptor(Element.prototype, "children")?.get;
          const childrenOf = (parent) =>
            Array.from(isA(parent, Element) && elementChildren !== undefined ? elementChildren.call(parent) : parent.children);
          // What a slotted element takes from the shadow tree that draws it: the elements between its slot and the host are above
          // it in the flat tree and are no ancestors of it in the document.
          const slotPathOf = (el, modal) => {
            let dropped = false;
            let ariaHidden = false;
            const host = parentElOf(el);
            for (let at = slotOf(el); at !== null && at !== host; at = flatParentOf(at)) {
              const aboveModal = modal !== undefined && modal.placeOf(at) !== "inside";
              dropped ||= aboveModal ? hidesSubtreeOfModal(at, styleOf(at)) : hidesSubtree(at, styleOf(at));
              ariaHidden ||= (getAttr(at, "aria-hidden") || "").toLowerCase() === "true";
            }
            return { dropped, ariaHidden };
          };
          // Port only: upstream has no paragraph role, so it needs no test for content inside a host.
          const inEditingHost = (el) => {
            const parentEl = parentElOf(el);
            if (parentEl === null || elClosest(parentEl, "[contenteditable]") === null) return false;
            for (let parent = parentElOf(el); parent !== null; parent = parentElOf(parent)) {
              if (isEditingHost(parent)) return true;
            }
            return false;
          };
          // Concrete WAI-ARIA roles, excluding abstract roles that cannot label an element.
          const ARIA_ROLES = [
            "alert", "alertdialog", "application", "article", "banner", "blockquote", "button", "caption",
            "cell", "checkbox", "code", "columnheader", "combobox", "complementary", "contentinfo", "definition",
            "deletion", "dialog", "directory", "document", "emphasis", "feed", "figure", "form",
            "generic", "grid", "gridcell", "group", "heading", "img", "insertion", "link",
            "list", "listbox", "listitem", "log", "main", "mark", "marquee", "math",
            "meter", "menu", "menubar", "menuitem", "menuitemcheckbox", "menuitemradio", "navigation", "none",
            "note", "option", "paragraph", "presentation", "progressbar", "radio", "radiogroup", "region",
            "row", "rowgroup", "rowheader", "scrollbar", "search", "searchbox", "separator", "slider",
            "spinbutton", "status", "strong", "subscript", "superscript", "switch", "tab", "table",
            "tablist", "tabpanel", "term", "textbox", "time", "timer", "toolbar", "tooltip",
            "tree", "treegrid", "treeitem",
          ];
          // ARIA uses the first recognized token, then native semantics if none is recognized.
          const explicitRole = (el) =>
            (getAttr(el, "role") ?? "").split(/[ \t\n\f\r]+/).map((role) => role.toLowerCase()).find((role) => ARIA_ROLES.indexOf(role) !== -1) ?? null;
          const NAME_PROHIBITED_ROLES = [
            "caption", "code", "deletion", "emphasis", "generic", "insertion", "paragraph", "presentation", "strong",
            "subscript", "superscript",
          ];
          // Global ARIA attributes, each with the roles it does not count on, as Playwright lists them.
          const GLOBAL_ARIA_ATTRIBUTES = [
            ["aria-atomic", []],
            ["aria-busy", []],
            ["aria-controls", []],
            ["aria-current", []],
            ["aria-describedby", []],
            ["aria-details", []],
            ["aria-dropeffect", []],
            ["aria-flowto", []],
            ["aria-grabbed", []],
            ["aria-hidden", []],
            ["aria-keyshortcuts", []],
            ["aria-label", NAME_PROHIBITED_ROLES],
            ["aria-labelledby", NAME_PROHIBITED_ROLES],
            ["aria-live", []],
            ["aria-owns", []],
            ["aria-relevant", []],
            ["aria-roledescription", ["generic"]],
          ];
          // Playwright's implicit role for the tags whose role some global ARIA attributes do not count on.
          const NAME_PROHIBITED_TAG_ROLES = {
            caption: "caption", code: "code", del: "deletion", em: "emphasis", ins: "insertion", p: "paragraph",
            strong: "strong", sub: "subscript", sup: "superscript",
          };
          // True when the element carries a global ARIA attribute that counts on `role`.
          const hasGlobalAriaAttribute = (el, role) =>
            GLOBAL_ARIA_ATTRIBUTES.some(([name, prohibited]) =>
              (role === null || prohibited.indexOf(role) === -1) && hasAttribute.call(el, name));
          // True when `tabindex` parses as a number, as Playwright reads it.
          const hasTabIndex = (el) => !Number.isNaN(Number(String(getAttr(el, "tabindex"))));
          // Whether a person can focus the element, as Playwright decides presentational-role conflicts.
          const isFocusable = (el) => {
            const tag = tagOf(el).toLowerCase();
            if (["button", "input", "select", "textarea", "option", "optgroup"].indexOf(tag) !== -1 && elMatches(el, ":disabled")) {
              return false;
            }
            if (hasTabIndex(el) || ["button", "details", "select", "textarea"].indexOf(tag) !== -1) return true;
            if (tag === "a" || tag === "area") return hasAttribute.call(el, "href");
            return tag === "input" && !el.hidden;
          };
          // WAI-ARIA presentational-role conflict resolution: `presentation` or `none` is ignored on a
          // focusable element or one with a global ARIA attribute, and the tag's role stands.
          const hasPresentationConflict = (el, role) => isFocusable(el) || hasGlobalAriaAttribute(el, role);
          // The parent tags a required child inherits a presentational role from, as Playwright's getByRole reads it. Playwright's
          // dt, dd, and div entries are left out on purpose: this reader gives those tags no role.
          const PRESENTATION_INHERITANCE_PARENTS = new Map([
            ["li", ["ol", "ul"]],
            ["thead", ["table"]],
            ["tbody", ["table"]],
            ["tfoot", ["table"]],
            ["tr", ["thead", "tbody", "tfoot", "table"]],
            ["td", ["tr"]],
            ["th", ["tr"]],
          ]);
          // WAI-ARIA presentational role inheritance: a row, cell, or list item has no role of its own once its table or list is
          // `presentation` or `none`.
          const inheritedPresentationRole = (el) => {
            for (let current = el; ; ) {
              const parent = parentElOf(current);
              const parents = PRESENTATION_INHERITANCE_PARENTS.get(tagOf(current).toLowerCase());
              if (parent === null || parents === undefined || parents.indexOf(tagOf(parent).toLowerCase()) === -1) return null;
              const role = explicitRole(parent);
              if ((role === "presentation" || role === "none") && !hasPresentationConflict(parent, role)) return role;
              current = parent;
            }
          };
          // Smallest side, in CSS pixels, an empty box must have to be worth reporting.
          const MIN_BOX_SIDE = 12;
          // True when a computed style paints something a person can see.
          const hasPaint = (style) => {
            if (style.backgroundImage !== "none" && style.backgroundImage !== "") return true;
            // A fully transparent color serializes with a zero alpha component.
            const background = style.backgroundColor;
            if (background !== "" && background !== "transparent" && !/^rgba\(.*,\s*0\)$/.test(background)) return true;
            if (parseFloat(style.outlineWidth) > 0 && style.outlineStyle !== "none") return true;
            const sides = ["borderTopWidth", "borderRightWidth", "borderBottomWidth", "borderLeftWidth"];
            const styles = ["borderTopStyle", "borderRightStyle", "borderBottomStyle", "borderLeftStyle"];
            for (let index = 0; index < sides.length; index += 1) {
              const width = parseFloat(style[sides[index]]);
              const kind = style[styles[index]];
              if (width > 0 && kind !== "none" && kind !== "hidden") return true;
            }
            return false;
          };
          // True when an element is an empty painted rectangle: no children, no text, no role, no name, and yet plainly visible, because
          // it has a border, an outline, or a background of its own. A drop zone, a canvas, a chart placeholder, a colour swatch: a person
          // sees a rectangle and can aim at it. The size floor and the paint requirement keep this from admitting every layout div.
          const isVisibleEmptyBox = memoized((el) => {
            const style = styleOf(el);
            if (style === undefined) return false;
            if (el.childElementCount > 0) return false;
            const explicit = (getAttr(el, "role") ?? "").trim();
            if (explicit !== "") return false;
            if (directTextOf(el) !== "") return false;
            const rect = boundingRectOf(el);
            if (rect.width < MIN_BOX_SIDE || rect.height < MIN_BOX_SIDE) return false;
            return hasPaint(style) || hasGeneratedContent(el);
          });
          const tagRole = (el) => {
            // Read by name whatever the namespace, as upstream lowercases tagName: an element a page adds in another namespace is still a button.
            const tag = tagOf(el).toUpperCase();
            switch (tag) {
              case "A": case "AREA": return hasAttribute.call(el, "href") ? "link" : null;
              case "DATALIST": return "listbox";
              case "BUTTON": return "button";
              case "SELECT": return el.multiple || el.size > 1 ? "listbox" : "combobox";
              case "TEXTAREA": return "textbox";
              case "IMG":
                return getAttr(el, "alt") === "" && !getAttr(el, "title") && !hasGlobalAriaAttribute(el, null) && !hasTabIndex(el)
                  ? "presentation"
                  : "image";
              // An inline icon is a picture whether or not anything names it, as
              // Playwright reads it; Chrome ignores an unnamed one.
              case "SVG": return "image";
              case "NAV": return "navigation";
              case "MAIN": return "main";
              case "ASIDE": return "complementary";
              case "HEADER": return pageLevel(el) ? "banner" : null;
              case "FOOTER": return pageLevel(el) ? "contentinfo" : null;
              case "SECTION": return hasLandmarkName(el) ? "region" : null;
              case "FORM": return hasLandmarkName(el) ? "form" : null;
              case "ARTICLE": return "article";
              case "FIGURE": return "figure";
              case "HR": return "separator";
              case "PROGRESS": return "progressbar";
              case "METER": return "meter";
              case "MENU": case "UL": case "OL": return "list";
              case "FIELDSET": case "DETAILS": case "OPTGROUP": case "ADDRESS": return "group";
              case "OPTION": return "option";
              case "LI": return "listitem";
              case "TABLE": return "table";
              case "THEAD": case "TBODY": case "TFOOT": return "rowgroup";
              case "TR": return "row";
              case "TD": {
                const table = elClosest(el, "table");
                const tableRole = table === null ? null : explicitRole(table);
                return tableRole === "grid" || tableRole === "treegrid" ? "gridcell" : "cell";
              }
              case "TH": {
                const scope = (getAttr(el, "scope") || "").toLowerCase();
                if (scope === "row" || scope === "rowgroup") return "rowheader";
                if (scope === "col" || scope === "colgroup") return "columnheader";
                const previous = el.previousElementSibling;
                const next = nextElSibling(el);
                if (previous === null && next === null) {
                  const row = parentElOf(el);
                  const table = row !== null && tagOf(row) === "TR" ? elClosest(row, "table") : null;
                  return table !== null && table.rows.length <= 1 ? null : "columnheader";
                }
                if (previous?.tagName === "TH" && next !== null && tagOf(next) === "TH") return "columnheader";
                const hasDataNeighbor = [previous, next].some((cell) =>
                  cell !== null && tagOf(cell) === "TD" && (textContentOf(cell).trim() !== "" || childrenOf(cell).length > 0));
                return hasDataNeighbor ? "rowheader" : "columnheader";
              }
              case "DIALOG": return "dialog";
              case "OUTPUT": return "status";
              case "P": return inEditingHost(el) ? null : "paragraph";
              case "IFRAME": return "iframe";
              case "INPUT": {
                const type = (getAttr(el, "type") || "text").toLowerCase();
                if (type === "hidden") return null;
                if (el.list && ["text", "search", "tel", "url", "email"].includes(el.type)) return "combobox";
                if (type === "checkbox") return "checkbox";
                if (type === "radio") return "radio";
                if (["button", "submit", "reset", "image", "file"].includes(type)) return "button";
                if (type === "range") return "slider";
                if (type === "number") return "spinbutton";
                if (type === "search") return "searchbox";
                return "textbox";
              }
            }
            if (/^H[1-6]$/.test(tag)) return "heading";
            if (getAttr(el, "aria-live")) return "status";
            // Last: an element with no role of its own that is an empty painted rectangle is a `box`, so the walk and a re-read agree.
            return isVisibleEmptyBox(el) ? "box" : null;
          };
          // Full HTML-AAM implicit role mapping for role queries, including text and structural roles omitted from tagRole to keep
          // observation trees compact.
          const ariaTagRole = (el) => {
            switch (el.tagName.toLowerCase()) {
              case "html": return el === el.ownerDocument.documentElement ? "document" : null;
              case "address": return null;
              case "blockquote": return "blockquote";
              case "caption": return "caption";
              case "code": return "code";
              case "dd": return "definition";
              case "del":
              case "s": return "deletion";
              case "dfn":
              case "dt": return "term";
              case "em": return "emphasis";
              case "ins": return "insertion";
              case "mark": return "mark";
              case "math": return "math";
              case "p": return "paragraph";
              case "search": return "search";
              case "strong": return "strong";
              case "sub": return "subscript";
              case "sup": return "superscript";
              case "time": return "time";
              default: return tagRole(el);
            }
          };
          const computeRole = (el, editorHostIsTextbox) => {
            const explicit = explicitRole(el);
            const tagName = tagOf(el).toLowerCase();
            if (explicit !== null && !((explicit === "presentation" || explicit === "none") && hasPresentationConflict(el, NAME_PROHIBITED_TAG_ROLES[tagName] ?? null))) {
              // The vocabulary spells ARIA's `img` as `image`.
              return explicit === "img" ? "image" : explicit;
            }
            // Ahead of the tag: an editor's host is the control, whatever landmark or structure its tag would otherwise be.
            if (editorHostIsTextbox && isEditingHost(el)) return "textbox";
            const role = editorHostIsTextbox ? tagRole(el) : ariaTagRole(el);
            return role === null ? null : inheritedPresentationRole(el) ?? role;
          };
          const roleOf = (el) => computeRole(el, true);
          // The ARIA role Playwright's getAriaRole reads: the tag's role, without the editor-host textbox. A plain <div contenteditable> has none.
          const ariaRoleOf = (el) => computeRole(el, false);
          // The accessible name, by upstream's accname rules. A walk's
          // inReference is set inside an aria-labelledby traversal, where a
          // nested reference is not followed (2B); hiddenAllowed when that
          // traversal began at a hidden target, whose whole subtree counts (2A);
          // visited holds every element already read, so each contributes once.
          // accessible is set for an accessible name, which reads CSS generated
          // content and an embedded control's value, and unset for label text.
          // fromContent is set while reading the content of an element accname
          // names from content, where a descendant adds its own content only
          // when its role allows it (addsContentToName).
          const nameWalk = (visited, accessible, fromContent = false, hiddenAllowed = false) => ({ inReference: false, hiddenAllowed, visited: new Set(visited), accessible, fromContent });
          // Icon-font glyphs (private-use code points) read as nothing a person could type; each becomes a space.
          const iconGlyphs = /\p{Co}/gu;
          const withoutGlyphs = (name) => {
            const spaced = name.replace(iconGlyphs, " ");
            return spaced === name ? name : spaced.replace(/\s+/g, " ").trim();
          };
          // A name of icon glyphs alone falls back to the element's title, else to no name.
          const reportedName = (el, name) => {
            if (name === null) return null;
            const shown = withoutGlyphs(name);
            if (shown !== "" || shown === name) return shown;
            const title = (getAttr(el, "title") || "").trim();
            return title === "" ? null : title;
          };
          // The text a content value contributes: its strings and attr() values,
          // or only the alternative text after a "/". Anything else contributes nothing.
          const contentTextOf = (el, value, pseudo) => {
            const tokens = [];
            const token = /\s*("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'|[-\w]+\(|\/|[-\w]+)/gy;
            const inner = /"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'|[()]/g;
            let match;
            let end = 0;
            while ((match = token.exec(value)) !== null) {
              const start = token.lastIndex - match[1].length;
              if (match[1].endsWith("(")) {
                inner.lastIndex = token.lastIndex;
                let depth = 1;
                let part;
                while (depth > 0 && (part = inner.exec(value)) !== null) {
                  if (part[0] === "(") depth++;
                  else if (part[0] === ")") depth--;
                }
                if (depth > 0) break;
                token.lastIndex = inner.lastIndex;
              }
              tokens.push(value.slice(start, token.lastIndex));
              end = token.lastIndex;
            }
            if (value.slice(end).trim() !== "" || (!pseudo && tokens.indexOf("/") === -1)) return null;
            let text = "";
            for (const part of tokens.slice(tokens.lastIndexOf("/") + 1)) {
              const attribute = /^attr\(\s*([-\w]+)\s*\)$/.exec(part);
              if (attribute !== null) text += getAttr(el, attribute[1]) ?? "";
              else if (part.startsWith('"') || part.startsWith("'")) {
                text += part.slice(1, -1).replace(/\\([0-9a-fA-F]{1,6})\s?|\\(.)/g, (_all, hex, char) =>
                  hex === undefined ? char : String.fromCodePoint(Number.parseInt(hex, 16)));
              } else return null;
            }
            return text;
          };
          // What an element's ::before or ::after adds to a name (accname 2F.ii), spaced like a block when it is not inline.
          const generatedContentOf = (el, pseudo) => {
            const style = getComputedStyle(el, pseudo);
            if (style.display === "none" || style.visibility === "hidden") return "";
            const value = style.content;
            if (value === "" || value === "none" || value === "normal") return "";
            const text = contentTextOf(el, value, true);
            if (text === null) return "";
            return style.display === "inline" ? text : " " + text + " ";
          };
          // Upstream's ownContentOf: the alternative text an element's own CSS content gives, which stands for its children.
          const ownContentOf = memoized((el) => {
            const style = styleOf(el);
            if (style === undefined || style.display === "none" || style.visibility === "hidden") return null;
            const value = style.content;
            return value === "" || value === "none" || value === "normal" ? null : contentTextOf(el, value, false);
          });
          // Nested named-from-content roles walk the same descendants again, so
          // each element's style, and each pseudo element, is read once.
          const styles = new Map();
          const styleOf = (el) => {
            let style = styles.get(el);
            if (!style) {
              styles.set(el, style = getComputedStyle(el));
              noteSkippedContent(el, style);
            }
            return style;
          };
          // Upstream's rectOf: the bounding client rect of any element, read once for the life of the reader. (The port's rectOf
          // below answers the node's rect, built on this.)
          const boundingRectOf = memoized((el) => {
            layOutSkippedContent();
            return rawGetBoundingClientRect.call(el);
          });
          // Upstream's noteSkippedContent and layOutSkippedContent: a tree with content-visibility: auto content the page has not drawn
          // is laid out once, with one range over it, before the first box is read; each box read would lay it out again otherwise.
          const unlaidTrees = new Set();
          const laidOutTrees = new Set();
          const noteSkippedContent = (el, style) => {
            if (style.display === "none" || style.display === "contents") return;
            const tree = rootNodeOf(el);
            if (laidOutTrees.has(tree) || unlaidTrees.has(tree) || rawCheckVisibility === undefined) return;
            try {
              if (rawCheckVisibility.call(el, { contentVisibilityAuto: true })) return;
            } catch {
              return;
            }
            const above = flatParentOf(el);
            if (above === null || !isUndisplayed(above)) unlaidTrees.add(tree);
          };
          const layOutSkippedContent = () => {
            if (unlaidTrees.size === 0) return;
            for (const tree of unlaidTrees) {
              laidOutTrees.add(tree);
              try {
                const range = document.createRange();
                range.selectNodeContents(tree === document ? document.documentElement : tree);
                range.getBoundingClientRect();
              } catch {}
            }
            unlaidTrees.clear();
          };
          // True when a box is laid out in its parent's line, or for display: contents, which lays out none of its own.
          const isInlineLevel = (style) =>
            style.display.startsWith("inline") || style.display.startsWith("ruby") || style.display === "contents";
          const rawCheckVisibility = Element.prototype.checkVisibility;
          // Upstream's checksVisible: the browser's own visibility check, past one the page defines; true where it has none.
          const checksVisible = (el, check) => {
            try {
              return rawCheckVisibility === undefined || rawCheckVisibility.call(el, check);
            } catch {
              return true;
            }
          };
          // True when an element or one in its light tree hosts an open shadow root, or is a select whose innerText leaves out its options.
          const holdsWalkedText = memoized((el) => {
            if (openShadowOf(el) !== null || dropsOptionText(el)) return true;
            for (let child = firstElChild(el); child !== null; child = nextElSibling(child)) {
              if (holdsWalkedText(child)) return true;
            }
            return false;
          });
          // True for an element with no box because it, or something above it in the flat tree, is not displayed, or no slot takes it.
          const isUndisplayed = memoizedUp((el) => flatParentOf(el), (el) => {
            const style = styleOf(el);
            if (style === undefined || style.display === "none") return true;
            const parent = parentElOf(el);
            if (parent !== null && shadowOf(parent) !== null && slotOf(el) === null) return true;
            const above = flatParentOf(el);
            return above !== null && isUndisplayed(above);
          });
          // Upstream's drawsBox: whether a text node, blank or not, lays out a box.
          const drawsBox = (node) => {
            const range = ownerDocOf(node).createRange();
            range.selectNodeContents(node);
            return Array.from(range.getClientRects()).some((rect) => rect.width > 0 || rect.height > 0);
          };
          // True for an element innerText reads nothing under: not displayed, in skipped content, or folded into a closed details.
          const isUnrendered = (el) => isUndisplayed(el) || isSkippedContent(el) || isInClosedDetails(el);
          // Rendered text as a person sees it: innerText, aria-hidden glyphs included.
          const textOf = (el) => {
            if (!isHtml(el)) return textContentOf(el);
            layOutSkippedContent();
            return rawInnerText !== undefined ? rawInnerText.call(el) : el.innerText;
          };
          // The text of a select's options, one per line, as upstream's optionTextOf reads them.
          const optionTextOf = (el) => Array.from(el.options, (option) => option.text).filter((text) => text !== "").join("\n");
          // Whether a select holds option or optgroup children, so a walk gives it a line break as innerText does.
          const listsOptions = (el) => {
            for (let child = firstElChild(el); child !== null; child = nextElSibling(child)) {
              if (localOf(child) === "option" || localOf(child) === "optgroup") return true;
            }
            return false;
          };
          // True for a rendered, visible select whose browser innerText leaves out its options (Firefox).
          const dropsOptionText = memoized((el) =>
            isA(el, HTMLSelectElement) && !isUnrendered(el) && styleOf(el)?.visibility === "visible" && textOf(el) === "" && optionTextOf(el) !== ""
          );
          // Upstream's wordSegmenterOf: Chromium's word breaks for a language, null where Intl has no segmenter.
          const wordSegmenters = new Map();
          const wordSegmenterOf = (lang) => {
            let segmenter = wordSegmenters.get(lang);
            if (segmenter !== undefined) return segmenter;
            const Segmenter = typeof Intl === "object" ? Intl.Segmenter : undefined;
            const make = (locale) => {
              if (typeof Segmenter !== "function") return null;
              try {
                return new Segmenter(locale, { granularity: "word" });
              } catch {
                return null;
              }
            };
            segmenter = make(lang) ?? make(undefined);
            wordSegmenters.set(lang, segmenter);
            return segmenter;
          };
          // Text in the case its text-transform draws it in, by the rules of the language set on it or above it. before is
          // the text it continues, so a word that began there is not capitalized again.
          const casedText = (data, transform, parent, before) => {
            if (transform !== "uppercase" && transform !== "lowercase" && transform !== "capitalize") return data;
            let lang;
            for (let at = parent; at !== null && lang === undefined; at = flatParentOf(at)) lang = getAttr(at, "lang") ?? undefined;
            const upper = (text) => {
              try {
                return text.toLocaleUpperCase(lang);
              } catch {
                return text.toUpperCase();
              }
            };
            if (transform === "uppercase") return upper(data);
            if (transform === "capitalize") {
              const segmenter = wordSegmenterOf(lang);
              // Dutch capitalizes the digraph ij as one letter, IJ.
              const dutch = lang !== undefined && /^nl(?:[-_]|$)/i.test(lang);
              if (segmenter === null) {
                const inWord = /[\p{L}\p{N}']$/u.test(before);
                return data.replace(/(^|[^\p{L}\p{N}'])(\p{L})/gu, (_all, gap, letter, at) =>
                  gap + (at === 0 && gap === "" && inWord ? letter : upper(letter)));
              }
              const previous = /\p{L}$/u.test(before) ? "a" : " ";
              let cased = "";
              let from = 0;
              for (const { segment, index } of segmenter.segment(`${previous}${data}`.replace(/\u00a0/g, " "))) {
                const first = /[\p{L}\p{N}]/u.exec(segment);
                const at = first === null ? -1 : index - previous.length + first.index;
                if (at < 0) continue;
                const letter = dutch && /^[iI][jJ]/.test(data.slice(at, at + 2)) ? data.slice(at, at + 2) : String.fromCodePoint(data.codePointAt(at));
                cased += data.slice(from, at) + upper(letter);
                from = at + letter.length;
              }
              return cased + data.slice(from);
            }
            try {
              return data.toLocaleLowerCase(lang);
            } catch {
              return data.toLowerCase();
            }
          };
          // Upstream's UNPAINTED_TEXT_TAGS: elements whose text is never painted.
          const UNPAINTED_TEXT_TAGS = ["script", "style", "noscript", "template"];
          // Upstream's paintableTextOf: the DOM text under an element, without what is never painted.
          const paintableTextOf = (el) => {
            let text = "";
            const walk = (node) => {
              for (let child = firstChildOf(node); child !== null; child = nextSiblingOf(child)) {
                if (child.nodeType === 3 || child.nodeType === 4) text += child.data;
                else if (child.nodeType === 1 && UNPAINTED_TEXT_TAGS.indexOf(localOf(child)) === -1) walk(child);
              }
            };
            walk(el);
            return text;
          };
          // Upstream's securedText: text -webkit-text-security draws as one mark per grapheme.
          const TEXT_SECURITY_MASKS = new Map([["disc", "\u2022"], ["circle", "\u25e6"], ["square", "\u25a0"]]);
          const securedText = (data, style) => {
            const mask = TEXT_SECURITY_MASKS.get(style.getPropertyValue("-webkit-text-security"));
            if (mask === undefined) return data;
            const Segmenter = typeof Intl === "object" ? Intl.Segmenter : undefined;
            const glyphs = typeof Segmenter === "function" ? Array.from(new Segmenter(undefined, { granularity: "grapheme" }).segment(data)) : Array.from(data);
            return mask.repeat(glyphs.length);
          };
          // Upstream's maskedTextOf: a text node as it is painted, its marks in place of what -webkit-text-security hides.
          const maskedTextOf = (node, parent, before) => {
            const data = node.data;
            const style = styleOf(parent);
            const masked = style !== undefined && TEXT_SECURITY_MASKS.has(style.getPropertyValue("-webkit-text-security")) && !isUnrendered(parent)
              && (data.trim() !== "" || drawsBox(node));
            return masked ? asPainted(() => securedText(casedText(data, style.textTransform, parent, before), style)) : data;
          };
          // Port only: runs a read with the page's own styles. The tree walk turns text-transform off for locators' sake, and
          // says here how to turn it back on, since the marks of a masked text count the letters as painted.
          let asPainted = (read) => read();
          // Upstream's firstLineOf: the ::first-line text-transform an element's text takes and the middle of that line, else null.
          const firstLineOf = memoized((el) => {
            let block = el;
            let style = styleOf(el);
            const own = style?.textTransform;
            while (style !== undefined && /^(inline|contents)$/.test(style.display)) {
              const above = flatParentOf(block);
              if (above === null) return null;
              block = above;
              style = styleOf(block);
              if (style?.textTransform !== own) return null;
            }
            if (style === undefined || !/^(block|inline-block|flow-root|table-cell|table-caption)$/.test(style.display)) return null;
            const transform = ownerDocOf(block).defaultView?.getComputedStyle(block, "::first-line").textTransform;
            if (transform === undefined || transform === own) return null;
            const range = ownerDocOf(block).createRange();
            const flatChildrenOf = (node) => {
              const shadow = node.nodeType === 1 ? openShadowOf(node) : null;
              if (isA(node, HTMLSlotElement) && node.assignedNodes().length > 0) return node.assignedNodes();
              const kids = [];
              for (let child = firstChildOf(shadow ?? node); child !== null; child = nextSiblingOf(child)) kids.push(child);
              return kids;
            };
            const outOfFlow = (child) => {
              const childStyle = styleOf(child);
              return childStyle !== undefined && childStyle.display !== "contents" && /^(absolute|fixed)$/.test(childStyle.position);
            };
            const firstGlyph = (node) => {
              for (const child of flatChildrenOf(node)) {
                if (child.nodeType === 3) {
                  const at = child.data.search(/\S/);
                  if (at < 0) continue;
                  range.setStart(child, at);
                  range.setEnd(child, at + 1);
                  const rect = range.getBoundingClientRect();
                  if (rect.height > 0) return rect.top + rect.height / 2;
                } else if (child.nodeType === 1 && UNPAINTED_TEXT_TAGS.indexOf(localOf(child)) === -1 && !outOfFlow(child)) {
                  const middle = firstGlyph(child);
                  if (middle !== null) return middle;
                }
              }
              return null;
            };
            const middle = firstGlyph(block);
            return middle === null ? null : { transform, middle };
          });
          // Upstream's lineCasedText: a text node cased by ::first-line up to where its first line ends, and by its own transform after.
          const lineCasedText = (node, transform, parent, before, from = 0) => {
            const data = node.data;
            const first = firstLineOf(parent);
            if (first === null) return casedText(data.slice(from), transform, parent, before);
            const range = ownerDocOf(parent).createRange();
            const onFirstLine = (end) => {
              range.setStart(node, 0);
              range.setEnd(node, end);
              return Array.from(range.getClientRects()).every((rect) => rect.top < first.middle);
            };
            let low = from;
            let high = data.length;
            if (onFirstLine(high)) low = high;
            while (high - low > 1) {
              const mid = (low + high) >> 1;
              if (onFirstLine(mid)) low = mid;
              else high = mid;
            }
            const head = casedText(data.slice(from, low), first.transform, parent, before);
            return head + casedText(data.slice(low), transform, parent, before + head);
          };
          // The text innerText reads from an element that is not HTML: the runs an SVG <text> draws, each on a line of its
          // own, the text of MathML, and the HTML inside a <foreignObject>, without what is hidden in them.
          const SVG_METADATA_TAGS = new Set(["title", "desc", "metadata"]);
          const foreignTextOf = (node, inRun, before) => {
            if (isUnrendered(node)) return "";
            if (isA(node, HTMLElement)) return isInlineLevel(styleOf(node)) ? shadowTextOf(node) : `\n${shadowTextOf(node)}\n`;
            const svg = namespaceOf(node) === "http://www.w3.org/2000/svg";
            if (svg && SVG_METADATA_TAGS.has(localOf(node))) return "";
            const style = styleOf(node);
            const shown = style?.visibility === "visible";
            const starts = svg ? !inRun && localOf(node) === "text" : shown && !isInlineLevel(style) && style.display !== "math";
            const run = inRun || starts || !svg;
            let out = "";
            for (let child = firstChildOf(node); child !== null; child = nextSiblingOf(child)) {
              const preceding = out === "" && !starts ? before : out.slice(-2);
              if (child.nodeType === 3 && run && shown) out += casedText(child.data, style.textTransform, node, preceding);
              else if (isA(child, Element) && (!svg || localOf(node) !== "switch" || rawGetClientRects.call(child).length > 0)) out += foreignTextOf(child, run, preceding);
            }
            return starts && shown ? `\n${out}\n` : out;
          };
          // An element's text read child by child, its light tree and then its open shadow root as Playwright's text
          // matching orders them, and whether a root added any: each element no root adds text under is read by its
          // innerText, and nothing innerText leaves out is read.
          // Upstream's isInSkippedAutoContent and holdsSkippedAutoContent: rows content-visibility: auto has not drawn, which
          // innerText leaves out though they are text on the page.
          const isInSkippedAutoContent = (el) => !checksVisible(el, { contentVisibilityAuto: true }) && checksVisible(el);
          const holdsSkippedAutoContent = memoized((el) => {
            let drawsChild = false;
            for (let child = firstElChild(el); child !== null; child = nextElSibling(child)) {
              if (isInSkippedAutoContent(child) || holdsSkippedAutoContent(child)) return true;
              drawsChild ||= checksVisible(child, { contentVisibilityAuto: true });
            }
            return !drawsChild && styleOf(el)?.getPropertyValue("content-visibility") === "auto";
          });
          // Upstream's isBlockLevel: a box that breaks the lines around it, which a table's inner boxes other than a caption do not.
          const isBlockLevel = (style) => !isInlineLevel(style) && (!style.display.startsWith("table-") || style.display === "table-caption");
          // Upstream's nextBoxOf: the display of the next sibling box, undefined at a text node that draws or at the end.
          const nextBoxOf = (node) => {
            for (let next = nextSiblingOf(node); next !== null; next = nextSiblingOf(next)) {
              if (next.nodeType === 3) {
                if (next.data.trim() === "") continue;
                return undefined;
              }
              if (isA(next, Element) && !isUnrendered(next)) return styleOf(next)?.display;
            }
            return undefined;
          };
          const TABLE_ROW_GROUP = /^table-(row|header|footer)-group$/;
          const precedesRow = (row) => {
            if (nextBoxOf(row) === "table-row") return true;
            const group = parentElOf(row);
            return group !== null && TABLE_ROW_GROUP.test(styleOf(group)?.display ?? "") && TABLE_ROW_GROUP.test(nextBoxOf(group) ?? "");
          };
          // Upstream's edgeBreakOf: whether the first (or last) thing an element draws is a block, which breaks the line at that edge.
          const edgeBreakOf = (node, last) => {
            if (node.nodeType === 3) {
              const parent = parentElOf(node);
              return node.data.trim() === "" || parent === null || styleOf(parent)?.visibility !== "visible" ? null : false;
            }
            if (!isA(node, Element) || isUnrendered(node) || UNPAINTED_TEXT_TAGS.indexOf(localOf(node)) !== -1) return null;
            const style = styleOf(node);
            if (style === undefined || skipsContents(node, style)) return null;
            if (localOf(node) === "br") return style.visibility === "visible" ? false : null;
            if (isBlockLevel(style) && style.visibility === "visible") return true;
            const children = Array.from(childNodesOf(node));
            if (last) children.reverse();
            for (const child of children) {
              const edge = edgeBreakOf(child, last);
              if (edge !== null) return edge;
            }
            return null;
          };
          // Upstream's FIRST_LETTER: the leading letter or number of a block's text, past leading whitespace and punctuation.
          const FIRST_LETTER = /^[\s\p{Ps}\p{Pe}\p{Pi}\p{Pf}\p{Po}]*[\p{L}\p{N}]/u;
          // Upstream's leadsWithBefore: whether an element's ::before adds content in flow before the element's own text.
          const leadsWithBefore = (view, el) => {
            const before = view.getComputedStyle(el, "::before");
            const inFlow = before.float === "none" && before.position !== "absolute" && before.position !== "fixed";
            return inFlow && !/^(none|normal|"\s*")$/.test(before.content);
          };
          // Upstream's firstLetterTransformOf: the ::first-letter text-transform a block's first letter takes, inherited or its own,
          // none when a ::before leads it.
          const firstLetterTransformOf = (el, inherited) => {
            const style = styleOf(el);
            const view = ownerDocOf(el).defaultView;
            if (style === undefined || view === null) return undefined;
            const boxed = /^(block|inline-block|list-item|flow-root|table-cell|table-caption)$/.test(style.display);
            const transform = boxed ? view.getComputedStyle(el, "::first-letter").textTransform : style.textTransform;
            const own = transform === style.textTransform ? inherited : transform;
            return own === undefined || leadsWithBefore(view, el) ? undefined : own;
          };
          // Upstream's inheritsFirstLetter: whether a box takes the first letter of the block it sits in.
          const inheritsFirstLetter = (style) =>
            /^(inline|contents|ruby|block|list-item|flow-root)$/.test(style.display) && style.float === "none" && style.position !== "absolute" && style.position !== "fixed";
          const walkedTextWith = (el, inherited) => {
            if (!isA(el, HTMLElement) || isUnrendered(el)) return { text: textOf(el), shadow: false };
            if (dropsOptionText(el)) return { text: optionTextOf(el), shadow: true };
            const skipped = isInSkippedAutoContent(el) || holdsSkippedAutoContent(el);
            if (!skipped && !holdsWalkedText(el)) return { text: textOf(el), shadow: false };
            layOutSkippedContent();
            let text = "";
            let shadow = false;
            let drawn = false;
            let firstLetter = firstLetterTransformOf(el, inherited);
            const add = (piece, draws = piece !== "") => {
              text += piece;
              drawn ||= draws;
              if (piece.trim() !== "") firstLetter = undefined;
            };
            const read = (node) => {
              if (node.nodeType === 3) {
                // Text takes its place and its style from its parent in the flat tree: its slot, or the element read.
                const slot = node.parentNode === el && openShadowOf(el) !== null ? node.assignedSlot : el;
                if (slot === null || (slot !== el && isUnrendered(slot))) return;
                const style = styleOf(slot);
                if (style?.visibility !== "visible" || skipsContents(slot, style)) return;
                if (localOf(slot) === "details" && isHtml(slot) && foldsBody(slot)) return;
                const data = node.data;
                const draws = data.trim() !== "" || drawsBox(node);
                const head = firstLetter === undefined ? "" : (FIRST_LETTER.exec(data)?.[0] ?? "");
                const lead = head === "" ? "" : casedText(head, firstLetter, slot, text);
                const cased = lead + lineCasedText(node, style.textTransform, slot, text + lead, head.length);
                add(draws ? securedText(cased, style) : cased, draws);
                return;
              }
              if (!isA(node, Element) || isUnrendered(node) || (localOf(node) === "noscript" && clientRectsOf(node).length === 0)) return;
              if (!isA(node, HTMLElement)) {
                const style = styleOf(node);
                const block = localOf(node) === "svg" && style?.visibility === "visible" && !isInlineLevel(style);
                const foreign = foreignTextOf(node, false, block ? "" : text.slice(-2));
                add(block ? `\n${foreign}\n` : foreign, foreign.trim() !== "");
                return;
              }
              // A slot with nodes assigned shows them, read as the host's light children, and not its fallback.
              if (isA(node, HTMLSlotElement) && node.assignedNodes().length > 0) return;
              const style = styleOf(node);
              if (localOf(node) === "br") {
                firstLetter = undefined;
                add(style.visibility === "visible" ? "\n" : "");
                return;
              }
              if (localOf(node) === "select" && style.visibility !== "visible") return;
              const inner = firstLetter !== undefined && inheritsFirstLetter(style) ? walkedTextWith(node, firstLetter) : walkedTextOf(node);
              shadow ||= inner.shadow;
              const block = (localOf(node) === "select" ? listsOptions(node) : isBlockLevel(style)) && style.visibility === "visible" && !skipsContents(node, style);
              if (block || (!inner.shadow && edgeBreakOf(node, false))) text += "\n";
              add(inner.text);
              if (style.display === "table-cell" && nextBoxOf(node) === "table-cell") text += "\t";
              if (style.display === "table-row" && precedesRow(node)) text += "\n";
              if (block || (!inner.shadow && edgeBreakOf(node, true))) text += "\n";
            };
            childNodesOf(el).forEach(read);
            drawn = false;
            const root = openShadowOf(el);
            if (root !== null) childNodesOf(root).forEach(read);
            shadow ||= drawn;
            return shadow || skipped ? { text, shadow } : { text: textOf(el), shadow };
          };
          const walkedTextOf = memoized((el) => walkedTextWith(el, undefined));
          // The text a locator reads: textOf, with what an open shadow root renders (walkedTextOf), since innerText stops at a
          // shadow root. Where no open root adds text, this is innerText exactly. A closed root stays unread, as Playwright leaves it.
          const shadowTextOf = (el) => walkedTextOf(el).text;
          // Upstream's projectedText: the text a locator reads of an element. A visibility: hidden one reads what a visible descendant
          // shows, and its DOM text when nothing in it shows or it is not rendered. A locator read of a button input is its value, the
          // caption it shows; the tree names it by that value already.
          const projectedText = (el, style, forLocator) => {
            if (forLocator && isButtonInput(el)) return valueOf(el);
            if (style?.visibility === "visible") return shadowTextOf(el);
            if (style === undefined || !isHtml(el)) return paintableTextOf(el);
            const shown = shadowTextOf(el);
            return shown.trim() === "" && !isUnrendered(el) ? paintableTextOf(el) : shown;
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
            const box = boundingRectOf(el);
            return !(box.width > 0 && box.height > 0);
          };
          // True when an element's text flows in its parent's line: a visible
          // inline-level box. A slot has no box and shows the nodes assigned to
          // it, so only its visibility counts: a hidden one hides the text they
          // inherit it with, and a child that shows itself again is listed on
          // its own.
          const flowsInLine = memoized((el) => {
            if (lineBreaking.has(tagOf(el).toUpperCase()) || isEditingHost(el)) return false;
            const style = styleOf(el);
            if (ariaHidden(el) || hidesSubtree(el, style)) return false;
            if (isA(el, HTMLSlotElement) ? style.visibility !== "visible" : invisible(el, style)) return false;
            return isInlineLevel(style);
          });
          // Text owned directly by an element, excluding descendant elements. An element that skips its contents (skipsContents) renders none
          // of it, as its innerText reads empty, so it owns none.
          const directTextOf = memoized((el) => {
            // A textarea's text is its default value, which it paints no longer once edited.
            if (localOf(el) === "textarea" && isHtml(el)) return "";
            // Fallback text a canvas, video, or audio never paints.
            const tag = tagOf(el).toLowerCase();
            if (OPAQUE_TAGS.indexOf(tag) !== -1 && tag !== "svg" && tag !== "math") return "";
            if (skipsContents(el, styleOf(el)) || (isA(el, HTMLSlotElement) && el.assignedNodes().length > 0 && flowsInLine(el))) return "";
            return textNodesOf(el, renderedChildrenOf(el)).replace(/\s+/g, " ").trim();
          });
          // Upstream's textNodesOf: the text nodes among what an element renders, those an inline slot takes included.
          const textNodesOf = (el, nodes) => {
            let out = "";
            for (const child of nodes) {
              if (foldsChild(el, child)) continue;
              if (child.nodeType === 3) out += child.nodeValue ?? "";
              if (isA(child, HTMLSlotElement) && child.assignedNodes().length > 0 && flowsInLine(child)) out += textNodesOf(child, child.assignedNodes());
            }
            return out;
          };
          const generated = new Map();
          const generatedOf = (el, pseudo) => {
            let entry = generated.get(el);
            if (!entry) generated.set(el, entry = {});
            if (!(pseudo in entry)) entry[pseudo] = generatedContentOf(el, pseudo);
            return entry[pseudo];
          };
          // A subtree the name computation drops: aria-hidden, or hidden by style as innerText leaves it out.
          const isNameHidden = (el, style) =>
            ariaHidden(el) || style.display === "none" || (style.visibility !== "visible" && !(localOf(el) === "option" && elClosest(el, "select") !== null));
          // alt of an element HTML-AAM names by it: an img, an image map's area, or an input type="image".
          const altOf = (el) => {
            const named = isA(el, HTMLImageElement) || isA(el, HTMLAreaElement) || (isA(el, HTMLInputElement) && el.type === "image");
            const alt = named ? getAttr(el, "alt") : null;
            return alt !== null && alt.trim() !== "" ? alt.trim() : null;
          };
          // HTML-AAM: a native option's `label` names it in place of its content.
          const optionLabelOf = (el) => {
            const label = isA(el, HTMLOptionElement) ? getAttr(el, "label") : null;
            return label !== null && label.trim() !== "" ? label.trim() : null;
          };
          // The <title> child an svg is named by (SVG-AAM), as Playwright reads
          // it. An svg marked presentation or none takes no name from it, and adds none to a link or button around it.
          const svgTitleOf = (el) => {
            if (!isA(el, SVGElement)) return null;
            const title = childrenOf(el).find((child) => isA(child, SVGTitleElement));
            const name = title === undefined
              ? ""
              : contentNameOf(title, styleOf(title), {
                inReference: true,
                hiddenAllowed: isReferenceHidden(title),
                visited: new Set(),
                accessible: true,
                fromContent: false,
              });
            const text = name.replace(/\s+/g, " ").trim();
            return text === "" ? null : text;
          };
          const isPresentational = (el) => {
            const role = roleOf(el);
            return role === "presentation" || role === "none";
          };
          // A referenced target accname 2A reads whole: hidden from the accessibility tree, or under an aria-hidden ancestor.
          const isReferenceHidden = (el) => isHiddenForAria(el) || elClosest(el, "[aria-hidden=\"true\" i]") !== null;
          // An IDREF resolves in the tree scope it is written in.
          const referencedElementOf = (el, id) => {
            const root = rootNodeOf(el);
            return isA(root, Document) || isA(root, DocumentFragment) ? root.getElementById(id) : null;
          };
          // Upstream's labelledByTargetsOf: the elements aria-labelledby names, else null.
          const labelledByTargetsOf = (el) => {
            // The native getter, past a named form control that shadows the property on its <form>.
            const reflected = rawLabelledByElements === undefined ? el.ariaLabelledByElements : rawLabelledByElements.call(el);
            if (reflected !== undefined && reflected !== null && reflected.length > 0) return Array.from(reflected);
            const ids = (getAttr(el, "aria-labelledby") || "").trim();
            if (ids === "") return null;
            const targets = ids.split(/\s+/).map((id) => referencedElementOf(el, id)).filter((target) => target !== null);
            return targets.length === 0 ? null : targets;
          };
          // Each aria-labelledby target's contribution (accname 2B), in attribute
          // order, unnamed targets dropped; null when their joined text is empty.
          const referencedNamesOf = (el, walk) => {
            if (walk.inReference) return null;
            const targets = labelledByTargetsOf(el);
            if (targets === null) return null;
            const contributions = [];
            for (const target of targets) {
              contributions.push(contentNameOf(target, styleOf(target), {
                inReference: true,
                hiddenAllowed: target === el ? walk.hiddenAllowed : isReferenceHidden(target),
                visited: walk.visited,
                accessible: walk.accessible,
                fromContent: false,
              }));
            }
            if (contributions.join(" ").trim() === "") return null;
            return contributions.map((text) => text.replace(/\s+/g, " ").trim()).filter((name) => name !== "");
          };
          // The browser's own matches, kept by the init script before the page's scripts ran (DocumentScripts.SecureFieldInitScript).
          // A document the script never ran in may hold something else under the name, such as an element with that id.
          const matchesSecureField = (el) => {
            try { return typeof window.__e2eIsSecureField === "function" && window.__e2eIsSecureField(el) === true; } catch { return false; }
          };
          const isSecureField = (el) => matchesSecureField(el) || isHtml(el) && tagOf(el).toLowerCase() === "input" && ((getAttr(el, "type") || "").toLowerCase() === "password" || (getAttr(el, "autocomplete") || "").toLowerCase() === "current-password");
          // Every element under el and every element its aria-owns names, with theirs.
          const ariaOwnedOf = (el) => {
            const owned = Array.from(el.querySelectorAll("*"));
            for (const id of (getAttr(el, "aria-owns") || "").trim().split(/\s+/)) {
              const target = id === "" ? null : referencedElementOf(el, id);
              if (target !== null) owned.push(target, ...Array.from(target.querySelectorAll("*")));
            }
            return owned;
          };
          // What an embedded control contributes to a name computed through
          // another element (accname 2C): a text field its value, a combobox or
          // listbox its selected options, a range widget its value. Null for any
          // other element, and for one its own aria-labelledby names.
          const embeddedControlNameOf = (el, walk) => {
            const role = ariaRoleOf(el);
            if (role === null) return null;
            if ((labelledByTargetsOf(el) ?? []).indexOf(el) !== -1) return null;
            if (isSecureField(el)) return "";
            if (role === "textbox" || role === "searchbox") {
              return isA(el, HTMLInputElement) || isA(el, HTMLTextAreaElement) ? valueOf(el) : textContentOf(el) ?? "";
            }
            if (role === "combobox" || role === "listbox") {
              let selected;
              if (isA(el, HTMLSelectElement)) {
                selected = Array.from(el.selectedOptions);
                if (selected.length === 0 && el.options.length > 0) selected.push(el.options[0]);
              } else {
                const listbox = role === "combobox" ? ariaOwnedOf(el).find((owned) => roleOf(owned) === "listbox") : el;
                selected = listbox === undefined
                  ? []
                  : ariaOwnedOf(listbox).filter((owned) => getAttr(owned, "aria-selected") === "true" && roleOf(owned) === "option");
              }
              if (selected.length === 0 && isA(el, HTMLInputElement)) return valueOf(el);
              return selected
                .filter((option) => walk.hiddenAllowed || !isHiddenForAria(option))
                .map((option) => contentNameOf(option, styleOf(option), walk))
                .join(" ");
            }
            if (role === "progressbar" || role === "scrollbar" || role === "slider" || role === "spinbutton" || role === "meter") {
              if (hasAttribute.call(el, "aria-valuetext")) return getAttr(el, "aria-valuetext") ?? "";
              if (hasAttribute.call(el, "aria-valuenow")) return getAttr(el, "aria-valuenow") ?? "";
              return getAttr(el, "value") ?? "";
            }
            return role === "menu" ? "" : null;
          };
          // Whether el is a child with no box inside an option of a native select or datalist, which only gives its plain text to the option's name.
          const isUndrawnOptionPart = (el) => {
            const parent = parentElOf(el);
            return parent !== null && elClosest(parent, "select option, datalist option") !== null && clientRectsOf(el).length === 0;
          };
          // The plain text under el: its own text nodes, and those of children not hidden from a name, without alt, aria-label, title, or SVG content.
          const plainTextOf = (el) => {
            if (isA(el, SVGElement) || nameOpaqueTags.has(tagOf(el))) return "";
            let out = "";
            for (let child = firstChildOf(el); child !== null; child = nextSiblingOf(child)) {
              if (child.nodeType === 3) out += child.nodeValue ?? "";
              else if (isA(child, Element) && !isNameHidden(child, styleOf(child))) out += plainTextOf(child);
            }
            return out;
          };
          // What one element contributes to a name computed through another, as
          // an aria-labelledby target (2B) or a descendant read for name from
          // content (2F): its references, its value as an embedded control, its
          // aria-label, its alt or svg title, its children, then its title.
          const contentNameOf = (el, style, walk) => {
            if (walk.visited.has(el)) return "";
            // A display: contents element has no box of its own to be hidden by: only aria-hidden takes it out of a name.
            const contentsRoot = style.display === "contents" && !ariaHidden(el);
            if (!walk.hiddenAllowed && (isFoldedAway(el) || (contentsRoot ? shadowOf(el) === null && isHiddenForAria(el) : isNameHidden(el, style)))) {
              walk.visited.add(el);
              return "";
            }
            if (!walk.hiddenAllowed && !contentsRoot && isUndrawnOptionPart(el)) {
              walk.visited.add(el);
              return plainTextOf(el);
            }
            const referenced = referencedNamesOf(el, walk);
            walk.visited.add(el);
            if (referenced !== null) return referenced.join(" ");
            const embedded = walk.accessible ? embeddedControlNameOf(el, walk) : null;
            if (embedded !== null) return embedded;
            const ariaLabel = getAttr(el, "aria-label");
            if (ariaLabel !== null && ariaLabel.trim() !== "") return ariaLabel.trim();
            // A presentation or none element has no text alternative of its own: an icon's alt or title never names the button around it.
            const presentational = isPresentational(el);
            const labelledImage = walk.accessible && !walk.inReference && isA(el, HTMLInputElement) && el.type === "image" && associatedLabels(el).length > 0;
            if (labelledImage) {
              const labelled = nativeControlNameOf(el, walk);
              if (labelled !== null) return labelled;
            }
            const alternative = presentational ? null : (altOf(el) ?? svgTitleOf(el));
            if (alternative !== null) return alternative;
            const optionLabel = optionLabelOf(el);
            if (optionLabel !== null) return optionLabel;
            const native = walk.accessible ? nativeControlNameOf(el, walk) : null;
            if (native !== null) return native;
            const namedTable = walk.accessible && !presentational && localOf(el) === "table";
            const tableCaption = namedTable ? namingChildOf(el) : undefined;
            if (tableCaption !== undefined) {
              const hiddenAllowed = walk.hiddenAllowed || isReferenceHidden(tableCaption);
              return contentNameOf(tableCaption, styleOf(tableCaption), { ...walk, fromContent: false, hiddenAllowed });
            }
            const tableSummary = namedTable ? getAttr(el, "summary") : null;
            if (tableSummary !== null && tableSummary !== "") return tableSummary;
            if (nameOpaqueTags.has(tagOf(el))) return "";
            const captioned = (walk.inReference || localOf(el) === "figure") && labelledByTargetsOf(el) === null;
            const caption = walk.accessible && captioned && !presentational ? namingChildOf(el) : undefined;
            if (caption !== undefined) {
              return contentNameOf(caption, styleOf(caption), { ...walk, hiddenAllowed: walk.hiddenAllowed || isReferenceHidden(caption), fromContent: false });
            }
            if (walk.fromContent && !addsContentToName(el)) return excludedDescendantNameOf(el, walk);
            const content = childrenNameOf(el, walk);
            if (content !== "" || presentational) return content;
            const title = getAttr(el, "title");
            return title === null ? "" : title.trim();
          };
          // Native form controls Playwright names by their labels, never their content (nativeControlNameOf).
          const NATIVE_CONTROL_TAGS = ["INPUT", "TEXTAREA", "SELECT", "METER", "PROGRESS"];
          // What an element adds to a name computed through another element when it adds no value
          // (embeddedControlNameOf), as Playwright's role selector reads it: its associated labels (for any
          // element, including labelled custom elements), else a file input's "Choose File", else its title,
          // or a text field's placeholder. Null only for an element with no associated labels that is not
          // a native control.
          // Set while matchedNameOf reads a name with includeHidden.
          let readsHiddenNames = false;
          const nativeControlNameOf = (el, walk) => {
            if (isPresentational(el)) return null;
            const native = NATIVE_CONTROL_TAGS.indexOf(tagOf(el)) !== -1;
            // A control its aria-labelledby names, itself included, reads by its own content, not its <label>.
            if (!(isA(el, HTMLInputElement) && el.type === "file") && labelledByTargetsOf(el) !== null) {
              return native ? (getAttr(el, "title") ?? "").trim() : null;
            }
            const labels = associatedLabels(el);
            if (labels.length > 0) {
              return labels
                .map((label) =>
                  contentNameOf(label, styleOf(label), {
                    inReference: false,
                    hiddenAllowed: readsHiddenNames || isReferenceHidden(label),
                    visited: walk.visited,
                    accessible: true,
                    fromContent: false,
                  })
                    .replace(/\s+/g, " ")
                    .trim())
                .filter((text) => text !== "")
                .join(" ");
            }
            if (tagOf(el) === "OUTPUT") return (getAttr(el, "title") ?? "").trim();
            if (!native) return null;
            if (isA(el, HTMLInputElement) && el.type === "file") return "Choose File";
            const title = (getAttr(el, "title") ?? "").trim();
            if (title === "" && isA(el, HTMLInputElement) && el.type === "image") return "Submit";
            if (title !== "" || !isPlaceholderNamed(el, null)) return title;
            return (getAttr(el, "placeholder") ?? "").trim();
          };
          // True when a descendant adds its own content to a name from content, as
          // Playwright's allowsNameFromContent reads it: no role, a role named from
          // content, or a text or structure role. So a tree item holding its child
          // group is named by its own label, and a tab by its text without its
          // status badge.
          const addsContentToName = (el) => {
            const tag = tagOf(el).toLowerCase();
            const contentRole = isEditingHost(el) ? ariaRoleOf(el) : roleOf(el);
            const role = explicitRole(el) === null && tag in PLAYWRIGHT_TAG_ROLES ? (PLAYWRIGHT_TAG_ROLES[tag] ?? null) : contentRole;
            return role === null || ACCNAME_CONTENT_ROLES.has(role) || CONTENT_DESCENDANT_ROLES.has(role);
          };
          // Tags whose role Playwright reads differently from roleOf in a way that
          // decides whether they add their content: an <address> has none, so its
          // text counts, and a <blockquote>, <math>, or <search> has one that is
          // not named from content.
          const PLAYWRIGHT_TAG_ROLES = { address: null, blockquote: "blockquote", math: "math", search: "search" };
          // What a descendant that adds no content of its own adds to a name from
          // content instead: a fieldset its legend, a figure its figcaption, read
          // whole, and anything else its title.
          const excludedDescendantNameOf = (el, walk) => {
            const caption = namingChildOf(el);
            if (caption === undefined) return getAttr(el, "title")?.trim() ?? "";
            const hiddenAllowed = walk.hiddenAllowed || isReferenceHidden(caption);
            return contentNameOf(caption, styleOf(caption), { ...walk, fromContent: false, hiddenAllowed });
          };
          // The children's contributions joined as Playwright's role selector
          // joins them: a space on each side of a block-level child and of a
          // <br>, none around an inline one. An accessible name wraps them in
          // the element's generated content.
          const childrenNameOf = (el, walk) => {
            const own = walk.accessible ? ownContentOf(el) : null;
            if (own !== null) return generatedOf(el, "::before") + own + generatedOf(el, "::after");
            let out = walk.accessible ? generatedOf(el, "::before") : "";
            for (const child of contentChildrenOf(el, walk)) {
              if (child.nodeType === 3) {
                if (walk.hiddenAllowed || !foldsChild(el, child)) out += maskedTextOf(child, el, out);
                continue;
              }
              // An SVG `<title>` or `<desc>` never renders: it names its parent, not what holds it, unless a reference reads it hidden.
              if (!isA(child, Element) || (!walk.hiddenAllowed && (isA(child, SVGTitleElement) || isA(child, SVGDescElement)))) continue;
              const style = styleOf(child);
              const token = contentNameOf(child, style, walk);
              const block = tagOf(child) === "BR" || style.display !== "inline";
              out += block ? " " + token + " " : token;
            }
            const owns = getAttr(el, "aria-owns");
            if (owns !== null && owns.trim() !== "") {
              const root = rootNodeOf(el);
              const lookup = isA(root, Document) || isA(root, ShadowRoot) ? root : ownerDocOf(el);
              for (const id of owns.trim().split(/\s+/)) {
                const owned = lookup.getElementById(id);
                if (owned === null || walk.visited.has(owned) || (!walk.hiddenAllowed && isHiddenForAria(owned))) continue;
                const style = styleOf(owned);
                const token = contentNameOf(owned, style, walk);
                const block = tagOf(owned) === "BR" || style.display !== "inline";
                out += block ? " " + token + " " : token;
              }
            }
            return walk.accessible ? out + generatedOf(el, "::after") : out;
          };
          // A slot reads what is assigned to it; a host reads its shadow tree,
          // plus its unslotted light children only for a hidden read with an
          // open shadow root.
          const contentChildrenOf = (el, walk) => {
            if (isA(el, HTMLSlotElement)) {
              const assigned = el.assignedNodes();
              if (assigned.length > 0) return assigned;
            }
            const shadow = shadowOf(el);
            if (shadow === null) return Array.from(childNodesOf(el));
            // A hidden read also takes the host's unslotted light children, so a
            // label that a hidden reference points at is read from them.
            const unslotted = walk.hiddenAllowed && openShadowOf(el) !== null
              ? Array.from(childNodesOf(el)).filter((child) => child.assignedSlot === null)
              : [];
            return unslotted.concat(Array.from(childNodesOf(shadow)));
          };
          // Text for a name from an element's own content (accname 2F). named is
          // the element the text names when that is not el (a control read
          // through its <label>), which never contributes to its own name.
          // fromContent when accname names el from its content, so each
          // descendant's role decides whether its content counts.
          const nameTextOf = (el, accessible, named = el, fromContent = false, hiddenAllowed = false) => {
            if (!hiddenAllowed && isNameHidden(el, styleOf(el))) return "";
            if (nameOpaqueTags.has(tagOf(el))) return "";
            return childrenNameOf(el, nameWalk([el, named], accessible, fromContent, hiddenAllowed)).replace(/\s+/g, " ").trim();
          };
          const nameOpaqueTags = new Set(["TEXTAREA", "SELECT", "INPUT", "SCRIPT", "STYLE"]);
          // Roles accname names from their content (2F), the list Playwright's role selector uses.
          const ACCNAME_CONTENT_ROLES = new Set([
            "button", "cell", "checkbox", "columnheader", "gridcell", "heading", "link", "menuitem", "menuitemcheckbox",
            "menuitemradio", "option", "radio", "row", "rowheader", "switch", "tab", "tooltip", "treeitem"
          ]);
          // Roles named from their content: accname's, plus listitem, status, and
          // alert, which the tree has always named so a list row or a message reads as one line.
          const nameFromContentRoles = new Set([...ACCNAME_CONTENT_ROLES, "listitem", "status", "alert"]);
          // Text and structure roles whose content a descendant adds to a name from
          // content, besides ACCNAME_CONTENT_ROLES (Playwright's allowsNameFromContent).
          const CONTENT_DESCENDANT_ROLES = new Set([
            "caption", "code", "contentinfo", "definition", "deletion", "emphasis", "insertion", "list", "listitem",
            "mark", "none", "paragraph", "presentation", "region", "row", "rowgroup", "section", "strong",
            "subscript", "superscript", "table", "term", "time"
          ]);
          // HTML-AAM: the child element that names its parent when nothing ARIA does.
          const namingChildTags = { FIELDSET: "LEGEND", FIGURE: "FIGCAPTION", TABLE: "CAPTION" };
          // The <legend>, <figcaption>, or <caption> child that names a fieldset, figure, or table (namingChildTags).
          const namingChildOf = (el) => {
            const captionTag = namingChildTags[tagOf(el)];
            return captionTag === undefined ? undefined : childrenOf(el).find((child) => tagOf(child) === captionTag);
          };
          // Each tree's controls with their <label> elements, by tree root (labelsByControlIn).
          const labelsByRoot = new Map();
          // The <label> elements of every control in one tree (a document or a shadow root), in tree order, read once per
          // read from each label's built-in control getter. A label names a control in its own tree only, so this is each
          // control's labels list. Reading labels element by element instead walks the whole document for each one in
          // Chromium, which on a page of many controls takes seconds. The browser gives a label a labelable control only,
          // so an element that keeps app data in a labels property (card.labels = ["urgent"]) has none.
          const labelsByControlIn = (root) => {
            const cached = labelsByRoot.get(root);
            if (cached !== undefined) return cached;
            const byControl = new Map();
            labelsByRoot.set(root, byControl);
            if (!isTreeRoot(root)) return byControl;
            const controlOf = Object.getOwnPropertyDescriptor(HTMLLabelElement.prototype, "control")?.get;
            if (controlOf === undefined) return byControl;
            for (const label of Array.from(root.querySelectorAll("label"))) {
              if (!isHtml(label)) continue;
              const control = controlOf.call(label);
              if (control === null) continue;
              const labels = byControl.get(control);
              if (labels === undefined) byControl.set(control, [label]);
              else labels.push(label);
            }
            return byControl;
          };
          // The <label> elements associated with a labelable element (button, input, meter, output, progress, select,
          // textarea, a form-associated custom element).
          const associatedLabels = (el) => labelsByControlIn(rootNodeOf(el)).get(el) ?? [];
          const placeholderNamedInputTypes = ["text", "password", "number", "search", "tel", "email", "url"];
          // The controls a placeholder may name: text-like inputs, textareas, and the textbox and searchbox roles.
          const isPlaceholderNamed = (el, role) => {
            if (isA(el, HTMLTextAreaElement)) return true;
            if (isA(el, HTMLInputElement)) return placeholderNamedInputTypes.indexOf(el.type) !== -1;
            return role === "textbox" || role === "searchbox";
          };
          // The placeholder a rich-text editor paints from data-placeholder: Quill
          // sets it on the host; ProseMirror and TipTap set it on the first empty
          // block and drop it once the document has content, as the painted hint goes.
          const editorPlaceholderOf = (host) => {
            const own = getAttr(host, "data-placeholder");
            if (own !== null && own.trim() !== "") return own.trim();
            for (const block of host.querySelectorAll("[data-placeholder]")) {
              if ((textContentOf(block) || "").trim() !== "") continue;
              const placeholder = getAttr(block, "data-placeholder");
              if (placeholder !== null && placeholder.trim() !== "") return placeholder.trim();
            }
            return null;
          };
          const isButtonInput = (el) => isA(el, HTMLInputElement) && (el.type === "button" || el.type === "submit" || el.type === "reset");
          // Whether ARIA prohibits author naming on the role, matching Playwright's role-name exclusion list (presentation, not none).
          const prohibitsName = (role) => role === "definition" || role === "mark" || role === "term" || role === "time" || NAME_PROHIBITED_ROLES.indexOf(role) !== -1;
          // The element's accessible name when it reads as role. With accnameOnly, only W3C accname name-from-content roles derive a name
          // from text content, as a role query reads it.
          const nameAs = (el, role, accnameOnly = false, contentNames = true, hiddenAllowed = false) => {
            if (accnameOnly && role !== null && prohibitsName(role)) return null;
            // accname reads a labelledby reference (2B) before the element's own aria-label (2C).
            const referenced = referencedNamesOf(el, nameWalk([], true, false, hiddenAllowed));
            if (referenced !== null) return referenced.join(" ");
            const ariaLabel = getAttr(el, "aria-label");
            if (ariaLabel !== null && ariaLabel.trim() !== "") return ariaLabel.trim();
            // Playwright / HTML-AAM: native submit, reset, and button inputs read their value / default name before associated labels.
            const accnameInput = accnameOnly || !contentNames;
            if (isButtonInput(el)) {
              if (valueOf(el).trim() !== "") return valueOf(el).trim();
              if (el.type === "submit") return "Submit";
              if (el.type === "reset") return "Reset";
              const buttonTitle = getAttr(el, "title");
              return buttonTitle !== null && buttonTitle.trim() !== "" ? buttonTitle.trim() : null;
            }
            const accnameOf = (target) =>
              contentNameOf(target, styleOf(target), {
                inReference: false,
                hiddenAllowed: hiddenAllowed || isReferenceHidden(target),
                visited: new Set([el]),
                accessible: true,
                fromContent: false,
              }).replace(/\s+/g, " ").trim();
            // A locator read (the node projection, no contentNames) also names a hidden label, legend, figcaption, or caption by its
            // own accname, as upstream's projection.hiddenLabels.
            const readsAccname = (target) => accnameOnly || hasOwnName(target) || (!contentNames && isReferenceHidden(target));
            const labels = associatedLabels(el);
            if (labels.length > 0) {
              const joined = accnameOnly
                ? labels.filter((label) => !labels.some((outer) => outer !== label && outer.contains(label))).map(accnameOf).filter((text) => text !== "").join(" ").trim()
                : labels
                  .filter((label) => !labels.some((outer) => outer !== label && outer.contains(label)))
                  .map((label) => (readsAccname(label) ? accnameOf(label) : nameTextOf(label, true, el, false, hiddenAllowed)))
                  .filter((text) => text !== "")
                  .join(" ")
                  .trim();
              if (joined !== "") return joined;
            }
            if (accnameInput && isA(el, HTMLInputElement) && el.type === "file") return "Choose File";
            const alternative = altOf(el) ?? (isPresentational(el) ? null : svgTitleOf(el)) ?? optionLabelOf(el);
            if (alternative !== null) return alternative;
            const caption = localOf(el) === "table" || labelledByTargetsOf(el) === null ? namingChildOf(el) : undefined;
            const captionText = caption === undefined ? "" : readsAccname(caption) ? accnameOf(caption) : nameTextOf(caption, true, el, false, hiddenAllowed);
            // A rendered <caption> names its table even when empty; a hidden one is skipped, so the title can name it.
            if (captionText !== "" || (caption !== undefined && tagOf(el).toLowerCase() === "table" && !isReferenceHidden(caption))) return captionText;
            if (caption === undefined && tagOf(el).toLowerCase() === "table") {
              const summary = getAttr(el, "summary");
              if (summary !== null && summary !== "") return summary.trim();
            }
            const contentRoles = accnameOnly || !contentNames ? ACCNAME_CONTENT_ROLES : nameFromContentRoles;
            const fromContent = role === null ? localOf(el) === "summary" && isHtml(el) : ACCNAME_CONTENT_ROLES.has(role);
            if (fromContent || (role !== null && contentRoles.has(role))) {
              const text = nameTextOf(el, true, el, fromContent, hiddenAllowed);
              if (text !== "") return text;
            }
            const title = getAttr(el, "title");
            if (title !== null && title.trim() !== "") return title.trim();
            // HTML-AAM names an unlabeled text control by its placeholder, after the title. A role query's strict name takes neither
            // aria-placeholder nor an editor's placeholder.
            if (isPlaceholderNamed(el, role)) {
              // A locator read takes neither, as a role query does not (upstream's projection.placeholderNames).
              const strict = accnameOnly || !contentNames;
              const placeholder = strict && !isNativeTextControl(el) ? null : getAttr(el, "placeholder");
              if (placeholder !== null && placeholder.trim() !== "") return placeholder.trim();
              const ariaPlaceholder = getAttr(el, "aria-placeholder");
              if (!strict && ariaPlaceholder !== null && ariaPlaceholder.trim() !== "") return ariaPlaceholder.trim();
              if (!strict && isEditingHost(el)) return editorPlaceholderOf(el);
            }
            return null;
          };
          const isNativeTextControl = (el) => isA(el, HTMLInputElement) || isA(el, HTMLTextAreaElement);
          const accessibleName = (el, role, contentNames = true, hiddenAllowed = false) => nameAs(el, role, false, contentNames, hiddenAllowed);
          // No name is null, as upstream reports it, so the snapshot shows the node's text instead.
          // A locator read takes upstream's node projection (contentNames and hiddenNames off): a role accname does not name from content
          // has no name from its text, and an element out of the accessibility tree has an empty one. hiddenAllowed reads a name past
          // aria-hidden and hidden content, as a raw role selector's include-hidden mode does.
          const nameOf = (el, role, forLocator = false) => {
            // A locator read gives a role that prohibits naming no name, a title included (upstream's projection.prohibitedNames).
            const ariaRole = forLocator ? ariaRoleOf(el) : null;
            const accname = ariaRole !== null && prohibitsName(ariaRole) ? null : accessibleName(el, role, !forLocator);
            const name = reportedName(el, forLocator && accname !== null && isHiddenForAria(el) ? "" : accname);
            return name === null ? null : cut(name, 256);
          };
          // The name a role query's name filter tests: a locator read's name in full, as upstream's queryRole tests it, with the
          // icon glyphs it keeps unless glyphless reads the name as the tree reports it. includeHidden reads past aria-hidden and
          // hidden content, a nested control's <label> included.
          const matchedNameOf = (el, role, includeHidden, glyphless) => {
            const ariaRole = ariaRoleOf(el);
            if (ariaRole !== null && prohibitsName(ariaRole)) return null;
            readsHiddenNames = includeHidden;
            try {
              const accname = accessibleName(el, role, false, includeHidden);
              const name = !includeHidden && accname !== null && isHiddenForAria(el) ? "" : accname;
              return glyphless ? reportedName(el, name) : name;
            } finally {
              readsHiddenNames = false;
            }
          };
          // The roles aria-disabled applies to (WAI-ARIA 1.2), as Playwright's
          // toBeDisabled reads them.
          const ariaDisabledRoles = new Set([
            "application", "button", "composite", "gridcell", "group", "input", "link", "menuitem", "scrollbar",
            "separator", "tab", "checkbox", "columnheader", "combobox", "grid", "listbox", "menu", "menubar",
            "menuitemcheckbox", "menuitemradio", "option", "radio", "radiogroup", "row", "rowheader", "searchbox",
            "select", "slider", "spinbutton", "switch", "tablist", "textbox", "toolbar", "tree", "treegrid", "treeitem"
          ]);
          const parentOrHostOf = (el) => {
            if (parentElOf(el)) return parentElOf(el);
            const root = rootNodeOf(el);
            return isA(root, ShadowRoot) ? root.host : null;
          };
          // The nearest aria-disabled on the element or above it; "false" cuts the chain.
          const ariaDisabledInChain = memoizedUp((el) => flatParentOf(el), (el) => {
            const value = (getAttr(el, "aria-disabled") || "").toLowerCase();
            if (value === "true") return true;
            if (value === "false") return false;
            const parent = flatParentOf(el);
            return parent !== null && ariaDisabledInChain(parent);
          });
          // The roles that take aria-readonly, as Playwright's getReadonly lists them.
          const ARIA_READONLY_ROLES = ["checkbox", "combobox", "grid", "gridcell", "listbox", "radiogroup", "slider", "spinbutton", "textbox",
            "columnheader", "rowheader", "searchbox", "switch", "treegrid"];
          // Whether the element is read-only, as Playwright's getReadonly reads it: an input, textarea, or select by its own readonly attribute
          // alone; an aria-readonly role by that attribute, case folded (an editing host by its ARIA role, not the textbox it reads as); an
          // editing host (or any element inside one) otherwise never. Null for anything else, which has no read-only state.
          const readOnlyOf = (el, role) => {
            const tag = tagOf(el).toLowerCase();
            if (tag === "input" || tag === "textarea" || tag === "select") return hasAttribute.call(el, "readonly");
            const ariaRole = isEditingHost(el) ? ariaRoleOf(el) : role;
            if (ariaRole !== null && ARIA_READONLY_ROLES.indexOf(ariaRole) !== -1) {
              return (getAttr(el, "aria-readonly") || "").toLowerCase() === "true";
            }
            if (isEditable(el)) return false;
            return null;
          };
          // :disabled covers the control's own attribute; an option or optgroup is disabled
          // by its own attribute, an optgroup's option, or a disabled fieldset (outside its first legend).
          // A fieldset node itself stays enabled; its contents inherit the disabled state.
          const isNativelyDisabled = (el) => {
            const tag = tagOf(el).toLowerCase();
            if (tag === "fieldset") return false;
            if (tag !== "option" && tag !== "optgroup") return elMatches(el, ":disabled");
            return elMatches(el, "[disabled], optgroup[disabled] option, fieldset[disabled] > :not(legend:first-of-type), fieldset[disabled] > :not(legend:first-of-type) *");
          };
          // aria-disabled, the element's own or inherited, counts only for the ARIA roles the state applies to.
          const disabledOf = (el) => {
            if (isNativelyDisabled(el)) return true;
            const role = ariaRoleOf(el);
            return role !== null && ariaDisabledRoles.has(role) && ariaDisabledInChain(el);
          };
          // A native checkbox or radio, known by tag and namespace, not `instanceof`: a control adopted from another
          // frame keeps that frame's prototypes.
          const isNativeCheckable = (el) => isHtml(el) && tagOf(el).toLowerCase() === "input" && (el.type === "checkbox" || el.type === "radio");
          // The roles Playwright's role selector reads `aria-checked` on.
          const ARIA_CHECKED_ROLES = ["checkbox", "menuitemcheckbox", "option", "radio", "switch", "menuitemradio", "treeitem"];
          // Upstream's ariaBoolean: an ARIA boolean attribute's value, null when absent.
          const ariaBoolean = (el, attribute) => {
            const value = getAttr(el, attribute);
            return value === null ? null : value.toLowerCase() === "true";
          };
          // Upstream's implicitRole: the element's effective role, the role the node's role reads.
          const implicitRole = (el) => roleOf(el);
          // Upstream's isValueWidget: the roles whose elements carry a value the platform reports.
          const isValueWidget = (el) => ["textbox", "searchbox", "combobox", "progressbar", "scrollbar", "slider", "spinbutton", "meter"].indexOf(implicitRole(el) ?? "") !== -1;
          // Upstream's rangeValueOf: a range widget's value, blank ARIA values are skipped.
          const rangeValueOf = (el) => {
            const filled = (name) => {
              const text = getAttr(el, name);
              return text === null || text.trim() === "" ? null : text;
            };
            const aria = filled("aria-valuetext") ?? filled("aria-valuenow");
            if (aria !== null) return aria;
            if (!isHtml(el) || (localOf(el) !== "meter" && localOf(el) !== "progress") || !hasAttribute.call(el, "value")) return null;
            const prototype = localOf(el) === "progress" ? HTMLProgressElement.prototype : HTMLMeterElement.prototype;
            const read = Object.getOwnPropertyDescriptor(prototype, "value")?.get;
            return read === undefined ? null : String(read.call(el));
          };
          // Upstream's widgetValueOf: a value widget's value as the platform reports it.
          const widgetValueOf = (el) => {
            const role = implicitRole(el) ?? "";
            if (role === "textbox" || role === "searchbox") return textOf(el);
            if (role === "combobox") return nameTextOf(el, true, el, true);
            if (["progressbar", "scrollbar", "slider", "spinbutton", "meter"].indexOf(role) !== -1) return rangeValueOf(el);
            return null;
          };
          // Upstream's controlStateOf: the control state an element holds on its own - value, checked, selected -
          // as the projection reads them. `widgetValue` is the node projection's and `optionValue` the tree's.
          const controlStateOf = (el, textLimit = null, widgetValue = false, optionValue = false) => {
            const tag = tagOf(el).toLowerCase();
            let value = null;
            let checked = null;
            let selected = null;
            const control = isHtml(el) ? tag : "";
            if (control === "input") {
              if (el.type === "checkbox" || el.type === "radio") checked = checkedOf(el);
              value = String(valueOf(el) ?? "");
            } else if (control === "textarea" || control === "select") {
              value = String(valueOf(el) ?? "");
            } else if (control === "option") {
              selected = !!selectedOf(el);
              if (optionValue) value = String(valueOf(el) ?? "");
            } else if (isEditingHost(el)) {
              const rendered = textOf(el).replace(/\uFEFF/g, "");
              const text = (textContentOf(el) || "").replace(/\uFEFF/g, "");
              value = text.trim() === "" && (rendered === "" || rendered === "\n") ? "" : rendered;
            } else if (widgetValue && isValueWidget(el)) {
              value = widgetValueOf(el);
            }
            if (checked === null) checked = ariaBoolean(el, "aria-checked");
            if (selected === null) selected = ariaBoolean(el, "aria-selected");
            return { value, checked, selected };
          };
          // Upstream's readTargetOf: the control a `<label>` or a button stands for.
          const labelControlOf = Object.getOwnPropertyDescriptor(HTMLLabelElement.prototype, "control")?.get;
          const readTargetOf = (el) => {
            const climbable = (at) => localOf(at) === "button" || ["button", "checkbox", "radio"].indexOf(explicitRole(at) ?? "") !== -1;
            let target = el;
            if (!elMatches(el, "input, textarea, select") && !isEditable(el)) {
              for (let at = el; at !== null; at = parentElOf(at)) {
                if (climbable(at)) { target = at; break; }
              }
            }
            if (elMatches(target, "a, input, textarea, button, select, option, optgroup") || explicitRole(target) === "link" || climbable(target) || isEditable(target)) return target;
            if (isValueWidget(target)) return target;
            const label = elClosest(target, "label");
            const control = label === null || !isHtml(label) || labelControlOf === undefined ? null : labelControlOf.call(label);
            return control ?? target;
          };
          // Whether the element's `checked` or `pressed` state is mixed, as
          // Playwright's role selector reads it: an indeterminate checkbox or radio
          // whose effective role takes `checked`, `aria-checked="mixed"` on a role
          // that takes it, or `aria-pressed="mixed"` on a button.
          const isMixed = (el, role) => {
            if (role === "button") return (getAttr(el, "aria-pressed") ?? "").toLowerCase() === "mixed";
            if (role === null || ARIA_CHECKED_ROLES.indexOf(role) === -1) return false;
            if (isA(el, HTMLInputElement) && (el.type === "checkbox" || el.type === "radio")) return el.indeterminate;
            return (getAttr(el, "aria-checked") ?? "").toLowerCase() === "mixed";
          };
          // The roles `aria-level` applies to, read as Playwright's role selector reads a level, which the web engine's role queries
          // run on: a heading tag's own level wins over `aria-level`, and a role="heading" with no aria-level has no level a query
          // can ask for. A null level is absent in the node the host builds.
          const levelOf = (el, role) => {
            if (role !== "heading" && role !== "listitem" && role !== "row" && role !== "treeitem") return null;
            const tagLevel = /^H[1-6]$/.test(tagOf(el)) ? Number(tagOf(el).slice(1)) : null;
            if (role === "heading" && tagLevel !== null) return tagLevel;
            const ariaLevel = Number.parseInt(getAttr(el, "aria-level") || "", 10);
            return Number.isInteger(ariaLevel) && ariaLevel > 0 ? ariaLevel : null;
          };
          // A link target as the model reads it: origin and path, without
          // userinfo, query, or fragment, which routinely carry tokens. A
          // dropped query or fragment leaves "?…" or "#…" behind, so the value
          // never reads as the whole target; a URL path never holds a literal
          // "…", since the URL parser percent-encodes it. mailto: and tel: keep
          // their scheme in place of an origin; blob: keeps its inner URL,
          // reduced the same way, or becomes "blob:…" when that has no origin.
          // Any other scheme with no origin (data:, javascript:) carries its
          // payload as its path, so it is reduced to "scheme:…". The path is
          // whole otherwise: the agent bounds what it renders.
          const originAndPath = (value, base) => {
            const elided = (query, fragment) => (query ? "?…" : "") + (fragment ? "#…" : "");
            try {
              const url = new URL(value, base);
              const rest = url.pathname + elided(url.search !== "", url.hash !== "");
              if (url.protocol === "blob:") {
                let inner = null;
                try { inner = new URL(url.pathname); } catch { inner = null; }
                return inner === null || inner.origin === "null" ? "blob:…" : "blob:" + inner.origin + inner.pathname + elided(url.search !== "", url.hash !== "");
              }
              if (url.origin !== "null") return url.origin + rest;
              if (url.protocol === "mailto:" || url.protocol === "tel:") return url.protocol + rest;
              return url.protocol + "…";
            } catch {
              const [beforeFragment, ...fragment] = value.split("#");
              const [path, ...query] = beforeFragment.split("?");
              return path + elided(query.join("?") !== "", fragment.join("#") !== "");
            }
          };
          const projectedAttributesOf = (el, secure, testIdAttribute) => {
            const out = {};
            for (const attr of attributesOf(el)) {
              if (secure && attr.name === "value") continue;
              if (attr.name === testIdAttribute) continue;
              // Observations expose href origin and path only: query strings and
              // fragments routinely carry tokens.
              out[attributeKey(attr.name)] = attr.name === "href" ? originAndPath(attr.value, ownerDocOf(el).baseURI) : attr.value;
            }
            return out;
          };
          // Upstream's strokeRectOf and its helpers (packages/dom/src/in-page/read-semantics.ts): an SVG shape's box takes in its
          // stroke, as Chromium's border box does. getBoundingClientRect() answers the geometry alone.
          const PATH_TOKEN = /[MmZzLlHhVvCcSsQqTtAa]|[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?/g;
          const pathTokensOf = (data) => Array.from(data.matchAll(PATH_TOKEN), ([token]) => token);
          // The attribute's own numbers when the computed d only rounds them.
          const pathDataOf = (el, style) => {
            const attribute = getAttr(el, "d") ?? "";
            const computed = style.getPropertyValue("d");
            if (computed === "") return attribute;
            const data = /^path\(["'](.*)["']\)$/s.exec(computed)?.[1] ?? "";
            const [ours, theirs] = [pathTokensOf(attribute), pathTokensOf(data)];
            const rounded = ours.length === theirs.length && ours.every((token, k) => token === theirs[k] || Number(Math.fround(Number(token)).toPrecision(6)) === Number(theirs[k]));
            return rounded ? attribute : data;
          };
          const pathShapeOf = (el, style) =>
            Array.from(pathDataOf(el, style).matchAll(PATH_TOKEN), ([token]) => (/^[A-Za-z]$/.test(token) ? token.toUpperCase() : "n")).join("");
          const affineOf = (matrix) => [matrix.a, matrix.b, matrix.c, matrix.d, matrix.e, matrix.f];
          const inverseOf = ([a, b, c, d, e, f]) => {
            const det = a * d - b * c;
            return det === 0 ? null : [d / det, -b / det, -c / det, a / det, (c * f - d * e) / det, (b * e - a * f) / det];
          };
          const productOf = ([a, b, c, d, e, f], [a2, b2, c2, d2, e2, f2]) =>
            [a * a2 + c * b2, b * a2 + d * b2, a * c2 + c * d2, b * c2 + d * d2, a * e2 + c * f2 + e, b * e2 + d * f2 + f];
          const mappedPoint = ([a, b, c, d, e, f], [x, y]) => [a * x + c * y + e, b * x + d * y + f];
          const boxAround = (points) => {
            let [left, top, right, bottom] = [Infinity, Infinity, -Infinity, -Infinity];
            for (const [x, y] of points) {
              left = Math.min(left, x);
              top = Math.min(top, y);
              right = Math.max(right, x);
              bottom = Math.max(bottom, y);
            }
            return { x: left, y: top, width: right - left, height: bottom - top };
          };
          const mappedBox = (matrix, box, grow) => {
            const xs = [box.x - grow, box.x + box.width + grow];
            const ys = [box.y - grow, box.y + box.height + grow];
            return boxAround(xs.flatMap((x) => ys.map((y) => mappedPoint(matrix, [x, y]))));
          };
          // An arc's conic control points, computed in single precision as Chromium (Skia) draws it.
          const arcPointsOf = (from, args, to) => {
            const f = Math.fround;
            const [x0, y0, x1, y1] = [f(from[0]), f(from[1]), f(to[0]), f(to[1])];
            const [rx = 0, ry = 0, angle = 0, large = 0, sweep = 0] = args.map(f);
            if (rx === 0 || ry === 0 || (x0 === x1 && y0 === y1)) return [];
            const snap = (value) => (Math.abs(value) <= 1 / 4096 ? 0 : f(value));
            const turn = f(angle * f(f(Math.PI) / 180));
            const [cos, sin] = [snap(Math.cos(turn)), snap(Math.sin(turn))];
            const [mx, my] = [f(f(x0 - x1) * 0.5), f(f(y0 - y1) * 0.5)];
            const [tx, ty] = [f(f(cos * mx) + f(sin * my)), f(f(-sin * mx) + f(cos * my))];
            const fit = f(f(f(tx * tx) / f(rx * rx)) + f(f(ty * ty) / f(ry * ry)));
            const grow = fit > 1 ? f(Math.sqrt(fit)) : 1;
            const [sx, sy] = [f(Math.abs(rx) * grow), f(Math.abs(ry) * grow)];
            const [a, b, c, d] = [f(f(1 / sx) * cos), f(f(1 / sx) * sin), f(f(1 / sy) * -sin), f(f(1 / sy) * cos)];
            const unit = (x, y) => [f(f(x * a) + f(y * b)), f(f(x * c) + f(y * d))];
            const back = ([x, y]) => [cos * sx * x - sin * sy * y, sin * sx * x + cos * sy * y];
            const [u1, u2] = [unit(x0, y0), unit(x1, y1)];
            const [dx, dy] = [f(u2[0] - u1[0]), f(u2[1] - u1[1])];
            const root = f(Math.sqrt(Math.max(f(f(1 / f(f(dx * dx) + f(dy * dy))) - 0.25), 0)));
            const scale = sweep === large ? -root : root;
            const [cx, cy] = [f(f(f(u1[0] + u2[0]) * 0.5) - f(dy * scale)), f(f(f(u1[1] + u2[1]) * 0.5) + f(dx * scale))];
            const start = f(Math.atan2(f(u1[1] - cy), f(u1[0] - cx)));
            const full = 2 * f(Math.PI);
            let sweepAngle = f(f(Math.atan2(f(u2[1] - cy), f(u2[0] - cx))) - start);
            if (sweepAngle < 0 && sweep === 1) sweepAngle = f(sweepAngle + full);
            else if (sweepAngle > 0 && sweep === 0) sweepAngle = f(sweepAngle - full);
            if (Math.abs(sweepAngle) < Math.PI / 1e6) return [];
            const segments = Math.ceil(Math.abs(f(sweepAngle / f(full / 3))));
            const step = sweepAngle / segments;
            const t = Math.tan(step / 2);
            const points = [];
            for (let k = 1; k <= segments; k++) {
              const [ex, ey] = [Math.cos(start + k * step), Math.sin(start + k * step)];
              points.push(back([cx + ex + t * ey, cy + ey - t * ex]));
              if (k < segments) points.push(back([cx + ex, cy + ey]));
            }
            return points;
          };
          const PATH_ARITY = { M: 2, L: 2, H: 1, V: 1, C: 6, S: 4, Q: 4, T: 2, A: 7, Z: 0 };
          const pathPointsOf = (data) => {
            const tokens = pathTokensOf(data);
            const points = [];
            let at = [0, 0];
            let start = at;
            let command = "";
            let previous = "";
            let lastControl = at;
            const reflected = (kinds) => (previous !== "" && kinds.includes(previous) ? [2 * at[0] - lastControl[0], 2 * at[1] - lastControl[1]] : at);
            for (let i = 0; i < tokens.length; ) {
              const letter = /^[A-Za-z]$/.test(tokens[i]);
              if (letter) command = tokens[i++];
              const kind = command.toUpperCase();
              const arity = PATH_ARITY[kind];
              if (arity === undefined || (arity === 0 && !letter)) break;
              // Compact arc flags ("011") would tokenize as one number.
              if (kind === "A" && !tokens.slice(i + 3, i + 5).every((flag) => flag === "0" || flag === "1")) return null;
              const args = tokens.slice(i, i + arity).map(Number);
              if (args.length < arity || args.some(Number.isNaN)) break;
              i += arity;
              const [ox, oy] = command === kind ? [0, 0] : at;
              const point = (k) => [ox + args[k], oy + args[k + 1]];
              if (kind !== "M") points.push(at);
              if (kind === "C" || kind === "S") {
                points.push(kind === "C" ? point(0) : reflected("CS"));
                lastControl = point(arity - 4);
                points.push(lastControl);
              } else if (kind === "Q" || kind === "T") {
                lastControl = kind === "Q" ? point(0) : reflected("QT");
                points.push(lastControl);
              } else if (kind === "A") {
                points.push(...arcPointsOf(at, args, point(5)));
              }
              if (kind === "Z") at = start;
              else if (kind === "H") at = [ox + args[0], at[1]];
              else if (kind === "V") at = [at[0], oy + args[0]];
              else at = point(arity - 2);
              if (kind === "M") {
                start = at;
                command = command === "m" ? "l" : "L";
              } else {
                points.push(at);
              }
              previous = kind;
            }
            return points;
          };
          const geometryBoxOf = (el, tag, style, box, matrix) => {
            let points = null;
            if (tag === "path") {
              points = pathPointsOf(pathDataOf(el, style));
            } else if (tag === "line") {
              points = [[el.x1.animVal.value, el.y1.animVal.value], [el.x2.animVal.value, el.y2.animVal.value]];
            } else if (tag === "polyline" || tag === "polygon") {
              const list = el.animatedPoints;
              points = Array.from({ length: list.numberOfItems }, (_, k) => [list.getItem(k).x, list.getItem(k).y]);
            }
            return points === null || points.length === 0 ? mappedBox(matrix, box, 0) : boxAround(points.map((point) => mappedPoint(matrix, point)));
          };
          const typedLengthOf = (value, percent) => {
            const of = (part) => typedLengthOf(part, percent);
            if (value instanceof CSSUnitValue) {
              if (value.unit === "percent") return (value.value / 100) * percent;
              return value.unit === "px" || value.unit === "number" ? value.value : Number.NaN;
            }
            if (value instanceof CSSMathSum) return Array.from(value.values, of).reduce((sum, part) => sum + part, 0);
            if (value instanceof CSSMathProduct) return Array.from(value.values, of).reduce((product, part) => product * part, 1);
            if (value instanceof CSSMathNegate) return -of(value.value);
            if (value instanceof CSSMathInvert) return 1 / of(value.value);
            if (value instanceof CSSMathMin) return Math.min(...Array.from(value.values, of));
            if (value instanceof CSSMathMax) return Math.max(...Array.from(value.values, of));
            if (value instanceof CSSMathClamp) return Math.max(of(value.lower), Math.min(of(value.value), of(value.upper)));
            return Number.NaN;
          };
          const viewportSizeOf = (svg) => {
            if (svg === null || svg === undefined) return [0, 0];
            const style = svg.ownerSVGElement === null ? styleOf(svg) : undefined;
            if (style === undefined) return [svg.width.baseVal.value, svg.height.baseVal.value];
            const px = (value) => Number.parseFloat(value) || 0;
            if (style.boxSizing !== "border-box") return [px(style.width), px(style.height)];
            return [
              px(style.width) - px(style.paddingLeft) - px(style.paddingRight) - px(style.borderLeftWidth) - px(style.borderRightWidth),
              px(style.height) - px(style.paddingTop) - px(style.paddingBottom) - px(style.borderTopWidth) - px(style.borderBottomWidth),
            ];
          };
          const dividesByW = (el) => {
            if (typeof DOMMatrix !== "function") return false;
            for (let at = el; at !== null; at = isTopLayer(at) ? null : flatParentOf(at)) {
              const transform = styleOf(at)?.transform ?? "none";
              if (!transform.startsWith("matrix3d")) continue;
              const m = new DOMMatrix(transform);
              if (m.m34 !== 0 || m.m44 !== 1) return true;
            }
            return false;
          };
          const strokeRectOf = (el, style) => {
            if (rawGetBBox === undefined || rawGetScreenCTM === undefined || rawGetCTM === undefined) return undefined;
            if (style === undefined || style.stroke === "none") return undefined;
            if (typeof SVGGeometryElement !== "function" || !isA(el, SVGGeometryElement)) return undefined;
            layOutSkippedContent();
            if (clientRectsOf(el).length === 0) return undefined;
            const box = rawGetBBox.call(el);
            const tag = localOf(el);
            let joins = false;
            if (tag === "path") {
              const shape = pathShapeOf(el, style).replace(/^(?:Mnn)+(?=M)/, "");
              if (!shape.startsWith("M")) return undefined;
              joins = !/^Mnn(?:L?nn|[HV]n)$/.test(shape);
            } else if (tag === "polyline" || tag === "polygon") {
              const points = el.animatedPoints.numberOfItems;
              if (points === 0) return undefined;
              joins = tag === "polygon" || points !== 2;
            } else if (tag !== "line" && (box.width <= 0 || box.height <= 0)) {
              return undefined;
            }
            const viewportDiagonal = () => {
              const viewport = el.ownerSVGElement;
              const viewBox = viewport?.viewBox.baseVal;
              const [w, h] = viewBox !== undefined && viewBox !== null && viewBox.width > 0 && viewBox.height > 0
                ? [viewBox.width, viewBox.height]
                : viewportSizeOf(viewport);
              return Math.sqrt((w * w + h * h) / 2);
            };
            let width = Number.parseFloat(style.strokeWidth);
            if (style.strokeWidth.endsWith("%")) {
              width = (width / 100) * viewportDiagonal();
            } else if (Number.isNaN(width) && rawComputedStyleMap !== undefined) {
              const value = rawComputedStyleMap.call(el).get("stroke-width");
              width = value instanceof CSSNumericValue ? typedLengthOf(value, viewportDiagonal()) : Number.NaN;
            }
            if (!(width > 0)) return undefined;
            let factor = 1;
            if (tag !== "rect" && tag !== "circle" && tag !== "ellipse" && style.strokeLinecap === "square") factor = Math.SQRT2;
            if (joins && style.strokeLinejoin === "miter") factor = Math.max(factor, Number.parseFloat(style.strokeMiterlimit) || 4);
            const grow = (width / 2) * factor;
            const screenCTMOmitsZoom = globalThis.CSS.supports("-moz-appearance", "none");
            const screenOf = (target) => {
              const ctm = rawGetScreenCTM.call(target);
              if (ctm === null) return null;
              const z = screenCTMOmitsZoom ? cssZoomOf(target) : 1;
              return [ctm.a * z, ctm.b * z, ctm.c * z, ctm.d * z, ctm.e, ctm.f];
            };
            const screen = screenOf(el);
            if (screen === null) return undefined;
            let root = el.ownerSVGElement;
            while (root?.ownerSVGElement) root = root.ownerSVGElement;
            // No affine matrix maps a shape under a perspective, so the browser's own quads of it answer.
            if (typeof rawGetBoxQuads === "function" && root !== null && (transformMatrixOf(root) === null || dividesByW(root))) {
              const corners = rawGetBoxQuads.call(el).flatMap((quad) => [quad.p1, quad.p2, quad.p3, quad.p4].map((p) => [p.x, p.y]));
              return corners.length === 0 ? undefined : boxAround(corners);
            }
            if (style.vectorEffect !== "non-scaling-stroke") return mappedBox(screen, box, grow);
            const rootScreen = root === null ? null : screenOf(root);
            const rootViewBox = root === null ? null : rawGetCTM.call(root);
            const fromScreen = rootScreen === null ? null : inverseOf(rootScreen);
            if (rootViewBox === null || fromScreen === null) return undefined;
            const [a, b, c, d] = productOf(productOf(affineOf(rootViewBox), fromScreen), screen);
            const toViewport = [a, b, c, d, 0, 0];
            const fromViewport = inverseOf(toViewport);
            if (fromViewport === null) return undefined;
            return mappedBox(screen, mappedBox(fromViewport, geometryBoxOf(el, tag, style, box, toViewport), grow), 0);
          };
          // No layout box at all (display: none on it or an ancestor, any
          // display: contents element) is no rect, as Playwright's
          // boundingBox() answers null; a box with no size, or one
          // visibility: hidden keeps, is still a rect.
          const rectOf = (el) => {
            const box = boundingRectOf(el);
            if (!(box.width > 0 || box.height > 0) && clientRectsOf(el).length === 0) return null;
            return { x: box.x, y: box.y, width: box.width, height: box.height };
          };
          // Where the padding box of a laid-out element starts in the viewport, or null when it has no border.
          // getBoundingClientRect() returns viewport CSS pixels (scaled by effective CSS zoom and transforms), whereas
          // computed border widths are in unscaled element CSS pixels. Read axis scales from CSS scale and transform
          // matrices (never AABB width/height ratios, which skew inflates). Under a linear map, each axis of the bounding
          // rect starts at the box corner that minimizes it, so each inset sums the two borders at that corner, scaled by
          // their matrix terms. With no such map (3D), the zoomed border widths stand in.
          const originOf = (el, style, rect) => {
            const zoom = cssZoomOf(el);
            const rawBorderLeft = Number.parseFloat(style?.borderLeftWidth ?? "") || 0;
            const rawBorderTop = Number.parseFloat(style?.borderTopWidth ?? "") || 0;
            const rawBorderRight = Number.parseFloat(style?.borderRightWidth ?? "") || 0;
            const rawBorderBottom = Number.parseFloat(style?.borderBottomWidth ?? "") || 0;
            if (rawBorderLeft + rawBorderTop + rawBorderRight + rawBorderBottom === 0) return null;
            const [ma, mb, mc, md] = transformMatrixOf(el) ?? [1, 0, 0, 1];
            const borderLeft = ((ma < 0 ? rawBorderRight : rawBorderLeft) * Math.abs(ma) + (mc < 0 ? rawBorderBottom : rawBorderTop) * Math.abs(mc)) * zoom;
            const borderTop = ((mb < 0 ? rawBorderRight : rawBorderLeft) * Math.abs(mb) + (md < 0 ? rawBorderBottom : rawBorderTop) * Math.abs(md)) * zoom;
            return borderLeft === 0 && borderTop === 0 ? null : { x: rect.x + borderLeft, y: rect.y + borderTop };
          };
          // The nodes an element renders in its place: a shadow host's shadow
          // tree, a slot's assigned nodes or else its fallback content, any
          // other element's children.
          const renderedChildrenOf = (el) => {
            const shadow = shadowOf(el);
            if (shadow) return [...childNodesOf(shadow)];
            if (isA(el, HTMLSlotElement)) {
              const assigned = el.assignedNodes();
              if (assigned.length > 0) return assigned;
            }
            return [...childNodesOf(el)];
          };
          // An element's whole text content as upstream's read-semantics domTextOf reads it (domTextOf here is the bounded one): its DOM text, input button values,
          // and an open shadow root's text, whitespace as written.
          const rawTextOf = (el) => {
            let out = "";
            const read = (node) => {
              if (node.nodeType === 1) {
                if (skip.has(tagOf(node))) return;
                if (isA(node, HTMLInputElement) && (node.type === "button" || node.type === "submit" || node.type === "reset")) {
                  out += valueOf(node);
                  return;
                }
              }
              for (const child of childNodesOf(node)) {
                if (child.nodeType === 3) out += child.nodeValue ?? "";
                else if (child.nodeType === 1) read(child);
              }
              if (node.nodeType === 1) {
                const open = openShadowOf(node);
                if (open !== null) read(open);
              }
            };
            read(el);
            return out;
          };
          // What a label query finds an element by, as Playwright's getByLabel does: its aria-label, the elements its
          // aria-labelledby names, and the labels it is associated with. Its content, title, and placeholder are no label.
          const labelsOf = (el) => {
            const labels = [];
            const ariaLabel = getAttr(el, "aria-label");
            if (ariaLabel !== null && ariaLabel.trim() !== "") labels.push(ariaLabel.trim());
            for (const name of referencedNamesOf(el, nameWalk([], false)) ?? []) labels.push(name);
            for (const label of associatedLabels(el)) {
              const text = nameTextOf(label, false);
              if (text !== "") labels.push(text);
            }
            const shown = labels.map(withoutGlyphs).filter((label) => label !== "");
            for (const label of shown.slice()) {
              const unbroken = label.replace(/[\u200b\u00ad]/g, "");
              if (unbroken !== label && unbroken.trim() !== "") shown.push(unbroken);
            }
            return shown;
          };
          // An element's DOM text as Playwright's text engine reads it: every descendant's text in place, with no
          // separator where one block ends and the next begins (innerText puts a line break there), and a button
          // input's value standing for its text. Script and style text is no text. Read to a bound, then cut.
          const domTextBound = 8192;
          const domTextOf = (el, limit) => {
            let out = "";
            const read = (node) => {
              if (out.length > domTextBound) return;
              if (node.nodeType === 3) out += node.nodeValue ?? "";
              if (node.nodeType !== 1 || skip.has(tagOf(node))) return;
              if (isA(node, HTMLInputElement) && (node.type === "button" || node.type === "submit")) {
                out += valueOf(node);
                return;
              }
              for (const child of renderedChildrenOf(node)) read(child);
            };
            read(el);
            return cut(out, limit);
          };
          // Upstream's read(element, { mode: 'hidden' }): whether one element reads as shown, as the tree reads it. A node is hidden when
          // it is (hidden), or an ancestor in the flat tree hides its subtree (display: none, content-visibility: hidden), which is the
          // verdict the tree walk carries down as parentHidden; it is not shown when it lays out a box with no size either (the tree's
          // emptyBox), except an option. The engine's own isNodeVisible reads Hidden and a located node's box with no size.
          const shownInTree = (el) => {
            for (let parent = flatParentOf(el); parent !== null; parent = flatParentOf(parent)) {
              if (hidesSubtreeForVisibility(parent, getComputedStyle(parent))) return false;
            }
            if (hidden(el)) return false;
            if (tagOf(el) === "OPTION") return true;
            const box = rectOf(el);
            return box === null || (box.width > 0 && box.height > 0);
          };
          // Upstream's isDrawnByLabel (in-page/read-semantics.ts): a checkbox or radio with no box under a shown label of its own that
          // draws it, as in Element Plus. A tap clicks the label in its place (PageScript.PickStandIn), which needs a box (so not
          // display: contents) and refuses when the label's centre lands on a link or other control. This rule is stricter: a label that
          // is one, or holds one anywhere, does not count.
          const isDrawnByLabel = (el, style) => {
            if (!isA(el, HTMLInputElement) || (el.type !== "checkbox" && el.type !== "radio")) return false;
            if (style.visibility !== "visible") return false;
            // A slotted element is skipped with the slot it renders in (upstream's isSkippedContent steps with flatParentOf).
            for (let parent = flatParentOf(el); parent !== null; parent = flatParentOf(parent)) {
              if (hidesSubtreeForVisibility(parent, getComputedStyle(parent))) return false;
            }
            const INTERACTIVE = 'a,button,input,select,textarea,summary,[contenteditable],[role="button"],[role="link"]';
            return associatedLabels(el).some((label) =>
              getComputedStyle(label).display !== "contents" &&
              shownInTree(label) &&
              !elMatches(label, INTERACTIVE) &&
              ![...label.querySelectorAll(INTERACTIVE)].some((inner) => inner !== el));
          };
          const isInFlatTree = (el, container) => {
            for (let current = el; current !== null; current = flatParentOf(current)) {
              if (current === container) return true;
            }
            return false;
          };
          // Upstream's ownedTargetsOf.
          const ownedTargetsOf = (owner) => {
            const owned = [];
            for (const id of (getAttr(owner, "aria-owns") ?? "").trim().split(/\s+/)) {
              const target = id === "" ? null : referencedElementOf(owner, id);
              if (target !== null && owned.indexOf(target) === -1 && !isInFlatTree(document.documentElement, target)) owned.push(target);
            }
            return owned;
          };
          // Upstream's isDrawnByLabelOrOwned.
          const isDrawnByLabelOrOwned = (el, style) =>
            isDrawnByLabel(el, style) || (style?.visibility === "visible" && ownedTargetsOf(el).some((target) => !hidden(target)));
          // Upstream's isInsideButtonOrLink.
          const isInsideButtonOrLink = (el) => {
            for (let at = flatParentOf(el); at !== null; at = flatParentOf(at)) {
              const role = implicitRole(at);
              // shownInTree is upstream's !isHidden: a button or link with no box lists nothing that could stand for the glyph.
              if ((role === "button" || role === "link") && (shownInTree(at) || isDrawnByLabelOrOwned(at, styleOf(at)))) return true;
            }
            return false;
          };
          // Upstream's hasGeneratedContent: a glyph ::before or ::after draws, outside a button or link that already stands for it.
          const hasGeneratedContent = (el) => {
            const view = ownerDocOf(el).defaultView;
            if (view === null || isInsideButtonOrLink(el)) return false;
            return ["::before", "::after"].some((pseudo) => {
              const style = view.getComputedStyle(el, pseudo);
              return style.display !== "none" && style.visibility === "visible" && style.opacity !== "0" && !/^(none|normal|"\s*")$/.test(style.content);
            });
          };
          // Upstream's formulaTextOf: a MathML formula's text on one line.
          const formulaTextOf = (el) => foreignTextOf(el, false, "").replace(/\s+/g, " ").trim();
        """;

    /// <summary>
    /// Upstream's <c>read(element, { mode: 'node' })</c> and the projection both modes share: what the reader reports for one element, as
    /// <c>fieldsOf</c>, with the state the walk carries down (hidden, aria-hidden, the focused element) given in, and as <c>nodeOf</c> for one
    /// element on its own, whose hidden state it reads up the flat tree. Port-only name: upstream's reader is one function with a mode, this
    /// one a fragment that follows <see cref="Prelude"/>. The tree walk (<see cref="PageScript.Collect"/>) adds its own fields (the ref, the
    /// line text, the inline nodes, the children); node mode is the full locator-read surface, so it cuts no text.
    /// </summary>
    public const string NodeMode = """
          const treeTextLimit = 512;
          // The element holding focus, through the shadow trees on the way down (upstream's focusedElement).
          const focusedElementOf = () => {
            let focused = document.activeElement;
            while (focused) {
              const inner = shadowOf(focused)?.activeElement ?? null;
              if (!inner) break;
              focused = inner;
            }
            return focused;
          };
          // A text limit cuts and collapses whitespace; none reads the text as it is.
          const clip = (value, limit) => limit === null ? value || "" : cut(value, limit);
          // A <details> reads its expanded state from open, whatever its role; any other element from aria-expanded.
          const expandedStateOf = (el) => {
            if (tagOf(el) === "DETAILS" && isHtml(el)) {
              return { expandedAbsent: false, expanded: hasAttribute.call(el, "open") };
            }
            const value = (getAttr(el, "aria-expanded") || "").toLowerCase();
            return { expandedAbsent: value !== "true" && value !== "false", expanded: value === "true" };
          };
          // A checkbox or radio with no size is no box on screen, as upstream's isHidden reads it.
          const isBoxlessCheckable = (el) => {
            if (!isNativeCheckable(el) || styleOf(el).display === "contents") return false;
            const box = boundingRectOf(el);
            return !(box.width > 0 && box.height > 0);
          };
          // Everything one element reports on its own. `state` carries what the caller knows about the element's place: whether it is hidden
          // (a tree walk carries it down), the focused element, the test id attribute, and the text limit (null for none).
          const fieldsOf = (el, role, state) => {
            const { isHidden, focused, testIdAttribute, textLimit, skipText, forLocator } = state;
            const isFrame = tagOf(el) === "IFRAME" || tagOf(el) === "FRAME";
            // Upstream's control state of the element itself, then the state of the
            // control a <label> or a button stands for, when the node read retargets.
            // Known by tag, not `instanceof`: a control adopted from another
            // frame keeps that frame's prototypes.
            const control = isHtml(el) ? tagOf(el).toLowerCase() : "";
            // Upstream's projection: a node read follows a label and reads a value widget, a tree read does neither and reads
            // an option's value.
            const nodeRead = state.followLabel === true;
            const own = controlStateOf(el, textLimit, nodeRead, !nodeRead);
            const target = nodeRead ? readTargetOf(el) : el;
            const followed = target === el ? own : controlStateOf(target, null, nodeRead, !nodeRead);
            // Upstream's value: a nested value widget's own value wins, else the
            // followed control's value.
            let value = target !== el && isValueWidget(el) ? own.value : followed.value;
            // Upstream's checked: the followed control's checked, or false when
            // the followed control is a checkable role with no state reported.
            let checked = followed.checked;
            if (checked === null && target !== el && ARIA_CHECKED_ROLES.indexOf(implicitRole(target) ?? "") !== -1) checked = false;
            let disabled = target === el ? disabledOf(el) : disabledOf(target);
            let readonly = target === el ? readOnlyOf(el, role) : readOnlyOf(target, roleOf(target));
            const type = (getAttr(el, "type") || "").toLowerCase();
            const autocomplete = (getAttr(el, "autocomplete") || "").toLowerCase();
            const secure = matchesSecureField(el) || type === "password" || autocomplete === "current-password";
            const inputPurpose = secure ? "password"
              : autocomplete === "username" ? "username"
              : autocomplete === "current-password" || autocomplete === "new-password" ? "password"
              : autocomplete === "one-time-code" ? "one-time-code"
              : null;
            // Upstream's read: a stroked SVG shape's box takes in its stroke.
            const stroked = strokeRectOf(el, styleOf(el));
            const nodeRect = stroked === undefined ? rectOf(el) : stroked.width > 0 || stroked.height > 0 || clientRectsOf(el).length > 0 ? stroked : null;
            const name = isFrame ? cut(getAttr(el, "title") || "", 256) || null : nameOf(el, role, forLocator);
            const level = levelOf(el, role);
            // A role query filters on the element's own states, not the ones of the control it stands for.
            let ariaRead;
            if (state.allRead === true && target !== el && (role !== null || ariaRoleOf(el) !== null)) {
              const ownDisabled = disabledOf(el);
              if (ownDisabled !== disabled || own.checked !== checked) {
                ariaRead = { role, name, level, states: { disabled: ownDisabled, checked: own.checked ?? false } };
              }
            }
            return {
              ...(ariaRead === undefined ? {} : { ariaRead }),
              role,
              name,
              // A leaf keeps its own text too: a labelled status or button
              // reads its content, not its label, as upstream's node read
              // does. A secure field withholds it. innerText is empty for a
              // node that does not render, and for a textarea; its DOM text is
              // what a text query matches.
              text: secure ? ""
                // A textarea's DOM text is its default value, which a tree read leaves out once edited.
                : tagOf(el) === "TEXTAREA"
                  ? clip(nodeRead ? textContentOf(el) : "", textLimit)
                  : clip(skipText ? el.innerText : projectedText(el, styleOf(el), forLocator), textLimit),
              domText: secure ? "" : domTextOf(el, textLimit ?? domTextBound),
              labels: labelsOf(el),
              value: secure || (target !== el && isSecureField(target)) ? null : value,
              selection: el === focused && !secure ? selectedTextOf(el)?.slice(0, textLimit ?? Infinity) ?? null : null,
              testId: getAttr(el, testIdAttribute),
              placeholder: getAttr(el, "placeholder"),
              inputPurpose,
              level,
              disabled: disabled,
              checked: checked,
              mixed: isMixed(el, role),
              // Playwright's toBeEmpty: an input or textarea by its value as it is, any other element by its trimmed text content.
              empty: !secure && ((localOf(el) === "input" || localOf(el) === "textarea") && isHtml(el) ? valueOf(el) === "" : (textContentOf(el) ?? "").trim() === ""),
              ...expandedStateOf(el),
              selected: control === "option" ? !!selectedOf(el) : (getAttr(el, "aria-selected") || "").toLowerCase() === "true",
              pressed: (getAttr(el, "aria-pressed") || "").toLowerCase() === "true",
              focused: el === focused,
              hidden: isHidden,
              secure,
              readonly: readonly,
              frame: isFrame,
              attributes: projectedAttributesOf(el, secure, testIdAttribute),
              // Upstream's node read keeps the whole href; the tree's attributes reduce it to origin and path.
              wholeHref: getAttr(el, "href"),
              rect: nodeRect,
              origin: nodeRect === null ? null : originOf(el, styleOf(el), nodeRect),
            };
          };
          // One element read on its own: hidden when it is or an ancestor in the flat tree hides its subtree, the verdict the tree
          // walk carries down.
          const nodeOf = (el, testIdAttribute) => {
            let isHidden = false;
            for (let parent = flatParentOf(el); parent !== null; parent = flatParentOf(parent)) {
              if (hidesSubtreeForVisibility(parent, getComputedStyle(parent))) isHidden = true;
            }
            return fieldsOf(el, roleOf(el), {
              isHidden: isHidden || hidden(el) || isBoxlessCheckable(el),
              focused: focusedElementOf(),
              testIdAttribute,
              textLimit: null,
              forLocator: true,
              followLabel: true,
            });
          };
        """;

    /// <summary>
    /// Upstream's <c>readSemanticsFunction</c> (<c>dom/in-page/read-semantics.ts</c>, assembled in <c>read-node.ts</c>): the shared
    /// in-page reader as one self-contained function an engine serializes into a page. <c>options.mode.kind</c> selects the read:
    /// <c>node</c> reads exactly one element (what <see cref="NodeMode"/>'s <c>nodeOf</c> reads), <c>hidden</c> answers that
    /// element's hidden verdict alone, <c>tree</c> walks the subtree for one observation and answers the flat node list with ids
    /// aligned (the web walk, <see cref="PageScript.Collect"/>, flattened: its nested roots under the root element, its inline
    /// companions left out, as upstream's tree read carries no inline nodes), and <c>all</c> walks every element under the root,
    /// hidden ones too, each read as <c>node</c> reads it, for locator resolution. <c>tree</c> and <c>all</c> take
    /// <c>maxNodes</c> and <c>idSeed</c>; <c>tree</c> also takes <c>nameLimit</c> and <c>textLimit</c>, which cut further what the
    /// walk already bounded (the reader's own bounds are <see cref="ObservationLimits.Name"/> and <see cref="ObservationLimits.Text"/>).
    /// An <c>all</c> read takes <c>keep</c>, the elements it lists though its walk does not read them (a caller already in the page
    /// sets it: the ones a selector matched), and marks each listed node under <c>aria-hidden</c> with <c>ariaHidden</c>. With
    /// <c>options.registry</c> naming a <c>Symbol.for</c> key (<see cref="ReadNode.RegistryKey"/>), the read returns no elements: it
    /// keeps each one in that registry, where the engine's node operations resolve ids, and returns each iframe's window by index.
    /// An engine without element handles (the Electron engine, #3171) runs this in the page's own world and builds the tree with
    /// <see cref="ProjectTree.AssembleTree"/>; the web engine embeds the fragments above in its own selector engines and walk.
    /// Port-only shape: the flat nodes carry the port reader's fields (states as fields, <c>domText</c>, <c>wholeHref</c>), not
    /// upstream's nested <c>RawNodeData</c>, and ids are the walk's <c>e</c>-stamps. Tree mode walks the element's document (the
    /// web walk's document), so an engine calls it on the document element, as upstream's document read does; and a secure field
    /// is marked by the reader's own rule (<see cref="ReadNode.SecureFieldSelector"/>), so <c>options.secureFieldSelector</c> is
    /// accepted for upstream's shape and not consulted.
    /// </summary>
    public const string Function = $$"""
        (element, options) => {
        {{PlainAttributeKey}}
        {{Prelude}}
        {{NodeMode}}
          const mode = options.mode;
          const testIdAttribute = options.testIdAttribute;
          // One element's hidden verdict, as nodeOf reads it: itself, or an ancestor in the flat tree that hides its subtree.
          const hiddenOf = (el) => {
            if (hidden(el)) return true;
            for (let parent = flatParentOf(el); parent !== null; parent = flatParentOf(parent)) {
              if (hidesSubtreeForVisibility(parent, getComputedStyle(parent))) return true;
            }
            return false;
          };
          if (mode.kind === "node") return nodeOf(element, testIdAttribute);
          if (mode.kind === "hidden") return hiddenOf(element);
          const maxNodes = mode.maxNodes;
          const nodes = [];
          const ids = [];
          const elements = [];
          const frames = [];
          let truncated = false;
          let nextId = mode.idSeed;
          // The engine's node operations find an element again by its id, for as long as it lives in this document. An entry goes
          // when the browser collects its element, so a page that re-renders for hours keeps none for the dead.
          const registry = (() => {
            if (options.registry === undefined) return undefined;
            const key = Symbol.for(options.registry);
            const kept = Reflect.get(globalThis, key);
            if (kept !== undefined) return kept;
            const refs = new Map();
            const collected = new FinalizationRegistry((id) => {
              if (refs.get(id)?.deref() === undefined) refs.delete(id);
            });
            const made = Object.assign(refs, { collected });
            Object.defineProperty(globalThis, key, { value: made, enumerable: false, configurable: false, writable: false });
            return made;
          })();
          const register = (id, el) => {
            if (registry === undefined || el === undefined || el === null) return;
            if (registry.get(id)?.deref() !== el) {
              registry.collected.register(el, id);
              registry.set(id, new WeakRef(el));
            }
          };
          const observation = () => registry === undefined ? { nodes, ids, truncated, elements } : { nodes, ids, truncated, frames };
          // The id lives on the element itself under a registry symbol: invisible to application code (no attribute, no enumerable
          // property), gone with the element, and readable by every later read of the same document. The tree walk stamps under the
          // same symbol, so an element keeps one id in both modes.
          const refKey = Symbol.for("e2e.observation.ref");
          const stamp = (el) => {
            let id = el[refKey];
            if (id === undefined) {
              id = "e" + nextId;
              nextId += 1;
              el[refKey] = id;
            }
            register(id, el);
            return id;
          };
          // The flat list's `frame` is an iframe's registry index, as upstream's; the fields' own `frame` (whether the element is
          // an iframe) answers apart from it.
          const flat = (fields) => {
            fields.isFrame = fields.frame;
            delete fields.frame;
            return fields;
          };
          const include = (el, parent, fields) => {
            nodes.push({ ...flat(fields), parent });
            ids.push(stamp(el));
            if (registry === undefined) elements.push(el);
            return nodes.length - 1;
          };
          // Where an iframe element's content box, the box its document's viewport fills, sits inside its border box: past the
          // border and the padding.
          const frameInsetOf = (el, style) => {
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
          };
          const frameSelectorOf = {{PageScript.FrameSelector}};
          const markFrame = (node, el, style) => {
            node.frameSelector = frameSelectorOf(el, testIdAttribute);
            node.frameInset = frameInsetOf(el, style);
            if (options.mode.kind === "all" && (style?.visibility !== "visible"
              || (rawCheckVisibility === undefined ? hidden(el) : !rawCheckVisibility.call(el)))) node.frameHidden = true;
            if (registry === undefined) return;
            node.frame = frames.length;
            frames.push(el.contentWindow);
          };
          // A checkbox or radio with no size is hidden, as upstream's isHidden reads it. The observation lists one its label draws as
          // shown, so a role query finds it all the same (upstream's roleHidden); none the tree walk drops whole (dropped) is kept.
          const markRoleHidden = (node, el, style, dropped) => {
            const boxless = isBoxlessCheckable(el);
            node.roleHidden = (node.hidden || boxless) && !(!dropped && isDrawnByLabel(el, style));
            if (boxless) node.hidden = true;
          };
          if (mode.kind === "all") {
            const keep = options.keep;
            const focused = focusedElementOf();
            // A hidden or renamed label can supply a different accessible name for a role query.
            const needsAccname = (target) =>
              isReferenceHidden(target) || hasAttribute.call(target, "aria-label") || hasAttribute.call(target, "aria-labelledby")
              || hasAttribute.call(target, "title") || (target.ariaLabelledByElements?.length ?? 0) > 0;
            // Role queries use stricter naming rules than the observation tree.
            const needsRoleName = (el, role) => {
              if (prohibitsName(role)) return true;
              if (associatedLabels(el).some(needsAccname)) return true;
              const caption = namingChildOf(el);
              if (caption !== undefined && needsAccname(caption)) return true;
              if (isButtonInput(el) || (isA(el, HTMLInputElement) && el.type === "file")) return true;
              return styleOf(el).display === "contents";
            };
            // Marks what a role query reads of a listed node beside its states: for an editing host its tag's role with the name and
            // level that role reads (ariaRead), which Playwright's role selector finds it by though the tree lists it as a textbox, and
            // the strict name of a role whose name the observation reads more loosely.
            const markRoleRead = (node, el) => {
              const ariaRole = ariaRoleOf(el);
              if (ariaRole !== node.role) {
                const raw = ariaRole === null ? null : nameAs(el, ariaRole, true);
                node.ariaRead = { ...node.ariaRead, role: ariaRole, name: reportedName(el, raw), level: ariaRole === null ? null : levelOf(el, ariaRole) };
                return;
              }
              if (node.role === null) return;
              if (needsRoleName(el, node.role)) {
                const name = reportedName(el, nameAs(el, node.role, true));
                if (name !== node.name) node.ariaRead = { ...node.ariaRead, role: node.role, name, level: node.level };
                return;
              }
            };
            // Each element read as node mode reads it, with the whole href kept in its attributes, as a locator read does.
            const fieldsFor = (el) => {
              const fields = fieldsOf(el, roleOf(el), { isHidden: hiddenOf(el), focused, testIdAttribute, textLimit: null, forLocator: true, followLabel: true, allRead: true });
              const href = getAttr(el, "href");
              if (href !== null) fields.attributes.href = href;
              // A locator read keeps every attribute, the test id's too, as upstream's all projection does.
              if (hasAttribute.call(el, testIdAttribute)) fields.attributes[testIdAttribute] = getAttr(el, testIdAttribute);
              // A range widget's value as a locator read reports it: an ARIA value, else a native progress or meter's own.
              if (fields.value == null && ["progressbar", "scrollbar", "slider", "spinbutton", "meter"].includes(fields.role)
                && !["input", "textarea", "select", "option"].includes(localOf(el))) {
                const filled = (name) => {
                  const text = getAttr(el, name);
                  return text === null || text.trim() === "" ? null : text;
                };
                let range = filled("aria-valuetext") ?? filled("aria-valuenow");
                if (range === null && isHtml(el) && (localOf(el) === "meter" || localOf(el) === "progress") && hasAttribute.call(el, "value")) {
                  const read = Object.getOwnPropertyDescriptor(localOf(el) === "progress" ? HTMLProgressElement.prototype : HTMLMeterElement.prototype, "value")?.get;
                  range = read === undefined ? null : String(read.call(el));
                }
                fields.value = range;
              }
              return fields;
            };
            // Candidate-filtered locator read (upstream's `filter` branch of the all mode): it skips the style reads, the name and text
            // reads and the serialization for elements that cannot match the query, and lists only the candidates, each under its
            // nearest listed ancestor. A role query never lists a hidden or aria-hidden element, as the resolver drops them anyway.
            const filter = mode.filter;
            const countSkipped = mode.countSkipped === true;
            if (filter != null) {
              const wantedRole = filter.kind === "role" ? String(filter.role ?? "").toLowerCase() : null;
              const parentOrHostOf = (el) => {
                if (parentElOf(el) !== null) return parentElOf(el);
                const root = rootNodeOf(el);
                return isA(root, ShadowRoot) ? root.host : null;
              };
              const isCheckable = (el) => isA(el, HTMLInputElement) && (el.type === "checkbox" || el.type === "radio");
              // What walkAll carries down as `dropped`: this element or one above it drops its whole subtree.
              const isDropped = memoizedUp((el) => parentOrHostOf(el), (el) => {
                if (hidesSubtree(el, styleOf(el)) || ariaHidden(el)) return true;
                if (slotPathOf(el).dropped) return true;
                const parent = parentOrHostOf(el);
                return parent !== null && isDropped(parent);
              });
              const matchesCandidate = (el, listed) => {
                switch (filter.kind) {
                  case "role": {
                    if (!listed) return false;
                    const role = roleOf(el);
                    return role !== null && role.toLowerCase() === wantedRole;
                  }
                  case "label":
                    return listed && (hasAttribute.call(el, "aria-label") || hasAttribute.call(el, "aria-labelledby") || associatedLabels(el).length > 0);
                  case "testId":
                    return hasAttribute.call(el, testIdAttribute);
                  case "placeholder":
                    return listed && hasAttribute.call(el, "placeholder");
                  case "displayValue": {
                    const control = isHtml(el) ? tagOf(el).toLowerCase() : "";
                    if (control === "input") return el.type !== "checkbox" && el.type !== "radio";
                    return control === "textarea" || control === "select";
                  }
                  case "keep":
                    return keep?.has(el) === true;
                }
                return false;
              };
              const includeCandidate = (el, parent, tag, ariaHiddenNow) => {
                const style = styleOf(el);
                if (filter.kind === "role") {
                  let isHiddenNow = hiddenOf(el);
                  if (!isHiddenNow && style.display !== "contents" && isCheckable(el)) {
                    const box = boundingRectOf(el);
                    if (!(box.width > 0 && box.height > 0)) isHiddenNow = true;
                  }
                  if (isHiddenNow && !(isCheckable(el) && !isDropped(el) && isDrawnByLabel(el, style))) return undefined;
                }
                if (nodes.length >= maxNodes) {
                  truncated = true;
                  return undefined;
                }
                const index = include(el, parent, fieldsFor(el));
                const node = nodes[index];
                if (ariaHiddenNow) node.ariaHidden = true;
                markRoleRead(node, el);
                markRoleHidden(node, el, style, isDropped(el));
                if (tag === "iframe" || tag === "frame") markFrame(node, el, style);
                return index;
              };
              const rootTag = tagOf(element).toLowerCase();
              const rootAriaHidden = ariaHidden(element);
              let rootIncluded = false;
              if (!(filter.kind === "role" && rootAriaHidden) && matchesCandidate(element, true)) {
                rootIncluded = includeCandidate(element, -1, rootTag, rootAriaHidden) !== undefined;
              }
              if (!rootIncluded) {
                // A placeholder root saves reading the document element's innerText on every filtered locate.
                const placeholderRoot = {
                  role: null, name: null, text: null, domText: null, labels: null, value: null, selection: null, testId: null,
                  placeholder: null, inputPurpose: null, level: null, disabled: false, checked: null,
                  mixed: false, empty: null, expandedAbsent: true, expanded: false, selected: false, pressed: false, focused: false,
                  hidden: true, secure: false, readonly: null, frame: false, attributes: {}, wholeHref: null, rect: null, origin: null,
                };
                const rootIndex = include(element, -1, placeholderRoot);
                if (rootAriaHidden) nodes[rootIndex].ariaHidden = true;
              }
              // Counting skipped elements rules out stopping at an aria-hidden subtree or the last selector match.
              let visited = 1;
              if (!countSkipped && filter.kind === "role" && rootAriaHidden) return observation();
              let remaining = -1;
              if (!countSkipped && filter.kind === "keep") {
                if (keep === undefined || keep.size === 0) return observation();
                remaining = keep.size - (keep.has(element) ? 1 : 0);
              }
              if (remaining === 0) return observation();
              const walkFiltered = (el, parent, aboveUnread, aboveAriaHidden) => {
                const tag = tagOf(el).toLowerCase();
                const unread = aboveUnread || isUnreadTag(el);
                const ariaHiddenNow = aboveAriaHidden || slotPathOf(el).ariaHidden || ariaHidden(el);
                const skipRole = filter.kind === "role" && ariaHiddenNow;
                if (skipRole && !countSkipped) return;
                const listed = !unread || keep?.has(el) === true || hasAttribute.call(el, testIdAttribute);
                if (countSkipped && listed) {
                  if (visited >= maxNodes) {
                    truncated = true;
                    return;
                  }
                  visited += 1;
                }
                let index = parent;
                if (!skipRole && matchesCandidate(el, listed)) {
                  const added = includeCandidate(el, parent, tag, ariaHiddenNow);
                  if (added !== undefined) {
                    index = added;
                    if (remaining > 0) remaining -= 1;
                  }
                }
                if (tag === "iframe" && listed) return;
                if (truncated || remaining === 0) return;
                const innerUnread = unread || (OPAQUE_TAGS.indexOf(tag) !== -1 && tag !== "svg" && tag !== "math");
                for (let child = firstElChild(el); child !== null; child = nextElSibling(child)) {
                  walkFiltered(child, index, innerUnread, ariaHiddenNow);
                  if (truncated || remaining === 0) return;
                }
                const shadow = shadowOf(el);
                if (shadow !== null) {
                  for (let child = shadow.firstElementChild; child !== null; child = nextElSibling(child)) {
                    walkFiltered(child, index, innerUnread, ariaHiddenNow);
                    if (truncated || remaining === 0) return;
                  }
                }
              };
              const rootAbove = rootAriaHidden;
              for (let child = firstElChild(element); child !== null; child = nextElSibling(child)) {
                walkFiltered(child, 0, false, rootAbove);
                if (truncated || remaining === 0) break;
              }
              return observation();
            }
            // Every element, hidden ones too: a locator finds a hidden element (and `toBeHidden` asks about it); a role query
            // leaves hidden ones out by their state, and off-tree ones by `ariaHidden`, as the harness's resolver does.
            const walkAll = (el, parent, above) => {
              if (truncated) return;
              const tag = tagOf(el).toLowerCase();
              const unread = above.unread || isUnreadTag(el);
              const style = styleOf(el);
              const slotPath = slotPathOf(el);
              const dropped = above.dropped || slotPath.dropped || hidesSubtree(el, style) || ariaHidden(el);
              const ariaHiddenNow = above.ariaHidden || slotPath.ariaHidden || ariaHidden(el);
              let index = parent;
              if (!unread || keep?.has(el) === true || hasAttribute.call(el, testIdAttribute)) {
                if (nodes.length >= maxNodes) {
                  truncated = true;
                  return;
                }
                index = include(el, parent, fieldsFor(el));
                const node = nodes[index];
                if (ariaHiddenNow) node.ariaHidden = true;
                markRoleRead(node, el);
                markRoleHidden(node, el, style, dropped);
                if (tag === "iframe" || tag === "frame") {
                  markFrame(node, el, style);
                  return;
                }
              }
              // A locator reaches into SVG and MathML (a focusable <mi>), whose parts the model's read leaves out.
              const inner = { unread: unread || (OPAQUE_TAGS.indexOf(tag) !== -1 && tag !== "svg" && tag !== "math"), dropped, ariaHidden: ariaHiddenNow };
              for (const child of childrenOf(el)) walkAll(child, index, inner);
              const shadow = shadowOf(el);
              if (shadow !== null) {
                for (const child of childrenOf(shadow)) walkAll(child, index, inner);
              }
            };
            const rootStyle = styleOf(element);
            const rootIndex = include(element, -1, fieldsFor(element));
            const root = {
              unread: false,
              dropped: hidesSubtree(element, rootStyle) || ariaHidden(element),
              ariaHidden: ariaHidden(element),
            };
            if (root.ariaHidden) nodes[rootIndex].ariaHidden = true;
            markRoleRead(nodes[rootIndex], element);
            for (const child of childrenOf(element)) walkAll(child, rootIndex, root);
            return observation();
          }
          if (mode.kind === "tree") {
            // The web walk, flattened: its roots under the root element, each node followed by its children, the inline companions
            // (nodes of text under their owner, for a text query) left out. The root takes the first id, so the walk starts after it.
            const rootIsDocument = tagOf(element) === "HTML";
            const rootFields = fieldsOf(element, rootIsDocument ? "document" : roleOf(element), {
              isHidden: hiddenOf(element),
              focused: focusedElementOf(),
              testIdAttribute,
              textLimit: mode.textLimit ?? treeTextLimit,
              followLabel: false,
            });
            if (rootIsDocument) rootFields.name = ownerDocOf(element).title || null;
            // Every node of the walk reads its own line only; the document element, with no text of its own, has none.
            if (rootFields.text != null && directTextOf(element) === "") rootFields.text = "";
            if (mode.nameLimit != null && rootFields.name != null) rootFields.name = cut(rootFields.name, mode.nameLimit);
            if (mode.textLimit != null && rootFields.text != null) rootFields.text = cut(rootFields.text, mode.textLimit);
            rootFields.empty = null;
            const rootIndex = include(element, -1, rootFields);
            const collect = {{PageScript.Collect}};
            const collected = collect({ seed: nextId, max: maxNodes, testIdAttribute, publish: true });
            truncated = collected.truncated;
            nextId = collected.next;
            const byId = new Map();
            (collected.ids ?? []).forEach((id, position) => byId.set(id, collected.elements?.[position]));
            const visit = (list, parent) => {
              for (const raw of list) {
                const fields = { ...raw };
                delete fields.children;
                delete fields.inline;
                delete fields.ref;
                flat(fields);
                fields.text = raw.ownText ?? raw.text ?? null;
                fields.empty = null;
                if (mode.nameLimit != null && fields.name != null) fields.name = cut(fields.name, mode.nameLimit);
                if (mode.textLimit != null && fields.text != null) fields.text = cut(fields.text, mode.textLimit);
                const index = nodes.length;
                nodes.push({ ...fields, parent });
                ids.push(raw.ref);
                const el = byId.get(raw.ref);
                if (registry === undefined) elements.push(el);
                else register(raw.ref, el);
                if (raw.frame) {
                  const node = nodes[index];
                  node.frameSelector = frameSelectorOf(el, testIdAttribute);
                  node.frameInset = frameInsetOf(el, styleOf(el));
                  if (registry !== undefined) {
                    node.frame = frames.length;
                    frames.push(el.contentWindow);
                  }
                }
                visit(raw.children ?? [], index);
              }
            };
            visit(collected.roots ?? [], rootIndex);
            return observation();
          }
          throw new Error("readSemanticsFunction mode " + mode.kind);
        }
        """;
}
