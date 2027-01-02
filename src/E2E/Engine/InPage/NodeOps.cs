// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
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

    /// <summary>Whether the box still moved between the frames it was read in.</summary>
    [JsonPropertyName("moving")]
    public bool Moving { get; init; }
}

/// <summary>What <c>probeActionable</c> answers.</summary>
internal sealed record ActionableProbe(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("reason")] string? Reason = null,
    [property: JsonPropertyName("covered")] bool Covered = false,
    [property: JsonPropertyName("outside")] bool Outside = false,
    [property: JsonPropertyName("point")] LabelPointResult? Point = null
);

/// <summary>What <c>swipeBox</c> answers.</summary>
internal sealed record SwipeBoxResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("point")] LabelPointResult? Point = null
);

/// <summary>What <c>checkState</c> answers.</summary>
internal sealed record CheckStateResult(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("native")] bool Native = false
);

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

    /// <summary>
    /// What <c>check</c> or <c>uncheck</c> does to the node. Takes <c>want: bool</c>. Answers <c>none</c>, <c>unstated</c>, <c>already</c>,
    /// <c>radio</c>, or <c>toggle</c> with whether the control is native.
    /// </summary>
    public const string CheckState = "checkState";

    /// <summary>Watches a file input for the events that show it took its files.</summary>
    public const string WatchUpload = "watchUpload";

    /// <summary>Resolves when the input <see cref="WatchUpload"/> watches has taken its files.</summary>
    public const string UploadSettled = "uploadSettled";

    /// <summary>Removes what <see cref="WatchUpload"/> added.</summary>
    public const string UnwatchUpload = "unwatchUpload";

    /// <summary>Selects the whole content of the focused text field. Answers false for a node that takes no text, or a frame.</summary>
    public const string SelectAll = "selectAll";

    /// <summary>
    /// Whether the node can take a pointer action, and where. Takes <c>enabled: bool</c>, <c>scrolls: bool</c> and an optional scroll
    /// alignment: <c>start</c>, <c>center</c>, <c>end</c>, or <c>nearest</c>.
    /// </summary>
    public const string ProbeActionable = "probeActionable";

    /// <summary>Where a mouse wheel goes to scroll the node along an axis. Takes <c>vertical: bool</c>.</summary>
    public const string SwipeBox = "swipeBox";

    /// <summary>The centre of the part of a box the window shows, when the node's own tree is hit there. Takes the box.</summary>
    public const string OwnTreePoint = "ownTreePoint";

    /// <summary>Whether a point hits the node as its own shadow tree sees it. Takes <c>x</c> and <c>y</c>.</summary>
    public const string OwnTreeHit = "ownTreeHit";

    /// <summary>The operations <c>OwnNodeOp</c> runs; every other name goes to the shared <c>nodeOp</c>. Upstream's <c>OWN_OPS</c>.</summary>
    private static readonly string[] OwnOps =
    [
        OwnTreePoint,
        OwnTreeHit,
        CheckEditable,
        SetValue,
        SelectContents,
        WatchChecked,
    ];

    /// <summary>The scroll alignments tried, in turn, on a node something covers. Upstream's <c>RETRY_ALIGNS</c>.</summary>
    internal static readonly string[] RetryAligns = ["end", "center", "start"];

    /// <summary>How much of the element's box is inside the window, past what its scrolling ancestors clip. Answers <see cref="NodeIntersection"/>.</summary>
    public const string ViewportIntersection = "viewportIntersection";

    /// <summary>
    /// The operations as the source of an expression that answers <c>(node, name, args)</c>: Electron's own operations
    /// (<see cref="OwnNodeOp"/>) under their names, and upstream's shared <c>nodeOp</c> (<see cref="SharedNodeOp"/>) for the rest, as
    /// upstream's <c>NODE_OP</c> in <c>electron/src/devtools.ts</c> assembles them.
    /// </summary>
    public static readonly string NodeOp = $$"""
        (() => {
          const readSemanticsFunction = {{ReadSemantics.Function}};
          const mayAffectGeometry = {{MayAffectGeometry}};
          const SECURE_FIELD_SELECTOR = {{JsonSerializer.Serialize(ReadNode.SecureFieldSelector)}};
          const FRAME_CHANNEL = {{JsonSerializer.Serialize(DocumentScripts.FrameChannel)}};
          const shared = {{SharedNodeOp}};
          const own = {{OwnNodeOp}};
          const ownOps = new Set({{JsonSerializer.Serialize(OwnOps)}});
          return (node, name, args) => (ownOps.has(name) ? own : shared)(node, name, args);
        })()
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
            for (const element of root.querySelectorAll(selector)) found.push(element);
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
          // Whether the container's scroll position starts at its far edge along the axis: right-to-left, reversed flex, or a
          // writing mode that stacks right to left.
          const startsAtFarEdge = (style) => {
            const inline = vertical !== style.writingMode.startsWith('horizontal');
            const far = inline ? (style.direction === 'rtl') !== (style.writingMode === 'sideways-lr') : style.writingMode.endsWith('-rl');
            const flexDirection = style.display.includes('flex') ? style.flexDirection : '';
            return far !== (flexDirection === (inline ? 'row-reverse' : 'column-reverse'));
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
                // A container that starts at its far edge has a scroll position that runs from 0 to negative values.
                const position = Reflect.get(Element.prototype, vertical ? 'scrollTop' : 'scrollLeft', node);
                const offset = Math.abs(position);
                const towardEnd = (direction === 'down' || direction === 'right') !== (position === 0 ? startsAtFarEdge(style) : position < 0);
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

    /// <summary>
    /// Upstream's <c>nodeOp</c> in <c>dom/src/in-page/node-ops.ts</c>, compiled to JavaScript, with the operations the port calls and what
    /// they reach. The port's reader answers a node's states as fields, so <c>.disabled</c> stands for upstream's <c>.states.disabled</c>.
    /// </summary>
    private const string SharedNodeOp = """
        function nodeOp(node, name, args) {
          const nodeProto = Object.getPrototypeOf(Element.prototype);
          const rawNodeType = nodeProto !== null && typeof nodeProto === "object" ? Object.getOwnPropertyDescriptor(nodeProto, "nodeType")?.get : void 0;
          const nodeTypeOf = (target) => rawNodeType !== void 0 ? rawNodeType.call(target) : target.nodeType;
          const isDocument = (target) => nodeTypeOf(target) === 9;
          const isShadowRoot = (target) => nodeTypeOf(target) === 11 && "host" in target;
          const elementOf = (target) => {
            if (isDocument(target)) return target.documentElement;
            return nodeTypeOf(target) === 1 ? target : target.parentElement;
          };
          const owner = elementOf(node);
          const viewport = () => {
            const doc = owner === null && isDocument(node) ? node : ownerDocOf(owner ?? node);
            return doc?.scrollingElement ?? null;
          };
          const viewWidth = () => viewport()?.clientWidth ?? innerWidth;
          const viewHeight = () => viewport()?.clientHeight ?? innerHeight;
          const TEXT_INPUT_TYPES = /* @__PURE__ */ new Set(["", "text", "password", "email", "search", "tel", "url", "number"]);
          const CHECKED_ROLES = /* @__PURE__ */ new Set(["checkbox", "menuitemcheckbox", "menuitemradio", "option", "radio", "switch", "treeitem"]);
          const VALID_ARIA_ROLES = /* @__PURE__ */ new Set([
            "alert",
            "alertdialog",
            "application",
            "article",
            "banner",
            "blockquote",
            "button",
            "caption",
            "cell",
            "checkbox",
            "code",
            "columnheader",
            "combobox",
            "complementary",
            "contentinfo",
            "definition",
            "deletion",
            "dialog",
            "directory",
            "document",
            "emphasis",
            "feed",
            "figure",
            "form",
            "generic",
            "grid",
            "gridcell",
            "group",
            "heading",
            "img",
            "insertion",
            "link",
            "list",
            "listbox",
            "listitem",
            "log",
            "main",
            "mark",
            "marquee",
            "math",
            "menu",
            "menubar",
            "menuitem",
            "menuitemcheckbox",
            "menuitemradio",
            "meter",
            "navigation",
            "none",
            "note",
            "option",
            "paragraph",
            "presentation",
            "progressbar",
            "radio",
            "radiogroup",
            "region",
            "row",
            "rowgroup",
            "rowheader",
            "scrollbar",
            "search",
            "searchbox",
            "separator",
            "slider",
            "spinbutton",
            "status",
            "strong",
            "subscript",
            "superscript",
            "switch",
            "tab",
            "table",
            "tablist",
            "tabpanel",
            "term",
            "textbox",
            "time",
            "timer",
            "toolbar",
            "tooltip",
            "tree",
            "treegrid",
            "treeitem"
          ]);
          const TYPEAHEAD_ROLES = /* @__PURE__ */ new Set(["listbox", "option", "tree", "treeitem", "menu", "menubar", "menuitem", "menuitemcheckbox", "menuitemradio", "combobox", "grid", "gridcell", "radiogroup", "tablist", "tab"]);
          const TYPED_PICKER_TYPES = /* @__PURE__ */ new Set(["date", "time", "datetime-local", "month", "week"]);
          const INTERACTIVE = 'a,button,input,select,textarea,summary,[contenteditable],[role="button"],[role="link"]';
          const FOLLOW_LABEL_STOPS = "a, input, textarea, button, select, option, optgroup";
          const FOLLOW_LABEL_ROLES = /* @__PURE__ */ new Set(["link", "button", "checkbox", "radio"]);
          const explicitRole = (element) => (Element.prototype.getAttribute.call(element, "role") ?? "").trim().split(/\s+/).map((token) => token.toLowerCase()).find((token) => VALID_ARIA_ROLES.has(token)) ?? "";
          const globalWeakMap = (symbolName) => {
            const key = Symbol.for(symbolName);
            const known = Reflect.get(globalThis, key);
            if (known !== void 0) return known;
            const created = /* @__PURE__ */ new WeakMap();
            Reflect.set(globalThis, key, created);
            return created;
          };
          const pendingUploads = () => globalWeakMap("e2e.pendingUploadFiles");
          const retainedUploads = () => globalWeakMap("e2e.retainedUploadFiles");
          const uploadWatches = () => globalWeakMap("e2e.uploadWatches");
          const live = (beforeMutation = true) => {
            if (owner?.isConnected !== true) {
              throw new Error(beforeMutation ? "Node is detached before action: it is no longer in the document" : "Node is detached: it is no longer in the document");
            }
            return owner;
          };
          const fileInput = (inDocument) => {
            if (inDocument) live();
            if (owner instanceof HTMLInputElement && owner.type === "file") return owner;
            if (owner === null) throw new Error("the input no longer takes files: it is no element");
            const description = owner instanceof HTMLInputElement ? `a ${owner.type} input` : `a <${tagOf(owner).toLowerCase()}>`;
            throw new Error(`the input no longer takes files: it is ${description}`);
          };
          const rawMatches = Element.prototype.matches;
          const rawClosest = Element.prototype.closest;
          const rawHasAttribute = Element.prototype.hasAttribute;
          const rawGetAttribute = Element.prototype.getAttribute;
          const rawGetBoundingClientRect = Element.prototype.getBoundingClientRect;
          const rawGetClientRects = Element.prototype.getClientRects;
          const rawCheckVisibility = typeof Element.prototype.checkVisibility === "function" ? Element.prototype.checkVisibility : void 0;
          const rawGetAnimations = typeof Element.prototype.getAnimations === "function" ? Element.prototype.getAnimations : void 0;
          const rawScrollIntoView = Element.prototype.scrollIntoView;
          const nativeScrollIfNeeded = Reflect.get(Element.prototype, "scrollIntoViewIfNeeded");
          const rawScrollIntoViewIfNeeded = typeof nativeScrollIfNeeded === "function" ? nativeScrollIfNeeded : void 0;
          const rawTagName = Object.getOwnPropertyDescriptor(Element.prototype, "tagName")?.get;
          const rawNamespaceURI = Object.getOwnPropertyDescriptor(Element.prototype, "namespaceURI")?.get;
          const rawId = Object.getOwnPropertyDescriptor(Element.prototype, "id")?.get;
          const rawShadowRoot = Object.getOwnPropertyDescriptor(Element.prototype, "shadowRoot")?.get;
          const rawAssignedSlot = Object.getOwnPropertyDescriptor(Element.prototype, "assignedSlot")?.get;
          const rawChecked = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "checked")?.get;
          const rawInputType = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "type")?.get;
          const rawInputReadOnly = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "readOnly")?.get;
          const rawTextAreaReadOnly = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, "readOnly")?.get;
          const rawOptionValue = Object.getOwnPropertyDescriptor(HTMLOptionElement.prototype, "value")?.get;
          const rawOptionLabel = Object.getOwnPropertyDescriptor(HTMLOptionElement.prototype, "label")?.get;
          const rawSetFiles = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "files")?.set;
          const rawSetSelectedIndex = Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, "selectedIndex")?.set;
          const rawSetOptionSelected = Object.getOwnPropertyDescriptor(HTMLOptionElement.prototype, "selected")?.set;
          const rawParentElement = nodeProto !== null && typeof nodeProto === "object" ? Object.getOwnPropertyDescriptor(nodeProto, "parentElement")?.get : void 0;
          const rawChildNodes = nodeProto !== null && typeof nodeProto === "object" ? Object.getOwnPropertyDescriptor(nodeProto, "childNodes")?.get : void 0;
          const rawOwnerDocument = nodeProto !== null && typeof nodeProto === "object" ? Object.getOwnPropertyDescriptor(nodeProto, "ownerDocument")?.get : void 0;
          const rawGetRootNode = nodeProto !== null && typeof nodeProto === "object" ? Object.getOwnPropertyDescriptor(nodeProto, "getRootNode")?.value : void 0;
          const elMatches = (el, selector) => rawMatches.call(el, selector);
          const elClosest = (el, selector) => rawClosest.call(el, selector);
          const elHasAttr = (el, attr) => rawHasAttribute.call(el, attr);
          const elGetAttr = (el, attr) => rawGetAttribute.call(el, attr);
          const elRect = (el) => rawGetBoundingClientRect.call(el);
          const clientRectsOf = (el) => rawGetClientRects.call(el);
          const elCheckVisible = (el) => rawCheckVisibility !== void 0 ? rawCheckVisibility.call(el, { visibilityProperty: true }) : el.checkVisibility({ visibilityProperty: true });
          const tagOf = (el) => rawTagName !== void 0 ? rawTagName.call(el) : el.tagName;
          const idOf = (el) => rawId !== void 0 ? rawId.call(el) : el.id;
          const parentElOf = (el) => rawParentElement !== void 0 ? rawParentElement.call(el) : el.parentElement;
          const childNodesOf = (target) => rawChildNodes !== void 0 ? rawChildNodes.call(target) : target.childNodes;
          const ownerDocOf = (target) => rawOwnerDocument !== void 0 ? rawOwnerDocument.call(target) : target.ownerDocument;
          const rootNodeOf = (el) => typeof rawGetRootNode === "function" ? rawGetRootNode.call(el) : el.getRootNode();
          const assignedSlotOf = (el) => rawAssignedSlot !== void 0 ? rawAssignedSlot.call(el) : el.assignedSlot;
          const checkedOf = (input) => rawChecked !== void 0 ? rawChecked.call(input) : input.checked;
          const optionValueOf = (option) => rawOptionValue !== void 0 ? rawOptionValue.call(option) : option.value;
          const optionLabelOf = (option) => rawOptionLabel !== void 0 ? rawOptionLabel.call(option) : option.label;
          const setFilesOf = (input, files) => {
            if (rawSetFiles !== void 0) rawSetFiles.call(input, files);
            else input.files = files;
          };
          const namespaceOf = (el) => rawNamespaceURI !== void 0 ? rawNamespaceURI.call(el) : el.namespaceURI;
          const isHtmlEl = (el) => namespaceOf(el) === "http://www.w3.org/1999/xhtml";
          const isSvgEl = (el) => namespaceOf(el) === "http://www.w3.org/2000/svg";
          const isMathEl = (el) => typeof MathMLElement === "function" && namespaceOf(el) === "http://www.w3.org/1998/Math/MathML";
          const isHtmlSvgOrMathEl = (el) => isHtmlEl(el) || isSvgEl(el) || isMathEl(el);
          const callFocusMethod = (el, method) => {
            if (typeof el[method] === "function") {
              el[method]();
              return;
            }
            if (isHtmlEl(el)) HTMLElement.prototype[method].call(el);
            else if (isSvgEl(el)) SVGElement.prototype[method].call(el);
            else MathMLElement.prototype[method].call(el);
          };
          const isInput = (el) => isHtmlEl(el) && tagOf(el).toLowerCase() === "input";
          const isTextArea = (el) => isHtmlEl(el) && tagOf(el).toLowerCase() === "textarea";
          const isSelect = (el) => isHtmlEl(el) && tagOf(el).toLowerCase() === "select";
          const isLabel = (el) => isHtmlEl(el) && tagOf(el).toLowerCase() === "label";
          const isEditableEl = (el) => isHtmlEl(el) && el.isContentEditable;
          const typeOf = (target) => {
            if (!isInput(target)) return (elGetAttr(target, "type") ?? "").toLowerCase();
            return rawInputType !== void 0 ? rawInputType.call(target) : target.type;
          };
          const readOnlyOf = (field) => {
            if (isInput(field)) return rawInputReadOnly !== void 0 ? rawInputReadOnly.call(field) : field.readOnly;
            return rawTextAreaReadOnly !== void 0 ? rawTextAreaReadOnly.call(field) : field.readOnly;
          };
          const above = (target, selector) => {
            for (let at = target; at !== null; at = flatParent(at)) {
              if (elMatches(at, selector)) return at;
            }
            return null;
          };
          const widgetOf = (target) => {
            if (elMatches(target, "input, textarea, select") || isEditableEl(target)) return target;
            for (let at = target; at !== null; at = parentElOf(at)) {
              if (elMatches(at, "button") || ["button", "checkbox", "radio"].includes(explicitRole(at))) return at;
            }
            return target;
          };
          const isAriaDisabled = (widget) => above(widget, '[aria-disabled="true" i]') !== null && readSemanticsFunction(widget, { testIdAttribute: "", secureFieldSelector: SECURE_FIELD_SELECTOR, mode: { kind: "node" } }).disabled;
          const isNativelyDisabled = (widget) => elClosest(widget, ":disabled:not(fieldset)") !== null;
          const isDisabled = (target) => {
            const widget = labelled(target);
            return isNativelyDisabled(widget) || isAriaDisabled(widget);
          };
          const closedRoots = globalThis[/* @__PURE__ */ Symbol.for("e2e.closedShadowRoots")];
          const modalOrder = globalThis[/* @__PURE__ */ Symbol.for("e2e.modalDialogOrder")];
          const hasClosedRoots = closedRoots !== void 0 && closedRoots.count !== 0;
          const shadowOf = (el) => (rawShadowRoot !== void 0 ? rawShadowRoot.call(el) : el.shadowRoot) ?? (hasClosedRoots ? closedRoots.get(el) ?? null : null);
          const flatParent = (at) => {
            const slot = assignedSlotOf(at);
            if (slot != null) return slot;
            const parent = parentElOf(at);
            if (parent !== null) {
              const closed = hasClosedRoots ? closedRoots.get(parent) : void 0;
              if (closed !== void 0 && typeof closed.querySelectorAll === "function") {
                const wanted = elGetAttr(at, "slot") ?? "";
                for (const candidate of closed.querySelectorAll("slot")) {
                  if (!(candidate instanceof HTMLSlotElement)) continue;
                  if (closed.slotAssignment === "manual") {
                    if (candidate.assignedElements().includes(at)) return candidate;
                  } else if ((elGetAttr(candidate, "name") ?? "") === wanted) {
                    return candidate;
                  }
                }
              }
              return parent;
            }
            const root = rootNodeOf(at);
            return isShadowRoot(root) ? root.host : null;
          };
          const firstArea = (rects) => {
            for (const rect of rects) if (rect.width > 0 && rect.height > 0) return { x: rect.x, y: rect.y, width: rect.width, height: rect.height };
            return null;
          };
          const replacedTags = /* @__PURE__ */ new Set(["img", "video", "audio", "canvas", "iframe", "embed", "object", "input", "textarea", "select", "button", "meter", "progress"]);
          const contentArea = (element, keep) => {
            const own = () => firstArea(Array.from(clientRectsOf(element)).filter(keep));
            if (!isHtmlEl(element) || replacedTags.has(tagOf(element).toLowerCase()) || getComputedStyle(element).display !== "inline") return own();
            const doc = ownerDocOf(element);
            const visit = (container) => {
              const assigned = container instanceof HTMLSlotElement ? container.assignedNodes() : [];
              const nodes = assigned.length > 0 ? assigned : Array.from(childNodesOf(container));
              for (const child of nodes) {
                if (child.nodeType === 3) {
                  const parent = child.assignedSlot ?? child.parentElement;
                  if (parent !== null && getComputedStyle(parent).visibility !== "visible") continue;
                  const range = doc.createRange();
                  range.selectNode(child);
                  const box2 = firstArea(Array.from(range.getClientRects()).filter(keep));
                  if (box2 !== null) return box2;
                  continue;
                }
                if (!(child instanceof Element)) continue;
                const { display, position, float, visibility } = getComputedStyle(child);
                if (display === "none" || float !== "none" || position === "absolute" || position === "fixed") continue;
                const box = display === "contents" || visibility !== "visible" ? visit(shadowOf(child) ?? child) : contentArea(child, keep);
                if (box !== null) return box;
              }
              return null;
            };
            return visit(shadowOf(element) ?? element) ?? own();
          };
          const firstContentArea = (element) => {
            const width = viewWidth();
            const height = viewHeight();
            return contentArea(element, (rect) => rect.x < width && rect.y < height && rect.x + rect.width > 0 && rect.y + rect.height > 0) ?? contentArea(element, () => true);
          };
          const contentsBox = (element) => {
            const style = getComputedStyle(element);
            if (clientRectsOf(element).length > 0 || style.display !== "contents") return null;
            if (shadowOf(element) === null && style.visibility === "visible") {
              const range = ownerDocOf(element).createRange();
              range.selectNodeContents(element);
              const direct = firstArea(Array.from(range.getClientRects()));
              if (direct !== null) return direct;
            }
            const rendered = firstRenderedContent(element);
            if (rendered === null) return null;
            return rendered.kind === "text" ? rendered.box : firstArea(Array.from(clientRectsOf(rendered.element)));
          };
          const firstRenderedContent = (root) => {
            const doc = ownerDocOf(root);
            const visit = (container, inheritedVisibility) => {
              const assigned = container instanceof HTMLSlotElement ? container.assignedNodes() : [];
              const nodes = assigned.length > 0 ? assigned : Array.from(childNodesOf(container));
              for (const child of nodes) {
                if (child.nodeType === 3) {
                  if (inheritedVisibility !== "visible") continue;
                  const range = doc.createRange();
                  range.selectNode(child);
                  const box = firstArea(Array.from(range.getClientRects()));
                  if (box !== null) return { kind: "text", box };
                  continue;
                }
                if (!(child instanceof Element)) continue;
                const style = getComputedStyle(child);
                if (style.display === "none") continue;
                const hasArea = firstArea(Array.from(clientRectsOf(child))) !== null;
                if (style.visibility === "visible" && hasArea) return { kind: "element", element: child };
                const clipsContent = style.overflowX === "hidden" || style.overflowY === "hidden" || style.overflowX === "clip" || style.overflowY === "clip";
                if (style.display === "contents" || !clipsContent || hasArea) {
                  const nested = visit(child, style.visibility);
                  if (nested !== null) return nested;
                }
                const shadow2 = shadowOf(child);
                if (shadow2 !== null) {
                  const inShadow = visit(shadow2, style.visibility);
                  if (inShadow !== null) return inShadow;
                }
              }
              return null;
            };
            const rootVisibility = getComputedStyle(root).visibility;
            const shadow = shadowOf(root);
            return shadow !== null ? visit(shadow, rootVisibility) : visit(root, rootVisibility);
          };
          const cssZoomOf = (element) => {
            const zoom = element.currentCSSZoom;
            return typeof zoom === "number" && Number.isFinite(zoom) && zoom > 0 ? zoom : 1;
          };
          const transformOf = (element) => {
            let kind = "none";
            for (let at = element; at !== null; at = flatParent(at)) {
              const style = getComputedStyle(at);
              if (style.rotate !== "none" || style.transform.startsWith("matrix3d")) return "turned";
              if (style.offsetPath !== "none" && style.offsetRotate !== "0deg") return "turned";
              const matrix = /^matrix\(([^,]+), ([^,]+), ([^,]+), ([^,]+),/.exec(style.transform);
              if (matrix !== null && (Number(matrix[2]) !== 0 || Number(matrix[3]) !== 0)) return "turned";
              const resized = matrix !== null && (Number(matrix[1]) !== 1 || Number(matrix[4]) !== 1);
              if (resized || style.scale !== "none" && style.scale !== "1") kind = "scaled";
            }
            return kind;
          };
          const scrollScale = (at, bounds) => {
            const zoom = cssZoomOf(at);
            const x = bounds !== null && at instanceof HTMLElement && at.offsetWidth > 0 ? (bounds.right - bounds.left) / at.offsetWidth : zoom;
            const y = bounds !== null && at instanceof HTMLElement && at.offsetHeight > 0 ? (bounds.bottom - bounds.top) / at.offsetHeight : zoom;
            return { x: x > 0 ? x : 1, y: y > 0 ? y : 1 };
          };
          const scrollBoxIntoView = (anchor, initial, block, force = false) => {
            let current = initial;
            const doc = ownerDocOf(anchor);
            const scrolling = doc.scrollingElement ?? doc.documentElement;
            const alignDelta = (pos, size, low, high) => {
              if (block === "start") return pos - low;
              if (block === "end") return pos + size - high;
              if (block === "nearest") {
                if (pos < low && pos + size > high) return 0;
                return pos < low ? pos - low : Math.max(0, pos + size - high);
              }
              return pos + size / 2 - (low + (high - low) / 2);
            };
            const isViewportFixed = (el) => !(el instanceof HTMLElement) || el.offsetParent === null;
            const anchorStyle = getComputedStyle(anchor);
            if (anchorStyle.display !== "contents" && anchorStyle.position === "fixed" && isViewportFixed(anchor)) return;
            for (let at = flatParent(anchor); at !== null; at = flatParent(at)) {
              const isRoot = at === scrolling;
              const style = getComputedStyle(at);
              const stopsAtFixed = style.display !== "contents" && style.position === "fixed" && isViewportFixed(at);
              const canY = (isRoot || style.overflowY !== "visible" && style.overflowY !== "clip") && at.scrollHeight > at.clientHeight;
              const canX = (isRoot || style.overflowX !== "visible" && style.overflowX !== "clip") && at.scrollWidth > at.clientWidth;
              if (!canX && !canY) {
                if (isRoot || stopsAtFixed) break;
                continue;
              }
              const bounds = isRoot ? { left: 0, top: 0, right: viewWidth(), bottom: viewHeight() } : elRect(at);
              const needY = canY && (force || current.y < bounds.top || current.y + current.height > bounds.bottom);
              const needX = canX && (force || current.x < bounds.left || current.x + current.width > bounds.right);
              if (needX || needY) {
                const div = scrollScale(at, isRoot ? null : bounds);
                const beforeX = at.scrollLeft;
                const beforeY = at.scrollTop;
                at.scrollBy({
                  left: needX ? alignDelta(current.x, current.width, bounds.left, bounds.right) / div.x : 0,
                  top: needY ? alignDelta(current.y, current.height, bounds.top, bounds.bottom) / div.y : 0,
                  behavior: "instant"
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
          const laidOut = (target) => {
            if (clientRectsOf(target).length > 0 || getComputedStyle(target).display !== "contents") return target;
            const first = firstRenderedContent(target);
            if (first?.kind === "element") return first.element;
            for (let at = flatParent(target); at !== null; at = flatParent(at)) if (clientRectsOf(at).length > 0) return at;
            return target;
          };
          const descendantsOf = (root) => {
            if ("getElementsByTagName" in root && typeof root.getElementsByTagName === "function") return root.getElementsByTagName("*");
            return typeof root.querySelectorAll === "function" ? root.querySelectorAll("*") : [];
          };
          const openModalDialogsIn = (root, found = []) => {
            if (typeof root.querySelectorAll === "function") {
              try {
                for (const el of root.querySelectorAll("dialog:modal")) {
                  if (el.localName === "dialog" && elMatches(el, "dialog:modal")) found.push(el);
                }
              } catch {
              }
            }
            const elements = descendantsOf(root);
            for (let i = 0; i < elements.length; i += 1) {
              const el = elements[i];
              const shadow = shadowOf(el);
              if (shadow !== null) openModalDialogsIn(shadow, found);
            }
            return found;
          };
          const deepAt = (doc, clientX, clientY) => {
            if (typeof doc.elementFromPoint !== "function") return null;
            const root = doc.documentElement;
            const inherited = root === null ? 1 : cssZoomOf(root) / (Number.parseFloat(getComputedStyle(root).zoom) || 1);
            const scale = Number.isFinite(inherited) && inherited > 0 ? inherited : 1;
            const x = clientX * scale;
            const y = clientY * scale;
            let hit = doc.elementFromPoint(x, y);
            const visited = /* @__PURE__ */ new Set();
            while (hit !== null && !visited.has(hit)) {
              visited.add(hit);
              const shadow = shadowOf(hit);
              if (shadow === null) break;
              let inner = typeof shadow.elementFromPoint === "function" ? shadow.elementFromPoint(x, y) : null;
              if ((inner === null || inner === hit) && typeof shadow.elementsFromPoint === "function") inner = shadow.elementsFromPoint(x, y)[0] ?? null;
              if (inner === null || inner === hit) break;
              if (rootNodeOf(inner) !== shadow) break;
              hit = inner;
            }
            return hit;
          };
          const modalAncestorsAt = (doc, open, x, y) => {
            const hit = deepAt(doc, x, y);
            if (hit === null) return void 0;
            const ancestors = [];
            for (let at = hit; at !== null; at = flatParent(at)) {
              if (open.has(at)) ancestors.push(at);
            }
            return ancestors.length > 0 ? { hit, ancestors } : void 0;
          };
          const hitTopModalIn = (doc, open, dialogs) => {
            let nestedCandidate;
            let nestedConsistent = true;
            const probeAt = (x, y) => {
              const res = modalAncestorsAt(doc, open, x, y);
              if (res === void 0) return void 0;
              if (res.ancestors.length === 1) return res.ancestors[0];
              const innermost = res.ancestors[0];
              if (res.hit === innermost) {
                const rect = elRect(innermost);
                if (x < rect.left || x >= rect.right || y < rect.top || y >= rect.bottom) return innermost;
              }
              if (nestedCandidate === void 0) nestedCandidate = innermost;
              else if (nestedCandidate !== innermost) nestedConsistent = false;
              return void 0;
            };
            const fromViewport = probeAt(0, 0) ?? probeAt(Math.floor(viewWidth() / 2), Math.floor(viewHeight() / 2));
            if (fromViewport !== void 0) return { definite: fromViewport };
            for (const dialog of dialogs) {
              if (typeof dialog.getBoundingClientRect !== "function") continue;
              const rect = dialog.getBoundingClientRect();
              const left = Math.max(0, rect.left);
              const topEdge = Math.max(0, rect.top);
              const right = Math.min(viewWidth(), rect.right);
              const bottom = Math.min(viewHeight(), rect.bottom);
              if (right <= left || bottom <= topEdge) continue;
              const hit = probeAt(Math.floor((left + right) / 2), Math.floor((topEdge + bottom) / 2)) ?? probeAt(Math.floor(left + 1), Math.floor(topEdge + 1));
              if (hit !== void 0) return { definite: hit };
            }
            return nestedConsistent && nestedCandidate !== void 0 ? { nested: nestedCandidate } : {};
          };
          const topModalIn = (doc, dialogs) => {
            if (dialogs.length <= 1) return dialogs[0];
            const open = new Set(dialogs);
            const hit = hitTopModalIn(doc, open, dialogs);
            if (hit.definite !== void 0) return hit.definite;
            let top;
            let topOrder = 0;
            let complete = true;
            for (const dialog of dialogs) {
              const order = modalOrder?.get(dialog);
              if (order === void 0) {
                complete = false;
                break;
              }
              if (order > topOrder) {
                top = dialog;
                topOrder = order;
              }
            }
            if (complete && top !== void 0) return top;
            let active = doc.activeElement;
            while (active !== null) {
              const inner = shadowOf(active)?.activeElement ?? null;
              if (inner === null) break;
              active = inner;
            }
            const focusedModals = [];
            for (let at = active; at !== null; at = flatParent(at)) {
              if (open.has(at)) focusedModals.push(at);
            }
            if (focusedModals.length === 1) return focusedModals[0];
            return hit.nested;
          };
          let modalState;
          const resolveModalState = (doc) => {
            if (modalState !== void 0 && modalState.doc === doc) return modalState;
            const modals = openModalDialogsIn(doc);
            modalState = { doc, hasModals: modals.length > 0, topModal: modals.length > 0 ? topModalIn(doc, modals) : void 0 };
            return modalState;
          };
          const isInert = (target) => {
            const { hasModals, topModal } = resolveModalState(ownerDocOf(target));
            for (let at = target; at !== null; at = flatParent(at)) {
              if (elHasAttr(at, "inert") || getComputedStyle(at).getPropertyValue("interactivity") === "inert") return true;
              if (hasModals) {
                if (topModal !== void 0 && at === topModal) return false;
              } else if (elMatches(at, "dialog:modal")) {
                return false;
              }
            }
            return hasModals;
          };
          const holdsFocus = (target) => {
            const root = rootNodeOf(target);
            return (isDocument(root) || isShadowRoot(root)) && root.activeElement === target;
          };
          const focusFrameOf = (target) => {
            const doc = ownerDocOf(target);
            const view = doc.defaultView ?? window;
            if (view !== view.parent && !doc.hasFocus()) view.focus();
          };
          const optionIndex = (options, wanted) => {
            if (wanted.index !== void 0) return wanted.index >= 0 && wanted.index < options.length ? wanted.index : -1;
            if (wanted.value !== void 0) return options.findIndex((option) => optionValueOf(option) === wanted.value);
            const { label } = wanted;
            if (label === void 0) return -1;
            const normalize = (text) => text.replace(/[\u200b\u00ad]/g, "").trim().replace(/\s+/g, " ");
            const needle = normalize(label);
            return options.findIndex((option) => normalize(optionLabelOf(option)) === needle);
          };
          const findOption = (select, wanted) => {
            const options = [...select.options];
            const index = optionIndex(options, wanted);
            const option = options[index];
            if (option === void 0) {
              const byValue = wanted.label !== void 0 && options.some((each) => optionValueOf(each) === wanted.label) ? `; an option has the value ${JSON.stringify(wanted.label)}: pass { value: ${JSON.stringify(wanted.label)} }` : "";
              return { ok: false, reason: `no option matches ${JSON.stringify(wanted)}; the options are ${options.map((each) => JSON.stringify(optionLabelOf(each))).join(", ")}${byValue}` };
            }
            if (elMatches(option, ":disabled") || isAriaDisabled(option)) return { ok: false, reason: `option being selected is not enabled: ${JSON.stringify(optionLabelOf(option))} is disabled` };
            return { option };
          };
          const selectReadiness = (element, wanted, shown) => {
            if (isDisabled(element)) return { ok: false, reason: "it is disabled" };
            if (isInert(element)) return { ok: false, reason: "it is inert (a modal or the app blocks it)" };
            if (!shown) return { ok: false, reason: "it is not visible" };
            if (!isSelect(element)) return { ok: false, reason: "Element is not a <select> element", final: true };
            const found = findOption(element, wanted);
            return "option" in found ? { ok: true } : found;
          };
          const labelled = (target = live()) => {
            const element = widgetOf(target);
            if (elMatches(element, FOLLOW_LABEL_STOPS) || FOLLOW_LABEL_ROLES.has(explicitRole(element)) || isEditableEl(element)) return element;
            const label = elClosest(element, "label");
            return label !== null && isHtmlEl(label) ? label.control ?? element : element;
          };
          const editingHost = (target) => {
            let host = target;
            if (isEditableEl(target) && !isInput(target) && !isTextArea(target)) {
              const root = ownerDocOf(target).documentElement;
              for (let parent = parentElOf(host); parent?.isContentEditable === true && parent !== root; parent = parentElOf(host)) host = parent;
            }
            return host;
          };
          const fire = (target) => {
            const NativeEvent = Object.getPrototypeOf(ownerDocOf(target).createEvent("Event")).constructor;
            target.dispatchEvent(new NativeEvent("input", { bubbles: true, composed: true }));
            target.dispatchEvent(new NativeEvent("change", { bubbles: true }));
          };
          const hitTestFor = (element, x, y) => {
            const hit = deepAt(ownerDocOf(element), x, y);
            if (hit === null) return { ok: false, reason: "its centre is outside the window" };
            const control = elMatches(element, "input, textarea, select") || isEditableEl(element) ? element : elClosest(element, "button, [role=button], a, [role=link]") ?? element;
            for (let at = hit; at !== null; at = flatParent(at)) {
              if (at === element || at === control) return { ok: true };
            }
            for (let at = hit; at !== null; at = flatParent(at)) {
              if (isLabel(at)) {
                if (at.control === element && isInput(element) && (typeOf(element) === "checkbox" || typeOf(element) === "radio")) return { ok: true };
                break;
              }
              if (elMatches(at, INTERACTIVE)) break;
            }
            const hitId = idOf(hit);
            return { ok: false, reason: `another element (${tagOf(hit).toLowerCase()}${hitId === "" ? "" : `#${hitId}`}) would receive the click` };
          };
          const isClippedHiddenCheckbox = (element) => {
            if (!isInput(element) || typeOf(element) !== "checkbox" && typeOf(element) !== "radio") return false;
            const own = elRect(element);
            if (own.width <= 0 || own.height <= 0) return true;
            const style = getComputedStyle(element);
            return style.clip === "rect(0px, 0px, 0px, 0px)" || style.clip === "rect(0px 0px 0px 0px)" || /^inset\(\s*(?:50%|100%)\s*\)$/.test(style.clipPath ?? "") || own.width <= 1 && own.height <= 1 && (style.overflow === "hidden" || style.overflow === "clip" || style.overflowX === "hidden" || style.overflowX === "clip");
          };
          const visibleLabels = (element) => {
            const found = [];
            for (const label of element.labels ?? []) {
              if (!label.checkVisibility({ visibilityProperty: true })) continue;
              const box = label.getBoundingClientRect();
              if (box.width > 0 && box.height > 0) found.push(label);
            }
            return found;
          };
          const verifiedLabelPoint = (element, label) => {
            if (typeof element.ownerDocument.elementFromPoint !== "function") return null;
            const rect = label.getBoundingClientRect();
            const left = Math.max(0, rect.left);
            const top = Math.max(0, rect.top);
            const right = Math.min(viewWidth(), rect.right);
            const bottom = Math.min(viewHeight(), rect.bottom);
            if (right <= left || bottom <= top) return null;
            const width = right - left;
            const height = bottom - top;
            const clampX = (value) => Math.min(Math.floor(right - 1e-3), Math.max(Math.ceil(left), Math.round(value)));
            const clampY = (value) => Math.min(Math.floor(bottom - 1e-3), Math.max(Math.ceil(top), Math.round(value)));
            const cx = clampX(left + width / 2);
            const cy = clampY(top + height / 2);
            const candidates = [
              [cx, cy],
              [clampX(left + width * 0.25), cy],
              [clampX(left + width * 0.75), cy],
              [clampX(left + 2), cy],
              [clampX(right - 2), cy],
              [cx, clampY(top + 2)],
              [cx, clampY(bottom - 2)]
            ];
            const seen = /* @__PURE__ */ new Set();
            for (const [x, y] of candidates) {
              const key = `${x},${y}`;
              if (seen.has(key)) continue;
              seen.add(key);
              if (hitTestFor(element, x, y).ok) return { x, y };
            }
            return null;
          };
          const pixel = (low, high) => {
            const middle = low + (high - low) / 2;
            const rounded = Math.round(middle);
            if (rounded >= low && rounded < high) return rounded;
            const floored = Math.floor(middle);
            return floored >= low ? floored : rounded;
          };
          const ownPointReachable = (element, own) => {
            if (typeof element.ownerDocument.elementFromPoint !== "function") return false;
            const left = Math.max(0, own.x);
            const top = Math.max(0, own.y);
            const right = Math.min(viewWidth(), own.x + own.width);
            const bottom = Math.min(viewHeight(), own.y + own.height);
            if (right <= left || bottom <= top) return false;
            return hitTestFor(element, pixel(left, right), pixel(top, bottom)).ok;
          };
          const labelFallback = (element) => {
            const labels = visibleLabels(element);
            if (labels.length === 0) return null;
            for (const label of labels) {
              const point = verifiedLabelPoint(element, label);
              if (point !== null) return { label, point };
            }
            return { label: labels[0], point: null };
          };
          const drawingLabel = (element) => {
            if (!isClippedHiddenCheckbox(element)) return null;
            const own = ops.box();
            if (own !== null && ownPointReachable(element, own)) return null;
            return labelFallback(element)?.label ?? null;
          };
          const contained = (style) => style.contain !== "none" || (style.containerType ?? "normal").split(" ").some((type) => type !== "normal" && type !== "scroll-state");
          const bodyGivesOverflow = (rootStyle, bodyStyle) => rootStyle.overflowX === "visible" && rootStyle.overflowY === "visible" && !contained(rootStyle) && !contained(bodyStyle);
          const holdsFixed = (style) => {
            const changes = style.willChange.split(",").map((change) => change.trim());
            if ([style.filter, style.backdropFilter].some((value) => value !== "none") || changes.some((change) => change === "filter" || change === "backdrop-filter")) return true;
            if (style.display === "inline") return false;
            return [style.transform, style.translate, style.rotate, style.scale, style.perspective].some((value) => value !== "none") || /layout|paint|strict|content/.test(style.contain) || changes.some((change) => ["transform", "translate", "rotate", "scale", "perspective"].includes(change)) || style.contentVisibility !== "visible";
          };
          const containsFrom = (position, style) => position === "fixed" ? holdsFixed(style) : position !== "absolute" || style.position !== "static";
          const clippingAncestors = (target) => {
            const found = [];
            let position = getComputedStyle(target).position;
            for (let parent = inTopLayer(target) ? null : flatParent(target); parent !== null; parent = inTopLayer(parent) ? null : flatParent(parent)) {
              const style = getComputedStyle(parent);
              if (style.display === "contents" || !containsFrom(position, style)) continue;
              position = style.position;
              found.push([parent, style]);
            }
            return found;
          };
          const clippedRect = (target, box, within, padded = false) => {
            const inView = within === void 0 || within === null;
            let left = inView ? Math.max(0, box.left) : box.left;
            let top = inView ? Math.max(0, box.top) : box.top;
            let right = inView ? Math.min(viewWidth(), box.right) : box.right;
            let bottom = inView ? Math.min(viewHeight(), box.bottom) : box.bottom;
            const clip = (parent, style, scroller = false) => {
              const viewportOwned = parent === document.documentElement || parent === document.body && !scroller;
              if (viewportOwned || style.overflow === "visible" || style.display === "inline") return;
              if (isSvgEl(parent) && parent.ownerSVGElement !== null && tagOf(parent) !== "foreignObject") return;
              const inner = elRect(parent);
              const zoom = cssZoomOf(parent);
              const transform = transformOf(parent);
              const margin = style.getPropertyValue("overflow-clip-margin");
              const visualBox = /content-box|border-box/.exec(margin)?.[0];
              const outset = (Number(/(-?[\d.]+)px/.exec(margin)?.[1]) || 0) * zoom;
              const px = (value) => Math.round((Number.parseFloat(value) || 0) * zoom * 64) / 64;
              const visualOutset = (border, padding) => {
                if (visualBox === "border-box") return border + outset;
                if (visualBox === "content-box") return outset - padding;
                return outset;
              };
              const { offsetWidth, offsetHeight } = parent instanceof HTMLElement ? parent : { offsetWidth: 0, offsetHeight: 0 };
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
                const [snapLow = 0, snapHigh = 0] = snap.map((value) => value.endsWith("%") ? (end - start) * Number.parseFloat(value) / 100 : px(value) * scale);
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
            if (within !== void 0) {
              if (within !== null) clip(within, getComputedStyle(within), true);
              return { left, top, right, bottom };
            }
            for (const [parent, style] of clippingAncestors(target)) clip(parent, style);
            return { left, top, right, bottom };
          };
          const scrollChain = (target) => {
            const chain = [];
            const doc = ownerDocOf(target);
            const root = doc.scrollingElement;
            let position = getComputedStyle(target).position;
            for (let parent = inTopLayer(target) ? null : flatParent(target); parent !== null; parent = inTopLayer(parent) ? null : flatParent(parent)) {
              if (parent === doc.documentElement) break;
              const style = getComputedStyle(parent);
              if (style.display === "contents" || !containsFrom(position, style)) continue;
              position = style.position;
              if (parent === root || parent === doc.body && bodyGivesOverflow(getComputedStyle(doc.documentElement), style)) continue;
              if ([style.overflowX, style.overflowY].some((overflow) => overflow !== "visible" && overflow !== "clip")) chain.push(parent);
            }
            return root === null ? chain : [...chain, root];
          };
          const inTopLayer = (element) => [":popover-open", ":modal", ":fullscreen"].some((selector) => {
            try {
              return elMatches(element, selector);
            } catch {
              return false;
            }
          });
          const visible = (element) => {
            const style = getComputedStyle(element);
            if (style.display === "contents") {
              const doc = ownerDocOf(element);
              const hasVisibleIn = (container, inheritedVisibility) => {
                const assigned = container instanceof HTMLSlotElement ? container.assignedNodes() : [];
                const nodes = assigned.length > 0 ? assigned : Array.from(childNodesOf(container));
                for (const child of nodes) {
                  if (child instanceof Element && visible(child)) return true;
                  if (child.nodeType !== 3 || inheritedVisibility !== "visible") continue;
                  const range = doc.createRange();
                  range.selectNode(child);
                  const box2 = range.getBoundingClientRect();
                  if (box2.width > 0 && box2.height > 0) return true;
                }
                return false;
              };
              const shadow = shadowOf(element);
              return shadow !== null ? hasVisibleIn(shadow, style.visibility) : hasVisibleIn(element, style.visibility);
            }
            if (!elCheckVisible(element)) return false;
            const box = elRect(element);
            return box.width > 0 && box.height > 0;
          };
          const overflowScrolls = (element, overflow) => overflow === "auto" || overflow === "scroll" || overflow === "overlay" || isTextArea(element) && overflow !== "hidden" && overflow !== "clip";
          const smoothChain = (start) => {
            for (let at = start; at !== null; at = flatParent(at)) if (getComputedStyle(at).scrollBehavior === "smooth") return true;
            return false;
          };
          const scrollsSmoothly = (target) => {
            if (smoothChain(target)) return true;
            for (let view = ownerDocOf(target).defaultView ?? window; view !== view.parent; view = view.parent) {
              const frame = view.frameElement;
              if (frame === null || smoothChain(frame)) return true;
            }
            return false;
          };
          let scrolled = false;
          const scroll = (target, block, before = elRect(target), inline = block, container = "all") => {
            const options = { block, inline, behavior: "instant", container };
            rawScrollIntoView.call(target, options);
            const after = elRect(target);
            scrolled = before.left !== after.left || before.top !== after.top;
          };
          const aim = (box, within) => {
            const area = within ?? { left: 0, top: 0, right: viewWidth(), bottom: viewHeight() };
            const left = Math.max(area.left, box.x);
            const top = Math.max(area.top, box.y);
            const right = Math.min(area.right, box.x + box.width);
            const bottom = Math.min(area.bottom, box.y + box.height);
            if (right <= left || bottom <= top) return { ok: false, reason: "it is outside the viewport", outside: true };
            const centre = { x: left + (right - left) / 2, y: top + (bottom - top) / 2 };
            const hit = ops.hitTest(centre.x, centre.y);
            const shown = !hit.ok && within === void 0 ? clippedRect(live(), { left, top, right, bottom }) : null;
            if (shown !== null && shown.right > shown.left && shown.bottom > shown.top) {
              const inside = { x: shown.left + (shown.right - shown.left) / 2, y: shown.top + (shown.bottom - shown.top) / 2 };
              if (ops.hitTest(inside.x, inside.y).ok) return { ok: true, point: inside, ownBox: ops.box() };
            }
            if (!hit.ok) return { ok: false, reason: hit.reason, covered: true, ...isSvgEl(live()) || turned(live()) ? { turned: { width: viewWidth(), height: viewHeight() } } : {} };
            return { ok: true, point: centre, ownBox: ops.box() };
          };
          const turned = (element) => transformOf(element) === "turned";
          const wheelAim = (aimed, box, vertical) => {
            const element = live();
            const scrollsAlong = (at) => {
              const range = vertical ? at.scrollHeight - at.clientHeight : at.scrollWidth - at.clientWidth;
              if (range < 1) return false;
              const style = getComputedStyle(at);
              return overflowScrolls(at, vertical ? style.overflowY : style.overflowX);
            };
            const doc = ownerDocOf(element);
            if (element === doc.scrollingElement || !scrollsAlong(element)) return aimed;
            const reaches = (x, y) => {
              if (!ops.hitTest(x, y).ok) return false;
              for (let at = deepAt(doc, x, y); at !== null && at !== element; at = flatParent(at)) {
                if (scrollsAlong(at)) return false;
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
            const candidates = along(left, right).flatMap((x) => along(top, bottom).map((y) => ({ x, y })));
            candidates.sort((a, b) => offCentre(a.x, a.y) - offCentre(b.x, b.y));
            for (const point of candidates) {
              if (reaches(point.x, point.y)) return { ...aimed, point };
            }
            return aimed;
          };
          const ops = {
            followLabel() {
              const control = labelled();
              return control === owner ? null : control;
            },
            checkControlEnabled() {
              return isDisabled(labelled()) ? { ok: false, reason: "the control its label names is disabled" } : { ok: true };
            },
            readCheckedAsLeft() {
              return owner !== null && isInput(owner) && (typeOf(owner) === "checkbox" || typeOf(owner) === "radio") ? checkedOf(owner) : null;
            },
            checkConnected() {
              live();
              return { ok: true };
            },
            checkEnabled(enabled) {
              const element = live();
              if (enabled && isDisabled(element)) return { ok: false, reason: "it is disabled" };
              if (isInert(element)) return { ok: false, reason: "it is inert (a modal or the app blocks it)" };
              const style = getComputedStyle(element);
              if (style.visibility !== "visible" && (style.display !== "contents" || !visible(element))) return { ok: false, reason: "it is not visible" };
              return { ok: true };
            },
            hitTest(x, y) {
              return hitTestFor(live(), x, y);
            },
            scrollIntoView(block = "center") {
              const element = live();
              const subject = drawingLabel(element) ?? element;
              if (clientRectsOf(subject).length === 0 && getComputedStyle(subject).display === "contents") {
                const first = firstRenderedContent(subject);
                if (first?.kind === "text") {
                  scrollBoxIntoView(subject, first.box, block, true);
                  return;
                }
              }
              const target = laidOut(subject);
              scroll(target, block);
            },
            focus(resetSelection = false) {
              const target = live();
              const wasFocused = holdsFocus(target);
              const prevRoot = rootNodeOf(target);
              const prevActive = isDocument(prevRoot) || isShadowRoot(prevRoot) ? prevRoot.activeElement : ownerDocOf(target).activeElement;
              const focusLeavesEditor = prevActive !== null && isHtmlSvgOrMathEl(prevActive) && !(isEditableEl(prevActive) && editingHost(prevActive) === editingHost(target));
              if (isEditableEl(target) && !wasFocused && focusLeavesEditor) callFocusMethod(prevActive, "blur");
              const hasCustomFocus = globalThis[/* @__PURE__ */ Symbol.for("e2e.hasCustomFocus")];
              if (isHtmlEl(target) && hasCustomFocus?.(target) === true) {
                return resetSelection && !wasFocused && isInput(target) ? "customReset" : "custom";
              }
              const caretToEnd = !resetSelection && !wasFocused;
              if (caretToEnd && (isInput(target) || isTextArea(target)) && target.selectionStart !== null) {
                const end = target.value.length;
                if (target.selectionStart !== end || target.selectionEnd !== end) target.setSelectionRange(end, end);
              }
              let took = false;
              const onFocus = (event) => {
                if (event.target === target) took = true;
              };
              prevRoot.addEventListener("focus", onFocus, true);
              if (isHtmlSvgOrMathEl(target)) {
                callFocusMethod(target, "focus");
                callFocusMethod(target, "focus");
              }
              prevRoot.removeEventListener("focus", onFocus, true);
              if (window.closed) return "closed";
              if (holdsFocus(target)) {
                focusFrameOf(target);
                if (resetSelection && !wasFocused && isInput(target)) {
                  try {
                    target.setSelectionRange(0, 0);
                  } catch {
                  }
                } else if (caretToEnd && isEditableEl(target) && !isInput(target) && !isTextArea(target)) {
                  const doc = ownerDocOf(target);
                  const selection = doc.getSelection();
                  const anchor = selection?.anchorNode ?? null;
                  if (selection === null || !selection.isCollapsed && anchor !== null && target.contains(anchor)) return "held";
                  const walker = doc.createTreeWalker(target, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
                    acceptNode: (at) => {
                      if (at.parentElement?.isContentEditable !== true) return NodeFilter.FILTER_REJECT;
                      if (at.nodeType === Node.TEXT_NODE) return /\S/.test(at.data) ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
                      return tagOf(at) === "BR" || !isEditableEl(at) ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
                    }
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
                    const index = [...childNodesOf(parent)].indexOf(last);
                    selection.collapse(parent, tagOf(last) === "BR" ? index : index + 1);
                  }
                }
                return "held";
              }
              const root = rootNodeOf(target);
              const active = isDocument(root) || isShadowRoot(root) ? root.activeElement : null;
              if (took && active !== null && target.contains(active)) return "held";
              return took ? "moved" : "none";
            },
            blur() {
              const target = live();
              if (isHtmlEl(target)) HTMLElement.prototype.blur.call(target);
              else if (isSvgEl(target)) SVGElement.prototype.blur.call(target);
              else if (isMathEl(target)) MathMLElement.prototype.blur.call(target);
            },
            readChecked() {
              const target = live();
              if (isInput(target) && (typeOf(target) === "checkbox" || typeOf(target) === "radio")) return checkedOf(target);
              const role = explicitRole(target) || (isHtmlEl(target) && tagOf(target).toLowerCase() === "option" ? "option" : "");
              if (!CHECKED_ROLES.has(role)) return null;
              const aria = elGetAttr(target, "aria-checked")?.toLowerCase();
              if (aria === "true") return true;
              return aria === "false" || aria === "mixed" ? false : "unstated";
            },
            checkSelect(wanted) {
              const matched = live();
              return selectReadiness(labelled(matched), wanted, visible(matched));
            },
            selectOption(wanted) {
              const element = labelled();
              const ready = selectReadiness(element, wanted, true);
              if (!ready.ok) return ready;
              if (!isSelect(element)) return { ok: false, reason: "Element is not a <select> element", final: true };
              const found = findOption(element, wanted);
              if (!("option" in found)) return found;
              if (rawSetSelectedIndex !== void 0) rawSetSelectedIndex.call(element, -1);
              else element.selectedIndex = -1;
              if (rawSetOptionSelected !== void 0) rawSetOptionSelected.call(found.option, true);
              else found.option.selected = true;
              fire(element);
              return { ok: true };
            },
            fileInputKind() {
              const input = owner instanceof HTMLInputElement ? owner : null;
              return { directory: input?.webkitdirectory === true, multiple: input?.multiple === true };
            },
            watchUpload() {
              const input = fileInput(false);
              const watches = uploadWatches();
              watches.get(input)?.stop();
              const types = ["input", "change", "cancel"];
              let resolve = () => void 0;
              const settled = new Promise((done) => {
                resolve = done;
              });
              const stop = () => {
                for (const type of types) EventTarget.prototype.removeEventListener.call(input, type, stop, true);
                resolve();
              };
              for (const type of types) EventTarget.prototype.addEventListener.call(input, type, stop, true);
              watches.set(input, { settled, stop });
            },
            uploadSettled() {
              return (owner === null ? void 0 : uploadWatches().get(owner))?.settled ?? Promise.resolve();
            },
            unwatchUpload() {
              if (owner === null) return;
              const watches = uploadWatches();
              watches.get(owner)?.stop();
              watches.delete(owner);
            },
            clearFiles(inDocument = true) {
              const input = fileInput(inDocument);
              setFilesOf(input, new globalThis.DataTransfer().files);
              fire(input);
            },
            setFiles(files, inDocument = true, fireEvents = true) {
              const input = fileInput(inDocument);
              if (files.length > 1 && !input.multiple && !input.webkitdirectory) throw new Error("Non-multiple file input can only accept single file");
              const transfer = new globalThis.DataTransfer();
              const attached = [];
              const stamped = [];
              for (const file of files) {
                const entry = new globalThis.File(
                  [globalThis.Uint8Array.from(globalThis.atob(file.base64), (character) => character.charCodeAt(0))],
                  file.name,
                  { type: file.mimeType, ...file.lastModified === void 0 ? {} : { lastModified: file.lastModified } }
                );
                if (fireEvents && file.relativePath !== void 0) {
                  Object.defineProperty(entry, "webkitRelativePath", { value: file.relativePath, enumerable: true, configurable: true });
                  stamped.push(entry);
                }
                transfer.items.add(entry);
                attached.push({ name: entry.name, size: entry.size, type: entry.type, lastModified: entry.lastModified, relativePath: file.relativePath ?? "" });
              }
              const selection = transfer.files;
              setFilesOf(input, selection);
              if (!fireEvents) {
                pendingUploads().set(input, { files: selection, length: selection.length });
                return attached;
              }
              if (stamped.length > 0) retainedUploads().set(selection, stamped).set(input, selection);
              fire(input);
              return void 0;
            },
            isNativeRadio() {
              const target = live();
              return isInput(target) && typeOf(target) === "radio";
            },
            box() {
              return firstContentArea(live());
            },
            async stableBox(wait = true) {
              const element = live();
              const steady = elMatches(element, "input, textarea, select") || isEditableEl(element) ? element : elClosest(element, "button, [role=button], [role=checkbox], [role=radio]") ?? element;
              const read = () => {
                const ownBox = ops.box() ?? contentsBox(element);
                if (!isClippedHiddenCheckbox(element)) {
                  if (ownBox === null) return null;
                  const { left: left2, top: top2, width: width2, height: height2 } = elRect(steady);
                  return { own: ownBox, point: null, left: left2, top: top2, width: width2, height: height2 };
                }
                if (ownBox !== null && ownPointReachable(element, ownBox)) {
                  const { left: left2, top: top2, width: width2, height: height2 } = elRect(element);
                  return { own: ownBox, point: null, left: left2, top: top2, width: width2, height: height2 };
                }
                const fallback = labelFallback(element);
                if (fallback !== null) {
                  const { left: left2, top: top2, width: width2, height: height2 } = elRect(fallback.label);
                  return { own: null, point: fallback.point, left: left2, top: top2, width: width2, height: height2 };
                }
                if (ownBox === null) return null;
                const { left, top, width, height } = elRect(element);
                return { own: ownBox, point: null, left, top, width, height };
              };
              const initial = read();
              if (initial === null) return { box: null, moving: false };
              const boxOf = (at, moving2) => {
                if (at.own !== null) return { box: at.own, moving: moving2 };
                const aimX = at.point?.x ?? Math.round(at.left + at.width / 2);
                const aimY = at.point?.y ?? Math.round(at.top + at.height / 2);
                return { box: { x: aimX - 0.5, y: aimY - 0.5, width: 1, height: 1 }, moving: moving2 };
              };
              if (!wait) return boxOf(initial, false);
              const animationsOf = (el) => rawGetAnimations !== void 0 ? rawGetAnimations.call(el) : [];
              const animated = (now = false) => {
                for (let at = steady; at !== null; at = flatParent(at)) {
                  if (animationsOf(at).some((animation) => (animation.pending || animation.playState === "running") && mayAffectGeometry(animation, now))) return true;
                }
                return false;
              };
              const pendingAnimation = () => {
                if (document.visibilityState === "hidden") return false;
                for (let at = steady; at !== null; at = flatParent(at)) {
                  if (animationsOf(at).some((animation) => animation.playState === "running" && animation.pending && animation.timeline !== null && animation.timeline.currentTime !== null && mayAffectGeometry(animation))) return true;
                }
                return false;
              };
              const needsTwoFrames = scrolled || initial.own === null || animated();
              const scriptless = document.visibilityState !== "hidden" && matchMedia("(scripting: none)").matches;
              const frame = async () => {
                if (document.visibilityState === "hidden" || scriptless) return false;
                const clock = Reflect.get(window, "__pwClock");
                const native = clock?.builtins ?? window;
                const rendered = await new Promise((resolve) => {
                  const timer = native.setTimeout(() => {
                    native.cancelAnimationFrame(request);
                    resolve(false);
                  }, 100);
                  const request = native.requestAnimationFrame(() => {
                    native.clearTimeout(timer);
                    resolve(true);
                  });
                });
                if (performance.dispatchEvent(new Event(`${FRAME_CHANNEL}:frame`, { cancelable: true }))) return rendered;
                await new Promise((resolve) => {
                  const framed = `${FRAME_CHANNEL}:framed`;
                  const waiting = /* @__PURE__ */ Symbol.for("e2e.frameWaits");
                  const world = globalThis;
                  world[waiting] = (world[waiting] ?? 0) + 1;
                  const finish = () => {
                    native.clearTimeout(timer);
                    performance.removeEventListener(framed, finish);
                    world[waiting] -= 1;
                    resolve();
                  };
                  const timer = native.setTimeout(() => {
                    finish();
                    if (world[waiting] === 0) performance.dispatchEvent(new Event(`${FRAME_CHANNEL}:cancel`));
                  }, 100);
                  performance.addEventListener(framed, finish);
                });
                return rendered;
              };
              const changed = (before, after2) => before === null || after2 === null || before.left !== after2.left || before.top !== after2.top || before.width !== after2.width || before.height !== after2.height || steady === element && ((before.width === 0 || before.height === 0) && (before.own?.x !== after2.own?.x || before.own?.y !== after2.own?.y || before.own?.width !== after2.own?.width || before.own?.height !== after2.own?.height) || before.point?.x !== after2.point?.x || before.point?.y !== after2.point?.y);
              await frame();
              let after = read();
              let moving = false;
              if (needsTwoFrames || changed(initial, after) || animated()) {
                const before = after;
                const hadPending = pendingAnimation();
                const rendered = await frame();
                after = read();
                moving = changed(before, after) || rendered && (hadPending || pendingAnimation()) || scriptless && animated(true);
              }
              if (after === null) return { box: null, moving: false };
              return boxOf(after, moving);
            },
            scrollIntoViewIfNeeded(label = false) {
              const element = live();
              const subject = (label ? drawingLabel(element) : null) ?? element;
              if (clientRectsOf(subject).length === 0 && getComputedStyle(subject).display === "contents") {
                const first = firstRenderedContent(subject);
                if (first?.kind === "text") {
                  scrollBoxIntoView(subject, first.box, "center");
                  return true;
                }
              }
              const target = laidOut(subject);
              if (clientRectsOf(target).length === 0) return false;
              const rect = elRect(target);
              if (rawScrollIntoViewIfNeeded !== void 0 && !scrollsSmoothly(target)) {
                rawScrollIntoViewIfNeeded.call(target, true);
                const after = elRect(target);
                scrolled = rect.left !== after.left || rect.top !== after.top;
              } else {
                const horizontal = getComputedStyle(target).writingMode.startsWith("horizontal");
                const aligns = (box, within) => {
                  const shown = clippedRect(target, box, within, true);
                  const across = shown.right > shown.left;
                  const down = shown.bottom > shown.top;
                  const [block2, inline2] = horizontal ? [down, across] : [across, down];
                  return [block2 ? "nearest" : "center", inline2 ? "nearest" : "center"];
                };
                const chain = scrollChain(target);
                const root = ownerDocOf(target).scrollingElement;
                const port = (at) => at === void 0 || at === root ? null : at;
                const [block, inline] = aligns(rect, port(chain[0]));
                scroll(target, block, rect, inline, "nearest");
                const { scrollMarginTop, scrollMarginRight, scrollMarginBottom, scrollMarginLeft } = getComputedStyle(target);
                const marginX = Number.parseFloat(scrollMarginRight) - Number.parseFloat(scrollMarginLeft);
                const marginY = Number.parseFloat(scrollMarginBottom) - Number.parseFloat(scrollMarginTop);
                for (const [at, style] of clippingAncestors(target)) {
                  if (at === root) break;
                  if (!(at instanceof HTMLElement) || at.offsetWidth === 0 || at.offsetHeight === 0) continue;
                  const outer = elRect(at);
                  const pane = clippedRect(target, { left: -Infinity, top: -Infinity, right: Infinity, bottom: Infinity }, at, true);
                  const shown = elRect(target);
                  const scaleX = outer.width / at.offsetWidth;
                  const scaleY = outer.height / at.offsetHeight;
                  const offset = (overflow, range, low, high, start, end, margin) => /hidden|auto|scroll|overlay/.test(overflow) && range > 0 && (high <= start || low >= end) ? (low + high + margin - start - end) / 2 : 0;
                  const dx = offset(style.overflowX, at.scrollWidth - at.clientWidth, shown.left, shown.right, pane.left, pane.right, marginX * scaleX);
                  const dy = offset(style.overflowY, at.scrollHeight - at.clientHeight, shown.top, shown.bottom, pane.top, pane.bottom, marginY * scaleY);
                  if (dx !== 0 || dy !== 0) at.scrollBy({ left: dx / scaleX, top: dy / scaleY, behavior: "instant" });
                }
                const settled = elRect(target);
                const [outerBlock, outerInline] = aligns(settled);
                const holds = chain.map((at) => {
                  const shown = clippedRect(target, settled, port(at), true);
                  return {
                    x: shown.left <= settled.left && shown.right >= settled.right,
                    y: shown.top <= settled.top && shown.bottom >= settled.bottom,
                    left: at.scrollLeft,
                    top: at.scrollTop
                  };
                });
                scroll(target, outerBlock, rect, outerInline);
                const placed = elRect(target);
                const extent = () => {
                  const shown = clippedRect(target, elRect(target));
                  return { x: Math.max(0, shown.right - shown.left), y: Math.max(0, shown.bottom - shown.top) };
                };
                const shownAt = extent();
                const offsets = chain.map((at) => ({ left: at.scrollLeft, top: at.scrollTop }));
                const restored = chain.findIndex((at, index) => {
                  const hold = holds[index];
                  return hold.x && at.scrollLeft !== hold.left || hold.y && at.scrollTop !== hold.top;
                });
                if (restored !== -1) {
                  chain.forEach((at, index) => {
                    const hold = holds[index];
                    if (hold.x || hold.y) at.scrollTo({ left: hold.x ? hold.left : at.scrollLeft, top: hold.y ? hold.top : at.scrollTop, behavior: "instant" });
                  });
                  chain.slice(restored + 1).forEach((at, index) => {
                    const hold = holds[restored + 1 + index];
                    const now = elRect(target);
                    const div = scrollScale(at, at === root ? null : elRect(at));
                    at.scrollBy({ left: hold.x ? 0 : (now.left - placed.left) / div.x, top: hold.y ? 0 : (now.top - placed.top) / div.y, behavior: "instant" });
                  });
                  const shown = extent();
                  if (shown.x < shownAt.x - 1 || shown.y < shownAt.y - 1) chain.forEach((at, index) => at.scrollTo({ ...offsets[index], behavior: "instant" }));
                  const after = elRect(target);
                  scrolled = rect.left !== after.left || rect.top !== after.top;
                }
              }
              return true;
            },
            selectAll() {
              const target = live();
              if (!ops.takesText(true) || ["IFRAME", "FRAME", "WEBVIEW"].includes(tagOf(target))) return false;
              if (isInput(target) || isTextArea(target)) {
                try {
                  target.select();
                } catch {
                }
                return true;
              }
              const doc = ownerDocOf(target);
              const range = doc.createRange();
              range.selectNodeContents(target);
              const selection = doc.getSelection();
              selection?.setBaseAndExtent(range.startContainer, range.startOffset, range.endContainer, range.endOffset);
              return true;
            },
            takesText(replacing) {
              const active = live();
              const activeTag = tagOf(active);
              if (activeTag === "IFRAME" || activeTag === "WEBVIEW") return true;
              if (isEditableEl(active)) return true;
              if (isTextArea(active)) return !readOnlyOf(active) && !active.disabled;
              if (isInput(active) && (readOnlyOf(active) || active.disabled)) return false;
              const activeDoc = ownerDocOf(active);
              if (active === activeDoc.body || active === activeDoc.documentElement) return false;
              if (!replacing) return true;
              if (TYPEAHEAD_ROLES.has(explicitRole(active))) return true;
              if (isInput(active)) return TEXT_INPUT_TYPES.has(typeOf(active)) || TYPED_PICKER_TYPES.has(typeOf(active));
              return !(active instanceof HTMLButtonElement || active instanceof HTMLAnchorElement || active instanceof SVGAElement);
            },
            async probeActionable(enabled, scrolls, align) {
              const ready = ops.checkEnabled(enabled);
              if (!ready.ok) return { ok: false, reason: ready.reason };
              if (align !== void 0) ops.scrollIntoView(align);
              else if (scrolls) ops.scrollIntoViewIfNeeded(true);
              const { box } = await ops.stableBox(false);
              if (box === null) return { ok: false, reason: "it has no box on screen (hidden, or empty)" };
              modalState = void 0;
              const settledState = ops.checkEnabled(enabled);
              if (!settledState.ok) return { ok: false, reason: settledState.reason };
              const aimed = aim(box);
              return aimed.ok && turned(live()) && drawingLabel(live()) === null ? { ...aimed, turned: { width: viewWidth(), height: viewHeight() } } : aimed;
            },
            swipeBox(vertical, align) {
              const ready = ops.checkEnabled(false);
              if (!ready.ok) return ready;
              if (align !== void 0) ops.scrollIntoView(align);
              else ops.scrollIntoViewIfNeeded();
              const box = ops.box();
              if (box !== null) {
                const aimed = aim(box);
                return aimed.ok ? wheelAim(aimed, box, vertical) : aimed;
              }
              return getComputedStyle(live()).display === "contents" ? { ok: false, reason: "it has no box on screen to swipe", final: true } : { ok: false, reason: "it has no box on screen to swipe" };
            },
            checkState(want) {
              const now = ops.readChecked();
              if (now === null) return { kind: "none" };
              if (now === "unstated") return { kind: "unstated" };
              if (now === want) return { kind: "already" };
              if (!want && ops.isNativeRadio()) return { kind: "radio" };
              return { kind: "toggle", native: ops.readCheckedAsLeft() !== null };
            },
            fileInputState(count) {
              const element = live();
              if (!(element instanceof HTMLInputElement) || element.type !== "file") return { kind: "chooser" };
              if (count > 1 && !element.multiple && !element.webkitdirectory) return { kind: "invalid", reason: `the file input takes one file, not ${count}: it has no multiple attribute` };
              return { kind: "ready" };
            },
            checkFileInput() {
              const element = labelled();
              if (!isInput(element) || typeOf(element) !== "file") return { ok: false, reason: "it is not a file input" };
              if (isDisabled(element)) return { ok: false, reason: "it is disabled" };
              if (isInert(element)) return { ok: false, reason: "it is inert (a modal or the app blocks it)" };
              return { ok: true };
            },
          };
          const run = ops[name];
          return run.apply(ops, args);
        }
        """;

    /// <summary>
    /// Upstream's <c>ownNodeOp</c> in <c>electron/src/in-page/node-ops.ts</c>. <c>watchChecked</c> is upstream's <c>reportChecked</c> with
    /// its registry of stops, which upstream installs as a function of its own.
    /// </summary>
    private const string OwnNodeOp = """
        function ownNodeOp(node, name, args) {
          const owner = node instanceof Element ? node : node.parentElement;
          const TEXT_INPUT_TYPES = /* @__PURE__ */ new Set(["", "text", "password", "email", "search", "tel", "url", "number"]);
          const SET_VALUE_TYPES = /* @__PURE__ */ new Set(["date", "time", "datetime-local", "month", "week", "color", "range"]);
          const INTERACTIVE = 'a,button,input,select,textarea,summary,[contenteditable],[role="button"],[role="link"]';
          const live = () => {
            if (owner === null || !Reflect.get(Node.prototype, "isConnected", owner)) throw new Error("Node is detached: it is no longer in the document");
            return owner;
          };
          const isContentEditable = (element) => element instanceof HTMLElement && Reflect.get(HTMLElement.prototype, "isContentEditable", element);
          const editingHost = (target) => {
            if (!isContentEditable(target)) return target;
            let host = target;
            while (true) {
              const parent = Reflect.get(Node.prototype, "parentElement", host);
              if (parent === null || !isContentEditable(parent)) return host;
              host = parent;
            }
          };
          const stillThere = (element) => {
            if (!Reflect.get(Node.prototype, "isConnected", element)) throw new Error("Node is detached: it is no longer in the document");
          };
          const typeOf = (target) => target instanceof HTMLInputElement ? target.type : (Element.prototype.getAttribute.call(target, "type") ?? "").toLowerCase();
          const parentOf = (element) => {
            const container = Reflect.get(Element.prototype, "assignedSlot", element) ?? Reflect.get(Node.prototype, "parentNode", element);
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
            const control = Element.prototype.closest.call(target, "button, input, select, textarea, option, optgroup");
            if (control?.matches(":disabled") === true) return true;
            const aria = above(target, "[aria-disabled]");
            return aria !== null && Element.prototype.getAttribute.call(aria, "aria-disabled")?.toLowerCase() === "true";
          };
          const isInert = (target) => {
            for (let at = target; at !== null; at = parentOf(at)) {
              if (Element.prototype.hasAttribute.call(at, "inert")) return true;
              if (Element.prototype.matches.call(at, "dialog:modal")) return false;
            }
            return false;
          };
          const holdsFocus = (target) => {
            const root = Node.prototype.getRootNode.call(target);
            return (root instanceof Document || root instanceof ShadowRoot) && root.activeElement === target;
          };
          const fire = (target) => {
            target.dispatchEvent(new Event("input", { bubbles: true, composed: true }));
            target.dispatchEvent(new Event("change", { bubbles: true }));
          };
          const ownTreeHit = (x, y) => {
            const element = live();
            const root = Node.prototype.getRootNode.call(element);
            const hit = (root instanceof ShadowRoot ? root : document).elementFromPoint(x, y);
            if (hit === null) return false;
            for (let at = hit; at !== null; ) {
              if (at === element) return true;
              const slot = at instanceof Element ? Reflect.get(Element.prototype, "assignedSlot", at) : null;
              at = slot ?? Reflect.get(Node.prototype, "parentNode", at) ?? (at instanceof ShadowRoot ? at.host : null);
            }
            const label = Element.prototype.closest.call(hit, "label");
            return label instanceof HTMLLabelElement && label.control === element && !label.contains(Element.prototype.closest.call(hit, INTERACTIVE));
          };
          const ops = {
            ownTreePoint(box) {
              const view = document.scrollingElement;
              const left = Math.max(0, box.x);
              const top = Math.max(0, box.y);
              const right = Math.min(view?.clientWidth ?? innerWidth, box.x + box.width);
              const bottom = Math.min(view?.clientHeight ?? innerHeight, box.y + box.height);
              if (right <= left || bottom <= top) return null;
              const point = { x: left + (right - left) / 2, y: top + (bottom - top) / 2 };
              return ownTreeHit(point.x, point.y) ? point : null;
            },
            ownTreeHit(x, y) {
              return ownTreeHit(x, y);
            },
            checkEditable() {
              const element = live();
              const type = typeOf(element);
              const field = element instanceof HTMLTextAreaElement || element instanceof HTMLInputElement && (TEXT_INPUT_TYPES.has(type) || SET_VALUE_TYPES.has(type)) ? element : void 0;
              if (field === void 0 && !isContentEditable(element)) return { ok: false, reason: "it is not a text field" };
              if (isDisabled(element)) return { ok: false, reason: "it is disabled" };
              if (isInert(element)) return { ok: false, reason: "it is inert (a modal or the app blocks it)" };
              const readOnly = (at) => Element.prototype.getAttribute.call(at, "aria-readonly")?.toLowerCase() === "true";
              if (field?.readOnly === true || field === void 0 && (readOnly(element) || readOnly(editingHost(element)))) return { ok: false, reason: "it is read-only" };
              if (!Element.prototype.checkVisibility.call(element, { visibilityProperty: true })) return { ok: false, reason: "it is not visible" };
              return { ok: true };
            },
            setValue(value) {
              const element = live();
              if (!(element instanceof HTMLInputElement)) return null;
              const type = typeOf(element);
              const refused = { ok: false, reason: `the ${type} input does not take ${JSON.stringify(value)}` };
              if (type === "number" && value.trim() !== "" && Number.isNaN(Number(value))) return refused;
              if (!SET_VALUE_TYPES.has(type)) return null;
              const set = type === "color" ? value.trim().toLowerCase() : value.trim();
              if (type === "range") {
                if (!/^-?(?:\d+(?:\.\d+)?|\.\d+)(?:[eE][+-]?\d+)?$/.test(set) || !Number.isFinite(Number(set))) return refused;
              } else {
                const probe = element.ownerDocument.createElement("input");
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
            selectContents() {
              const target = live();
              const host = editingHost(target);
              if (host instanceof HTMLElement) HTMLElement.prototype.focus.call(host);
              stillThere(target);
              if (!holdsFocus(host)) return "moved";
              if (target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement) {
                target.select();
                return "selected";
              }
              const doc = Reflect.get(Element.prototype, "ownerDocument", target);
              const range = doc.createRange();
              range.selectNodeContents(target);
              const selection = doc.getSelection();
              selection?.removeAllRanges();
              selection?.addRange(range);
              if (Reflect.get(Node.prototype, "textContent", target) === "" && Reflect.get(Element.prototype, "firstElementChild", target) === null) return "empty";
              return selection?.isCollapsed === false ? "selected" : "empty";
            }
          };
          const run = ops[name];
          return run.apply(ops, args);
        }
        """;

    /// <summary>Upstream's <c>mayAffectGeometry</c>: whether an animation's keyframes can move or resize what it animates.</summary>
    private const string MayAffectGeometry = """
        function mayAffectGeometry(animation, now = false) {
          try {
            const effect = animation.effect;
            if (effect === null || effect === void 0 || typeof effect.getKeyframes !== "function") return true;
            const keyframes = effect.getKeyframes();
            if (!Array.isArray(keyframes) || keyframes.length === 0) return true;
            const progress = now ? effect.getComputedTiming().progress : 0;
            if (progress === null || progress === void 0) return false;
            const changesNow = (prop) => {
              if (progress < 0 || progress > 1) return true;
              const frames = keyframes.filter((frame) => Object.prototype.hasOwnProperty.call(frame, prop));
              const next = frames.findIndex((frame) => frame.computedOffset > progress);
              const from = frames[next === -1 ? frames.length - 1 : next - 1];
              const to = next === -1 ? void 0 : frames[next];
              if (from === void 0) return true;
              if (to === void 0) return from.computedOffset !== 1;
              return from[prop] !== to[prop] || from.composite !== to.composite;
            };
            const paintOnly = Object.assign(/* @__PURE__ */ Object.create(null), {
              color: 1,
              backgroundColor: 1,
              "background-color": 1,
              backgroundPosition: 1,
              "background-position": 1,
              backgroundPositionX: 1,
              "background-position-x": 1,
              backgroundPositionY: 1,
              "background-position-y": 1,
              backgroundSize: 1,
              "background-size": 1,
              borderColor: 1,
              "border-color": 1,
              borderTopColor: 1,
              "border-top-color": 1,
              borderRightColor: 1,
              "border-right-color": 1,
              borderBottomColor: 1,
              "border-bottom-color": 1,
              borderLeftColor: 1,
              "border-left-color": 1,
              borderBlockColor: 1,
              "border-block-color": 1,
              borderInlineColor: 1,
              "border-inline-color": 1,
              outlineColor: 1,
              "outline-color": 1,
              boxShadow: 1,
              "box-shadow": 1,
              textShadow: 1,
              "text-shadow": 1,
              textDecorationColor: 1,
              "text-decoration-color": 1,
              caretColor: 1,
              "caret-color": 1,
              accentColor: 1,
              "accent-color": 1,
              fillOpacity: 1,
              "fill-opacity": 1,
              strokeOpacity: 1,
              "stroke-opacity": 1,
              stopColor: 1,
              "stop-color": 1,
              stopOpacity: 1,
              "stop-opacity": 1
            });
            let sawProp = false;
            for (const frame of keyframes) {
              if (frame === null || typeof frame !== "object") return true;
              for (const prop of Object.getOwnPropertyNames(frame)) {
                if (prop === "offset" || prop === "computedOffset" || prop === "easing" || prop === "composite") continue;
                sawProp = true;
                if (!Object.prototype.hasOwnProperty.call(paintOnly, prop) && (!now || changesNow(prop))) return true;
              }
            }
            return !sawProp;
          } catch {
            return true;
          }
        }
        """;
}
