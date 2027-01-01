---
title: "E2E.Engine.InPage"
description: "Public types in the `E2E.Engine.InPage` namespace."
editUrl: false
sidebar:
  label: "E2E.Engine.InPage"
---

[API reference](/api/)

Public types in the `E2E.Engine.InPage` namespace.

## Classes

| Type | Summary |
| --- | --- |
| [FileInputKind](/api/E2E.Engine.InPage/FileInputKind/) | What fileInputKind answers. |
| [FileInputState](/api/E2E.Engine.InPage/FileInputState/) | What fileInputState answers. Upstream's FileInputState. |
| [FilePayload](/api/E2E.Engine.InPage/FilePayload/) | An uploaded file as setFiles takes it. |
| [LabelPointResult](/api/E2E.Engine.InPage/LabelPointResult/) | A viewport point, as scrollTarget answers one. |
| [NodeBox](/api/E2E.Engine.InPage/NodeBox/) | A node's box in viewport CSS pixels, as stableBox answers it. |
| [NodeIntersection](/api/E2E.Engine.InPage/NodeIntersection/) | What viewportIntersection answers. |
| [NodeOps](/api/E2E.Engine.InPage/NodeOps/) | The engine's page-side work on one node, run in its isolated world with the node as its first argument. Port of upstream's in-page/node-ops.ts. .NET-only holder: C# has no free functions, and the page-side functions stay JavaScript, sent as source text (upstream sends fn.toString()). The operation names (upstream's keyof NodeOps) are the constants below; each runs through a DevTools call on a page target and answers JSON. |
| [Readiness](/api/E2E.Engine.InPage/Readiness/) | A page-side check's answer: ok, or why the node cannot take the action yet. Upstream's Readiness in in-page/node-ops.ts. |
| [ScrollTargetResult](/api/E2E.Engine.InPage/ScrollTargetResult/) | What scrollTarget answers. Upstream's return shape of scrollTarget. |
| [StableBoxResult](/api/E2E.Engine.InPage/StableBoxResult/) | What stableBox answers. |
| [WantedOption](/api/E2E.Engine.InPage/WantedOption/) | The option selectOption names: by label (the default), value, or position. Upstream's WantedOption. |
