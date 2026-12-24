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
          const PREPARED_DRAGS_KEY = Symbol.for('e2e.bidi.preparedDrags');
          const getPreparedDrags = () => {
            let store = Reflect.get(globalThis, PREPARED_DRAGS_KEY);
            if (store === undefined) {
              store = { seq: 0, map: new Map() };
              Reflect.set(globalThis, PREPARED_DRAGS_KEY, store);
            }
            return store;
          };
          const deepAt = (x, y) => {
            let at = document.elementFromPoint(x, y);
            const visited = new Set();
            while (at !== null && !visited.has(at)) {
              visited.add(at);
              const shadow = at.shadowRoot ?? closedRoots?.get(at);
              const inner = shadow?.elementFromPoint(x, y) ?? null;
              if (inner === null || inner === at) break;
              at = inner;
            }
            return at;
          };
          const dragParentOf = (el) => {
            const root = typeof el.getRootNode === 'function' ? el.getRootNode() : null;
            return el.assignedSlot ?? el.parentElement ?? (root instanceof ShadowRoot ? root.host : null);
          };
          const isContainedIn = (child, ancestor) => {
            for (let at = child; at !== null; at = dragParentOf(at)) {
              if (at === ancestor) return true;
            }
            return false;
          };
          const findDraggable = (start, explicitOnly) => {
            for (let at = start; at !== null; at = dragParentOf(at)) {
              if (explicitOnly ? at.getAttribute?.('draggable')?.toLowerCase() === 'true' : at.draggable === true) return at;
            }
            return null;
          };
          const clippedCenter = (el) => {
            if (typeof el.getBoundingClientRect !== 'function') return null;
            const rect = el.getBoundingClientRect();
            if (rect.width <= 0 || rect.height <= 0) return null;
            const vw = typeof innerWidth === 'number' && innerWidth > 0 ? innerWidth : Number.POSITIVE_INFINITY;
            const vh = typeof innerHeight === 'number' && innerHeight > 0 ? innerHeight : Number.POSITIVE_INFINITY;
            const left = Math.max(0, rect.left);
            const top = Math.max(0, rect.top);
            const right = Math.min(vw, rect.left + rect.width);
            const bottom = Math.min(vh, rect.top + rect.height);
            if (right > left && bottom > top) return { x: left + (right - left) / 2, y: top + (bottom - top) / 2 };
            return null;
          };
          const MIN_POINTER_DRAG_DISTANCE = 5;
          const enclosingLink = (el) => {
            for (let at = el; at !== null; at = dragParentOf(at)) {
              if (at.localName === 'a' && (typeof at.hasAttribute !== 'function' || at.hasAttribute('href'))) return at;
            }
            return null;
          };
          const elementPoint = (el) => {
            const center = clippedCenter(el);
            if (center !== null) return center;
            if (typeof el.getBoundingClientRect === 'function') {
              const rect = el.getBoundingClientRect();
              if (rect.width > 0 && rect.height > 0) return { x: rect.left + rect.width / 2, y: rect.top + rect.height / 2 };
            }
            return null;
          };
          const resolveHtmlDragSource = (fromX, fromY, sourceId) => {
            const located = sourceId === undefined ? deepAt(fromX, fromY) : element(sourceId);
            // An iframe's document gets its own drag; the pointer drags into it.
            if (located?.localName === 'iframe') return null;
            let startX = fromX;
            let startY = fromY;
            // Re-measure `located` (not the walked-up draggable ancestor) clipped to the visible viewport so offscreen target
            // scrolling refreshes the press point without moving it outside the viewport or shifting a handle to its outer card.
            if (sourceId !== undefined && located !== null) {
              const pt = clippedCenter(located);
              if (pt !== null) {
                startX = pt.x;
                startY = pt.y;
              }
            }
            let source = null;
            if (sourceId !== undefined && located !== null) {
              // Prefer an explicit draggable="true" descendant at the press point inside `located` before walking out to an
              // outer draggable ancestor, while skipping default-draggable `<a>`/`<img>` descendants so pointer cards fall back.
              const hit = deepAt(startX, startY);
              if (hit !== null && isContainedIn(hit, located)) {
                const child = findDraggable(hit, true);
                if (child !== null && isContainedIn(child, located)) source = child;
              }
            }
            source ??= findDraggable(located, false);
            return source === null ? null : { source, located, startX, startY };
          };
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
            prepareHtmlDrag(fromX, fromY, sourceId) {
              const resolved = resolveHtmlDragSource(fromX, fromY, sourceId);
              if (resolved === null) return 'none';
              const store = getPreparedDrags();
              if (store.map.size >= 16) store.map.clear();
              store.seq += 1;
              const token = `e2e-drag:${String(store.seq)}`;
              store.map.set(token, {
                source: new WeakRef(resolved.source),
                // Preserve the caller's supplied origin for coordinate-based drags (`sourceId === undefined`) instead of
                // re-centering on the hit element's bounding box.
                located: sourceId === undefined || resolved.located === null ? null : new WeakRef(resolved.located),
                startX: resolved.startX,
                startY: resolved.startY,
              });
              return token;
            },
            htmlDrag(fromX, fromY, toX, toY, sourceId) {
              let source;
              let startX;
              let startY;
              let originX;
              let originY;
              const store = getPreparedDrags();
              if (sourceId !== undefined && store.map.has(sourceId)) {
                const entry = store.map.get(sourceId);
                store.map.delete(sourceId);
                const liveSource = entry.source.deref();
                if (liveSource === undefined || !liveSource.isConnected) throw new Error('Node is detached: it is no longer in the document');
                source = liveSource;
                const liveLocated = entry.located?.deref();
                const connected = liveLocated !== undefined && liveLocated.isConnected ? liveLocated : null;
                // Keep the captured viewport press point for `dragstart` when offscreen target scrolling moves the source out
                // of view, and measure fallback distance separately against the element's current bounding box.
                const refreshed = connected === null ? null : clippedCenter(connected);
                startX = refreshed?.x ?? entry.startX;
                startY = refreshed?.y ?? entry.startY;
                const distanceOrigin = connected === null ? null : elementPoint(connected);
                originX = distanceOrigin?.x ?? startX;
                originY = distanceOrigin?.y ?? startY;
              } else {
                const resolved = resolveHtmlDragSource(fromX, fromY, sourceId);
                if (resolved === null) return 'none';
                ({ source, startX, startY } = resolved);
                const distanceOrigin = sourceId !== undefined && resolved.located !== null ? elementPoint(resolved.located) : null;
                originX = distanceOrigin?.x ?? startX;
                originY = distanceOrigin?.y ?? startY;
              }
              const data = new DataTransfer();
              const fire = (target, type, x, y) =>
                target.dispatchEvent(new DragEvent(type, { bubbles: true, composed: true, cancelable: type !== 'dragleave' && type !== 'dragend', clientX: x, clientY: y, screenX: x, screenY: y, dataTransfer: data }));
              if (!fire(source, 'dragstart', startX, startY)) return 'cancelled';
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
              // When a default-draggable <a> or <img> without explicit draggable="true" is refused by HTML5 drop targets and
              // dragged past the browser drag threshold outside the same link, fall back to pointer drag so pointer-driven
              // link/image cards still work without triggering a click/navigation on sub-threshold or in-link drags.
              const isDefaultDraggable =
                (source.localName === 'a' || source.localName === 'img') &&
                source.getAttribute?.('draggable')?.toLowerCase() !== 'true';
              const sourceLink = enclosingLink(source);
              const landsInSameLink = sourceLink !== null && target !== null && enclosingLink(target) === sourceLink;
              if (result === 'refused' && isDefaultDraggable && !landsInSameLink && Math.hypot(toX - originX, toY - originY) >= MIN_POINTER_DRAG_DISTANCE) {
                return 'none';
              }
              return result;
            },
          };
        }
        """;
}
