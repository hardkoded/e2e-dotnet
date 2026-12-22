---
title: "CompiledSelector"
description: "Picks the nodes one compiled selector matches, in document order."
editUrl: false
prev: false
next: false
sidebar:
  label: "CompiledSelector"
  hidden: true
---

<a id="E2E_Mobile_CompiledSelector"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public delegate IReadOnlyList<ProjectedNode> CompiledSelector(IReadOnlyList<ProjectedNode> entries)
```


Picks the nodes one compiled selector matches, in document order.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `entries` | [IReadOnlyList&lt;ProjectedNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

**Returns:** [IReadOnlyList&lt;ProjectedNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceSelector.cs)
