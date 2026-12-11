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

<a id="E2E_Electron_InPage_NodeOps"></a>

Namespace: [E2E.Electron.InPage](/api/E2E.Electron.InPage/)


```csharp
public static class NodeOps
```


The engine's page-side work on one node, run in its isolated world with the node as its first argument. Port of upstream's
`in-page/node-ops.ts`. .NET-only holder: C# has no free functions, and the page-side functions stay JavaScript, sent as source text
(upstream sends `fn.toString()`). The operation names (upstream's `keyof NodeOps`) are the constants below; each runs through
`CallOnAsync` and answers JSON.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InPage/NodeOps.cs)

## Fields

<a id="E2E_Electron_InPage_NodeOps_ActiveUnder"></a>

### ActiveUnder


```csharp
public const string ActiveUnder = "function activeUnder(root) {\n  let active = root instanceof Document || root instanceof ShadowRoot ? root.activeElement : null;\n  while (active?.shadowRoot?.activeElement != null) active = active.shadowRoot.activeElement;\n  return active;\n}"
```


Upstream's `activeUnder`: the focused element under a document or shadow root, through every open shadow root; it stops at a
closed root's host. Its answer is a handle, which only the protocol can hold, so it is no operation.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_Blur"></a>

### Blur


```csharp
public const string Blur = "blur"
```


Blurs the element.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_CheckConnected"></a>

### CheckConnected


```csharp
public const string CheckConnected = "checkConnected"
```


In the document.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_CheckControlEnabled"></a>

### CheckControlEnabled


```csharp
public const string CheckControlEnabled = "checkControlEnabled"
```


