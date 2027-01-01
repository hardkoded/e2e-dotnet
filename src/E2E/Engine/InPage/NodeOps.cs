// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Serialization;

namespace E2E.Engine.InPage;

/// <summary>
/// A page-side check's answer: ok, or why the node cannot take the action yet. Upstream's <c>Readiness</c> in <c>in-page/node-ops.ts</c>.
/// </summary>
public sealed record Readiness
{
    /// <summary>Whether the node can take the action.</summary>
    [JsonPropertyName("ok")]
    public bool Ok { get; init; }

    /// <summary>Why it cannot, when <see cref="Ok"/> is false.</summary>
    [JsonPropertyName("reason")]
    public string? Reason { get; init; }

    /// <summary>Whether no wait can change the answer, when <see cref="Ok"/> is false: the action fails at once.</summary>
    [JsonPropertyName("final")]
    public bool Final { get; init; }
}

/// <summary>The option <c>selectOption</c> names: by label (the default), value, or position. Upstream's <c>WantedOption</c>.</summary>
public sealed record WantedOption
{
    /// <summary>The option's label.</summary>
    [JsonPropertyName("label")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; init; }

    /// <summary>The option's value.</summary>
    [JsonPropertyName("value")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; init; }

    /// <summary>The option's position.</summary>
    [JsonPropertyName("index")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Index { get; init; }
}

/// <summary>A viewport point, as <c>scrollTarget</c> answers one.</summary>
public sealed record LabelPointResult
{
    /// <summary>X in the viewport.</summary>
    [JsonPropertyName("x")]
    public double X { get; init; }

    /// <summary>Y in the viewport.</summary>
    [JsonPropertyName("y")]
    public double Y { get; init; }
}

/// <summary>A node's box in viewport CSS pixels, as <c>stableBox</c> answers it.</summary>
public sealed record NodeBox
{
    /// <summary>X in the viewport.</summary>
    [JsonPropertyName("x")]
    public double X { get; init; }

    /// <summary>Y in the viewport.</summary>
    [JsonPropertyName("y")]
    public double Y { get; init; }

    /// <summary>The box's width.</summary>
    [JsonPropertyName("width")]
    public double Width { get; init; }

    /// <summary>The box's height.</summary>
    [JsonPropertyName("height")]
    public double Height { get; init; }
}

/// <summary>What <c>stableBox</c> answers.</summary>
public sealed record StableBoxResult
{
    /// <summary>The box a pointer reaches the node through; null when it has none.</summary>
    [JsonPropertyName("box")]
    public NodeBox? Box { get; init; }
}

/// <summary>What <c>fileInputState</c> answers. Upstream's <c>FileInputState</c>.</summary>
public sealed record FileInputState
{
    /// <summary><c>ready</c>, <c>invalid</c>, or <c>chooser</c> for a node that is not a file input.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "";

    /// <summary>Why the input does not take the files, for <c>invalid</c>.</summary>
    [JsonPropertyName("reason")]
    public string? Reason { get; init; }
}

/// <summary>What <c>fileInputKind</c> answers.</summary>
public sealed record FileInputKind
{
    /// <summary>Whether the input takes a directory.</summary>
    [JsonPropertyName("directory")]
    public bool Directory { get; init; }
}

/// <summary>What <c>scrollTarget</c> answers. Upstream's return shape of <c>scrollTarget</c>.</summary>
public sealed record ScrollTargetResult
{
    /// <summary>The client size along the swipe axis of the container that scrolls there.</summary>
    [JsonPropertyName("extent")]
    public double Extent { get; init; }

    /// <summary>The point the finger goes down at, or null when a page-only swipe cannot start there.</summary>
    [JsonPropertyName("start")]
    public LabelPointResult? Start { get; init; }

    /// <summary>Whether a container scrolls at the anchor.</summary>
    [JsonPropertyName("hasContainer")]
    public bool HasContainer { get; init; }

    /// <summary>Whether a frame takes the touch at the anchor.</summary>
    [JsonPropertyName("inFrame")]
    public bool InFrame { get; init; }

    /// <summary>Whether a <c>touch-action</c> stops the pan where the finger starts.</summary>
    [JsonPropertyName("blocked")]
    public bool Blocked { get; init; }
}

/// <summary>What <c>viewportIntersection</c> answers.</summary>
public sealed record NodeIntersection
{
    /// <summary>Whether any of the box is inside the window.</summary>
    [JsonPropertyName("intersects")]
    public bool Intersects { get; init; }

    /// <summary>How much of the box is inside the window, 0 to 1.</summary>
    [JsonPropertyName("ratio")]
    public double Ratio { get; init; }
}

/// <summary>An uploaded file as <c>setFiles</c> takes it.</summary>
public sealed record FilePayload
{
    /// <summary>The file's name.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>The file's MIME type.</summary>
    [JsonPropertyName("mimeType")]
    public required string MimeType { get; init; }

    /// <summary>The file's bytes, in base 64.</summary>
    [JsonPropertyName("base64")]
    public required string Base64 { get; init; }
}

/// <summary>
/// The engine's page-side work on one node, run in its isolated world with the node as its first argument. Port of upstream's
/// <c>in-page/node-ops.ts</c>. .NET-only holder: C# has no free functions, and the page-side functions stay JavaScript, sent as source text
/// (upstream sends <c>fn.toString()</c>). The operation names (upstream's <c>keyof NodeOps</c>) are the constants below; each runs through
/// a DevTools call on a page target and answers JSON.
/// </summary>
public static class NodeOps
{
    /// <summary>In the document.</summary>
    public const string CheckConnected = "checkConnected";

    /// <summary>In the document, visible, and enabled when the argument asks. Takes <c>enabled: bool</c>; answers <see cref="Readiness"/>.</summary>
    public const string CheckEnabled = "checkEnabled";

