// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.InPage;

/// <summary>
/// The page-side library factory run inside each document. Upstream's <c>createPageLibrary</c> in <c>in-page/library.ts</c>: one
/// self-contained function, sent as source text with the page functions it needs as its <c>deps</c> (<c>PageLib.Library</c> passes them).
/// </summary>
internal static class InPageLibrary
{
    /// <summary>
    /// Builds the page-side library object in the current document realm. <c>deps</c> carries <c>readSemantics</c>, <c>encodeJsonTransfer</c>,
    /// <c>nodeOp</c>, <c>activeUnder</c>, <c>placeMasks</c>, <c>removeMasks</c>, <c>nextFrame</c>, <c>closedShadowRootsKey</c>, and
    /// <c>registryKey</c>. Upstream's <c>createPageLibrary</c>.
    /// </summary>
    public const string CreatePageLibrary = """
        function createPageLibrary(deps) {
          const { readSemantics, encodeJsonTransfer, nodeOp, activeUnder, placeMasks, removeMasks, nextFrame, closedShadowRootsKey, registryKey } = deps;
          const closedRoots = Reflect.get(globalThis, Symbol.for(closedShadowRootsKey));
          const element = (id) => {
            const registry = Reflect.get(globalThis, Symbol.for(registryKey));
            const found = registry === undefined ? undefined : registry.get(id)?.deref();
            if (found === undefined || !found.isConnected) throw new Error('Node is detached: it is no longer in the document');
            return found;
          };
          const shadowOf = (el) => el.shadowRoot ?? closedRoots?.get(el) ?? null;
          // A form answers `children` with its control of that name, so walks ask the prototype's own getter.
          const elementChildren = typeof Element === 'function' ? Object.getOwnPropertyDescriptor(Element.prototype, 'children')?.get : undefined;
          const childrenOf = (parent) => elementChildren !== undefined && parent instanceof Element ? elementChildren.call(parent) : parent.children;
          const collectRoots = () => {
            const roots = [document];
            const visit = (root) => {
              const all = typeof root.getElementsByTagName === 'function' ? root.getElementsByTagName('*') : root.querySelectorAll('*');
              for (let index = 0; index < all.length; index += 1) {
                const shadow = shadowOf(all[index]);
                if (shadow !== null) {
                  roots.push(shadow);
                  visit(shadow);
                }
              }
            };
            visit(document);
            return roots;
          };
          const queryAll = (selector, getRoots) => {
            const xpath = selector.startsWith('xpath=') ? selector.slice(6) : selector.startsWith('/') || selector.startsWith('(') ? selector : undefined;
            if (xpath !== undefined) {
              const result = document.evaluate(xpath, document, null, XPathResult.ORDERED_NODE_SNAPSHOT_TYPE, null);
              const found = [];
              for (let index = 0; index < result.snapshotLength; index += 1) {
                const node = result.snapshotItem(index);
                if (node instanceof Element) found.push(node);
              }
              return found;
            }
            const css = selector.startsWith('css=') ? selector.slice(4) : selector;
            const roots = getRoots();
            if (roots.length === 1) return [...document.querySelectorAll(css)];
            const found = [];
            for (let index = 0; index < roots.length; index += 1) found.push(...roots[index].querySelectorAll(css));
            if (found.length < 2) return found;
            const ordered = new Set(found);
            return [...ordered].sort((a, b) => (a === b ? 0 : a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1));
          };
          // An iframe the reader listed, by its selector: the path in the document, then the positions inside each shadow root
          // on the way, joined by ' >>> '. A separator inside an attribute value has a quote after it; the positions have none.
          const frameAt = (selector) => {
            const [outer, ...inner] = selector.split(/ >>> (?=[^"]*$)/);
            let found = document.querySelector(outer);
            for (const segment of inner) {
              let at = found === null ? null : shadowOf(found);
              for (const step of segment.split(' > ')) {
                const match = /^(.+):nth-child\((\d+)\)$/.exec(step);
                const child = at === null || match === null ? undefined : childrenOf(at)[Number(match[2]) - 1];
                at = child !== undefined && child.tagName.toLowerCase() === match[1] ? child : null;
              }
              found = at;
            }
            return found;
          };
          const own = (value) => value !== null && value !== undefined;
          // Upstream's bit layout, with the port reader's own flags beside it: the states are fields here, not a nested record.
          const packNode = (node, all) => {
            let bits = (node.disabled ? 1 : 0) | (node.focused ? 2 : 0) | (node.hidden ? 4 : 0) | (node.secure ? 8 : 0) | (node.ariaHidden === true ? 16 : 0);
            if (node.checked) bits |= 32;
            if (node.checkedReported) bits |= 64;
            if (node.mixed) bits |= 128;
            if (node.expandedAbsent) bits |= 256;
            if (node.expanded) bits |= 512;
            if (node.selected) bits |= 1024;
            if (node.pressed) bits |= 2048;
            if (node.isFrame) bits |= 4096;
            if (own(node.readonly)) bits |= (node.readonly ? 2 : 1) << 13;
            if (own(node.empty)) bits |= (node.empty ? 2 : 1) << 15;
            const packed = bits === 0 ? { p: node.parent } : { p: node.parent, b: bits };
            if (own(node.role)) packed.r = node.role;
            if (own(node.name)) packed.n = node.name;
            if (own(node.labels)) packed.la = node.labels.length === 1 && own(node.name) && node.labels[0] === node.name ? 1 : node.labels;
            if (own(node.text)) {
              if (own(node.name) && node.text === node.name) packed.t = 2;
              else if (node.parent >= 0 && all[node.parent]?.text === node.text) packed.t = 1;
              else packed.t = node.text;
            }
            if (own(node.domText)) packed.dt = node.domText;
            if (own(node.value)) packed.v = node.value;
            if (own(node.selection)) packed.se = node.selection;
            if (own(node.placeholder)) packed.ph = node.placeholder;
            if (own(node.inputPurpose) && node.inputPurpose !== 'none') packed.ip = node.inputPurpose;
            if (own(node.level)) packed.lv = node.level;
            if (own(node.testId)) packed.ti = node.testId;
            if (own(node.wholeHref)) packed.wh = node.wholeHref;
            if (own(node.rect)) packed.rc = [node.rect.x, node.rect.y, node.rect.width, node.rect.height];
            if (own(node.origin)) packed.or = [node.origin.x, node.origin.y];
            if (own(node.frame)) packed.f = node.frame;
            if (own(node.frameSelector)) packed.fs = node.frameSelector;
            if (own(node.frameInset)) packed.fi = [node.frameInset.x, node.frameInset.y, node.frameInset.width, node.frameInset.height];
            for (const _ in node.attributes) {
              packed.a = node.attributes;
              break;
            }
            return packed;
          };
          const REF_KEY = Symbol.for('e2e.observation.ref');
          return {
            read(options, selectors, base64) {
              // No prototype: __proto__ is a selector too, and an entry like any other.
              const matched = Object.create(null);
              const invalid = Object.create(null);
              const keep = new Set();
              let roots;
              const getRoots = () => (roots ??= collectRoots());
              for (const selector of selectors) {
                try {
                  matched[selector] = queryAll(selector, getRoots);
                  for (const el of matched[selector]) keep.add(el);
                } catch (error) {
                  invalid[selector] = error instanceof Error ? error.message : String(error);
                }
              }
              const read = readSemantics(document.documentElement, { ...options, registry: registryKey, keep });
              const listed = new Set(read.ids);
              const selected = Object.create(null);
              for (const selector in matched) {
                selected[selector] = matched[selector].map((el) => el[REF_KEY]).filter((id) => listed.has(id));
              }
              let idBase;
              if (read.ids.length > 0 && /^e\d+$/.test(read.ids[0])) {
                const base = Number(read.ids[0].slice(1));
                let sequential = true;
                for (let index = 1; index < read.ids.length; index += 1) {
                  if (read.ids[index] !== `e${base + index}`) {
                    sequential = false;
                    break;
                  }
                }
                if (sequential) idBase = base;
              }
              const packedNodes = [];
              for (let index = 0; index < read.nodes.length; index += 1) packedNodes.push(packNode(read.nodes[index], read.nodes));
              const meta = {
                packed: packedNodes,
                ...(idBase === undefined ? { ids: read.ids } : { idBase }),
                truncated: read.truncated,
                href: location.href,
                title: document.title,
                baseURI: document.baseURI,
                viewport: { width: innerWidth, height: innerHeight },
                selected,
                invalid,
              };
              const sent = encodeJsonTransfer(meta, base64);
              // The engine takes no structured read here: a page that replaced the serializer answers through its own.
              return [typeof sent === 'string' ? sent : JSON.stringify(meta), ...read.frames];
            },
            op(id, name, args) {
              return nodeOp(element(id), name, args);
            },
            focused(name, args) {
              const active = activeUnder(document, closedRoots);
              return active === null ? null : nodeOp(active, name, args);
            },
            focusedFrame() {
              const active = activeUnder(document, closedRoots);
              return active !== null && (active.localName === 'iframe' || active.localName === 'frame') ? active.contentWindow : null;
            },
            frameBox(selector, x, y) {
              const frame = frameAt(selector);
              if (frame === null) return null;
              const box = frame.getBoundingClientRect();
              const style = getComputedStyle(frame);
              const left = box.left + frame.clientLeft + (parseFloat(style.paddingLeft) || 0);
              const top = box.top + frame.clientTop + (parseFloat(style.paddingTop) || 0);
              if (typeof x !== 'number' || typeof y !== 'number') return { x: left, y: top, hit: true };
              if (!frame.checkVisibility({ visibilityProperty: true })) return { x: left, y: top, hit: false };
              let at = document.elementFromPoint(left + x, top + y);
              // Into open and closed shadow roots, where an iframe can sit inside a component.
              const closed = Reflect.get(globalThis, Symbol.for(closedShadowRootsKey));
              for (let depth = 0; at !== null && depth < 32; depth += 1) {
                const shadow = at.shadowRoot ?? closed?.get(at);
                const inner = shadow?.elementFromPoint(left + x, top + y) ?? null;
                if (inner === null || inner === at) break;
                at = inner;
              }
              return { x: left, y: top, hit: at === frame };
            },
            placeMasks,
            removeMasks,
            metrics() {
              const root = document.scrollingElement ?? document.documentElement;
              return { width: innerWidth, height: innerHeight, scrollX, scrollY, pageWidth: Math.max(root.scrollWidth, innerWidth), pageHeight: Math.max(root.scrollHeight, innerHeight), devicePixelRatio };
            },
            nextFrame,
            readyState() {
              return document.readyState;
            },
            htmlDrag(fromX, fromY, toX, toY) {
              const closed = Reflect.get(globalThis, Symbol.for(closedShadowRootsKey));
              const deepAt = (x, y) => {
                let at = document.elementFromPoint(x, y);
                for (let depth = 0; at !== null && depth < 32; depth += 1) {
                  const shadow = at.shadowRoot ?? closed?.get(at);
                  const inner = shadow?.elementFromPoint(x, y) ?? null;
                  if (inner === null || inner === at) break;
                  at = inner;
                }
                return at;
              };
              let source = deepAt(fromX, fromY);
              // An iframe's document gets its own drag; the pointer drags into it.
              if (source?.localName === 'iframe') return 'none';
              while (source !== null && source.draggable !== true) {
                const root = source.getRootNode();
                source = source.parentElement ?? (root instanceof ShadowRoot ? root.host : null);
              }
              if (source === null) return 'none';
              const data = new DataTransfer();
              const fire = (target, type, x, y) =>
                target.dispatchEvent(new DragEvent(type, { bubbles: true, composed: true, cancelable: type !== 'dragleave' && type !== 'dragend', clientX: x, clientY: y, screenX: x, screenY: y, dataTransfer: data }));
              if (!fire(source, 'dragstart', fromX, fromY)) return 'cancelled';
              fire(source, 'drag', toX, toY);
              const target = deepAt(toX, toY);
              let result = 'refused';
              if (target !== null) {
                fire(target, 'dragenter', toX, toY);
                // A drop target accepts by cancelling dragover.
                if (!fire(target, 'dragover', toX, toY)) {
                  fire(target, 'drop', toX, toY);
                  result = 'dropped';
                } else fire(target, 'dragleave', toX, toY);
              }
              fire(source, 'dragend', toX, toY);
              return result;
            },
          };
        }
        """;
}
