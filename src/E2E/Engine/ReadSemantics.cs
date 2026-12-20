// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

// Upstream's in-page/read-semantics.ts, the part that reads one element on its own: role, accessible name, state,
// labels, DOM text, attributes and rect. It is a fragment of function-body declarations, not a function of its own, so
// the tree reader (PageScript.Collect) and the selector engines embed it first (upstream's e2e-label and e2e-shown embed
// readSemanticsFunction and call it in mode node and hidden: here LabelSelector calls labelsOf and ShownSelector calls
// HiddenMode); each embedding has its own memo caches. A helper here reads the element it is given
// and no walk state: it closes over nothing the walk owns, and takes what the walk keeps as arguments (domTextOf its
// text limit, attributesOf the test id attribute). Function below assembles the fragments into upstream's one shared
// reader, with its tree and all modes, for an engine that holds no element handles to call as a whole.
internal static class ReadSemantics
{
    /// <summary>
    /// The name an attribute is read under, for the web engine only (.NET-only): Playwright for .NET tags each object it returns with a
    /// <c>$id</c> reference tag, so a <c>$</c>-leading name gains one more <c>$</c> to stay apart from it, and
    /// <c>WebEngine.DropReferenceTags</c> takes it back after deserializing. The shared reader (<see cref="Function"/>) keeps the name.
    /// </summary>
    public const string EscapedAttributeKey = """
          const attributeKey = (name) => (name.startsWith("$") ? "$" + name : name);
        """;

    /// <summary>The name an attribute is read under everywhere but the web engine's tree reader: as the page spells it.</summary>
    public const string PlainAttributeKey = """
          const attributeKey = (name) => name;
        """;