    /// <summary>Whether a click at the viewport point lands on the element, a node inside it, or a label for it. Takes <c>x, y</c>; answers <see cref="Readiness"/>.</summary>
    public const string HitTest = "hitTest";

    /// <summary>
    /// Whether the box a pointer reaches the element through is the same in two animation frames in a row, as Playwright's <c>stable</c>
    /// check reads it: not while it slides or resizes. That box is the element's, or for a checkbox or radio with no box, the label of its own
    /// that draws it. Answers <see cref="Readiness"/>.
    /// </summary>
    public const string CheckStable = "checkStable";

    /// <summary>Scrolls the node's element into the centre of its scrollers.</summary>
    public const string ScrollIntoView = "scrollIntoView";

    /// <summary>
    /// The box a pointer reaches the node through: its own, or for a checkbox or radio hidden behind a label of its own, one pixel at a point
    /// of that label a click reaches the control through, off any link in it. Takes <c>wait: bool</c>, which this engine passes false;
    /// answers <see cref="StableBoxResult"/>.
    /// </summary>
    public const string StableBox = "stableBox";

    /// <summary>Scrolls the node into view, or with <c>label: bool</c> the label that draws it.</summary>
    public const string ScrollIntoViewIfNeeded = "scrollIntoViewIfNeeded";

    /// <summary>
    /// Focuses the element: <c>held</c> when it holds focus after, <c>moved</c> when the app sent focus elsewhere, <c>none</c> when it cannot
    /// take focus and focus stayed where it was, <c>closed</c> when the app closed the window as it took focus.
    /// </summary>
    public const string Focus = "focus";

    /// <summary>Blurs the element.</summary>
    public const string Blur = "blur";

    /// <summary>A text field or editing host that is enabled and not read-only. Answers <see cref="Readiness"/>.</summary>
    public const string CheckEditable = "checkEditable";

    /// <summary>
    /// Sets the value of an input that takes no typed text, with its input and change events; null when the value is to be typed instead.
    /// Takes <c>value: string</c>; answers <see cref="Readiness"/> or null.
    /// </summary>
    public const string SetValue = "setValue";

    /// <summary>
    /// Focuses the element and selects its whole content: <c>selected</c>, or <c>empty</c> when an element in an editing host has no content
    /// and the selection is a caret, or <c>moved</c> when the app moved focus away.
    /// </summary>
    public const string SelectContents = "selectContents";

    /// <summary>
    /// The element a field action on the node works on: the node, or the control of the label it is the text of. Returned as an object, never
    /// by value: it reads its backend id.
    /// </summary>
    public const string FollowLabel = "followLabel";

    /// <summary>Not disabled, whether or not it shows. Answers <see cref="Readiness"/>.</summary>
    public const string CheckControlEnabled = "checkControlEnabled";

    /// <summary>A checkbox's or radio's checked state, or <c>aria-checked</c> on a role that has one; null when it has none.</summary>
    public const string ReadChecked = "readChecked";

    /// <summary>A native checkbox's or radio's checked state, read whether or not it is still in the document; null for any other node.</summary>
    public const string ReadCheckedAsLeft = "readCheckedAsLeft";

    /// <summary>
    /// Watches the native box's checked state to become <c>want</c> on its change event after a trusted click, reporting through the page
    /// binding <c>binding</c> with the id <c>id</c>. Takes <c>binding, watches, id, want, ms</c>; answers whether the watch was set up.
    /// Upstream's <c>watchChecked</c>.
    /// </summary>
    public const string WatchChecked = "watchChecked";

    /// <summary>A <c>&lt;select&gt;</c> that is enabled and holds the option, enabled. Takes a <see cref="WantedOption"/>; answers <see cref="Readiness"/>.</summary>
    public const string CheckSelect = "checkSelect";

    /// <summary>Selects the option. Takes a <see cref="WantedOption"/>; answers <see cref="Readiness"/>.</summary>
    public const string SelectOption = "selectOption";

    /// <summary>An enabled file input. Answers <see cref="Readiness"/>.</summary>
    public const string CheckFileInput = "checkFileInput";

    /// <summary>Whether the node is a file input that takes <c>count</c> files. Takes <c>count: int</c>; answers <see cref="Engine.InPage.FileInputState"/>.</summary>
    public const string FileInputState = "fileInputState";

    /// <summary>What the file input takes, whether or not it is still in the document. Answers <see cref="Engine.InPage.FileInputKind"/>.</summary>
    public const string FileInputKind = "fileInputKind";

    /// <summary>Empties a file input, with its input and change events; <c>inDocument</c> fails it as detached once the document dropped it.</summary>
    public const string ClearFiles = "clearFiles";

    /// <summary>Sets a file input's files, made here from their bytes (<see cref="FilePayload"/>), with its input and change events; <c>inDocument</c> as for <see cref="ClearFiles"/>.</summary>
    public const string SetFiles = "setFiles";

    /// <summary>A native radio: one a click never clears.</summary>
    public const string IsNativeRadio = "isNativeRadio";

    /// <summary>
    /// Whether the node, the focused element, takes typed text. Takes <c>replacing: bool</c>: typing that replaces the field's content needs
    /// something that takes text, a widget's typeahead, or keys the app handles itself; typing that does not takes any focused element.
    /// </summary>
    public const string TakesText = "takesText";

    /// <summary>How much of the element's box is inside the window, past what its scrolling ancestors clip. Answers <see cref="NodeIntersection"/>.</summary>
    public const string ViewportIntersection = "viewportIntersection";