Not disabled, whether or not it shows. Answers [Readiness](/api/E2E.Electron.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_CheckEditable"></a>

### CheckEditable


```csharp
public const string CheckEditable = "checkEditable"
```


A text field or editing host that is enabled and not read-only. Answers [Readiness](/api/E2E.Electron.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_CheckEnabled"></a>

### CheckEnabled


```csharp
public const string CheckEnabled = "checkEnabled"
```


In the document, visible, and enabled when the argument asks. Takes `enabled: bool`; answers [Readiness](/api/E2E.Electron.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_CheckFileInput"></a>

### CheckFileInput


```csharp
public const string CheckFileInput = "checkFileInput"
```


An enabled file input. Answers [Readiness](/api/E2E.Electron.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_CheckSelect"></a>

### CheckSelect


```csharp
public const string CheckSelect = "checkSelect"
```


A `<select>` that is enabled and holds the option, enabled. Takes a [WantedOption](/api/E2E.Electron.InPage/WantedOption/); answers [Readiness](/api/E2E.Electron.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_ClearFiles"></a>

### ClearFiles


```csharp
public const string ClearFiles = "clearFiles"
```


Empties a file input, with its input and change events; `inDocument` fails it as detached once the document dropped it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_Focus"></a>

### Focus


```csharp
public const string Focus = "focus"
```


Focuses the element: `held` when it holds focus after, `moved` when the app sent focus elsewhere, `none` when it cannot
take focus and focus stayed where it was.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_FollowLabel"></a>

### FollowLabel


```csharp
public const string FollowLabel = "followLabel"
```


The element a field action on the node works on: the node, or the control of the label it is the text of. Returned as an object, never
by value: `FollowLabelAsync` reads its backend id.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_HitTest"></a>

### HitTest


```csharp
public const string HitTest = "hitTest"
```


Whether a click at the viewport point lands on the element, a node inside it, or a label for it. Takes `x, y`; answers [Readiness](/api/E2E.Electron.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_IsFileInput"></a>

### IsFileInput


```csharp
public const string IsFileInput = "isFileInput"
```


Whether the node is a file input, which takes files itself.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_IsNativeRadio"></a>

### IsNativeRadio


```csharp
public const string IsNativeRadio = "isNativeRadio"
```


A native radio: one a click never clears.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_LabelPoint"></a>

### LabelPoint


```csharp
public const string LabelPoint = "labelPoint"
```


For a checkbox or radio with no box that a label of its own draws: the viewport point at that label's centre, scrolled into view,
which a click reaches the control through. Null for any other node. Answers [LabelPointResult](/api/E2E.Electron.InPage/LabelPointResult/) or null.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_NextFrame"></a>

### NextFrame


```csharp
public const string NextFrame = "function nextFrame() {\n  if (document.visibilityState === 'hidden') return Promise.resolve();\n  return new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve, 0)));\n}"
```


Upstream's `nextFrame`: resolves after the next frame renders, or at once in a hidden window, which renders none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_NodeOp"></a>

### NodeOp


```csharp
public const string NodeOp = "function nodeOp(node, name, args) {\n  const owner = node instanceof Element ? node : node.parentElement;\n  const TEXT_INPUT_TYPES = new Set(['', 'text', 'password', 'email', 'search', 'tel', 'url', 'number']);\n  const SET_VALUE_TYPES = new Set(['date', 'time', 'datetime-local', 'month', 'week', 'color', 'range']);\n  const CHECKED_ROLES = new Set(['checkbox', 'menuitemcheckbox', 'menuitemradio', 'option', 'radio', 'switch', 'treeitem']);\n  const TYPEAHEAD_ROLES = new Set(['listbox', 'option', 'tree', 'treeitem', 'menu', 'menubar', 'menuitem', 'combobox', 'grid', 'gridcell', 'radiogroup', 'tablist', 'tab']);\n  const TYPED_PICKER_TYPES = new Set(['date', 'time', 'datetime-local', 'month', 'week']);\n  const INTERACTIVE = 'a,button,input,select,textarea,summary,[contenteditable],[role=\"button\"],[role=\"link\"]';\n  const FOLLOW_LABEL_STOPS = 'a, input, textarea, button, select, [role=link], [role=button], [role=checkbox], [role=switch], [role=radio]';\n  const live = () => {\n    if (owner?.isConnected !== true) throw new Error('Node is detached: it is no longer in the document');\n    return owner;\n  };\n  const labelled = () => {\n    const element = live();\n    if (element.matches(FOLLOW_LABEL_STOPS) || (element instanceof HTMLElement && element.isContentEditable)) return element;\n    return element.closest('label')?.control ?? element;\n  };\n  const editingHost = (target) => {\n    let host = target;\n    if (target instanceof HTMLElement && target.isContentEditable) while (host.parentElement?.isContentEditable === true) host = host.parentElement;\n    return host;\n  };\n  const stillThere = (element) => {\n    if (!element.isConnected) throw new Error('Node is detached: it is no longer in the document');\n  };\n  const fileInput = (inDocument) => {\n    if (inDocument) live();\n    if (owner instanceof HTMLInputElement && owner.type === 'file') return owner;\n    throw new Error(`the input no longer takes files: it is ${owner instanceof HTMLInputElement ? `a ${owner.type} input` : owner === null ? 'no element' : `a <${owner.tagName.toLowerCase()}>`}`);\n  };\n  const typeOf = (target) => (target instanceof HTMLInputElement ? target.type : (target.getAttribute('type') ?? '').toLowerCase());\n  const above = (target, selector) => {\n    for (let at = target; at !== null; at = at.assignedSlot ?? at.parentElement ?? at.getRootNode().host ?? null) {\n      if (at.matches(selector)) return at;\n    }\n    return null;\n  };\n  const isDisabled = (target) => {\n    const control = target.closest('button, input, select, textarea, option, optgroup');\n    if (control?.matches(':disabled') === true) return true;\n    return above(target, '[aria-disabled]')?.getAttribute('aria-disabled')?.toLowerCase() === 'true';\n  };\n  const isInert = (target) => {\n    for (let at = target; at !== null; ) {\n      if (at.hasAttribute('inert')) return true;\n      if (at.matches('dialog:modal')) return false;\n      const root = at.getRootNode();\n      at = at.assignedSlot ?? at.parentElement ?? (root instanceof ShadowRoot ? root.host : null);\n    }\n    return false;\n  };\n  const holdsFocus = (target) => {\n    const root = target.getRootNode();\n    return (root instanceof Document || root instanceof ShadowRoot) && root.activeElement === target;\n  };\n  const findOption = (select, wanted) => {\n    const options = [...select.options];\n    const byLabel = options.findIndex((option) => option.label === wanted.label);\n    let index;\n    if (wanted.index !== undefined) index = wanted.index >= 0 && wanted.index < options.length ? wanted.index : -1;\n    else if (wanted.value !== undefined) index = options.findIndex((option) => option.value === wanted.value);\n    else index = byLabel >= 0 ? byLabel : options.findIndex((option) => !option.hasAttribute('label') && option.text.trim() === wanted.label);\n    const option = options[index];\n    if (option === undefined) {\n      const byValue = wanted.label !== undefined && options.some((each) => each.value === wanted.label) ? `; an option has the value ${JSON.stringify(wanted.label)}: pass { value: ${JSON.stringify(wanted.label)} }` : '';\n      return { ok: false, reason: `no option matches ${JSON.stringify(wanted)}; the options are ${options.map((each) => JSON.stringify(each.label)).join(', ')}${byValue}` };\n    }\n    if (option.matches(':disabled')) return { ok: false, reason: `option ${JSON.stringify(option.label)} is disabled` };\n    return { index };\n  };\n  const fire = (target) => {\n    target.dispatchEvent(new Event('input', { bubbles: true, composed: true }));\n    target.dispatchEvent(new Event('change', { bubbles: true }));\n  };\n\n  const ops = {\n    checkConnected() {\n      live();\n      return { ok: true };\n    },\n    checkEnabled(enabled) {\n      const element = live();\n      if (enabled && isDisabled(element)) return { ok: false, reason: 'it is disabled' };\n      if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };\n      if (getComputedStyle(element).visibility !== 'visible') return { ok: false, reason: 'it is not visible' };\n      return { ok: true };\n    },\n    hitTest(x, y) {\n      const element = live();\n      const root = element.getRootNode();\n      const hit = (root instanceof ShadowRoot ? root : document).elementFromPoint(x, y);\n      if (hit === null) return { ok: false, reason: 'its centre is outside the window' };\n      for (let at = hit; at !== null; at = at instanceof Element && at.assignedSlot !== null ? at.assignedSlot : (at.parentNode ?? (at instanceof ShadowRoot ? at.host : null))) {\n        if (at === element) return { ok: true };\n      }\n      const label = hit.closest('label');\n      if (label !== null && label.control === element && !label.contains(hit.closest(INTERACTIVE))) return { ok: true };\n      return { ok: false, reason: `another element (${hit.tagName.toLowerCase()}${hit.id === '' ? '' : `#${hit.id}`}) would receive the click` };\n    },\n    labelPoint() {\n      const element = live();\n      if (!(element instanceof HTMLInputElement) || (element.type !== 'checkbox' && element.type !== 'radio')) return null;\n      const own = element.getBoundingClientRect();\n      if (own.width > 0 && own.height > 0) return null;\n      for (const label of element.labels ?? []) {\n        if (!label.checkVisibility({ visibilityProperty: true })) continue;\n        label.scrollIntoView({ block: 'nearest', inline: 'nearest' });\n        const box = label.getBoundingClientRect();\n        if (box.width > 0 && box.height > 0) return { x: Math.round(box.left + box.width / 2), y: Math.round(box.top + box.height / 2) };\n      }\n      return null;\n    },\n    scrollIntoView() {\n      live().scrollIntoView({ block: 'center', inline: 'center', behavior: 'instant' });\n    },\n    focus() {\n      const target = live();\n      let took = false;\n      const onFocus = () => {\n        took = true;\n      };\n      target.addEventListener('focus', onFocus, { once: true });\n      if (target instanceof HTMLElement || target instanceof SVGElement) target.focus();\n      target.removeEventListener('focus', onFocus);\n      if (holdsFocus(target)) return 'held';\n      const root = target.getRootNode();\n      const active = root instanceof Document || root instanceof ShadowRoot ? root.activeElement : null;\n      if (took && active !== null && target.contains(active)) return 'held';\n      return took ? 'moved' : 'none';\n    },\n    blur() {\n      const target = live();\n      if (target instanceof HTMLElement || target instanceof SVGElement) target.blur();\n    },\n    checkEditable() {\n      const element = live();\n      const type = typeOf(element);\n      const field = element instanceof HTMLTextAreaElement || (element instanceof HTMLInputElement && (TEXT_INPUT_TYPES.has(type) || SET_VALUE_TYPES.has(type))) ? element : undefined;\n      if (field === undefined && !(element instanceof HTMLElement && element.isContentEditable)) return { ok: false, reason: 'it is not a text field' };\n      if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };\n      if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };\n      const readOnly = (at) => at.getAttribute('aria-readonly')?.toLowerCase() === 'true';\n      if (field?.readOnly === true || (field === undefined && (readOnly(element) || readOnly(editingHost(element))))) return { ok: false, reason: 'it is read-only' };\n      if (!element.checkVisibility({ visibilityProperty: true })) return { ok: false, reason: 'it is not visible' };\n      return { ok: true };\n    },\n    setValue(value) {\n      const element = live();\n      if (!(element instanceof HTMLInputElement)) return null;\n      const type = typeOf(element);\n      const refused = { ok: false, reason: `the ${type} input does not take ${JSON.stringify(value)}` };\n      if (type === 'number' && value.trim() !== '' && Number.isNaN(Number(value))) return refused;\n      if (!SET_VALUE_TYPES.has(type)) return null;\n      const set = type === 'color' ? value.trim().toLowerCase() : value.trim();\n      if (type !== 'range') {\n        const probe = element.ownerDocument.createElement('input');\n        probe.type = type;\n        probe.value = set;\n        if (probe.value !== set) return refused;\n      }\n      element.focus();\n      stillThere(element);\n      element.value = set;\n      fire(element);\n      return { ok: true };\n    },\n    selectContents() {\n      const target = live();\n      const host = editingHost(target);\n      if (host instanceof HTMLElement) host.focus();\n      stillThere(target);\n      if (!holdsFocus(host)) return 'moved';\n      if (target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement) {\n        target.select();\n        return 'selected';\n      }\n      const range = target.ownerDocument.createRange();\n      range.selectNodeContents(target);\n      const selection = target.ownerDocument.getSelection();\n      selection?.removeAllRanges();\n      selection?.addRange(range);\n      if (target.textContent === '' && target.firstElementChild === null) return 'empty';\n      return selection?.isCollapsed === false ? 'selected' : 'empty';\n    },\n    followLabel() {\n      return labelled();\n    },\n    checkControlEnabled() {\n      return isDisabled(live()) ? { ok: false, reason: 'the control its label names is disabled' } : { ok: true };\n    },\n    readChecked() {\n      const target = live();\n      if (target instanceof HTMLInputElement && (target.type === 'checkbox' || target.type === 'radio')) return target.checked;\n      if (!CHECKED_ROLES.has(target.getAttribute('role')?.trim().split(/\\s+/)[0]?.toLowerCase() ?? '')) return null;\n      const aria = target.getAttribute('aria-checked')?.toLowerCase();\n      return aria === 'true' ? true : aria === 'false' || aria === 'mixed' ? false : null;\n    },\n    readCheckedAsLeft() {\n      return owner instanceof HTMLInputElement && (owner.type === 'checkbox' || owner.type === 'radio') ? owner.checked : null;\n    },\n    checkSelect(wanted) {\n      const element = live();\n      if (!(element instanceof HTMLSelectElement)) return { ok: false, reason: 'it is not a <select>' };\n      if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };\n      if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };\n      if (!element.checkVisibility({ visibilityProperty: true })) return { ok: false, reason: 'it is not visible' };\n      const found = findOption(element, wanted);\n      return 'index' in found ? { ok: true } : found;\n    },\n    selectOption(wanted) {\n      const element = live();\n      if (!(element instanceof HTMLSelectElement)) return { ok: false, reason: 'it is not a <select>' };\n      element.focus();\n      live();\n      const found = findOption(element, wanted);\n      if (!('index' in found)) return found;\n      element.selectedIndex = found.index;\n      fire(element);\n      return { ok: true };\n    },\n    checkFileInput() {\n      const element = live();\n      if (!(element instanceof HTMLInputElement) || element.type !== 'file') return { ok: false, reason: 'it is not a file input' };\n      if (isDisabled(element)) return { ok: false, reason: 'it is disabled' };\n      if (isInert(element)) return { ok: false, reason: 'it is inert (a modal or the app blocks it)' };\n      return { ok: true };\n    },\n    takesFiles(count) {\n      const input = live();\n      if (count > 1 && input instanceof HTMLInputElement && !input.multiple) return { ok: false, reason: `the file input takes one file, not ${count}: it has no multiple attribute` };\n      return { ok: true };\n    },\n    takesDirectory() {\n      return owner instanceof HTMLInputElement && owner.webkitdirectory;\n    },\n    clearFiles(inDocument) {\n      const input = fileInput(inDocument);\n      if (input.files === null || input.files.length === 0) return;\n      input.value = '';\n      fire(input);\n    },\n    setFiles(files, inDocument) {\n      const input = fileInput(inDocument);\n      const transfer = new DataTransfer();\n      for (const file of files) transfer.items.add(new File([Uint8Array.from(atob(file.base64), (character) => character.charCodeAt(0))], file.name, { type: file.mimeType }));\n      input.files = transfer.files;\n      fire(input);\n    },\n    isNativeRadio() {\n      const target = live();\n      return target instanceof HTMLInputElement && target.type === 'radio';\n    },\n    isFileInput() {\n      const target = live();\n      return target instanceof HTMLInputElement && target.type === 'file';\n    },\n    readStyle(names) {\n      const computed = getComputedStyle(live());\n      return Object.fromEntries(names.map((property) => [property, computed.getPropertyValue(property)]));\n    },\n    viewportIntersection() {\n      const target = live();\n      const box = target.getBoundingClientRect();\n      if (box.width <= 0 || box.height <= 0) return { intersects: false, ratio: 0 };\n      let { left, top, right, bottom } = box;\n      const clip = (by, x, y) => {\n        if (x) [left, right] = [Math.max(left, by.left), Math.min(right, by.right)];\n        if (y) [top, bottom] = [Math.max(top, by.top), Math.min(bottom, by.bottom)];\n      };\n      let position = getComputedStyle(target).position;\n      for (let parent = target.parentElement ?? target.getRootNode().host ?? null; parent !== null && position !== 'fixed'; parent = parent.parentElement ?? parent.getRootNode().host ?? null) {\n        const style = getComputedStyle(parent);\n        if (position !== 'absolute' || style.position !== 'static') {\n          const inner = parent.getBoundingClientRect();\n          const edge = { left: inner.left + parent.clientLeft, top: inner.top + parent.clientTop, right: inner.left + parent.clientLeft + parent.clientWidth, bottom: inner.top + parent.clientTop + parent.clientHeight };\n          if (parent !== document.documentElement && parent !== document.body) clip(edge, style.overflowX !== 'visible', style.overflowY !== 'visible');\n          position = style.position;\n        }\n      }\n      clip({ left: 0, top: 0, right: innerWidth, bottom: innerHeight }, true, true);\n      const inside = Math.max(0, right - left) * Math.max(0, bottom - top);\n      const ratio = Math.min(1, inside / (box.width * box.height));\n      return { intersects: inside > 0, ratio };\n    },\n    takesText() {\n      const active = live();\n      if (active.tagName === 'IFRAME' || active.tagName === 'WEBVIEW') return true;\n      if (active instanceof HTMLElement && active.isContentEditable) return true;\n      if (active instanceof HTMLTextAreaElement) return !active.readOnly && !active.disabled;\n      if (TYPEAHEAD_ROLES.has(active.getAttribute('role') ?? '')) return true;\n      if (active instanceof HTMLInputElement) return (TEXT_INPUT_TYPES.has(typeOf(active)) || TYPED_PICKER_TYPES.has(typeOf(active))) && !active.readOnly && !active.disabled;\n      if (active === active.ownerDocument.body || active === active.ownerDocument.documentElement) return false;\n      return !(active instanceof HTMLSelectElement || active instanceof HTMLButtonElement || active instanceof HTMLAnchorElement || active instanceof SVGAElement);\n    },\n  };\n  const run = ops[name];\n  return run.apply(ops, args);\n}"
```


Upstream's `nodeOp`, as the source of a function expression: `(node, name, args)`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_QueryAll"></a>

### QueryAll


```csharp
public const string QueryAll = "function queryAll(selector) {\n  const closed = globalThis[Symbol.for('e2e.closedShadowRoots')];\n  const found = [];\n  const visit = (root) => {\n    found.push(...root.querySelectorAll(selector));\n    for (const element of root.querySelectorAll('*')) {\n      const shadow = element.shadowRoot ?? closed?.get(element) ?? null;\n      if (shadow !== null) visit(shadow);\n    }\n  };\n  visit(document);\n  return found;\n}"
```


Upstream's `queryAll`: the elements a CSS selector matches in the document and in each shadow root, open or recorded by the reader's
script as closed, in no order across roots: the caller orders them by the tree it read. It never enters a frame.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_ReadChecked"></a>

### ReadChecked


```csharp
public const string ReadChecked = "readChecked"
```


A checkbox's or radio's checked state, or `aria-checked` on a role that has one; null when it has none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_ReadCheckedAsLeft"></a>

### ReadCheckedAsLeft


```csharp
public const string ReadCheckedAsLeft = "readCheckedAsLeft"
```


A native checkbox's or radio's checked state, read whether or not it is still in the document; null for any other node.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_ReadStyle"></a>

### ReadStyle


```csharp
public const string ReadStyle = "readStyle"
```


The element's computed value of each named CSS property. Takes `names: string[]`; answers an object of them.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_ScrollIntoView"></a>

### ScrollIntoView


```csharp
public const string ScrollIntoView = "scrollIntoView"
```


Scrolls the node's element into the centre of its scrollers.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_SelectContents"></a>

### SelectContents


```csharp
public const string SelectContents = "selectContents"
```


Focuses the element and selects its whole content: `selected`, or `empty` when an element in an editing host has no content
and the selection is a caret, or `moved` when the app moved focus away.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_SelectOption"></a>

### SelectOption


```csharp
public const string SelectOption = "selectOption"
```


Selects the option. Takes a [WantedOption](/api/E2E.Electron.InPage/WantedOption/); answers [Readiness](/api/E2E.Electron.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_SetFiles"></a>

### SetFiles


```csharp
public const string SetFiles = "setFiles"
```


Sets a file input's files, made here from their bytes ([FilePayload](/api/E2E.Electron.InPage/FilePayload/)), with its input and change events; `inDocument` as for [ClearFiles](#E2E_Electron_InPage_NodeOps_ClearFiles).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_SetValue"></a>

### SetValue


```csharp
public const string SetValue = "setValue"
```


Sets the value of an input that takes no typed text, with its input and change events; null when the value is to be typed instead.
Takes `value: string`; answers [Readiness](/api/E2E.Electron.InPage/Readiness/) or null.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_TakesDirectory"></a>

### TakesDirectory


```csharp
public const string TakesDirectory = "takesDirectory"
```


Whether the file input takes a directory, whether or not it is still in the document.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_TakesFiles"></a>

### TakesFiles


```csharp
public const string TakesFiles = "takesFiles"
```


Whether the file input takes `count` files: more than one needs `multiple`. Answers [Readiness](/api/E2E.Electron.InPage/Readiness/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_TakesText"></a>

### TakesText


```csharp
public const string TakesText = "takesText"
```


Whether the node, the focused element, takes typed text, typed keys as a widget's typeahead, or keys the app handles itself.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_ViewportIntersection"></a>

### ViewportIntersection


```csharp
public const string ViewportIntersection = "viewportIntersection"
```


How much of the element's box is inside the window, past what its scrolling ancestors clip. Answers [NodeIntersection](/api/E2E.Electron.InPage/NodeIntersection/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_NodeOps_ViewportSize"></a>

### ViewportSize


```csharp
public const string ViewportSize = "function viewportSize() {\n  return { width: innerWidth, height: innerHeight };\n}"
```


Upstream's `viewportSize`: the window's inner size in CSS pixels, as `{ width, height }`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