    public const string Prelude = """
          // A named form control can shadow a method on its form (upstream's hasAttribute).
          const hasAttribute = Element.prototype.hasAttribute;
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
          const closedRoots = globalThis[Symbol.for("e2e.closedShadowRoots")];
          const shadowOf = (el) => el.shadowRoot ?? closedRoots?.get(el) ?? null;
          const hasOwnName = (el) => ["aria-label", "aria-labelledby", "title"].some((attribute) => (el.getAttribute(attribute) || "").trim() !== "");
          // A shadow tree sits inside its host's sections, so the scope goes up through the hosts.
          const pageLevel = (el) => {
            for (let current = el; current; ) {
              if (current.closest("article, aside, main, nav, section, [role~=article], [role~=complementary], [role~=main], [role~=navigation], [role~=region]") !== null) return false;
              const root = current.getRootNode();
              current = root instanceof ShadowRoot ? root.host : null;
            }
            return true;
          };
          // Tags a contenteditable never makes an editing host: a drawn or embedded
          // surface, a void element, and a native control with a value of its own.
          // Named and shaped as upstream's OPAQUE_TAGS and NON_HOST_TAGS in read-semantics.ts.
          const OPAQUE_TAGS = ["svg", "math", "canvas", "video", "audio"];
          const NON_HOST_TAGS = [...OPAQUE_TAGS, "iframe", "img", "hr", "br", "wbr", "area", "a", "button", "input", "textarea", "select"];
          const isEditingHost = (el) => el instanceof HTMLElement && el.isContentEditable && NON_HOST_TAGS.indexOf(el.tagName.toLowerCase()) === -1
            && !(el.parentElement instanceof HTMLElement && el.parentElement.isContentEditable)
            // Port only: a document in designMode makes <html> editable, and the page is not a control.
            && el !== el.ownerDocument.documentElement;
          // The text selected inside a focused field: the slice between a field's
          // selection ends, or the document selection inside an editing host.
          // Null for a collapsed caret.
          const selectedTextOf = (el) => {
            if (el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement) {
              const start = el.selectionStart;
              const end = el.selectionEnd;
              if (start === null || end === null || start === end) return null;
              return el.value.slice(Math.min(start, end), Math.max(start, end));
            }
            if (!isEditingHost(el)) return null;
            const selection = el.ownerDocument.getSelection();
            if (selection === null || selection.rangeCount === 0 || selection.isCollapsed || !el.contains(selection.getRangeAt(0).commonAncestorContainer)) return null;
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
          // Upstream's isHtml: an HTML element; an SVG slot or a foreign summary does nothing.
          const isHtml = (node) => node.namespaceURI === "http://www.w3.org/1999/xhtml";
          // Upstream's skipsContents: whether an element with this style renders nothing under it. In SVG only an outermost svg, one whose
          // parent is not SVG or is a foreignObject, has a box for content-visibility to act on, and as a replaced element it skips whatever
          // its display. An HTML button or fieldset also makes a box of its own short of display: contents.
          const skipsContents = (el, style) => {
            if (style?.getPropertyValue("content-visibility") !== "hidden") return false;
            const svg = "http://www.w3.org/2000/svg";
            if (el.namespaceURI === svg) return el.localName === "svg" && (el.parentElement?.namespaceURI !== svg || el.parentElement.localName === "foreignObject");
            if (!BOXES_THAT_SKIP_NOTHING.has(style.display)) return true;
            return (el.localName === "button" || el.localName === "fieldset") && el.namespaceURI === "http://www.w3.org/1999/xhtml" && style.display !== "contents";
          };
          // Upstream's closedSlots: a tracked closed root's HTML slots, read once per root in a read: by name, the first slot of each name in
          // tree order, as named assignment picks it; in a root that assigns by hand, by each element a slot holds. A named lookup never lists
          // what a slot holds, so a locator's read of one match costs one pass over the root's slots.
          const closedSlots = new Map();
          // Upstream's slotOf: assignedSlot, which a closed root hides from the outside, else the tracked closed root's slot for the element.
          const slotOf = (el) => {
            if (el.assignedSlot !== null) return el.assignedSlot;
            const host = el.parentElement;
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
          // Upstream's firstSummaryOf: a details element's summary, its first HTML summary child.
          const firstSummaryOf = memoized((details) => {
            // One read of the children, not a step per sibling, so a wide details costs one pass for the whole read.
            for (const child of details.children) {
              if (child.localName === "summary" && isHtml(child)) return child;
            }
            return null;
          });
          // Upstream's foldsBody: whether a details element hides its body: its ::details-content skips its contents (skipsContents), so page
          // CSS can show a closed body. Without that pseudo element, the open attribute decides.
          const foldsBody = memoized((details) => {
            const style = details.ownerDocument.defaultView?.getComputedStyle(details, "::details-content");
            const skip = style?.getPropertyValue("content-visibility") ?? "";
            return skip === "" ? !hasAttribute.call(details, "open") : skipsContents(details, style);
          });
          // Upstream's isInClosedDetails: content a closed details folds away: anything under it in the flat tree, slotted and shadow content
          // included, outside its summary. Every details on the way up is asked. Known by name, not instanceof, so one adopted from another
          // frame still counts.
          const isInClosedDetails = memoized((el) => {
            const parent = flatParentOf(el);
            if (parent === null) return false;
            if (parent.localName === "details" && isHtml(parent) && foldsBody(parent) && firstSummaryOf(parent) !== el) return true;
            return isInClosedDetails(parent);
          });
          // Whether an element hides its subtree for the walk: display: none, which no descendant can undo, or content it skips.
          // Port only: the ancestors of one element, read up the flat tree and kept once per element.
          const hiddenAbove = memoized((el) => {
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
            if (style.display === "contents") {
              // A host paints its shadow tree, so that counts as its children too.
              const children = [...el.childNodes, ...(shadowOf(el)?.childNodes ?? [])];
              for (const child of children) {
                if (child.nodeType === 1 && !skip.has(child.tagName) && !hidden(child)) return false;
                if (child.nodeType === 3 && style.visibility === "visible" && visibleText(child)) return false;
              }
              return true;
            }
            return style.display === "none" || style.visibility !== "visible" || isInClosedDetails(el);
          });
          const ariaHidden = (el) => (el.getAttribute("aria-hidden") || "").toLowerCase() === "true";
          // What stops the element and everything under it from rendering:
          // display: none, which no descendant can undo, and content-visibility:
          // hidden, which keeps the element's own box and renders nothing under
          // it. visibility is not in it, since a child may set visibility:
          // visible and paint again; nor is aria-hidden, which only the
          // accessibility tree drops. A closed details body is in it too: no
          // descendant can undo the fold.
          const hidesSubtree = (el, style) => style.display === "none" || skipsContents(el, style) || isInClosedDetails(el);
          // A form answers `children` with its control of that name, so the walks ask the prototype's own getter.
          const elementChildren = Object.getOwnPropertyDescriptor(Element.prototype, "children")?.get;
          const childrenOf = (parent) =>
            Array.from(parent instanceof Element && elementChildren !== undefined ? elementChildren.call(parent) : parent.children);
          // What a slotted element takes from the shadow tree that draws it: the elements between its slot and the host are above
          // it in the flat tree and are no ancestors of it in the document.
          const slotPathOf = (el) => {
            let dropped = false;
            let ariaHidden = false;
            const host = el.parentElement;
            for (let at = slotOf(el); at !== null && at !== host; at = flatParentOf(at)) {
              dropped ||= hidesSubtree(at, styleOf(at));
              ariaHidden ||= (at.getAttribute("aria-hidden") || "").toLowerCase() === "true";
            }
            return { dropped, ariaHidden };
          };
          // Port only: upstream has no paragraph role, so it needs no test for content inside a host.
          const inEditingHost = (el) => {
            if (el.parentElement?.closest("[contenteditable]") == null) return false;
            for (let parent = el.parentElement; parent !== null; parent = parent.parentElement) {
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
            (el.getAttribute("role") ?? "").split(/[ \t\n\f\r]+/).find((role) => ARIA_ROLES.indexOf(role) !== -1) ?? null;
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
          const hasTabIndex = (el) => !Number.isNaN(Number(String(el.getAttribute("tabindex"))));
          // Whether a person can focus the element, as Playwright decides presentational-role conflicts.
          const isFocusable = (el) => {
            const tag = el.tagName.toLowerCase();
            if (["button", "input", "select", "textarea", "option", "optgroup"].indexOf(tag) !== -1 && el.matches(":disabled")) {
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
              const parent = current.parentElement;
              const parents = PRESENTATION_INHERITANCE_PARENTS.get(current.tagName.toLowerCase());
              if (parent === null || parents === undefined || parents.indexOf(parent.tagName.toLowerCase()) === -1) return null;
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
            if (background !== "" && background !== "transparent" && !/,\s*0\)$/.test(background)) return true;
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
            const explicit = (el.getAttribute("role") ?? "").trim();
            if (explicit !== "") return false;
            if (directTextOf(el) !== "") return false;
            const rect = boundingRectOf(el);
            if (rect.width < MIN_BOX_SIDE || rect.height < MIN_BOX_SIDE) return false;
            return hasPaint(style);
          });
          const tagRole = (el) => {
            // Read by name whatever the namespace, as upstream lowercases tagName: an element a page adds in another namespace is still a button.
            const tag = el.tagName.toUpperCase();
            switch (tag) {
              case "A": return hasAttribute.call(el, "href") ? "link" : null;
              case "BUTTON": return "button";
              case "SELECT": return el.multiple || el.size > 1 ? "listbox" : "combobox";
              case "TEXTAREA": return "textbox";
              case "IMG":
                return el.getAttribute("alt") === "" && !el.getAttribute("title") && !hasGlobalAriaAttribute(el, null) && !hasTabIndex(el)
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
              case "SECTION": return hasOwnName(el) ? "region" : null;
              case "FORM": return hasOwnName(el) ? "form" : null;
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
                const table = el.closest("table");
                const tableRole = table === null ? null : explicitRole(table);
                return tableRole === "grid" || tableRole === "treegrid" ? "gridcell" : "cell";
              }
              case "TH": {
                const scope = (el.getAttribute("scope") || "").toLowerCase();
                if (scope === "row" || scope === "rowgroup") return "rowheader";
                if (scope === "col" || scope === "colgroup") return "columnheader";
                const previous = el.previousElementSibling;
                const next = el.nextElementSibling;
                if (previous === null && next === null) {
                  const row = el.parentElement;
                  const table = row?.tagName === "TR" ? row.closest("table") : null;
                  return table !== null && table.rows.length <= 1 ? null : "columnheader";
                }
                if (previous?.tagName === "TH" && next?.tagName === "TH") return "columnheader";
                const hasDataNeighbor = [previous, next].some((cell) =>
                  cell?.tagName === "TD" && ((cell.textContent || "").trim() !== "" || cell.children.length > 0));
                return hasDataNeighbor ? "rowheader" : "columnheader";
              }
              case "DIALOG": return "dialog";
              case "OUTPUT": return "status";
              case "P": return inEditingHost(el) ? null : "paragraph";
              case "IFRAME": return "iframe";
              case "INPUT": {
                const type = (el.getAttribute("type") || "text").toLowerCase();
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
            if (el.getAttribute("aria-live")) return "status";
            // Last: an element with no role of its own that is an empty painted rectangle is a `box`, so the walk and a re-read agree.
            return isVisibleEmptyBox(el) ? "box" : null;
          };
          // Full HTML-AAM implicit role mapping for role queries, including text and structural roles omitted from tagRole to keep
          // observation trees compact.
          const ariaTagRole = (el) => {
            switch (el.tagName.toLowerCase()) {
              case "html": return el === el.ownerDocument.documentElement ? "document" : null;
              case "address": return null;
              case "area": return hasAttribute.call(el, "href") ? "link" : null;
              case "blockquote": return "blockquote";
              case "caption": return "caption";
              case "code": return "code";
              case "datalist": return "listbox";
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
            const tagName = el.tagName.toLowerCase();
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
          const nameWalk = (visited, accessible, fromContent = false) => ({ inReference: false, hiddenAllowed: false, visited: new Set(visited), accessible, fromContent });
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
            const title = (el.getAttribute("title") || "").trim();
            return title === "" ? null : title;
          };
          // The text a content value contributes: its strings and attr() values,
          // or only the alternative text after a "/". Anything else contributes nothing.
          const contentTextOf = (el, value) => {
            const tokens = [];
            const token = /\s*("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'|[-\w]+\((?:[^()"']|"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*')*\)|\/|[-\w]+)/gy;
            let match;
            let end = 0;
            while ((match = token.exec(value)) !== null) {
              tokens.push(match[1]);
              end = token.lastIndex;
            }
            if (value.slice(end).trim() !== "") return null;
            let text = "";
            for (const part of tokens.slice(tokens.lastIndexOf("/") + 1)) {
              const attribute = /^attr\(\s*([-\w]+)\s*\)$/.exec(part);
              if (attribute !== null) text += el.getAttribute(attribute[1]) ?? "";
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
            const text = contentTextOf(el, value);
            if (text === null) return "";
            return style.display === "inline" ? text : " " + text + " ";
          };
          // Nested named-from-content roles walk the same descendants again, so
          // each element's style, and each pseudo element, is read once.
          const styles = new Map();
          const styleOf = (el) => {
            let style = styles.get(el);
            if (!style) styles.set(el, style = getComputedStyle(el));
            return style;
          };
          // Upstream's rectOf: the bounding client rect of any element, read once for the life of the reader. (The port's rectOf
          // below answers the node's rect, built on this.)
          const boundingRectOf = memoized((el) => el.getBoundingClientRect());
          // Text owned directly by an element, excluding descendant elements. An element that skips its contents (skipsContents) renders none
          // of it, as its innerText reads empty, so it owns none.
          const directTextOf = memoized((el) => {
            if (skipsContents(el, styleOf(el))) return "";
            let out = "";
            for (const child of Array.from(el.childNodes)) {
              if (child.nodeType === 3) out += child.nodeValue ?? "";
            }
            return out.replace(/\s+/g, " ").trim();
          });
          const generated = new Map();
          const generatedOf = (el, pseudo) => {
            let entry = generated.get(el);
            if (!entry) generated.set(el, entry = {});
            if (!(pseudo in entry)) entry[pseudo] = generatedContentOf(el, pseudo);
            return entry[pseudo];
          };
          // A subtree the name computation drops: aria-hidden, or hidden by style as innerText leaves it out.
          const isNameHidden = (el, style) =>
            ariaHidden(el) || style.display === "none" || style.visibility === "hidden";
          // alt of an element HTML-AAM names by it: an img or an input type="image".
          const altOf = (el) => {
            const named = el instanceof HTMLImageElement || (el instanceof HTMLInputElement && el.type === "image");
            const alt = named ? el.getAttribute("alt") : null;
            return alt !== null && alt.trim() !== "" ? alt.trim() : null;
          };
          // The <title> child an svg is named by (SVG-AAM), as Playwright reads
          // it. An svg marked presentation or none takes no name of its own from
          // it, though the title still names a link or button around it.
          const svgTitleOf = (el) => {
            if (!(el instanceof SVGElement)) return null;
            const title = Array.from(el.children).find((child) => child instanceof SVGTitleElement);
            const text = (title?.textContent ?? "").replace(/\s+/g, " ").trim();
            return text === "" ? null : text;
          };
          const isPresentational = (el) => {
            const role = roleOf(el);
            return role === "presentation" || role === "none";
          };
          // A referenced target accname 2A reads whole: hidden itself, or under an aria-hidden ancestor.
          // Upstream's hidden includes a box with no size, which a target under display: none has.
          const isReferenceHidden = (el) => {
            if (hidden(el) || el.closest("[aria-hidden=\"true\" i]") !== null) return true;
            const box = boundingRectOf(el);
            return !(box.width > 0 && box.height > 0);
          };
          // An IDREF resolves in the tree scope it is written in.
          const referencedElementOf = (el, id) => {
            const root = el.getRootNode();
            return root instanceof Document || root instanceof DocumentFragment ? root.getElementById(id) : null;
          };
          // Each aria-labelledby target's contribution (accname 2B), in attribute
          // order, unnamed targets dropped; null when their joined text is empty.
          const referencedNamesOf = (el, walk) => {
            if (walk.inReference) return null;
            const ids = (el.getAttribute("aria-labelledby") || "").trim();
            if (ids === "") return null;
            const contributions = [];
            for (const id of ids.split(/\s+/)) {
              const target = referencedElementOf(el, id);
              if (target === null) continue;
              contributions.push(contentNameOf(target, styleOf(target), {
                inReference: true,
                hiddenAllowed: isReferenceHidden(target),
                visited: walk.visited,
                accessible: walk.accessible,
                fromContent: false,
              }));
            }
            if (contributions.join(" ") === "") return null;
            return contributions.map((text) => text.replace(/\s+/g, " ").trim()).filter((name) => name !== "");
          };
          const isSecureField = (el) => el instanceof HTMLInputElement && (el.type === "password" || el.getAttribute("autocomplete") === "current-password");
          // Every element under el and every element its aria-owns names, with theirs.
          const ariaOwnedOf = (el) => {
            const owned = Array.from(el.querySelectorAll("*"));
            for (const id of (el.getAttribute("aria-owns") || "").trim().split(/\s+/)) {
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
            const role = roleOf(el);
            if (role === null) return null;
            if (el.id !== "" && (el.getAttribute("aria-labelledby") || "").trim().split(/\s+/).indexOf(el.id) !== -1) return null;
            if (isSecureField(el)) return "";
            if (role === "textbox" || role === "searchbox") {
              return el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement ? el.value : el.textContent ?? "";
            }
            if (role === "combobox" || role === "listbox") {
              let selected;
              if (el instanceof HTMLSelectElement) {
                selected = Array.from(el.selectedOptions);
                if (selected.length === 0 && el.options.length > 0) selected.push(el.options[0]);
              } else {
                const listbox = role === "combobox" ? ariaOwnedOf(el).find((owned) => roleOf(owned) === "listbox") : el;
                selected = listbox === undefined
                  ? []
                  : ariaOwnedOf(listbox).filter((owned) => owned.getAttribute("aria-selected") === "true" && roleOf(owned) === "option");
              }
              if (selected.length === 0 && el instanceof HTMLInputElement) return el.value;
              return selected.map((option) => contentNameOf(option, styleOf(option), walk)).join(" ");
            }
            if (role === "progressbar" || role === "scrollbar" || role === "slider" || role === "spinbutton" || role === "meter") {
              if (hasAttribute.call(el, "aria-valuetext")) return el.getAttribute("aria-valuetext") ?? "";
              if (hasAttribute.call(el, "aria-valuenow")) return el.getAttribute("aria-valuenow") ?? "";
              return el.getAttribute("value") ?? "";
            }
            return role === "menu" ? "" : null;
          };
          // What one element contributes to a name computed through another, as
          // an aria-labelledby target (2B) or a descendant read for name from
          // content (2F): its references, its value as an embedded control, its
          // aria-label, its alt or svg title, its children, then its title.
          const contentNameOf = (el, style, walk) => {
            if (walk.visited.has(el)) return "";
            walk.visited.add(el);
            if (!walk.hiddenAllowed && isNameHidden(el, style)) return "";
            const referenced = referencedNamesOf(el, walk);
            if (referenced !== null) return referenced.join(" ");
            const embedded = walk.accessible ? embeddedControlNameOf(el, walk) : null;
            if (embedded !== null) return embedded;
            const ariaLabel = el.getAttribute("aria-label");
            if (ariaLabel !== null && ariaLabel.trim() !== "") return ariaLabel.trim();
            const alternative = altOf(el) ?? svgTitleOf(el);
            if (alternative !== null) return alternative;
            if (nameOpaqueTags.has(el.tagName)) return "";
            if (walk.fromContent && !addsContentToName(el)) return excludedDescendantNameOf(el, walk);
            const content = childrenNameOf(el, walk);
            if (content !== "") return content;
            const title = el.getAttribute("title");
            return title === null ? "" : title.trim();
          };
          // True when a descendant adds its own content to a name from content, as
          // Playwright's allowsNameFromContent reads it: no role, a role named from
          // content, or a text or structure role. So a tree item holding its child
          // group is named by its own label, and a tab by its text without its
          // status badge.
          const addsContentToName = (el) => {
            const tag = el.tagName.toLowerCase();
            const role = explicitRole(el) === null && tag in PLAYWRIGHT_TAG_ROLES ? (PLAYWRIGHT_TAG_ROLES[tag] ?? null) : roleOf(el);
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
            if (caption !== undefined) return contentNameOf(caption, styleOf(caption), { ...walk, fromContent: false });
            return el.getAttribute("title")?.trim() ?? "";
          };
          // The children's contributions joined as Playwright's role selector
          // joins them: a space on each side of a block-level child and of a
          // <br>, none around an inline one. An accessible name wraps them in
          // the element's generated content.
          const childrenNameOf = (el, walk) => {
            let out = walk.accessible ? generatedOf(el, "::before") : "";
            for (const child of contentChildrenOf(el)) {
              if (child.nodeType === 3) {
                out += child.nodeValue ?? "";
                continue;
              }
              if (!(child instanceof Element)) continue;
              const style = styleOf(child);
              const token = contentNameOf(child, style, walk);
              const block = child.tagName === "BR" || style.display !== "inline";
              out += block ? " " + token + " " : token;
            }
            return walk.accessible ? out + generatedOf(el, "::after") : out;
          };
          // A slot reads what is assigned to it; a host reads its light children
          // (a slotted one skipped, its slot reads it) and then its shadow tree.
          const contentChildrenOf = (el) => {
            if (el instanceof HTMLSlotElement) {
              const assigned = el.assignedNodes();
              if (assigned.length > 0) return assigned;
            }
            const shadow = shadowOf(el);
            if (shadow === null) return Array.from(el.childNodes);
            const slotted = new Set();
            for (const slot of Array.from(shadow.querySelectorAll("slot"))) {
              for (const node of slot.assignedNodes()) slotted.add(node);
            }
            const own = Array.from(el.childNodes).filter((child) => !slotted.has(child));
            return own.concat(Array.from(shadow.childNodes));
          };
          // Text for a name from an element's own content (accname 2F). named is
          // the element the text names when that is not el (a control read
          // through its <label>), which never contributes to its own name.
          // fromContent when accname names el from its content, so each
          // descendant's role decides whether its content counts.
          const nameTextOf = (el, accessible, named = el, fromContent = false) => {
            if (isNameHidden(el, styleOf(el))) return "";
            if (nameOpaqueTags.has(el.tagName)) return "";
            return childrenNameOf(el, nameWalk([el, named], accessible, fromContent)).replace(/\s+/g, " ").trim();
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
            const captionTag = namingChildTags[el.tagName];
            return captionTag === undefined ? undefined : Array.from(el.children).find((child) => child.tagName === captionTag);
          };
          const placeholderNamedInputTypes = ["text", "password", "number", "search", "tel", "email", "url"];
          // The controls a placeholder may name: text-like inputs, textareas, and the textbox and searchbox roles.
          const isPlaceholderNamed = (el, role) => {
            if (el instanceof HTMLTextAreaElement) return true;
            if (el instanceof HTMLInputElement) return placeholderNamedInputTypes.indexOf(el.type) !== -1;
            return role === "textbox" || role === "searchbox";
          };
          // The placeholder a rich-text editor paints from data-placeholder: Quill
          // sets it on the host; ProseMirror and TipTap set it on the first empty
          // block and drop it once the document has content, as the painted hint goes.
          const editorPlaceholderOf = (host) => {
            const own = host.getAttribute("data-placeholder");
            if (own !== null && own.trim() !== "") return own.trim();
            for (const block of host.querySelectorAll("[data-placeholder]")) {
              if ((block.textContent || "").trim() !== "") continue;
              const placeholder = block.getAttribute("data-placeholder");
              if (placeholder !== null && placeholder.trim() !== "") return placeholder.trim();
            }
            return null;
          };
          const isButtonInput = (el) => el instanceof HTMLInputElement && (el.type === "button" || el.type === "submit" || el.type === "reset");
          const associatedLabels = (el) => (el.labels ? Array.from(el.labels) : []);
          // Whether ARIA prohibits author naming on the role, matching Playwright's role-name exclusion list (presentation, not none).
          const prohibitsName = (role) => role === "definition" || role === "mark" || role === "term" || role === "time" || NAME_PROHIBITED_ROLES.indexOf(role) !== -1;
          // The element's accessible name when it reads as role. With accnameOnly, only W3C accname name-from-content roles derive a name
          // from text content, as a role query reads it.
          const nameAs = (el, role, accnameOnly = false) => {
            if (accnameOnly && role !== null && prohibitsName(role)) return null;
            // accname reads a labelledby reference (2B) before the element's own aria-label (2C).
            const referenced = referencedNamesOf(el, nameWalk([], true));
            if (referenced !== null) return referenced.join(" ");
            const ariaLabel = el.getAttribute("aria-label");
            if (ariaLabel !== null && ariaLabel.trim() !== "") return ariaLabel.trim();
            // Playwright / HTML-AAM: native submit, reset, and button inputs read their value / default name before associated labels.
            if (accnameOnly && isButtonInput(el)) {
              if (el.value.trim() !== "") return el.value.trim();
              if (el.type === "submit") return "Submit";
              if (el.type === "reset") return "Reset";
              const buttonTitle = el.getAttribute("title");
              if (buttonTitle !== null && buttonTitle.trim() !== "") return buttonTitle.trim();
            }
            const accnameOf = (target) =>
              contentNameOf(target, styleOf(target), {
                inReference: false,
                hiddenAllowed: isReferenceHidden(target),
                visited: new Set([el]),
                accessible: true,
                fromContent: false,
              }).replace(/\s+/g, " ").trim();
            const labels = associatedLabels(el);
            if (labels.length > 0) {
              const joined = accnameOnly
                ? labels.map(accnameOf).filter((text) => text !== "").join(" ").trim()
                : labels.map((label) => nameTextOf(label, true, el)).join(" ").trim();
              if (joined !== "") return joined;
            }
            if (accnameOnly && el instanceof HTMLInputElement && el.type === "file") return "Choose File";
            const alternative = altOf(el) ?? (isPresentational(el) ? null : svgTitleOf(el));
            if (alternative !== null) return alternative;
            const caption = namingChildOf(el);
            const captionText = caption === undefined ? "" : accnameOnly ? accnameOf(caption) : nameTextOf(caption, true);
            if (captionText !== "") return captionText;
            if (el instanceof HTMLInputElement && (el.type === "button" || el.type === "submit" || el.type === "reset")) {
              if (el.value.trim() !== "") return el.value.trim();
              // HTML-AAM: a submit or reset button with no value reads its default label.
              if (el.type === "submit") return "Submit";
              if (el.type === "reset") return "Reset";
            }
            if (role !== null && (accnameOnly ? ACCNAME_CONTENT_ROLES : nameFromContentRoles).has(role)) {
              const text = nameTextOf(el, true, el, ACCNAME_CONTENT_ROLES.has(role));
              if (text !== "") return text;
            }
            const title = el.getAttribute("title");
            if (title !== null && title.trim() !== "") return title.trim();
            // HTML-AAM names an unlabeled text control by its placeholder, after the title. A role query's strict name takes neither
            // aria-placeholder nor an editor's placeholder.
            if (isPlaceholderNamed(el, role)) {
              const placeholder = el.getAttribute("placeholder");
              if (placeholder !== null && placeholder.trim() !== "") return placeholder.trim();
              const ariaPlaceholder = el.getAttribute("aria-placeholder");
              if (!accnameOnly && ariaPlaceholder !== null && ariaPlaceholder.trim() !== "") return ariaPlaceholder.trim();
              if (!accnameOnly && isEditingHost(el)) return editorPlaceholderOf(el);
            }
            return null;
          };
          const accessibleName = (el, role) => nameAs(el, role);
          // No name is null, as upstream reports it, so the snapshot shows the node's text instead.
          const nameOf = (el, role) => {
            const name = reportedName(el, accessibleName(el, role));
            return name === null ? null : cut(name, 256);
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
            if (el.parentElement) return el.parentElement;
            const root = el.getRootNode();
            return root instanceof ShadowRoot ? root.host : null;
          };
          // The nearest aria-disabled on the element or above it; "false" cuts the chain.
          const ariaDisabledInChain = (el) => {
            for (let current = el; current; current = parentOrHostOf(current)) {
              const value = (current.getAttribute("aria-disabled") || "").toLowerCase();
              if (value === "true") return true;
              if (value === "false") return false;
            }
            return false;
          };
          // :disabled covers the control's own attribute, a disabled fieldset
          // (outside its first legend), and a disabled optgroup. aria-disabled
          // on the element counts for any role; inherited, it reaches only the
          // roles the state applies to.
          // The roles that take aria-readonly, as Playwright's getReadonly lists them.
          const ARIA_READONLY_ROLES = ["checkbox", "combobox", "grid", "gridcell", "listbox", "radiogroup", "slider", "spinbutton", "textbox",
            "columnheader", "rowheader", "searchbox", "switch", "treegrid"];
          // Whether the element is read-only, as Playwright's getReadonly reads it: an input, textarea, or select by its own readonly attribute
          // alone; an aria-readonly role by that attribute, case folded (an editing host by its ARIA role, not the textbox it reads as); an
          // editing host (or any element inside one) otherwise never. Null for anything else, which has no read-only state.
          const readOnlyOf = (el, role) => {
            const tag = el.tagName.toLowerCase();
            if (tag === "input" || tag === "textarea" || tag === "select") return hasAttribute.call(el, "readonly");
            const ariaRole = isEditingHost(el) ? ariaRoleOf(el) : role;
            if (ariaRole !== null && ARIA_READONLY_ROLES.indexOf(ariaRole) !== -1) {
              return (el.getAttribute("aria-readonly") || "").toLowerCase() === "true";
            }
            if (el instanceof HTMLElement && el.isContentEditable) return false;
            return null;
          };
          const disabledOf = (el, role) => {
            if (el.matches(":disabled")) return true;
            if (el.getAttribute("aria-disabled") === "true") return true;
            return !!role && ariaDisabledRoles.has(role) && ariaDisabledInChain(el);
          };
          // A native checkbox or radio reports its own state; aria-checked
          // fills in only where the element has no native state.
          const checkedOf = (el) => {
            if (el instanceof HTMLInputElement && (el.type === "checkbox" || el.type === "radio")) return el.checked;
            return el.getAttribute("aria-checked") === "true";
          };
          // Whether the element reports a checked state at all: a native checkbox or radio, or an aria-checked attribute.
          const checkedReportedOf = (el) => (el instanceof HTMLInputElement && (el.type === "checkbox" || el.type === "radio")) || el.getAttribute("aria-checked") !== null;
          // The roles Playwright's role selector reads `aria-checked` on.
          const ARIA_CHECKED_ROLES = ["checkbox", "menuitemcheckbox", "option", "radio", "switch", "menuitemradio", "treeitem"];
          // Whether the element's `checked` or `pressed` state is mixed, as
          // Playwright's role selector reads it: an indeterminate checkbox or radio
          // whose effective role takes `checked`, `aria-checked="mixed"` on a role
          // that takes it, or `aria-pressed="mixed"` on a button.
          const isMixed = (el, role) => {
            if (role === "button") return (el.getAttribute("aria-pressed") ?? "").toLowerCase() === "mixed";
            if (role === null || ARIA_CHECKED_ROLES.indexOf(role) === -1) return false;
            if (el instanceof HTMLInputElement && (el.type === "checkbox" || el.type === "radio")) return el.indeterminate;
            return (el.getAttribute("aria-checked") ?? "").toLowerCase() === "mixed";
          };
          // The roles `aria-level` applies to, read as Playwright's role selector reads a level, which the web engine's role queries
          // run on: a heading tag's own level wins over `aria-level`, and a role="heading" with no aria-level has no level a query
          // can ask for. A null level is absent in the node the host builds.
          const levelOf = (el, role) => {
            if (role !== "heading" && role !== "listitem" && role !== "row" && role !== "treeitem") return null;
            const tagLevel = /^H[1-6]$/.test(el.tagName) ? Number(el.tagName.slice(1)) : null;
            if (role === "heading" && tagLevel !== null) return tagLevel;
            const ariaLevel = Number.parseInt(el.getAttribute("aria-level") || "", 10);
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
          const attributesOf = (el, secure, testIdAttribute) => {
            const out = {};
            for (const attr of el.attributes) {
              if (secure && attr.name === "value") continue;
              if (attr.name === testIdAttribute) continue;
              // Observations expose href origin and path only: query strings and
              // fragments routinely carry tokens.
              out[attributeKey(attr.name)] = attr.name === "href" ? originAndPath(attr.value, el.ownerDocument.baseURI) : attr.value;
            }
            return out;
          };
          // No layout box at all (display: none on it or an ancestor, any
          // display: contents element) is no rect, as Playwright's
          // boundingBox() answers null; a box with no size, or one
          // visibility: hidden keeps, is still a rect.
          const rectOf = (el) => {
            const box = boundingRectOf(el);
            if (!(box.width > 0 || box.height > 0) && el.getClientRects().length === 0) return null;
            return { x: box.x, y: box.y, width: box.width, height: box.height };
          };
          // The element's padding-box corner, when a border puts it past the
          // rect's: where an offset into the element is measured from.
          const originOf = (el) => {
            if (el.getClientRects().length === 0) return null;
            const style = getComputedStyle(el);
            const borderLeft = Number.parseFloat(style.borderLeftWidth) || 0;
            const borderTop = Number.parseFloat(style.borderTopWidth) || 0;
            if (borderLeft === 0 && borderTop === 0) return null;
            const box = boundingRectOf(el);
            return { x: box.x + borderLeft, y: box.y + borderTop };
          };
          // The nodes an element renders in its place: a shadow host's shadow
          // tree, a slot's assigned nodes or else its fallback content, any
          // other element's children.
          const renderedChildrenOf = (el) => {
            const shadow = shadowOf(el);
            if (shadow) return [...shadow.childNodes];
            if (el instanceof HTMLSlotElement) {
              const assigned = el.assignedNodes();
              if (assigned.length > 0) return assigned;
            }
            return [...el.childNodes];
          };
          // What a label query finds an element by, as Playwright's getByLabel does: its aria-label, the elements its
          // aria-labelledby names, and the labels it is associated with. Its content, title, and placeholder are no label.
          const labelsOf = (el) => {
            const labels = [];
            const ariaLabel = el.getAttribute("aria-label");
            if (ariaLabel !== null && ariaLabel.trim() !== "") labels.push(ariaLabel.trim());
            for (const name of referencedNamesOf(el, nameWalk([], false)) ?? []) labels.push(name);
            for (const label of el.labels ? Array.from(el.labels) : []) {
              const text = nameTextOf(label, false);
              if (text !== "") labels.push(text);
            }
            return labels.map(withoutGlyphs).filter((label) => label !== "");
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
              if (node.nodeType !== 1 || skip.has(node.tagName)) return;
              if (node instanceof HTMLInputElement && (node.type === "button" || node.type === "submit")) {
                out += node.value;
                return;
              }
              for (const child of renderedChildrenOf(node)) read(child);
            };
            read(el);
            return cut(out, limit);
          };
        """;

