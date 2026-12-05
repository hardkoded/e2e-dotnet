---
title: "Masks"
description: "Page-side halves of a masked screenshot: a black box painted over every element a selector matches, with the caret hidden and animations stopped, and the cle..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Masks"
  hidden: true
---

<a id="E2E_Electron_InPage_Masks"></a>

Namespace: [E2E.Electron.InPage](/api/E2E.Electron.InPage/)


```csharp
public static class Masks
```


Page-side halves of a masked screenshot: a black box painted over every element a selector matches, with the caret hidden and
animations stopped, and the cleanup that takes it all away again. Port of upstream's `in-page/masks.ts`. .NET-only holder: the
functions stay JavaScript, sent as source text, each self-contained.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InPage/Masks.cs)

## Fields

<a id="E2E_Electron_InPage_Masks_PixelRatio"></a>

### PixelRatio


```csharp
public const string PixelRatio = "function pixelRatio() {\n  return devicePixelRatio;\n}"
```


Upstream's `pixelRatio`: how many device pixels one CSS pixel covers.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_Masks_PlaceMasks"></a>

### PlaceMasks


```csharp
public const string PlaceMasks = "function placeMasks(selector) {\n  const earlier = Reflect.get(globalThis, 'e2eRemoveMasks');\n  if (typeof earlier === 'function') earlier();\n  const elements = [];\n  const visit = (root) => {\n    elements.push(...root.querySelectorAll(selector));\n    for (const element of root.querySelectorAll('*')) if (element.shadowRoot !== null) visit(element.shadowRoot);\n  };\n  visit(document);\n\n  const resume = [];\n  for (const animation of document.getAnimations()) {\n    if (animation.effect === null || animation.playbackRate === 0 || animation.playState === 'paused') continue;\n    const end = animation.effect.getComputedTiming().endTime;\n    try {\n      if (Number.isFinite(Number(end))) {\n        animation.finish();\n      } else {\n        animation.cancel();\n        resume.push(animation);\n      }\n    } catch {\n      // An animation that cannot be finished or cancelled is left running.\n    }\n  }\n\n  const important = (declarations) => declarations.map((declaration) => `${declaration} !important;`).join(' ');\n  const style = document.createElement('style');\n  style.textContent = '* { caret-color: transparent !important; }';\n  const layer = document.createElement('div');\n  const popover = typeof layer.showPopover === 'function';\n  if (popover) layer.popover = 'manual';\n  layer.style.cssText = important([\n    'all: initial',\n    'display: block',\n    'position: fixed',\n    'inset: 0',\n    'width: 100%',\n    'height: 100%',\n    'margin: 0',\n    'border: 0',\n    'padding: 0',\n    'background: transparent',\n    'overflow: visible',\n    'opacity: 1',\n    'visibility: visible',\n    'z-index: 2147483647',\n    'pointer-events: none',\n  ]);\n  document.documentElement.append(style, layer);\n  let covered = true;\n  if (popover) {\n    layer.showPopover();\n  } else {\n    try {\n      covered = document.querySelector('dialog:modal, :fullscreen') === null;\n    } catch {\n      covered = false;\n    }\n  }\n  const zoom = layer.currentCSSZoom ?? 1;\n  const boxes = [];\n  for (const element of elements) {\n    const { x, y, width, height } = element.getBoundingClientRect();\n    boxes.push([x, y, width, height].map(Math.round).join(','));\n    const box = document.createElement('div');\n    box.style.cssText = important(['all: initial', 'display: block', 'position: fixed', `left: ${x / zoom}px`, `top: ${y / zoom}px`, `width: ${width / zoom}px`, `height: ${height / zoom}px`, 'background: #000000', 'opacity: 1', 'visibility: visible']);\n    layer.append(box);\n    const drawn = box.getBoundingClientRect();\n    covered &&= drawn.left <= x + 1 && drawn.top <= y + 1 && drawn.right >= x + width - 1 && drawn.bottom >= y + height - 1;\n  }\n  const painted = layer.outerHTML;\n  Reflect.set(globalThis, 'e2eRemoveMasks', () => {\n    const whole = layer.parentNode === document.documentElement && (!popover || layer.matches(':popover-open')) && layer.outerHTML === painted;\n    style.remove();\n    layer.remove();\n    for (const animation of resume) {\n      try {\n        animation.play();\n      } catch {\n        // The animation's element is gone.\n      }\n    }\n    Reflect.deleteProperty(globalThis, 'e2eRemoveMasks');\n    return whole;\n  });\n  return { count: elements.length, boxes: boxes.join(';'), placed: covered };\n}"
```


Upstream's `placeMasks`: paints a black box over every element the selector matches in the document and in each open shadow
root, hides the text caret, and stops animations: a finite one jumps to its end, an endless one to its start. Answers a
[MaskState](/api/E2E.Electron.InPage/MaskState/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_Masks_RemoveMasks"></a>

### RemoveMasks


```csharp
public const string RemoveMasks = "function removeMasks(selector) {\n  const remove = Reflect.get(globalThis, 'e2eRemoveMasks');\n  const placed = typeof remove === 'function' && remove() === true;\n  const boxes = [];\n  const visit = (root) => {\n    for (const element of root.querySelectorAll(selector)) {\n      const { x, y, width, height } = element.getBoundingClientRect();\n      boxes.push([x, y, width, height].map(Math.round).join(','));\n    }\n    for (const element of root.querySelectorAll('*')) if (element.shadowRoot !== null) visit(element.shadowRoot);\n  };\n  visit(document);\n  return { count: boxes.length, boxes: boxes.join(';'), placed };\n}"
```


Upstream's `removeMasks`: takes the masks away, and says what the selector matches now: an element that appeared or moved since was
not under one. Answers a [MaskState](/api/E2E.Electron.InPage/MaskState/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