    /// <summary>Upstream's <c>nodeOp</c>, as the source of a function expression: <c>(node, name, args)</c>.</summary>
    public const string NodeOp = """
        function nodeOp(node, name, args) {
          const owner = node instanceof Element ? node : node.parentElement;
          const TEXT_INPUT_TYPES = new Set(['', 'text', 'password', 'email', 'search', 'tel', 'url', 'number']);
          const SET_VALUE_TYPES = new Set(['date', 'time', 'datetime-local', 'month', 'week', 'color', 'range']);
          const CHECKED_ROLES = new Set(['checkbox', 'menuitemcheckbox', 'menuitemradio', 'option', 'radio', 'switch', 'treeitem']);
          const TYPEAHEAD_ROLES = new Set(['listbox', 'option', 'tree', 'treeitem', 'menu', 'menubar', 'menuitem', 'menuitemcheckbox', 'menuitemradio', 'combobox', 'grid', 'gridcell', 'radiogroup', 'tablist', 'tab']);
          const TYPED_PICKER_TYPES = new Set(['date', 'time', 'datetime-local', 'month', 'week']);
          const INTERACTIVE = 'a,button,input,select,textarea,summary,[contenteditable],[role="button"],[role="link"]';
          const FOLLOW_LABEL_STOPS = 'a, input, textarea, button, select, [role=link], [role=button], [role=checkbox], [role=radio]';
          const live = () => {
            if (owner === null || !Reflect.get(Node.prototype, 'isConnected', owner)) throw new Error('Node is detached: it is no longer in the document');
            return owner;
          };
          // The box an element is drawn in: its own, or for one that lays out no box of its own (`display: contents`), the box around what it holds.
          const drawnBox = (element) => {
            if (getComputedStyle(element).display !== 'contents') return Element.prototype.getBoundingClientRect.call(element);
            const range = document.createRange();
            range.selectNodeContents(element);
            return range.getBoundingClientRect();
          };
          // The visible label of its own that draws a checkbox or radio with no box; null for any other element.
          const drawingLabel = (element) => {
            if (!(element instanceof HTMLInputElement) || (element.type !== 'checkbox' && element.type !== 'radio')) return null;
            const own = element.getBoundingClientRect();
            if (own.width > 0 && own.height > 0) return null;
            for (const label of element.labels ?? []) {
              if (!label.checkVisibility({ visibilityProperty: true })) continue;
              const box = label.getBoundingClientRect();
              if (box.width > 0 && box.height > 0) return label;
            }
            return null;
          };
          const isContentEditable = (element) => element instanceof HTMLElement && Reflect.get(HTMLElement.prototype, 'isContentEditable', element);
          const labelled = () => {
            const element = live();
            if (Element.prototype.matches.call(element, FOLLOW_LABEL_STOPS) || isContentEditable(element)) return element;
            const label = Element.prototype.closest.call(element, 'label');
            return label instanceof HTMLLabelElement ? (label.control ?? element) : element;
          };
          const editingHost = (target) => {
            if (!isContentEditable(target)) return target;
            let host = target;
            while (true) {
              const parent = Reflect.get(Node.prototype, 'parentElement', host);
              if (parent === null || !isContentEditable(parent)) return host;
              host = parent;
            }
          };
          const shadowOf = (element) => element.shadowRoot ?? globalThis[Symbol.for('e2e.closedShadowRoots')]?.get(element) ?? null;
          // Whether the element shows: laid out with a box and not hidden, or for `display: contents`, something in it is.
          const visible = (element) => {
            const style = getComputedStyle(element);
            if (style.display === 'contents') {
              const doc = Reflect.get(Node.prototype, 'ownerDocument', element);
              const hasVisibleIn = (container, inherited) => {
                const assigned = container instanceof HTMLSlotElement ? container.assignedNodes() : [];
                const nodes = assigned.length > 0 ? assigned : Array.from(Reflect.get(Node.prototype, 'childNodes', container));
                for (const child of nodes) {
                  if (child instanceof Element && visible(child)) return true;
                  if (child.nodeType !== 3 || inherited !== 'visible') continue;
                  const range = doc.createRange();
                  range.selectNode(child);
                  const box = range.getBoundingClientRect();
                  if (box.width > 0 && box.height > 0) return true;
                }
                return false;
              };
              return hasVisibleIn(shadowOf(element) ?? element, style.visibility);
            }
            if (!Element.prototype.checkVisibility.call(element, { visibilityProperty: true })) return false;
            const box = Element.prototype.getBoundingClientRect.call(element);
            return box.width > 0 && box.height > 0;
          };
          // A checkbox or radio the page hides, drawing it with a label instead: no box, or one clipped away.
          const isClippedHiddenCheckbox = (element) => {
            if (!(element instanceof HTMLInputElement) || (element.type !== 'checkbox' && element.type !== 'radio')) return false;
            const own = Element.prototype.getBoundingClientRect.call(element);
            if (own.width <= 0 || own.height <= 0) return true;
            const style = getComputedStyle(element);
            return (
              style.clip === 'rect(0px, 0px, 0px, 0px)' ||
              style.clip === 'rect(0px 0px 0px 0px)' ||
              /^inset\(\s*(?:50%|100%)\s*\)$/.test(style.clipPath ?? '') ||
              (own.width <= 1 && own.height <= 1 && (style.overflow === 'hidden' || style.overflow === 'clip' || style.overflowX === 'hidden' || style.overflowX === 'clip'))
            );
          };
          const ownBox = (element) => {
            const rect = drawnBox(element);
            return rect.width > 0 && rect.height > 0 ? { x: rect.x, y: rect.y, width: rect.width, height: rect.height } : null;
          };
          const viewWidth = () => document.documentElement.clientWidth || innerWidth;
          const viewHeight = () => document.documentElement.clientHeight || innerHeight;
          // The whole pixel nearest the middle of a span, kept inside it.
          const pixel = (low, high) => {
            const middle = low + (high - low) / 2;
            const rounded = Math.round(middle);
            if (rounded >= low && rounded < high) return rounded;
            const floored = Math.floor(middle);
            return floored >= low ? floored : rounded;
          };
          const ownPointReachable = (box) => {
            const left = Math.max(0, box.x);
            const top = Math.max(0, box.y);
            const right = Math.min(viewWidth(), box.x + box.width);
            const bottom = Math.min(viewHeight(), box.y + box.height);
            if (right <= left || bottom <= top) return false;
            return ops.hitTest(pixel(left, right), pixel(top, bottom)).ok;
          };
          const visibleLabels = (element) =>
            [...(element.labels ?? [])].filter((label) => {
              if (!label.checkVisibility({ visibilityProperty: true })) return false;
              const box = label.getBoundingClientRect();
              return box.width > 0 && box.height > 0;
            });
          // A point of the label a click reaches the control through: not one on a link or button in it, or under something else.
          const verifiedLabelPoint = (label) => {
            const { left, top, right, bottom, width, height } = label.getBoundingClientRect();
            const clampX = (value) => Math.min(Math.floor(right - 0.001), Math.max(Math.ceil(left), Math.round(value)));
            const clampY = (value) => Math.min(Math.floor(bottom - 0.001), Math.max(Math.ceil(top), Math.round(value)));
            const cx = clampX(left + width / 2);
            const cy = clampY(top + height / 2);
            const candidates = [[cx, cy], [clampX(left + width * 0.25), cy], [clampX(left + width * 0.75), cy], [clampX(left + 2), cy], [clampX(right - 2), cy], [cx, clampY(top + 2)], [cx, clampY(bottom - 2)]];
            for (const [x, y] of candidates) {
              if (ops.hitTest(x, y).ok) return { x, y };
            }
            return null;
          };
          const labelFallback = (element) => {
            const labels = visibleLabels(element);
            if (labels.length === 0) return null;
            for (const label of labels) {
              const point = verifiedLabelPoint(label);
              if (point !== null) return { label, point };
            }
            return { label: labels[0], point: null };
          };
          const stillThere = (element) => {
            if (!Reflect.get(Node.prototype, 'isConnected', element)) throw new Error('Node is detached: it is no longer in the document');
          };
          const fileInput = (inDocument) => {
            if (inDocument) live();
            if (owner instanceof HTMLInputElement && owner.type === 'file') return owner;
            if (owner === null) throw new Error('the input no longer takes files: it is no element');
            const description = owner instanceof HTMLInputElement ? `a ${owner.type} input` : `a <${Reflect.get(Element.prototype, 'tagName', owner).toLowerCase()}>`;
            throw new Error(`the input no longer takes files: it is ${description}`);
          };
          const typeOf = (target) => (target instanceof HTMLInputElement ? target.type : (Element.prototype.getAttribute.call(target, 'type') ?? '').toLowerCase());
          const parentOf = (element) => {
            const container = Reflect.get(Element.prototype, 'assignedSlot', element) ?? Reflect.get(Node.prototype, 'parentNode', element);
            if (container instanceof ShadowRoot) return container.host;
            return container instanceof Element ? container : null;
          };
          const above = (target, selector) => {
            for (let at = target; at !== null; at = parentOf(at)) {
              if (Element.prototype.matches.call(at, selector)) return at;
            }
            return null;
          };
          const isDisabled = (target) => {
            const control = Element.prototype.closest.call(target, 'button, input, select, textarea, option, optgroup');
            if (control?.matches(':disabled') === true) return true;
            const aria = above(target, '[aria-disabled]');
            return aria !== null && Element.prototype.getAttribute.call(aria, 'aria-disabled')?.toLowerCase() === 'true';
          };
          const isInert = (target) => {
            for (let at = target; at !== null; at = parentOf(at)) {
              if (Element.prototype.hasAttribute.call(at, 'inert')) return true;
              if (Element.prototype.matches.call(at, 'dialog:modal')) return false;
            }
            return false;
          };
          const holdsFocus = (target) => {
            const root = Node.prototype.getRootNode.call(target);
            return (root instanceof Document || root instanceof ShadowRoot) && root.activeElement === target;
          };
          const optionIndex = (options, wanted) => {
            if (wanted.index !== undefined) return wanted.index >= 0 && wanted.index < options.length ? wanted.index : -1;
            if (wanted.value !== undefined) return options.findIndex((option) => option.value === wanted.value);
            const { label } = wanted;
            if (label === undefined) return -1;
            const normalize = (text) => text.replace(/[\u200b\u00ad]/g, '').trim().replace(/\s+/g, ' ');
            const needle = normalize(label);
            return options.findIndex((option) => normalize(option.label) === needle);
          };
          const findOption = (select, wanted) => {
            const options = [...select.options];
            const index = optionIndex(options, wanted);
            const option = options[index];
            if (option === undefined) {
              const byValue = wanted.label !== undefined && options.some((each) => each.value === wanted.label) ? `; an option has the value ${JSON.stringify(wanted.label)}: pass { value: ${JSON.stringify(wanted.label)} }` : '';
              return { ok: false, reason: `no option matches ${JSON.stringify(wanted)}; the options are ${options.map((each) => JSON.stringify(each.label)).join(', ')}${byValue}` };
            }
            const aria = above(option, '[aria-disabled]');
            if (option.matches(':disabled') || (aria !== null && Element.prototype.getAttribute.call(aria, 'aria-disabled')?.toLowerCase() === 'true')) {
              return { ok: false, reason: `option being selected is not enabled: ${JSON.stringify(option.label)} is disabled` };
            }
            return { option };
          };
          const selectReadiness = (element, wanted, shown) => {
            if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };
            if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };
            if (!shown) return { ok: false, reason: 'it is not visible' };
            if (!(element instanceof HTMLSelectElement)) return { ok: false, reason: 'Element is not a <select> element', final: true };
            const found = findOption(element, wanted);
            return 'option' in found ? { ok: true } : found;
          };
          const fire = (target) => {
            target.dispatchEvent(new Event('input', { bubbles: true, composed: true }));
            target.dispatchEvent(new Event('change', { bubbles: true }));
          };

          const ops = {
            checkConnected() {
              live();
              return { ok: true };
            },
            checkEnabled(enabled) {
              const element = live();
              if (enabled && isDisabled(element)) return { ok: false, reason: 'it is disabled' };
              if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };
              if (getComputedStyle(element).visibility !== 'visible') return { ok: false, reason: 'it is not visible' };
              return { ok: true };
            },
            hitTest(x, y) {
              const element = live();
              const root = Node.prototype.getRootNode.call(element);
              const hit = (root instanceof ShadowRoot ? root : document).elementFromPoint(x, y);
              if (hit === null) return { ok: false, reason: 'its centre is outside the window' };
              let at = hit;
              while (at !== null) {
                if (at === element) return { ok: true };
                const slot = at instanceof Element ? Reflect.get(Element.prototype, 'assignedSlot', at) : null;
                at = slot ?? Reflect.get(Node.prototype, 'parentNode', at) ?? (at instanceof ShadowRoot ? at.host : null);
              }
              const label = Element.prototype.closest.call(hit, 'label');
              if (label instanceof HTMLLabelElement && label.control === element && !label.contains(Element.prototype.closest.call(hit, INTERACTIVE))) return { ok: true };
              const tag = Reflect.get(Element.prototype, 'tagName', hit).toLowerCase();
              const id = Reflect.get(Element.prototype, 'id', hit);
              return { ok: false, reason: `another element (${tag}${id === '' ? '' : `#${id}`}) would receive the click` };
            },
            async checkStable() {
              const target = live();
              const element = drawingLabel(target) ?? target;
              const box = () => {
                const { x, y, width, height } = drawnBox(element);
                return `${x} ${y} ${width} ${height}`;
              };
              // A hidden document renders no frames: its animations still advance, so a frame's time stands in for one.
              const frame = () =>
                new Promise((resolve) => (document.visibilityState === 'hidden' ? setTimeout(() => resolve(box()), 16) : requestAnimationFrame(() => resolve(box()))));
              const starting = () => {
                if (document.visibilityState === 'hidden') return false;
                const { timeline } = Reflect.get(Element.prototype, 'ownerDocument', element);
                for (let at = element; at !== null; at = parentOf(at)) {
                  if (Element.prototype.getAnimations.call(at).some((animation) => animation.pending && animation.timeline === timeline)) return true;
                }
                return false;
              };
              const before = await frame();
              if ((await frame()) !== before) return { ok: false, reason: 'it is not stable (it is still moving)' };
              return starting() ? { ok: false, reason: 'it is not stable (an animation on it has yet to start)' } : { ok: true };
            },
            async stableBox() {
              const element = live();
              const own = ownBox(element);
              const asBox = (point) => ({ x: point.x - 0.5, y: point.y - 0.5, width: 1, height: 1 });
              if (!isClippedHiddenCheckbox(element) || (own !== null && ownPointReachable(own))) return { box: own, moving: false };
              const fallback = labelFallback(element);
              if (fallback === null) return { box: own, moving: false };
              const rect = fallback.label.getBoundingClientRect();
              const point = fallback.point ?? { x: Math.round(rect.left + rect.width / 2), y: Math.round(rect.top + rect.height / 2) };
              return { box: asBox(point), moving: false };
            },
            scrollIntoViewIfNeeded(label = false) {
              const element = live();
              const own = ownBox(element);
              const drawing = label && isClippedHiddenCheckbox(element) && !(own !== null && ownPointReachable(own)) ? (labelFallback(element)?.label ?? null) : null;
              const target = drawing ?? element;
              if (target.getClientRects().length === 0) return false;
              if (typeof Element.prototype.scrollIntoViewIfNeeded === 'function') Element.prototype.scrollIntoViewIfNeeded.call(target, true);
              else target.scrollIntoView({ block: 'nearest', inline: 'nearest' });
              return true;
            },
            scrollIntoView() {
              Element.prototype.scrollIntoView.call(live(), { block: 'center', inline: 'center', behavior: 'instant' });
            },
            focus() {
              const target = live();
              let took = false;
              const onFocus = () => {
                took = true;
              };
              EventTarget.prototype.addEventListener.call(target, 'focus', onFocus, { once: true });
              if (target instanceof HTMLElement) HTMLElement.prototype.focus.call(target);
              else if (target instanceof SVGElement) target.focus();
              EventTarget.prototype.removeEventListener.call(target, 'focus', onFocus);
              if (window.closed) return 'closed';
              if (holdsFocus(target)) return 'held';
              const root = Node.prototype.getRootNode.call(target);
              const active = root instanceof Document || root instanceof ShadowRoot ? root.activeElement : null;
              if (took && active !== null && Node.prototype.contains.call(target, active)) return 'held';
              return took ? 'moved' : 'none';
            },
            blur() {
              const target = live();
              if (target instanceof HTMLElement) HTMLElement.prototype.blur.call(target);
              else if (target instanceof SVGElement) target.blur();
            },
            checkEditable() {
              const element = live();
              const type = typeOf(element);
              const field = element instanceof HTMLTextAreaElement || (element instanceof HTMLInputElement && (TEXT_INPUT_TYPES.has(type) || SET_VALUE_TYPES.has(type))) ? element : undefined;
              if (field === undefined && !isContentEditable(element)) return { ok: false, reason: 'it is not a text field' };
              if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };
              if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };
              const readOnly = (at) => Element.prototype.getAttribute.call(at, 'aria-readonly')?.toLowerCase() === 'true';
              if (field?.readOnly === true || (field === undefined && (readOnly(element) || readOnly(editingHost(element))))) return { ok: false, reason: 'it is read-only' };
              if (!Element.prototype.checkVisibility.call(element, { visibilityProperty: true })) return { ok: false, reason: 'it is not visible' };
              return { ok: true };
            },
            setValue(value) {
              const element = live();
              if (!(element instanceof HTMLInputElement)) return null;
              const type = typeOf(element);
              const refused = { ok: false, reason: `the ${type} input does not take ${JSON.stringify(value)}` };
              if (type === 'number' && value.trim() !== '' && Number.isNaN(Number(value))) return refused;
              if (!SET_VALUE_TYPES.has(type)) return null;
              const set = type === 'color' ? value.trim().toLowerCase() : value.trim();
              if (type === 'range') {
                if (!/^-?(?:\d+(?:\.\d+)?|\.\d+)(?:[eE][+-]?\d+)?$/.test(set) || !Number.isFinite(Number(set))) return refused;
              } else {
                const probe = element.ownerDocument.createElement('input');
                probe.type = type;
                probe.value = set;
                if (probe.value !== set) return refused;
              }
              element.focus();
              stillThere(element);
              element.value = set;
              fire(element);
              return { ok: true };
            },
            selectContents() {
              const target = live();
              const host = editingHost(target);
              if (host instanceof HTMLElement) HTMLElement.prototype.focus.call(host);
              stillThere(target);
              if (!holdsFocus(host)) return 'moved';
              if (target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement) {
                target.select();
                return 'selected';
              }
              const doc = Reflect.get(Element.prototype, 'ownerDocument', target);
              const range = doc.createRange();
              range.selectNodeContents(target);
              const selection = doc.getSelection();
              selection?.removeAllRanges();
              selection?.addRange(range);
              if (Reflect.get(Node.prototype, 'textContent', target) === '' && Reflect.get(Element.prototype, 'firstElementChild', target) === null) return 'empty';
              return selection?.isCollapsed === false ? 'selected' : 'empty';
            },
            followLabel() {
              const control = labelled();
              return control === owner ? null : control;
            },
            checkControlEnabled() {
              return isDisabled(live()) ? { ok: false, reason: 'the control its label names is disabled' } : { ok: true };
            },
            readChecked() {
              const target = live();
              if (target instanceof HTMLInputElement && (target.type === 'checkbox' || target.type === 'radio')) return target.checked;
              if (!CHECKED_ROLES.has(Element.prototype.getAttribute.call(target, 'role')?.trim().split(/\s+/)[0]?.toLowerCase() ?? '')) return null;
              const aria = Element.prototype.getAttribute.call(target, 'aria-checked')?.toLowerCase();
              return aria === 'true' ? true : aria === 'false' || aria === 'mixed' ? false : null;
            },
            readCheckedAsLeft() {
              return owner instanceof HTMLInputElement && (owner.type === 'checkbox' || owner.type === 'radio') ? owner.checked : null;
            },
            watchChecked(binding, watches, id, want, ms) {
              const target = live();
              if (!(target instanceof HTMLInputElement) || (target.type !== 'checkbox' && target.type !== 'radio')) return false;
              const report = Reflect.get(globalThis, binding);
              if (typeof report !== 'function') throw new Error(`this world has no ${binding} binding to report through`);
              const registry = Symbol.for(watches);
              const stops = Reflect.get(globalThis, registry) ?? new Map();
              Reflect.set(globalThis, registry, stops);
              // A change in the document bubbles on to its window, the last stop. One in a shadow root stops at that root: the
              // event is not composed.
              const root = target.getRootNode();
              const last = root instanceof Document ? (root.defaultView ?? root) : root;
              // A window already closing as the click landed closed first, as on a box that closes it on mousedown: the click
              // still lands, since the window closes only after it. A click from script, as a label handler's that cancels the
              // engine's click, says nothing of the engine's click: every change waits for a trusted click on an open window.
              let landedOpen = false;
              const clicked = (event) => {
                landedOpen = event.isTrusted && !window.closed;
              };
              // The change event fires after the click's own handlers and the input event, which can close the window as they
              // take the change. It is read as it bubbles to its last stop, after the app's own change handlers, which can
              // take the change back and close the window in one go. Only the browser's own change of the box counts: one a
              // click handler dispatches itself reads the box before a click it then cancels is rolled back. An app that
              // stops it on the way leaves no report, so a box whose window then closes is not taken as checked.
              // A change handler can dispatch a change of its own on another control, as a "select all" box does on the boxes
              // it sets, which bubbles past this listener before the box's own change does: the listener stays until the box's
              // own change reports.
              const changed = (event) => {
                if (!landedOpen || !event.isTrusted || event.target !== target || target.checked !== want) return;
                report(id);
                stop();
              };
              // The DOM copies a target's listener list at the start of each phase on it, so a bubble listener added as the
              // change arrives runs after every listener added before then, such as one a click handler adds to undo the box
              // and close the window. It is removed first: adding a listener already there keeps its place, which a change
              // that a second click sets off inside the first would leave ahead of a listener that click's handler adds. One a
              // change handler adds during this same event still runs after it.
              const arriving = (event) => {
                if (!event.isTrusted || event.target !== target) return;
                last.removeEventListener('change', changed);
                last.addEventListener('change', changed);
              };
              let timer;
              const stop = () => {
                clearTimeout(timer);
                stops.delete(id);
                target.removeEventListener('click', clicked, true);
                last.removeEventListener('change', arriving, true);
                last.removeEventListener('change', changed);
              };
              target.addEventListener('click', clicked, true);
              last.addEventListener('change', arriving, true);
              stops.set(id, stop);
              timer = setTimeout(stop, Math.min(Math.max(1, ms), 2 ** 31 - 1));
              return true;
            },
            checkSelect(wanted) {
              const matched = live();
              return selectReadiness(labelled(), wanted, visible(matched));
            },
            selectOption(wanted) {
              const element = labelled();
              const ready = selectReadiness(element, wanted, true);
              if (!ready.ok) return ready;
              const found = findOption(element, wanted);
              if (!('option' in found)) return found;
              element.selectedIndex = -1;
              found.option.selected = true;
              fire(element);
              return { ok: true };
            },
            checkFileInput() {
              const element = live();
              if (!(element instanceof HTMLInputElement) || element.type !== 'file') return { ok: false, reason: 'it is not a file input' };
              if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };
              if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };
              return { ok: true };
            },
            fileInputState(count) {
              const element = live();
              if (!(element instanceof HTMLInputElement) || element.type !== 'file') return { kind: 'chooser' };
              if (count > 1 && !element.multiple && !element.webkitdirectory) return { kind: 'invalid', reason: `the file input takes one file, not ${count}: it has no multiple attribute` };
              return { kind: 'ready' };
            },
            fileInputKind() {
              const input = owner instanceof HTMLInputElement ? owner : null;
              return { directory: input?.webkitdirectory === true, multiple: input?.multiple === true };
            },
            clearFiles(inDocument) {
              const input = fileInput(inDocument);
              input.files = new DataTransfer().files;
              fire(input);
            },
            setFiles(files, inDocument) {
              const input = fileInput(inDocument);
              if (files.length > 1 && !input.multiple && !input.webkitdirectory) throw new Error('Non-multiple file input can only accept single file');
              const transfer = new DataTransfer();
              for (const file of files) transfer.items.add(new File([Uint8Array.from(atob(file.base64), (character) => character.charCodeAt(0))], file.name, { type: file.mimeType }));
              input.files = transfer.files;
              fire(input);
            },
            isNativeRadio() {
              const target = live();
              return target instanceof HTMLInputElement && target.type === 'radio';
            },
            takesText(replacing) {
              const active = live();
              const tag = Reflect.get(Element.prototype, 'tagName', active);
              if (tag === 'IFRAME' || tag === 'WEBVIEW') return true;
              if (isContentEditable(active)) return true;
              if (active instanceof HTMLTextAreaElement) return !active.readOnly && !active.disabled;
              if (active instanceof HTMLInputElement && (active.readOnly || active.disabled)) return false;
              const doc = Reflect.get(Element.prototype, 'ownerDocument', active);
              if (active === doc.body || active === doc.documentElement) return false;
              if (!replacing) return true;
              if (TYPEAHEAD_ROLES.has(Element.prototype.getAttribute.call(active, 'role')?.trim().split(/\s+/)[0]?.toLowerCase() ?? '')) return true;
              if (active instanceof HTMLInputElement) return TEXT_INPUT_TYPES.has(typeOf(active)) || TYPED_PICKER_TYPES.has(typeOf(active));
              return !(active instanceof HTMLButtonElement || active instanceof HTMLAnchorElement || active instanceof SVGAElement);
            },
          };
          const run = ops[name];
          return run.apply(ops, args);
        }
        """;

