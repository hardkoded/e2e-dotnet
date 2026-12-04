---
title: "LocatorAction.DragTo"
description: "Drags the node onto Target, a ref of the observation or locate that named the node."
editUrl: false
prev: false
next: false
sidebar:
  label: "LocatorAction.DragTo"
  hidden: true
---

<a id="E2E_Engine_LocatorAction_DragTo"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record LocatorAction.DragTo : LocatorAction, IEquatable<LocatorAction>, IEquatable<LocatorAction.DragTo>
```


Drags the node onto `Target`, a ref of the observation or locate that named the node.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [LocatorAction](/api/E2E.Engine/LocatorAction/)

**Implements:** [IEquatable&lt;LocatorAction&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;LocatorAction.DragTo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/LocatorAction.cs)

## Constructors

<a id="E2E_Engine_LocatorAction_DragTo__ctor_"></a>
<a id="E2E_Engine_LocatorAction_DragTo__ctor_E2E_Engine_NodeRef_"></a>

### DragTo(NodeRef)


```csharp
public DragTo(NodeRef Target)
```


Drags the node onto `Target`, a ref of the observation or locate that named the node.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Target` | [NodeRef](/api/E2E.Engine/NodeRef/) |  |

## Properties

<a id="E2E_Engine_LocatorAction_DragTo_Target_"></a>
<a id="E2E_Engine_LocatorAction_DragTo_Target"></a>

### Target


```csharp
public NodeRef Target { get; init; }
```


**Value:** [NodeRef](/api/E2E.Engine/NodeRef/)
