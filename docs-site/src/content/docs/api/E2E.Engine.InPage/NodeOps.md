---
title: "NodeOps"
description: "The engine's page-side work on one node, run in its isolated world with the node as its first argument. Port of upstream's in-page/node-ops.ts. .NET-only hol..."
editUrl: false
prev: false
next: false
sidebar:
  label: "NodeOps"
  hidden: true
---

<a id="E2E_Engine_InPage_NodeOps"></a>

Namespace: [E2E.Engine.InPage](/api/E2E.Engine.InPage/)


```csharp
public static class NodeOps
```


The engine's page-side work on one node, run in its isolated world with the node as its first argument. Port of upstream's
`in-page/node-ops.ts`. .NET-only holder: C# has no free functions, and the page-side functions stay JavaScript, sent as source text
(upstream sends `fn.toString()`). The operation names (upstream's `keyof NodeOps`) are the constants below; each runs through
a DevTools call on a page target and answers JSON.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/InPage/NodeOps.cs)

## Fields

<a id="E2E_Engine_InPage_NodeOps_ActiveUnder"></a>

### ActiveUnder


```csharp
public const string ActiveUnder = "function activeUnder(root) {\n  let active = root instanceof Document || root instanceof ShadowRoot ? root.activeElement : null;\n  while (active !== null) {\n    const inner = Reflect.get(Element.prototype, 'shadowRoot', active)?.activeElement ?? null;\n    if (inner === null) break;\n    active = inner;\n  }\n  return active;\n}"
```


Upstream's `activeUnder`: the focused element under a document or shadow root, through every open shadow root; it stops at a
closed root's host. Its answer is a handle, which only the protocol can hold, so it is no operation.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_Blur"></a>

### Blur


```csharp
public const string Blur = "blur"
```


Blurs the element.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_CheckConnected"></a>

### CheckConnected


```csharp
public const string CheckConnected = "checkConnected"
```


In the document.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_CheckControlEnabled"></a>

### CheckControlEnabled


```csharp
public const string CheckControlEnabled = "checkControlEnabled"
```