    /// <summary>
    /// Upstream's <c>activeUnder</c>: the focused element under a document or shadow root, through every open shadow root; it stops at a
    /// closed root's host. Its answer is a handle, which only the protocol can hold, so it is no operation.
    /// </summary>
    public const string ActiveUnder = """
        function activeUnder(root) {
          let active = root instanceof Document || root instanceof ShadowRoot ? root.activeElement : null;
          while (active !== null) {
            const inner = Reflect.get(Element.prototype, 'shadowRoot', active)?.activeElement ?? null;
            if (inner === null) break;
            active = inner;
          }
          return active;
        }
        """;

    /// <summary>
    /// Upstream's <c>queryAll</c>: the elements a CSS selector matches in the document and in each shadow root, open or recorded by the reader's
    /// script as closed, in no order across roots: the caller orders them by the tree it read. It never enters a frame.
    /// </summary>
    public const string QueryAll = """
        function queryAll(selector) {
          const closed = globalThis[Symbol.for('e2e.closedShadowRoots')];
          const found = [];
          const visit = (root) => {
            found.push(...root.querySelectorAll(selector));
            for (const element of root.querySelectorAll('*')) {
              const shadow = Reflect.get(Element.prototype, 'shadowRoot', element) ?? closed?.get(element) ?? null;
              if (shadow !== null) visit(shadow);
            }
          };
          visit(document);
          return found;
        }
        """;