    /// <summary>
    /// Upstream's <c>read(element, { mode: 'hidden' })</c>: whether one element reads as shown, as the tree reads it. Port-only name:
    /// upstream's reader is one function with a mode, this one a fragment that follows <see cref="Prelude"/>. A node is hidden when
    /// it is (<c>hidden</c>), or an ancestor in the flat tree hides its subtree (<c>display: none</c>, <c>content-visibility: hidden</c>),
    /// which is the verdict the tree walk carries down as <c>parentHidden</c>; it is not shown when it lays out a box with no size
    /// either (the tree's <c>emptyBox</c>), except an <c>option</c>. The engine's own <c>isNodeVisible</c> reads <c>Hidden</c> and a located node's box with no size.
    /// </summary>
    public const string HiddenMode = """
          const shownInTree = (el) => {
            for (let parent = flatParentOf(el); parent !== null; parent = flatParentOf(parent)) {
              if (hidesSubtree(parent, getComputedStyle(parent))) return false;
            }
            if (hidden(el)) return false;
            if (el.tagName === "OPTION") return true;
            const box = rectOf(el);
            return box === null || (box.width > 0 && box.height > 0);
          };
          // Upstream's isDrawnByLabel (in-page/read-semantics.ts): a checkbox or radio with no box under a shown label of its own that
          // draws it, as in Element Plus. A tap clicks the label in its place (PageScript.PickStandIn), which needs a box (so not
          // display: contents) and refuses when the label's centre lands on a link or other control. This rule is stricter: a label that
          // is one, or holds one anywhere, does not count.
          const isDrawnByLabel = (el, style) => {
            if (!(el instanceof HTMLInputElement) || (el.type !== "checkbox" && el.type !== "radio")) return false;
            if (style.visibility !== "visible") return false;
            // A slotted element is skipped with the slot it renders in (upstream's isSkippedContent steps with flatParentOf).
            for (let parent = flatParentOf(el); parent !== null; parent = flatParentOf(parent)) {
              if (hidesSubtree(parent, getComputedStyle(parent))) return false;
            }
            const INTERACTIVE = 'a,button,input,select,textarea,summary,[contenteditable],[role="button"],[role="link"]';
            return [...(el.labels ?? [])].some((label) =>
              getComputedStyle(label).display !== "contents" &&
              shownInTree(label) &&
              !label.matches(INTERACTIVE) &&
              ![...label.querySelectorAll(INTERACTIVE)].some((inner) => inner !== el));
          };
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
          // Everything one element reports on its own. `state` carries what the caller knows about the element's place: whether it is hidden
          // (a tree walk carries it down), the focused element, the test id attribute, and the text limit (null for none).
          const fieldsOf = (el, role, state) => {
            const { isHidden, focused, testIdAttribute, textLimit } = state;
            const isFrame = el.tagName === "IFRAME";
            // An editor's document is its value, as a textarea's text is: kept as
            // rendered, spaces and newlines included. An empty editor renders
            // <p><br></p>, which innerText reads as a newline, so a document with
            // no text nodes, or with only markup whitespace that renders as that one
            // newline, is an empty value; typed spaces are text nodes and stay. The
            // zero-width no-break space Slate and Quill pad an empty line with
            // renders nothing, so it is no text either.
            let editorValue = null;
            if (isEditingHost(el)) {
              const rendered = el.innerText.replace(/\uFEFF/g, "");
              const text = (el.textContent || "").replace(/\uFEFF/g, "");
              editorValue = text === "" || (text.trim() === "" && rendered === "\n") ? "" : rendered;
            }
            const type = (el.getAttribute("type") || "").toLowerCase();
            const secure = type === "password" || el.getAttribute("autocomplete") === "current-password";
            const autocomplete = (el.getAttribute("autocomplete") || "").toLowerCase();
            const inputPurpose = secure ? "password"
              : autocomplete === "username" ? "username"
              : autocomplete === "current-password" || autocomplete === "new-password" ? "password"
              : autocomplete === "one-time-code" ? "one-time-code"
              : null;
            return {
              role,
              name: isFrame ? cut(el.getAttribute("title") || "", 256) || null : nameOf(el, role),
              // A leaf keeps its own text too: a labelled status or button
              // reads its content, not its label, as upstream's node read
              // does. A secure field withholds it. innerText is empty for a
              // node that does not render, and for a textarea; its DOM text is
              // what a text query matches.
              text: secure ? "" : clip(isHidden || el.tagName === "TEXTAREA" ? el.textContent : el.innerText, textLimit),
              domText: secure ? "" : domTextOf(el, textLimit ?? domTextBound),
              labels: labelsOf(el),
              value: secure ? null : el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement || el instanceof HTMLSelectElement || (textLimit === null && el instanceof HTMLOptionElement) ? String(el.value ?? "") : editorValue,
              selection: el === focused && !secure ? selectedTextOf(el)?.slice(0, textLimit ?? Infinity) ?? null : null,
              testId: el.getAttribute(testIdAttribute),
              placeholder: el.getAttribute("placeholder"),
              inputPurpose,
              level: levelOf(el, role),
              disabled: disabledOf(el, role),
              checked: checkedOf(el),
              checkedReported: checkedReportedOf(el),
              mixed: isMixed(el, role),
              // Playwright's toBeEmpty: an input or textarea by its value as it is, any other element by its trimmed text content.
              empty: !secure && ((el.localName === "input" || el.localName === "textarea") && isHtml(el) ? el.value === "" : (el.textContent ?? "").trim() === ""),
              expandedAbsent: !["true", "false"].includes(el.getAttribute("aria-expanded") || ""),
              expanded: el.getAttribute("aria-expanded") === "true",
              selected: el.tagName === "OPTION" ? !!el.selected : (el.getAttribute("aria-selected") || "").toLowerCase() === "true",
              pressed: el.getAttribute("aria-pressed") === "true",
              focused: el === focused,
              hidden: isHidden,
              secure,
              readonly: readOnlyOf(el, role),
              frame: isFrame,
              attributes: attributesOf(el, secure, testIdAttribute),
              // Upstream's node read keeps the whole href; the tree's attributes reduce it to origin and path.
              wholeHref: el.getAttribute("href"),
              rect: rectOf(el),
              origin: originOf(el),
            };
          };
          // One element read on its own: hidden when it is or an ancestor in the flat tree hides its subtree, the verdict the tree
          // walk carries down.
          const nodeOf = (el, testIdAttribute) => {
            let isHidden = false;
            for (let parent = flatParentOf(el); parent !== null; parent = flatParentOf(parent)) {
              if (hidesSubtree(parent, getComputedStyle(parent))) isHidden = true;
            }
            return fieldsOf(el, roleOf(el), {
              isHidden: isHidden || hidden(el),
              focused: focusedElementOf(),
              testIdAttribute,
              textLimit: null,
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
        {{HiddenMode}}
          const mode = options.mode;
          const testIdAttribute = options.testIdAttribute;
          // One element's hidden verdict, as nodeOf reads it: itself, or an ancestor in the flat tree that hides its subtree.
          const hiddenOf = (el) => {
            if (hidden(el)) return true;
            for (let parent = flatParentOf(el); parent !== null; parent = flatParentOf(parent)) {
              if (hidesSubtree(parent, getComputedStyle(parent))) return true;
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
            if (registry === undefined) return;
            node.frame = frames.length;
            frames.push(el.contentWindow);
          };
          if (mode.kind === "all") {
            const keep = options.keep;
            // Tags the walk does not read, as upstream's SKIP_TAGS: an element under one is still one a CSS selector or a test id
            // names, and is listed when a locator asks for it (keep, or testIdAttribute).
            const unreadTags = new Set(["SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE", "HEAD", "META", "LINK", "TITLE", "BASE", "PARAM",
              "SOURCE", "TRACK", "COL", "COLGROUP", "FRAME", "FRAMESET", "OBJECT", "EMBED", "NEXT-ROUTE-ANNOUNCER"]);
            const focused = focusedElementOf();
            // A hidden or renamed label can supply a different accessible name for a role query.
            const needsAccname = (target) =>
              isReferenceHidden(target) || hasAttribute.call(target, "aria-label") || hasAttribute.call(target, "aria-labelledby")
              || hasAttribute.call(target, "title") || (target.ariaLabelledByElements?.length ?? 0) > 0;
            // Role queries use stricter naming rules than the observation tree.
            const needsRoleName = (el, role) => {
              if (prohibitsName(role)) return true;
              if (isPlaceholderNamed(el, role)) {
                if (hasAttribute.call(el, "aria-placeholder") || (isEditingHost(el) && editorPlaceholderOf(el) !== null)) return true;
              }
              if (nameFromContentRoles.has(role) && !ACCNAME_CONTENT_ROLES.has(role)) return true;
              if (associatedLabels(el).some(needsAccname)) return true;
              const caption = namingChildOf(el);
              if (caption !== undefined && needsAccname(caption)) return true;
              if (isButtonInput(el) || (el instanceof HTMLInputElement && el.type === "file")) return true;
              return styleOf(el).display === "contents";
            };
            // Marks what a role query reads of a listed node beside its states: for an editing host its tag's role with the name and
            // level that role reads (ariaRead), which Playwright's role selector finds it by though the tree lists it as a textbox, and
            // the strict name of a role whose name the observation reads more loosely.
            const markRoleRead = (node, el) => {
              const ariaRole = ariaRoleOf(el);
              if (ariaRole !== node.role) {
                const raw = ariaRole === null ? null : nameAs(el, ariaRole, true);
                node.ariaRead = { role: ariaRole, name: reportedName(el, raw), level: ariaRole === null ? null : levelOf(el, ariaRole) };
                return;
              }
              if (node.role === null) return;
              if (needsRoleName(el, node.role)) {
                const name = reportedName(el, nameAs(el, node.role, true));
                if (name !== node.name) node.ariaRead = { role: node.role, name, level: node.level };
                return;
              }
            };
            // Each element read as node mode reads it, with the whole href kept in its attributes, as a locator read does.
            const fieldsFor = (el) => {
              const fields = fieldsOf(el, roleOf(el), { isHidden: hiddenOf(el), focused, testIdAttribute, textLimit: null });
              const href = el.getAttribute("href");
              if (href !== null) fields.attributes.href = href;
              // A locator read keeps every attribute, the test id's too, as upstream's all projection does.
              if (hasAttribute.call(el, testIdAttribute)) fields.attributes[testIdAttribute] = el.getAttribute(testIdAttribute);
              // A range widget's value as a locator read reports it: an ARIA value, else a native progress or meter's own.
              if (fields.value == null && ["progressbar", "scrollbar", "slider", "spinbutton", "meter"].includes(fields.role)
                && !["input", "textarea", "select", "option"].includes(el.localName)) {
                const filled = (name) => {
                  const text = el.getAttribute(name);
                  return text === null || text.trim() === "" ? null : text;
                };
                let range = filled("aria-valuetext") ?? filled("aria-valuenow");
                if (range === null && isHtml(el) && (el.localName === "meter" || el.localName === "progress") && hasAttribute.call(el, "value")) {
                  const read = Object.getOwnPropertyDescriptor(el.localName === "progress" ? HTMLProgressElement.prototype : HTMLMeterElement.prototype, "value")?.get;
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
                if (el.parentElement !== null) return el.parentElement;
                const root = el.getRootNode();
                return root instanceof ShadowRoot ? root.host : null;
              };
              const isCheckable = (el) => el instanceof HTMLInputElement && (el.type === "checkbox" || el.type === "radio");
              // What walkAll carries down as `dropped`: this element or one above it drops its whole subtree.
              const isDropped = memoized((el) => {
                if (hidesSubtree(el, styleOf(el)) || ariaHidden(el) || hasAttribute.call(el, "inert") || styleOf(el).getPropertyValue("interactivity") === "inert") return true;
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
                    return listed && (hasAttribute.call(el, "aria-label") || hasAttribute.call(el, "aria-labelledby") || (el.labels?.length ?? 0) > 0);
                  case "testId":
                    return hasAttribute.call(el, testIdAttribute);
                  case "placeholder":
                    return listed && hasAttribute.call(el, "placeholder");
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
                if (!node.hidden && style.display !== "contents" && isCheckable(el)) {
                  const box = boundingRectOf(el);
                  if (!(box.width > 0 && box.height > 0)) node.hidden = true;
                }
                if (node.hidden && !isDropped(el) && isDrawnByLabel(el, style)) node.hidden = false;
                if (tag === "iframe") markFrame(node, el, style);
                return index;
              };
              const rootTag = element.tagName.toLowerCase();
              const rootAriaHidden = ariaHidden(element);
              let rootIncluded = false;
              if (!(filter.kind === "role" && rootAriaHidden) && matchesCandidate(element, true)) {
                rootIncluded = includeCandidate(element, -1, rootTag, rootAriaHidden) !== undefined;
              }
              if (!rootIncluded) {
                // A placeholder root saves reading the document element's innerText on every filtered locate.
                const placeholderRoot = {
                  role: null, name: null, text: null, domText: null, labels: null, value: null, selection: null, testId: null,
                  placeholder: null, inputPurpose: null, level: null, disabled: false, checked: false, checkedReported: false,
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
                if (truncated || remaining === 0) return;
                const tag = el.tagName.toLowerCase();
                const unread = aboveUnread || unreadTags.has(el.tagName.toUpperCase());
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
                for (const child of childrenOf(el)) walkFiltered(child, index, innerUnread, ariaHiddenNow);
                const shadow = shadowOf(el);
                if (shadow !== null) {
                  for (const child of childrenOf(shadow)) walkFiltered(child, index, innerUnread, ariaHiddenNow);
                }
              };
              const rootAbove = rootAriaHidden;
              for (const child of childrenOf(element)) walkFiltered(child, 0, false, rootAbove);
              return observation();
            }
            // Every element, hidden ones too: a locator finds a hidden element (and `toBeHidden` asks about it); a role query
            // leaves hidden ones out by their state, and off-tree ones by `ariaHidden`, as the harness's resolver does.
            const walkAll = (el, parent, above) => {
              if (truncated) return;
              const tag = el.tagName.toLowerCase();
              const unread = above.unread || unreadTags.has(el.tagName.toUpperCase());
              const style = styleOf(el);
              const slotPath = slotPathOf(el);
              const dropped = above.dropped || slotPath.dropped || hidesSubtree(el, style) || ariaHidden(el)
                || hasAttribute.call(el, "inert") || style.getPropertyValue("interactivity") === "inert";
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
                // A checkbox or radio with no size is no box on screen, as upstream's isHidden reads it: hidden, unless a label draws it (below).
                if (!node.hidden && style.display !== "contents" && el instanceof HTMLInputElement && (el.type === "checkbox" || el.type === "radio")) {
                  const box = boundingRectOf(el);
                  if (!(box.width > 0 && box.height > 0)) node.hidden = true;
                }
                // The observation lists such an input as shown, and a role query has to find what the model was shown. It lists
                // none the tree walk drops whole (display: none, aria-hidden, inert), so those stay hidden here.
                if (node.hidden && !dropped && isDrawnByLabel(el, style)) node.hidden = false;
                if (tag === "iframe") {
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
              dropped: hidesSubtree(element, rootStyle) || ariaHidden(element) || hasAttribute.call(element, "inert"),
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
            const rootIsDocument = element.tagName === "HTML";
            const rootFields = fieldsOf(element, rootIsDocument ? "document" : roleOf(element), {
              isHidden: hiddenOf(element),
              focused: focusedElementOf(),
              testIdAttribute,
              textLimit: mode.textLimit ?? treeTextLimit,
            });
            if (rootIsDocument) rootFields.name = element.ownerDocument.title || null;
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