Not disabled, whether or not it shows. Answers [Readiness](/api/E2E.Engine.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_CheckEditable"></a>

### CheckEditable


```csharp
public const string CheckEditable = "checkEditable"
```


A text field or editing host that is enabled and not read-only. Answers [Readiness](/api/E2E.Engine.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_CheckEnabled"></a>

### CheckEnabled


```csharp
public const string CheckEnabled = "checkEnabled"
```


In the document, visible, and enabled when the argument asks. Takes `enabled: bool`; answers [Readiness](/api/E2E.Engine.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_CheckFileInput"></a>

### CheckFileInput


```csharp
public const string CheckFileInput = "checkFileInput"
```


An enabled file input. Answers [Readiness](/api/E2E.Engine.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_CheckSelect"></a>

### CheckSelect


```csharp
public const string CheckSelect = "checkSelect"
```


A `<select>` that is enabled and holds the option, enabled. Takes a [WantedOption](/api/E2E.Engine.InPage/WantedOption/); answers [Readiness](/api/E2E.Engine.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_CheckState"></a>

### CheckState


```csharp
public const string CheckState = "checkState"
```


What `check` or `uncheck` does to the node. Takes `want: bool`. Answers `none`, `unstated`, `already`,
`radio`, or `toggle` with whether the control is native.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ClearFiles"></a>

### ClearFiles


```csharp
public const string ClearFiles = "clearFiles"
```


Empties a file input, with its input and change events; `inDocument` fails it as detached once the document dropped it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_FileInputKind"></a>

### FileInputKind


```csharp
public const string FileInputKind = "fileInputKind"
```


What the file input takes, whether or not it is still in the document. Answers [FileInputKind](/api/E2E.Engine.InPage/FileInputKind/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_FileInputState"></a>

### FileInputState


```csharp
public const string FileInputState = "fileInputState"
```


Whether the node is a file input that takes `count` files. Takes `count: int`; answers [FileInputState](/api/E2E.Engine.InPage/FileInputState/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_Focus"></a>

### Focus


```csharp
public const string Focus = "focus"
```


Focuses the element: `held` when it holds focus after, `moved` when the app sent focus elsewhere, `none` when it cannot
take focus and focus stayed where it was, `closed` when the app closed the window as it took focus.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_FollowLabel"></a>

### FollowLabel


```csharp
public const string FollowLabel = "followLabel"
```


The element a field action on the node works on: the node, or the control of the label it is the text of. Returned as an object, never
by value: it reads its backend id.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_HitTest"></a>

### HitTest


```csharp
public const string HitTest = "hitTest"
```


Whether a click at the viewport point lands on the element, a node inside it, or a label for it. Takes `x, y`; answers [Readiness](/api/E2E.Engine.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_IsNativeRadio"></a>

### IsNativeRadio


```csharp
public const string IsNativeRadio = "isNativeRadio"
```


A native radio: one a click never clears.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_NextFrame"></a>

### NextFrame


```csharp
public const string NextFrame = "function nextFrame() {\n  if (document.visibilityState === 'hidden') return Promise.resolve();\n  return new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve, 0)));\n}"
```


Upstream's `nextFrame`: resolves after the next frame renders, or at once in a hidden window, which renders none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_NodeOp"></a>

### NodeOp


```csharp
public static readonly string NodeOp
```


The operations as the source of an expression that answers `(node, name, args)`: Electron's own operations
(`OwnNodeOp`) under their names, and upstream's shared `nodeOp` (`SharedNodeOp`) for the rest, as
upstream's `NODE_OP` in `electron/src/devtools.ts` assembles them.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_OwnTreeHit"></a>

### OwnTreeHit


```csharp
public const string OwnTreeHit = "ownTreeHit"
```


Whether a point hits the node as its own shadow tree sees it. Takes `x` and `y`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_OwnTreePoint"></a>

### OwnTreePoint


```csharp
public const string OwnTreePoint = "ownTreePoint"
```


The centre of the part of a box the window shows, when the node's own tree is hit there. Takes the box.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ProbeActionable"></a>

### ProbeActionable


```csharp
public const string ProbeActionable = "probeActionable"
```


Whether the node can take a pointer action, and where. Takes `enabled: bool`, `scrolls: bool` and an optional scroll
alignment: `start`, `center`, `end`, or `nearest`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_QueryAll"></a>

### QueryAll


```csharp
public const string QueryAll = "function queryAll(selector) {\n  const closed = globalThis[Symbol.for('e2e.closedShadowRoots')];\n  const found = [];\n  const visit = (root) => {\n    for (const element of root.querySelectorAll(selector)) found.push(element);\n    for (const element of root.querySelectorAll('*')) {\n      const shadow = Reflect.get(Element.prototype, 'shadowRoot', element) ?? closed?.get(element) ?? null;\n      if (shadow !== null) visit(shadow);\n    }\n  };\n  visit(document);\n  return found;\n}"
```


Upstream's `queryAll`: the elements a CSS selector matches in the document and in each shadow root, open or recorded by the reader's
script as closed, in no order across roots: the caller orders them by the tree it read. It never enters a frame.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ReadChecked"></a>

### ReadChecked


```csharp
public const string ReadChecked = "readChecked"
```


A checkbox's or radio's checked state, or `aria-checked` on a role that has one; null when it has none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ReadCheckedAsLeft"></a>

### ReadCheckedAsLeft


```csharp
public const string ReadCheckedAsLeft = "readCheckedAsLeft"
```


A native checkbox's or radio's checked state, read whether or not it is still in the document; null for any other node.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ScrollIntoView"></a>

### ScrollIntoView


```csharp
public const string ScrollIntoView = "scrollIntoView"
```


Scrolls the node's element into the centre of its scrollers.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ScrollIntoViewIfNeeded"></a>

### ScrollIntoViewIfNeeded


```csharp
public const string ScrollIntoViewIfNeeded = "scrollIntoViewIfNeeded"
```


Scrolls the node into view, or with `label: bool` the label that draws it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ScrollTarget"></a>

### ScrollTarget


```csharp
public const string ScrollTarget = "function scrollTarget(direction, anchor, start, pageOnly = false, allowBlocked = false) {\n  const vertical = direction === 'up' || direction === 'down';\n  const axis = vertical ? 'overflowY' : 'overflowX';\n  // The root element scrolls the viewport, and `body` does too unless the root\n  // sets non-`visible` overflow on either axis (CSS Overflow 3, section 3.3)\n  // or either element has containment, which makes `body` scroll on its own.\n  const contained = (style) => style.contain !== 'none' || style.containerType.split(' ').some((type) => type !== 'normal' && type !== 'scroll-state');\n  const rootStyle = getComputedStyle(document.documentElement);\n  const bodyScrollsViewport = document.body !== null && rootStyle.overflowX === 'visible' && rootStyle.overflowY === 'visible' && !contained(rootStyle) && !contained(getComputedStyle(document.body));\n  const parentOf = (element) => {\n    const container = Reflect.get(Element.prototype, 'assignedSlot', element) ?? Reflect.get(Node.prototype, 'parentNode', element);\n    if (container instanceof ShadowRoot) return container.host;\n    return container instanceof Element ? container : null;\n  };\n  const hitAt = (x, y) => {\n    let node = document.elementFromPoint(x, y);\n    while (node !== null) {\n      const inner = Reflect.get(Element.prototype, 'shadowRoot', node)?.elementFromPoint(x, y) ?? null;\n      if (inner === null || inner === node) break;\n      node = inner;\n    }\n    return node;\n  };\n  // A pan direction names the way the content moves, as `direction` does: `pan-down` lets a swipe reveal content below.\n  const blocksPan = (touchAction) => {\n    if (touchAction === '') return false;\n    const tokens = touchAction.split(/\\s+/);\n    if (tokens.includes('none')) return true;\n    if (tokens.includes('auto') || tokens.includes('manipulation')) return false;\n    return !tokens.includes(vertical ? 'pan-y' : 'pan-x') && !tokens.includes(`pan-${direction}`);\n  };\n  // Whether the container's scroll position starts at its far edge along the axis: right-to-left, reversed flex, or a\n  // writing mode that stacks right to left.\n  const startsAtFarEdge = (style) => {\n    const inline = vertical !== style.writingMode.startsWith('horizontal');\n    const far = inline ? (style.direction === 'rtl') !== (style.writingMode === 'sideways-lr') : style.writingMode.endsWith('-rl');\n    const flexDirection = style.display.includes('flex') ? style.flexDirection : '';\n    return far !== (flexDirection === (inline ? 'row-reverse' : 'column-reverse'));\n  };\n  // The container a swipe at a point scrolls, whether a `touch-action` on the way up to it stops the pan, and the frame\n  // there, which takes the touch for its own document.\n  const targetAt = (x, y) => {\n    let node = hitAt(x, y);\n    const tag = node === null ? null : Reflect.get(Element.prototype, 'tagName', node);\n    const frame = tag === 'IFRAME' || tag === 'FRAME' ? node : null;\n    let blocked = false;\n    while (node !== null && node !== document.documentElement) {\n      const style = getComputedStyle(node);\n      if (blocksPan(style.touchAction)) blocked = true;\n      const clientExtent = Reflect.get(Element.prototype, vertical ? 'clientHeight' : 'clientWidth', node);\n      const scrollSize = Reflect.get(Element.prototype, vertical ? 'scrollHeight' : 'scrollWidth', node);\n      const scrolls = !(node === document.body && bodyScrollsViewport) && /auto|scroll|overlay/.test(style[axis]);\n      if (scrollSize > clientExtent && scrolls && clientExtent > 0) {\n        // A container that starts at its far edge has a scroll position that runs from 0 to negative values.\n        const position = Reflect.get(Element.prototype, vertical ? 'scrollTop' : 'scrollLeft', node);\n        const offset = Math.abs(position);\n        const towardEnd = (direction === 'down' || direction === 'right') !== (position === 0 ? startsAtFarEdge(style) : position < 0);\n        const room = towardEnd ? scrollSize - clientExtent - offset : offset;\n        if (room > 1 || style[vertical ? 'overscrollBehaviorY' : 'overscrollBehaviorX'] !== 'auto') return { container: node, blocked, frame };\n      }\n      node = parentOf(node);\n    }\n    if (blocksPan(rootStyle.touchAction)) blocked = true;\n    return { container: null, blocked, frame };\n  };\n\n  const expected = pageOnly ? { container: null, blocked: allowBlocked, frame: null } : targetAt(anchor.x, anchor.y);\n  const hasContainer = expected.container !== null;\n  const inFrame = expected.frame !== null;\n  const { blocked } = expected;\n  let extent = vertical ? innerHeight : innerWidth;\n  let box;\n  if (expected.container !== null) {\n    const rect = Element.prototype.getBoundingClientRect.call(expected.container);\n    const x = Math.max(0, rect.left);\n    const y = Math.max(0, rect.top);\n    extent = Reflect.get(Element.prototype, vertical ? 'clientHeight' : 'clientWidth', expected.container);\n    box = { x, y, width: Math.min(innerWidth, rect.right) - x, height: Math.min(innerHeight, rect.bottom) - y };\n  }\n  if (start === null) return { extent, start: { x: anchor.x, y: anchor.y }, hasContainer, inFrame, blocked };\n\n  let candidate;\n  if ('share' in start) {\n    // The content scrolls down as the finger moves up.\n    const travel = Math.max(1, Math.round(extent * start.share)) + start.slop;\n    const sign = direction === 'down' || direction === 'right' ? -1 : 1;\n    const [dx, dy] = vertical ? [0, sign] : [sign, 0];\n    const area = box ?? { x: 0, y: 0, width: innerWidth, height: innerHeight };\n    const inside = (value, from, size) => Math.min(from + size - 1, Math.max(from + 1, value));\n    candidate = {\n      x: Math.round(inside(area.x + area.width / 2 - (dx * travel) / 2, area.x, area.width)),\n      y: Math.round(inside(area.y + area.height / 2 - (dy * travel) / 2, area.y, area.height)),\n    };\n  } else {\n    candidate = start;\n  }\n  // A widget that handles every touch itself (`touch-action: none` under `anchor`) takes the swipe as it is.\n  const matches = (x, y) => {\n    const found = targetAt(x, y);\n    return found.container === expected.container && found.frame === expected.frame && (!found.blocked || expected.blocked);\n  };\n  let best = { x: candidate.x, y: candidate.y };\n  if (!matches(candidate.x, candidate.y)) {\n    if (pageOnly && !matches(anchor.x, anchor.y)) return { extent, start: null, hasContainer, inFrame, blocked };\n    best = { x: anchor.x, y: anchor.y };\n    let low = 0;\n    let high = 1;\n    for (let step = 0; step < 8; step += 1) {\n      const mid = (low + high) / 2;\n      const x = Math.round(anchor.x + (candidate.x - anchor.x) * mid);\n      const y = Math.round(anchor.y + (candidate.y - anchor.y) * mid);\n      if (matches(x, y)) {\n        best = { x, y };\n        low = mid;\n      } else {\n        high = mid;\n      }\n    }\n  }\n  return { extent, start: best, hasContainer, inFrame, blocked };\n}"
```


Upstream's `scrollTarget`: where a touch swipe in a direction goes, as the web engine's `scrollExtent` measures a swipe: the
client size along the swipe axis of the container a swipe at `anchor` scrolls, the part of that container's box the window shows,
and the point the finger goes down at. Sent as source text: self-contained.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_SelectAll"></a>

### SelectAll


```csharp
public const string SelectAll = "selectAll"
```


Selects the whole content of the focused text field. Answers false for a node that takes no text, or a frame.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_SelectContents"></a>

### SelectContents


```csharp
public const string SelectContents = "selectContents"
```


Focuses the element and selects its whole content: `selected`, or `empty` when an element in an editing host has no content
and the selection is a caret, or `moved` when the app moved focus away.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_SelectOption"></a>

### SelectOption


```csharp
public const string SelectOption = "selectOption"
```


Selects the option. Takes a [WantedOption](/api/E2E.Engine.InPage/WantedOption/); answers [Readiness](/api/E2E.Engine.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_SetFiles"></a>

### SetFiles


```csharp
public const string SetFiles = "setFiles"
```


Sets a file input's files, made here from their bytes ([FilePayload](/api/E2E.Engine.InPage/FilePayload/)), with its input and change events; `inDocument` as for [ClearFiles](#E2E_Engine_InPage_NodeOps_ClearFiles).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_SetValue"></a>

### SetValue


```csharp
public const string SetValue = "setValue"
```


Sets the value of an input that takes no typed text, with its input and change events; null when the value is to be typed instead.
Takes `value: string`; answers [Readiness](/api/E2E.Engine.InPage/Readiness/) or null.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_StableBox"></a>

### StableBox


```csharp
public const string StableBox = "stableBox"
```


The box a pointer reaches the node through: its own, or for a checkbox or radio hidden behind a label of its own, one pixel at a point
of that label a click reaches the control through, off any link in it. Takes `wait: bool`, which this engine passes false;
answers [StableBoxResult](/api/E2E.Engine.InPage/StableBoxResult/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_SwipeBox"></a>

### SwipeBox


```csharp
public const string SwipeBox = "swipeBox"
```


Where a mouse wheel goes to scroll the node along an axis. Takes `vertical: bool`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_TakesText"></a>

### TakesText


```csharp
public const string TakesText = "takesText"
```


Whether the node, the focused element, takes typed text. Takes `replacing: bool`: typing that replaces the field's content needs
something that takes text, a widget's typeahead, or keys the app handles itself; typing that does not takes any focused element.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_UnwatchUpload"></a>

### UnwatchUpload


```csharp
public const string UnwatchUpload = "unwatchUpload"
```


Removes what [WatchUpload](#E2E_Engine_InPage_NodeOps_WatchUpload) added.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_UploadSettled"></a>

### UploadSettled


```csharp
public const string UploadSettled = "uploadSettled"
```


Resolves when the input [WatchUpload](#E2E_Engine_InPage_NodeOps_WatchUpload) watches has taken its files.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ViewportIntersection"></a>

### ViewportIntersection


```csharp
public const string ViewportIntersection = "viewportIntersection"
```


How much of the element's box is inside the window, past what its scrolling ancestors clip. Answers [NodeIntersection](/api/E2E.Engine.InPage/NodeIntersection/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_ViewportSize"></a>

### ViewportSize


```csharp
public const string ViewportSize = "function viewportSize() {\n  return { width: innerWidth, height: innerHeight };\n}"
```


Upstream's `viewportSize`: the window's inner size in CSS pixels, as `{ width, height }`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_WatchChecked"></a>

### WatchChecked


```csharp
public const string WatchChecked = "watchChecked"
```


Watches the native box's checked state to become `want` on its change event after a trusted click, reporting through the page
binding `binding` with the id `id`. Takes `binding, watches, id, want, ms`; answers whether the watch was set up.
Upstream's `watchChecked`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_WatchUpload"></a>

### WatchUpload


```csharp
public const string WatchUpload = "watchUpload"
```


Watches a file input for the events that show it took its files.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