    /// <summary>Upstream's <c>nextFrame</c>: resolves after the next frame renders, or at once in a hidden window, which renders none.</summary>
    public const string NextFrame = """
        function nextFrame() {
          if (document.visibilityState === 'hidden') return Promise.resolve();
          return new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve, 0)));
        }
        """;

    /// <summary>Upstream's <c>viewportSize</c>: the window's inner size in CSS pixels, as <c>{ width, height }</c>.</summary>
    public const string ViewportSize = """
        function viewportSize() {
          return { width: innerWidth, height: innerHeight };
        }
        """;

    /// <summary>
    /// Upstream's <c>scrollTarget</c>: where a touch swipe in a direction goes, as the web engine's <c>scrollExtent</c> measures a swipe: the
    /// client size along the swipe axis of the container a swipe at <c>anchor</c> scrolls, the part of that container's box the window shows,
    /// and the point the finger goes down at. Sent as source text: self-contained.
    /// </summary>
    public const string ScrollTarget = """
        function scrollTarget(direction, anchor, start, pageOnly = false, allowBlocked = false) {
          const vertical = direction === 'up' || direction === 'down';
          const axis = vertical ? 'overflowY' : 'overflowX';
          // The root element scrolls the viewport, and `body` does too unless the root
          // sets non-`visible` overflow on either axis (CSS Overflow 3, section 3.3)
          // or either element has containment, which makes `body` scroll on its own.
          const contained = (style) => style.contain !== 'none' || style.containerType.split(' ').some((type) => type !== 'normal' && type !== 'scroll-state');
          const rootStyle = getComputedStyle(document.documentElement);
          const bodyScrollsViewport = document.body !== null && rootStyle.overflowX === 'visible' && rootStyle.overflowY === 'visible' && !contained(rootStyle) && !contained(getComputedStyle(document.body));
          const parentOf = (element) => {
            const container = Reflect.get(Element.prototype, 'assignedSlot', element) ?? Reflect.get(Node.prototype, 'parentNode', element);
            if (container instanceof ShadowRoot) return container.host;
            return container instanceof Element ? container : null;
          };
          const hitAt = (x, y) => {
            let node = document.elementFromPoint(x, y);
            while (node !== null) {
              const inner = Reflect.get(Element.prototype, 'shadowRoot', node)?.elementFromPoint(x, y) ?? null;
              if (inner === null || inner === node) break;
              node = inner;
            }
            return node;
          };
          // A pan direction names the way the content moves, as `direction` does: `pan-down` lets a swipe reveal content below.
          const blocksPan = (touchAction) => {
            if (touchAction === '') return false;
            const tokens = touchAction.split(/\s+/);
            if (tokens.includes('none')) return true;
            if (tokens.includes('auto') || tokens.includes('manipulation')) return false;
            return !tokens.includes(vertical ? 'pan-y' : 'pan-x') && !tokens.includes(`pan-${direction}`);
          };
          // The container a swipe at a point scrolls, whether a `touch-action` on the way up to it stops the pan, and the frame
          // there, which takes the touch for its own document.
          const targetAt = (x, y) => {
            let node = hitAt(x, y);
            const tag = node === null ? null : Reflect.get(Element.prototype, 'tagName', node);
            const frame = tag === 'IFRAME' || tag === 'FRAME' ? node : null;
            let blocked = false;
            while (node !== null && node !== document.documentElement) {
              const style = getComputedStyle(node);
              if (blocksPan(style.touchAction)) blocked = true;
              const clientExtent = Reflect.get(Element.prototype, vertical ? 'clientHeight' : 'clientWidth', node);
              const scrollSize = Reflect.get(Element.prototype, vertical ? 'scrollHeight' : 'scrollWidth', node);
              const scrolls = !(node === document.body && bodyScrollsViewport) && /auto|scroll|overlay/.test(style[axis]);
              if (scrollSize > clientExtent && scrolls && clientExtent > 0) {
                // A right-to-left container's `scrollLeft` runs from 0 at its right edge to negative values, so its end is to the left.
                const offset = Math.abs(Reflect.get(Element.prototype, vertical ? 'scrollTop' : 'scrollLeft', node));
                const towardEnd = (direction === 'down' || direction === 'right') !== (!vertical && style.direction === 'rtl');
                const room = towardEnd ? scrollSize - clientExtent - offset : offset;
                if (room > 1 || style[vertical ? 'overscrollBehaviorY' : 'overscrollBehaviorX'] !== 'auto') return { container: node, blocked, frame };
              }
              node = parentOf(node);
            }
            if (blocksPan(rootStyle.touchAction)) blocked = true;
            return { container: null, blocked, frame };
          };

          const expected = pageOnly ? { container: null, blocked: allowBlocked, frame: null } : targetAt(anchor.x, anchor.y);
          const hasContainer = expected.container !== null;
          const inFrame = expected.frame !== null;
          const { blocked } = expected;
          let extent = vertical ? innerHeight : innerWidth;
          let box;
          if (expected.container !== null) {
            const rect = Element.prototype.getBoundingClientRect.call(expected.container);
            const x = Math.max(0, rect.left);
            const y = Math.max(0, rect.top);
            extent = Reflect.get(Element.prototype, vertical ? 'clientHeight' : 'clientWidth', expected.container);
            box = { x, y, width: Math.min(innerWidth, rect.right) - x, height: Math.min(innerHeight, rect.bottom) - y };
          }
          if (start === null) return { extent, start: { x: anchor.x, y: anchor.y }, hasContainer, inFrame, blocked };

          let candidate;
          if ('share' in start) {
            // The content scrolls down as the finger moves up.
            const travel = Math.max(1, Math.round(extent * start.share)) + start.slop;
            const sign = direction === 'down' || direction === 'right' ? -1 : 1;
            const [dx, dy] = vertical ? [0, sign] : [sign, 0];
            const area = box ?? { x: 0, y: 0, width: innerWidth, height: innerHeight };
            const inside = (value, from, size) => Math.min(from + size - 1, Math.max(from + 1, value));
            candidate = {
              x: Math.round(inside(area.x + area.width / 2 - (dx * travel) / 2, area.x, area.width)),
              y: Math.round(inside(area.y + area.height / 2 - (dy * travel) / 2, area.y, area.height)),
            };
          } else {
            candidate = start;
          }
          // A widget that handles every touch itself (`touch-action: none` under `anchor`) takes the swipe as it is.
          const matches = (x, y) => {
            const found = targetAt(x, y);
            return found.container === expected.container && found.frame === expected.frame && (!found.blocked || expected.blocked);
          };
          let best = { x: candidate.x, y: candidate.y };
          if (!matches(candidate.x, candidate.y)) {
            if (pageOnly && !matches(anchor.x, anchor.y)) return { extent, start: null, hasContainer, inFrame, blocked };
            best = { x: anchor.x, y: anchor.y };
            let low = 0;
            let high = 1;
            for (let step = 0; step < 8; step += 1) {
              const mid = (low + high) / 2;
              const x = Math.round(anchor.x + (candidate.x - anchor.x) * mid);
              const y = Math.round(anchor.y + (candidate.y - anchor.y) * mid);
              if (matches(x, y)) {
                best = { x, y };
                low = mid;
              } else {
                high = mid;
              }
            }
          }
          return { extent, start: best, hasContainer, inFrame, blocked };
        }
        """;
}
