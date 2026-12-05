---
title: "E2E.Electron.InPage"
description: "Public types in the `E2E.Electron.InPage` namespace."
editUrl: false
sidebar:
  label: "E2E.Electron.InPage"
---

[API reference](/api/)

Public types in the `E2E.Electron.InPage` namespace.

## Classes

| Type | Summary |
| --- | --- |
| [FilePayload](/api/E2E.Electron.InPage/FilePayload/) | An uploaded file as setFiles takes it. |
| [LabelPointResult](/api/E2E.Electron.InPage/LabelPointResult/) | The viewport point labelPoint answers. |
| [Masks](/api/E2E.Electron.InPage/Masks/) | Page-side halves of a masked screenshot: a black box painted over every element a selector matches, with the caret hidden and animations stopped, and the cleanup that takes it all away again. Port of upstream's in-page/masks.ts. .NET-only holder: the functions stay JavaScript, sent as source text, each self-contained. |
| [MaskState](/api/E2E.Electron.InPage/MaskState/) | What the masks cover: how many elements, and where each one is. Upstream's MaskState. |
| [NodeIntersection](/api/E2E.Electron.InPage/NodeIntersection/) | What viewportIntersection answers. |
| [NodeOps](/api/E2E.Electron.InPage/NodeOps/) | The engine's page-side work on one node, run in its isolated world with the node as its first argument. Port of upstream's in-page/node-ops.ts. .NET-only holder: C# has no free functions, and the page-side functions stay JavaScript, sent as source text (upstream sends fn.toString()). The operation names (upstream's keyof NodeOps) are the constants below; each runs through CallOnAsync and answers JSON. |
| [Readiness](/api/E2E.Electron.InPage/Readiness/) | A page-side check's answer: ok, or why the node cannot take the action yet. Upstream's Readiness in in-page/node-ops.ts. |
| [WantedOption](/api/E2E.Electron.InPage/WantedOption/) | The option selectOption names: by label (the default), value, or position. Upstream's WantedOption. |
