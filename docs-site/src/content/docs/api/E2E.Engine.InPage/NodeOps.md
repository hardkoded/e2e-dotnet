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

<a id="E2E_Engine_InPage_NodeOps_CheckStable"></a>

### CheckStable


```csharp
public const string CheckStable = "checkStable"
```


Whether the box a pointer reaches the element through is the same in two animation frames in a row, as Playwright's `stable`
check reads it: not while it slides or resizes. That box is the element's, or for a checkbox or radio with no box, the label of its own
that draws it. Answers [Readiness](/api/E2E.Engine.InPage/Readiness/).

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
public const string NodeOp = "function nodeOp(node, name, args) {\n  const owner = node instanceof Element ? node : node.parentElement;\n  const TEXT_INPUT_TYPES = new Set(['', 'text', 'password', 'email', 'search', 'tel', 'url', 'number']);\n  const SET_VALUE_TYPES = new Set(['date', 'time', 'datetime-local', 'month', 'week', 'color', 'range']);\n  const CHECKED_ROLES = new Set(['checkbox', 'menuitemcheckbox', 'menuitemradio', 'option', 'radio', 'switch', 'treeitem']);\n  const TYPEAHEAD_ROLES = new Set(['listbox', 'option', 'tree', 'treeitem', 'menu', 'menubar', 'menuitem', 'menuitemcheckbox', 'menuitemradio', 'combobox', 'grid', 'gridcell', 'radiogroup', 'tablist', 'tab']);\n  const TYPED_PICKER_TYPES = new Set(['date', 'time', 'datetime-local', 'month', 'week']);\n  const INTERACTIVE = 'a,button,input,select,textarea,summary,[contenteditable],[role=\"button\"],[role=\"link\"]';\n  const FOLLOW_LABEL_STOPS = 'a, input, textarea, button, select, [role=link], [role=button], [role=checkbox], [role=radio]';\n  const live = () => {\n    if (owner === null || !Reflect.get(Node.prototype, 'isConnected', owner)) throw new Error('Node is detached: it is no longer in the document');\n    return owner;\n  };\n  // The box an element is drawn in: its own, or for one that lays out no box of its own (`display: contents`), the box around what it holds.\n  const drawnBox = (element) => {\n    if (getComputedStyle(element).display !== 'contents') return Element.prototype.getBoundingClientRect.call(element);\n    const range = document.createRange();\n    range.selectNodeContents(element);\n    return range.getBoundingClientRect();\n  };\n  // The visible label of its own that draws a checkbox or radio with no box; null for any other element.\n  const drawingLabel = (element) => {\n    if (!(element instanceof HTMLInputElement) || (element.type !== 'checkbox' && element.type !== 'radio')) return null;\n    const own = element.getBoundingClientRect();\n    if (own.width > 0 && own.height > 0) return null;\n    for (const label of element.labels ?? []) {\n      if (!label.checkVisibility({ visibilityProperty: true })) continue;\n      const box = label.getBoundingClientRect();\n      if (box.width > 0 && box.height > 0) return label;\n    }\n    return null;\n  };\n  const isContentEditable = (element) => element instanceof HTMLElement && Reflect.get(HTMLElement.prototype, 'isContentEditable', element);\n  const labelled = () => {\n    const element = live();\n    if (Element.prototype.matches.call(element, FOLLOW_LABEL_STOPS) || isContentEditable(element)) return element;\n    const label = Element.prototype.closest.call(element, 'label');\n    return label instanceof HTMLLabelElement ? (label.control ?? element) : element;\n  };\n  const editingHost = (target) => {\n    if (!isContentEditable(target)) return target;\n    let host = target;\n    while (true) {\n      const parent = Reflect.get(Node.prototype, 'parentElement', host);\n      if (parent === null || !isContentEditable(parent)) return host;\n      host = parent;\n    }\n  };\n  const shadowOf = (element) => element.shadowRoot ?? globalThis[Symbol.for('e2e.closedShadowRoots')]?.get(element) ?? null;\n  // Whether the element shows: laid out with a box and not hidden, or for `display: contents`, something in it is.\n  const visible = (element) => {\n    const style = getComputedStyle(element);\n    if (style.display === 'contents') {\n      const doc = Reflect.get(Node.prototype, 'ownerDocument', element);\n      const hasVisibleIn = (container, inherited) => {\n        const assigned = container instanceof HTMLSlotElement ? container.assignedNodes() : [];\n        const nodes = assigned.length > 0 ? assigned : Array.from(Reflect.get(Node.prototype, 'childNodes', container));\n        for (const child of nodes) {\n          if (child instanceof Element && visible(child)) return true;\n          if (child.nodeType !== 3 || inherited !== 'visible') continue;\n          const range = doc.createRange();\n          range.selectNode(child);\n          const box = range.getBoundingClientRect();\n          if (box.width > 0 && box.height > 0) return true;\n        }\n        return false;\n      };\n      return hasVisibleIn(shadowOf(element) ?? element, style.visibility);\n    }\n    if (!Element.prototype.checkVisibility.call(element, { visibilityProperty: true })) return false;\n    const box = Element.prototype.getBoundingClientRect.call(element);\n    return box.width > 0 && box.height > 0;\n  };\n  // A checkbox or radio the page hides, drawing it with a label instead: no box, or one clipped away.\n  const isClippedHiddenCheckbox = (element) => {\n    if (!(element instanceof HTMLInputElement) || (element.type !== 'checkbox' && element.type !== 'radio')) return false;\n    const own = Element.prototype.getBoundingClientRect.call(element);\n    if (own.width <= 0 || own.height <= 0) return true;\n    const style = getComputedStyle(element);\n    return (\n      style.clip === 'rect(0px, 0px, 0px, 0px)' ||\n      style.clip === 'rect(0px 0px 0px 0px)' ||\n      /^inset\\(\\s*(?:50%|100%)\\s*\\)$/.test(style.clipPath ?? '') ||\n      (own.width <= 1 && own.height <= 1 && (style.overflow === 'hidden' || style.overflow === 'clip' || style.overflowX === 'hidden' || style.overflowX === 'clip'))\n    );\n  };\n  const ownBox = (element) => {\n    const rect = drawnBox(element);\n    return rect.width > 0 && rect.height > 0 ? { x: rect.x, y: rect.y, width: rect.width, height: rect.height } : null;\n  };\n  const viewWidth = () => document.documentElement.clientWidth || innerWidth;\n  const viewHeight = () => document.documentElement.clientHeight || innerHeight;\n  // The whole pixel nearest the middle of a span, kept inside it.\n  const pixel = (low, high) => {\n    const middle = low + (high - low) / 2;\n    const rounded = Math.round(middle);\n    if (rounded >= low && rounded < high) return rounded;\n    const floored = Math.floor(middle);\n    return floored >= low ? floored : rounded;\n  };\n  const ownPointReachable = (box) => {\n    const left = Math.max(0, box.x);\n    const top = Math.max(0, box.y);\n    const right = Math.min(viewWidth(), box.x + box.width);\n    const bottom = Math.min(viewHeight(), box.y + box.height);\n    if (right <= left || bottom <= top) return false;\n    return ops.hitTest(pixel(left, right), pixel(top, bottom)).ok;\n  };\n  const visibleLabels = (element) =>\n    [...(element.labels ?? [])].filter((label) => {\n      if (!label.checkVisibility({ visibilityProperty: true })) return false;\n      const box = label.getBoundingClientRect();\n      return box.width > 0 && box.height > 0;\n    });\n  // A point of the label a click reaches the control through: not one on a link or button in it, or under something else.\n  const verifiedLabelPoint = (label) => {\n    const { left, top, right, bottom, width, height } = label.getBoundingClientRect();\n    const clampX = (value) => Math.min(Math.floor(right - 0.001), Math.max(Math.ceil(left), Math.round(value)));\n    const clampY = (value) => Math.min(Math.floor(bottom - 0.001), Math.max(Math.ceil(top), Math.round(value)));\n    const cx = clampX(left + width / 2);\n    const cy = clampY(top + height / 2);\n    const candidates = [[cx, cy], [clampX(left + width * 0.25), cy], [clampX(left + width * 0.75), cy], [clampX(left + 2), cy], [clampX(right - 2), cy], [cx, clampY(top + 2)], [cx, clampY(bottom - 2)]];\n    for (const [x, y] of candidates) {\n      if (ops.hitTest(x, y).ok) return { x, y };\n    }\n    return null;\n  };\n  const labelFallback = (element) => {\n    const labels = visibleLabels(element);\n    if (labels.length === 0) return null;\n    for (const label of labels) {\n      const point = verifiedLabelPoint(label);\n      if (point !== null) return { label, point };\n    }\n    return { label: labels[0], point: null };\n  };\n  const stillThere = (element) => {\n    if (!Reflect.get(Node.prototype, 'isConnected', element)) throw new Error('Node is detached: it is no longer in the document');\n  };\n  const fileInput = (inDocument) => {\n    if (inDocument) live();\n    if (owner instanceof HTMLInputElement && owner.type === 'file') return owner;\n    if (owner === null) throw new Error('the input no longer takes files: it is no element');\n    const description = owner instanceof HTMLInputElement ? `a ${owner.type} input` : `a <${Reflect.get(Element.prototype, 'tagName', owner).toLowerCase()}>`;\n    throw new Error(`the input no longer takes files: it is ${description}`);\n  };\n  const typeOf = (target) => (target instanceof HTMLInputElement ? target.type : (Element.prototype.getAttribute.call(target, 'type') ?? '').toLowerCase());\n  const parentOf = (element) => {\n    const container = Reflect.get(Element.prototype, 'assignedSlot', element) ?? Reflect.get(Node.prototype, 'parentNode', element);\n    if (container instanceof ShadowRoot) return container.host;\n    return container instanceof Element ? container : null;\n  };\n  const above = (target, selector) => {\n    for (let at = target; at !== null; at = parentOf(at)) {\n      if (Element.prototype.matches.call(at, selector)) return at;\n    }\n    return null;\n  };\n  const isDisabled = (target) => {\n    const control = Element.prototype.closest.call(target, 'button, input, select, textarea, option, optgroup');\n    if (control?.matches(':disabled') === true) return true;\n    const aria = above(target, '[aria-disabled]');\n    return aria !== null && Element.prototype.getAttribute.call(aria, 'aria-disabled')?.toLowerCase() === 'true';\n  };\n  const isInert = (target) => {\n    for (let at = target; at !== null; at = parentOf(at)) {\n      if (Element.prototype.hasAttribute.call(at, 'inert')) return true;\n      if (Element.prototype.matches.call(at, 'dialog:modal')) return false;\n    }\n    return false;\n  };\n  const holdsFocus = (target) => {\n    const root = Node.prototype.getRootNode.call(target);\n    return (root instanceof Document || root instanceof ShadowRoot) && root.activeElement === target;\n  };\n  const optionIndex = (options, wanted) => {\n    if (wanted.index !== undefined) return wanted.index >= 0 && wanted.index < options.length ? wanted.index : -1;\n    if (wanted.value !== undefined) return options.findIndex((option) => option.value === wanted.value);\n    const { label } = wanted;\n    if (label === undefined) return -1;\n    const normalize = (text) => text.replace(/[\\u200b\\u00ad]/g, '').trim().replace(/\\s+/g, ' ');\n    const needle = normalize(label);\n    return options.findIndex((option) => normalize(option.label) === needle);\n  };\n  const findOption = (select, wanted) => {\n    const options = [...select.options];\n    const index = optionIndex(options, wanted);\n    const option = options[index];\n    if (option === undefined) {\n      const byValue = wanted.label !== undefined && options.some((each) => each.value === wanted.label) ? `; an option has the value ${JSON.stringify(wanted.label)}: pass { value: ${JSON.stringify(wanted.label)} }` : '';\n      return { ok: false, reason: `no option matches ${JSON.stringify(wanted)}; the options are ${options.map((each) => JSON.stringify(each.label)).join(', ')}${byValue}` };\n    }\n    const aria = above(option, '[aria-disabled]');\n    if (option.matches(':disabled') || (aria !== null && Element.prototype.getAttribute.call(aria, 'aria-disabled')?.toLowerCase() === 'true')) {\n      return { ok: false, reason: `option being selected is not enabled: ${JSON.stringify(option.label)} is disabled` };\n    }\n    return { option };\n  };\n  const selectReadiness = (element, wanted, shown) => {\n    if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };\n    if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };\n    if (!shown) return { ok: false, reason: 'it is not visible' };\n    if (!(element instanceof HTMLSelectElement)) return { ok: false, reason: 'Element is not a <select> element', final: true };\n    const found = findOption(element, wanted);\n    return 'option' in found ? { ok: true } : found;\n  };\n  const fire = (target) => {\n    target.dispatchEvent(new Event('input', { bubbles: true, composed: true }));\n    target.dispatchEvent(new Event('change', { bubbles: true }));\n  };\n\n  const ops = {\n    checkConnected() {\n      live();\n      return { ok: true };\n    },\n    checkEnabled(enabled) {\n      const element = live();\n      if (enabled && isDisabled(element)) return { ok: false, reason: 'it is disabled' };\n      if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };\n      if (getComputedStyle(element).visibility !== 'visible') return { ok: false, reason: 'it is not visible' };\n      return { ok: true };\n    },\n    hitTest(x, y) {\n      const element = live();\n      const root = Node.prototype.getRootNode.call(element);\n      const hit = (root instanceof ShadowRoot ? root : document).elementFromPoint(x, y);\n      if (hit === null) return { ok: false, reason: 'its centre is outside the window' };\n      let at = hit;\n      while (at !== null) {\n        if (at === element) return { ok: true };\n        const slot = at instanceof Element ? Reflect.get(Element.prototype, 'assignedSlot', at) : null;\n        at = slot ?? Reflect.get(Node.prototype, 'parentNode', at) ?? (at instanceof ShadowRoot ? at.host : null);\n      }\n      const label = Element.prototype.closest.call(hit, 'label');\n      if (label instanceof HTMLLabelElement && label.control === element && !label.contains(Element.prototype.closest.call(hit, INTERACTIVE))) return { ok: true };\n      const tag = Reflect.get(Element.prototype, 'tagName', hit).toLowerCase();\n      const id = Reflect.get(Element.prototype, 'id', hit);\n      return { ok: false, reason: `another element (${tag}${id === '' ? '' : `#${id}`}) would receive the click` };\n    },\n    async checkStable() {\n      const target = live();\n      const element = drawingLabel(target) ?? target;\n      const box = () => {\n        const { x, y, width, height } = drawnBox(element);\n        return `${x} ${y} ${width} ${height}`;\n      };\n      // A hidden document renders no frames: its animations still advance, so a frame's time stands in for one.\n      const frame = () =>\n        new Promise((resolve) => (document.visibilityState === 'hidden' ? setTimeout(() => resolve(box()), 16) : requestAnimationFrame(() => resolve(box()))));\n      const starting = () => {\n        if (document.visibilityState === 'hidden') return false;\n        const { timeline } = Reflect.get(Element.prototype, 'ownerDocument', element);\n        for (let at = element; at !== null; at = parentOf(at)) {\n          if (Element.prototype.getAnimations.call(at).some((animation) => animation.pending && animation.timeline === timeline)) return true;\n        }\n        return false;\n      };\n      const before = await frame();\n      if ((await frame()) !== before) return { ok: false, reason: 'it is not stable (it is still moving)' };\n      return starting() ? { ok: false, reason: 'it is not stable (an animation on it has yet to start)' } : { ok: true };\n    },\n    async stableBox() {\n      const element = live();\n      const own = ownBox(element);\n      const asBox = (point) => ({ x: point.x - 0.5, y: point.y - 0.5, width: 1, height: 1 });\n      if (!isClippedHiddenCheckbox(element) || (own !== null && ownPointReachable(own))) return { box: own, moving: false };\n      const fallback = labelFallback(element);\n      if (fallback === null) return { box: own, moving: false };\n      const rect = fallback.label.getBoundingClientRect();\n      const point = fallback.point ?? { x: Math.round(rect.left + rect.width / 2), y: Math.round(rect.top + rect.height / 2) };\n      return { box: asBox(point), moving: false };\n    },\n    scrollIntoViewIfNeeded(label = false) {\n      const element = live();\n      const own = ownBox(element);\n      const drawing = label && isClippedHiddenCheckbox(element) && !(own !== null && ownPointReachable(own)) ? (labelFallback(element)?.label ?? null) : null;\n      const target = drawing ?? element;\n      if (target.getClientRects().length === 0) return false;\n      if (typeof Element.prototype.scrollIntoViewIfNeeded === 'function') Element.prototype.scrollIntoViewIfNeeded.call(target, true);\n      else target.scrollIntoView({ block: 'nearest', inline: 'nearest' });\n      return true;\n    },\n    scrollIntoView() {\n      Element.prototype.scrollIntoView.call(live(), { block: 'center', inline: 'center', behavior: 'instant' });\n    },\n    focus() {\n      const target = live();\n      let took = false;\n      const onFocus = () => {\n        took = true;\n      };\n      EventTarget.prototype.addEventListener.call(target, 'focus', onFocus, { once: true });\n      if (target instanceof HTMLElement) HTMLElement.prototype.focus.call(target);\n      else if (target instanceof SVGElement) target.focus();\n      EventTarget.prototype.removeEventListener.call(target, 'focus', onFocus);\n      if (window.closed) return 'closed';\n      if (holdsFocus(target)) return 'held';\n      const root = Node.prototype.getRootNode.call(target);\n      const active = root instanceof Document || root instanceof ShadowRoot ? root.activeElement : null;\n      if (took && active !== null && Node.prototype.contains.call(target, active)) return 'held';\n      return took ? 'moved' : 'none';\n    },\n    blur() {\n      const target = live();\n      if (target instanceof HTMLElement) HTMLElement.prototype.blur.call(target);\n      else if (target instanceof SVGElement) target.blur();\n    },\n    checkEditable() {\n      const element = live();\n      const type = typeOf(element);\n      const field = element instanceof HTMLTextAreaElement || (element instanceof HTMLInputElement && (TEXT_INPUT_TYPES.has(type) || SET_VALUE_TYPES.has(type))) ? element : undefined;\n      if (field === undefined && !isContentEditable(element)) return { ok: false, reason: 'it is not a text field' };\n      if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };\n      if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };\n      const readOnly = (at) => Element.prototype.getAttribute.call(at, 'aria-readonly')?.toLowerCase() === 'true';\n      if (field?.readOnly === true || (field === undefined && (readOnly(element) || readOnly(editingHost(element))))) return { ok: false, reason: 'it is read-only' };\n      if (!Element.prototype.checkVisibility.call(element, { visibilityProperty: true })) return { ok: false, reason: 'it is not visible' };\n      return { ok: true };\n    },\n    setValue(value) {\n      const element = live();\n      if (!(element instanceof HTMLInputElement)) return null;\n      const type = typeOf(element);\n      const refused = { ok: false, reason: `the ${type} input does not take ${JSON.stringify(value)}` };\n      if (type === 'number' && value.trim() !== '' && Number.isNaN(Number(value))) return refused;\n      if (!SET_VALUE_TYPES.has(type)) return null;\n      const set = type === 'color' ? value.trim().toLowerCase() : value.trim();\n      if (type === 'range') {\n        if (!/^-?(?:\\d+(?:\\.\\d+)?|\\.\\d+)(?:[eE][+-]?\\d+)?$/.test(set) || !Number.isFinite(Number(set))) return refused;\n      } else {\n        const probe = element.ownerDocument.createElement('input');\n        probe.type = type;\n        probe.value = set;\n        if (probe.value !== set) return refused;\n      }\n      element.focus();\n      stillThere(element);\n      element.value = set;\n      fire(element);\n      return { ok: true };\n    },\n    selectContents() {\n      const target = live();\n      const host = editingHost(target);\n      if (host instanceof HTMLElement) HTMLElement.prototype.focus.call(host);\n      stillThere(target);\n      if (!holdsFocus(host)) return 'moved';\n      if (target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement) {\n        target.select();\n        return 'selected';\n      }\n      const doc = Reflect.get(Element.prototype, 'ownerDocument', target);\n      const range = doc.createRange();\n      range.selectNodeContents(target);\n      const selection = doc.getSelection();\n      selection?.removeAllRanges();\n      selection?.addRange(range);\n      if (Reflect.get(Node.prototype, 'textContent', target) === '' && Reflect.get(Element.prototype, 'firstElementChild', target) === null) return 'empty';\n      return selection?.isCollapsed === false ? 'selected' : 'empty';\n    },\n    followLabel() {\n      const control = labelled();\n      return control === owner ? null : control;\n    },\n    checkControlEnabled() {\n      return isDisabled(live()) ? { ok: false, reason: 'the control its label names is disabled' } : { ok: true };\n    },\n    readChecked() {\n      const target = live();\n      if (target instanceof HTMLInputElement && (target.type === 'checkbox' || target.type === 'radio')) return target.checked;\n      if (!CHECKED_ROLES.has(Element.prototype.getAttribute.call(target, 'role')?.trim().split(/\\s+/)[0]?.toLowerCase() ?? '')) return null;\n      const aria = Element.prototype.getAttribute.call(target, 'aria-checked')?.toLowerCase();\n      return aria === 'true' ? true : aria === 'false' || aria === 'mixed' ? false : null;\n    },\n    readCheckedAsLeft() {\n      return owner instanceof HTMLInputElement && (owner.type === 'checkbox' || owner.type === 'radio') ? owner.checked : null;\n    },\n    watchChecked(binding, watches, id, want, ms) {\n      const target = live();\n      if (!(target instanceof HTMLInputElement) || (target.type !== 'checkbox' && target.type !== 'radio')) return false;\n      const report = Reflect.get(globalThis, binding);\n      if (typeof report !== 'function') throw new Error(`this world has no ${binding} binding to report through`);\n      const registry = Symbol.for(watches);\n      const stops = Reflect.get(globalThis, registry) ?? new Map();\n      Reflect.set(globalThis, registry, stops);\n      // A change in the document bubbles on to its window, the last stop. One in a shadow root stops at that root: the\n      // event is not composed.\n      const root = target.getRootNode();\n      const last = root instanceof Document ? (root.defaultView ?? root) : root;\n      // A window already closing as the click landed closed first, as on a box that closes it on mousedown: the click\n      // still lands, since the window closes only after it. A click from script, as a label handler's that cancels the\n      // engine's click, says nothing of the engine's click: every change waits for a trusted click on an open window.\n      let landedOpen = false;\n      const clicked = (event) => {\n        landedOpen = event.isTrusted && !window.closed;\n      };\n      // The change event fires after the click's own handlers and the input event, which can close the window as they\n      // take the change. It is read as it bubbles to its last stop, after the app's own change handlers, which can\n      // take the change back and close the window in one go. Only the browser's own change of the box counts: one a\n      // click handler dispatches itself reads the box before a click it then cancels is rolled back. An app that\n      // stops it on the way leaves no report, so a box whose window then closes is not taken as checked.\n      // A change handler can dispatch a change of its own on another control, as a \"select all\" box does on the boxes\n      // it sets, which bubbles past this listener before the box's own change does: the listener stays until the box's\n      // own change reports.\n      const changed = (event) => {\n        if (!landedOpen || !event.isTrusted || event.target !== target || target.checked !== want) return;\n        report(id);\n        stop();\n      };\n      // The DOM copies a target's listener list at the start of each phase on it, so a bubble listener added as the\n      // change arrives runs after every listener added before then, such as one a click handler adds to undo the box\n      // and close the window. It is removed first: adding a listener already there keeps its place, which a change\n      // that a second click sets off inside the first would leave ahead of a listener that click's handler adds. One a\n      // change handler adds during this same event still runs after it.\n      const arriving = (event) => {\n        if (!event.isTrusted || event.target !== target) return;\n        last.removeEventListener('change', changed);\n        last.addEventListener('change', changed);\n      };\n      let timer;\n      const stop = () => {\n        clearTimeout(timer);\n        stops.delete(id);\n        target.removeEventListener('click', clicked, true);\n        last.removeEventListener('change', arriving, true);\n        last.removeEventListener('change', changed);\n      };\n      target.addEventListener('click', clicked, true);\n      last.addEventListener('change', arriving, true);\n      stops.set(id, stop);\n      timer = setTimeout(stop, Math.min(Math.max(1, ms), 2 ** 31 - 1));\n      return true;\n    },\n    checkSelect(wanted) {\n      const matched = live();\n      return selectReadiness(labelled(), wanted, visible(matched));\n    },\n    selectOption(wanted) {\n      const element = labelled();\n      const ready = selectReadiness(element, wanted, true);\n      if (!ready.ok) return ready;\n      const found = findOption(element, wanted);\n      if (!('option' in found)) return found;\n      element.selectedIndex = -1;\n      found.option.selected = true;\n      fire(element);\n      return { ok: true };\n    },\n    checkFileInput() {\n      const element = live();\n      if (!(element instanceof HTMLInputElement) || element.type !== 'file') return { ok: false, reason: 'it is not a file input' };\n      if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };\n      if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };\n      return { ok: true };\n    },\n    fileInputState(count) {\n      const element = live();\n      if (!(element instanceof HTMLInputElement) || element.type !== 'file') return { kind: 'chooser' };\n      if (count > 1 && !element.multiple && !element.webkitdirectory) return { kind: 'invalid', reason: `the file input takes one file, not ${count}: it has no multiple attribute` };\n      return { kind: 'ready' };\n    },\n    fileInputKind() {\n      const input = owner instanceof HTMLInputElement ? owner : null;\n      return { directory: input?.webkitdirectory === true, multiple: input?.multiple === true };\n    },\n    clearFiles(inDocument) {\n      const input = fileInput(inDocument);\n      input.files = new DataTransfer().files;\n      fire(input);\n    },\n    setFiles(files, inDocument) {\n      const input = fileInput(inDocument);\n      if (files.length > 1 && !input.multiple && !input.webkitdirectory) throw new Error('Non-multiple file input can only accept single file');\n      const transfer = new DataTransfer();\n      for (const file of files) transfer.items.add(new File([Uint8Array.from(atob(file.base64), (character) => character.charCodeAt(0))], file.name, { type: file.mimeType }));\n      input.files = transfer.files;\n      fire(input);\n    },\n    isNativeRadio() {\n      const target = live();\n      return target instanceof HTMLInputElement && target.type === 'radio';\n    },\n    takesText(replacing) {\n      const active = live();\n      const tag = Reflect.get(Element.prototype, 'tagName', active);\n      if (tag === 'IFRAME' || tag === 'WEBVIEW') return true;\n      if (isContentEditable(active)) return true;\n      if (active instanceof HTMLTextAreaElement) return !active.readOnly && !active.disabled;\n      if (active instanceof HTMLInputElement && (active.readOnly || active.disabled)) return false;\n      const doc = Reflect.get(Element.prototype, 'ownerDocument', active);\n      if (active === doc.body || active === doc.documentElement) return false;\n      if (!replacing) return true;\n      if (TYPEAHEAD_ROLES.has(Element.prototype.getAttribute.call(active, 'role')?.trim().split(/\\s+/)[0]?.toLowerCase() ?? '')) return true;\n      if (active instanceof HTMLInputElement) return TEXT_INPUT_TYPES.has(typeOf(active)) || TYPED_PICKER_TYPES.has(typeOf(active));\n      return !(active instanceof HTMLButtonElement || active instanceof HTMLAnchorElement || active instanceof SVGAElement);\n    },\n  };\n  const run = ops[name];\n  return run.apply(ops, args);\n}"
```


Upstream's `nodeOp`, as the source of a function expression: `(node, name, args)`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_NodeOps_QueryAll"></a>

### QueryAll


```csharp
public const string QueryAll = "function queryAll(selector) {\n  const closed = globalThis[Symbol.for('e2e.closedShadowRoots')];\n  const found = [];\n  const visit = (root) => {\n    found.push(...root.querySelectorAll(selector));\n    for (const element of root.querySelectorAll('*')) {\n      const shadow = Reflect.get(Element.prototype, 'shadowRoot', element) ?? closed?.get(element) ?? null;\n      if (shadow !== null) visit(shadow);\n    }\n  };\n  visit(document);\n  return found;\n}"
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
public const string ScrollTarget = "function scrollTarget(direction, anchor, start, pageOnly = false, allowBlocked = false) {\n  const vertical = direction === 'up' || direction === 'down';\n  const axis = vertical ? 'overflowY' : 'overflowX';\n  // The root element scrolls the viewport, and `body` does too unless the root\n  // sets non-`visible` overflow on either axis (CSS Overflow 3, section 3.3)\n  // or either element has containment, which makes `body` scroll on its own.\n  const contained = (style) => style.contain !== 'none' || style.containerType.split(' ').some((type) => type !== 'normal' && type !== 'scroll-state');\n  const rootStyle = getComputedStyle(document.documentElement);\n  const bodyScrollsViewport = document.body !== null && rootStyle.overflowX === 'visible' && rootStyle.overflowY === 'visible' && !contained(rootStyle) && !contained(getComputedStyle(document.body));\n  const parentOf = (element) => {\n    const container = Reflect.get(Element.prototype, 'assignedSlot', element) ?? Reflect.get(Node.prototype, 'parentNode', element);\n    if (container instanceof ShadowRoot) return container.host;\n    return container instanceof Element ? container : null;\n  };\n  const hitAt = (x, y) => {\n    let node = document.elementFromPoint(x, y);\n    while (node !== null) {\n      const inner = Reflect.get(Element.prototype, 'shadowRoot', node)?.elementFromPoint(x, y) ?? null;\n      if (inner === null || inner === node) break;\n      node = inner;\n    }\n    return node;\n  };\n  // A pan direction names the way the content moves, as `direction` does: `pan-down` lets a swipe reveal content below.\n  const blocksPan = (touchAction) => {\n    if (touchAction === '') return false;\n    const tokens = touchAction.split(/\\s+/);\n    if (tokens.includes('none')) return true;\n    if (tokens.includes('auto') || tokens.includes('manipulation')) return false;\n    return !tokens.includes(vertical ? 'pan-y' : 'pan-x') && !tokens.includes(`pan-${direction}`);\n  };\n  // The container a swipe at a point scrolls, whether a `touch-action` on the way up to it stops the pan, and the frame\n  // there, which takes the touch for its own document.\n  const targetAt = (x, y) => {\n    let node = hitAt(x, y);\n    const tag = node === null ? null : Reflect.get(Element.prototype, 'tagName', node);\n    const frame = tag === 'IFRAME' || tag === 'FRAME' ? node : null;\n    let blocked = false;\n    while (node !== null && node !== document.documentElement) {\n      const style = getComputedStyle(node);\n      if (blocksPan(style.touchAction)) blocked = true;\n      const clientExtent = Reflect.get(Element.prototype, vertical ? 'clientHeight' : 'clientWidth', node);\n      const scrollSize = Reflect.get(Element.prototype, vertical ? 'scrollHeight' : 'scrollWidth', node);\n      const scrolls = !(node === document.body && bodyScrollsViewport) && /auto|scroll|overlay/.test(style[axis]);\n      if (scrollSize > clientExtent && scrolls && clientExtent > 0) {\n        // A right-to-left container's `scrollLeft` runs from 0 at its right edge to negative values, so its end is to the left.\n        const offset = Math.abs(Reflect.get(Element.prototype, vertical ? 'scrollTop' : 'scrollLeft', node));\n        const towardEnd = (direction === 'down' || direction === 'right') !== (!vertical && style.direction === 'rtl');\n        const room = towardEnd ? scrollSize - clientExtent - offset : offset;\n        if (room > 1 || style[vertical ? 'overscrollBehaviorY' : 'overscrollBehaviorX'] !== 'auto') return { container: node, blocked, frame };\n      }\n      node = parentOf(node);\n    }\n    if (blocksPan(rootStyle.touchAction)) blocked = true;\n    return { container: null, blocked, frame };\n  };\n\n  const expected = pageOnly ? { container: null, blocked: allowBlocked, frame: null } : targetAt(anchor.x, anchor.y);\n  const hasContainer = expected.container !== null;\n  const inFrame = expected.frame !== null;\n  const { blocked } = expected;\n  let extent = vertical ? innerHeight : innerWidth;\n  let box;\n  if (expected.container !== null) {\n    const rect = Element.prototype.getBoundingClientRect.call(expected.container);\n    const x = Math.max(0, rect.left);\n    const y = Math.max(0, rect.top);\n    extent = Reflect.get(Element.prototype, vertical ? 'clientHeight' : 'clientWidth', expected.container);\n    box = { x, y, width: Math.min(innerWidth, rect.right) - x, height: Math.min(innerHeight, rect.bottom) - y };\n  }\n  if (start === null) return { extent, start: { x: anchor.x, y: anchor.y }, hasContainer, inFrame, blocked };\n\n  let candidate;\n  if ('share' in start) {\n    // The content scrolls down as the finger moves up.\n    const travel = Math.max(1, Math.round(extent * start.share)) + start.slop;\n    const sign = direction === 'down' || direction === 'right' ? -1 : 1;\n    const [dx, dy] = vertical ? [0, sign] : [sign, 0];\n    const area = box ?? { x: 0, y: 0, width: innerWidth, height: innerHeight };\n    const inside = (value, from, size) => Math.min(from + size - 1, Math.max(from + 1, value));\n    candidate = {\n      x: Math.round(inside(area.x + area.width / 2 - (dx * travel) / 2, area.x, area.width)),\n      y: Math.round(inside(area.y + area.height / 2 - (dy * travel) / 2, area.y, area.height)),\n    };\n  } else {\n    candidate = start;\n  }\n  // A widget that handles every touch itself (`touch-action: none` under `anchor`) takes the swipe as it is.\n  const matches = (x, y) => {\n    const found = targetAt(x, y);\n    return found.container === expected.container && found.frame === expected.frame && (!found.blocked || expected.blocked);\n  };\n  let best = { x: candidate.x, y: candidate.y };\n  if (!matches(candidate.x, candidate.y)) {\n    if (pageOnly && !matches(anchor.x, anchor.y)) return { extent, start: null, hasContainer, inFrame, blocked };\n    best = { x: anchor.x, y: anchor.y };\n    let low = 0;\n    let high = 1;\n    for (let step = 0; step < 8; step += 1) {\n      const mid = (low + high) / 2;\n      const x = Math.round(anchor.x + (candidate.x - anchor.x) * mid);\n      const y = Math.round(anchor.y + (candidate.y - anchor.y) * mid);\n      if (matches(x, y)) {\n        best = { x, y };\n        low = mid;\n      } else {\n        high = mid;\n      }\n    }\n  }\n  return { extent, start: best, hasContainer, inFrame, blocked };\n}"
```


Upstream's `scrollTarget`: where a touch swipe in a direction goes, as the web engine's `scrollExtent` measures a swipe: the
client size along the swipe axis of the container a swipe at `anchor` scrolls, the part of that container's box the window shows,
and the point the finger goes down at. Sent as source text: self-contained.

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

<a id="E2E_Engine_InPage_NodeOps_TakesText"></a>

### TakesText


```csharp
public const string TakesText = "takesText"
```


Whether the node, the focused element, takes typed text. Takes `replacing: bool`: typing that replaces the field's content needs
something that takes text, a widget's typeahead, or keys the app handles itself; typing that does not takes any focused element.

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
