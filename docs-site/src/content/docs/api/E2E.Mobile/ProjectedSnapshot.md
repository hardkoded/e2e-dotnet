---
title: "ProjectedSnapshot"
description: "ProjectedSnapshot in E2E.Mobile."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProjectedSnapshot"
  hidden: true
---

<a id="E2E_Mobile_ProjectedSnapshot"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class ProjectedSnapshot
```


**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/RawNode.cs)

## Properties

<a id="E2E_Mobile_ProjectedSnapshot_Index_"></a>
<a id="E2E_Mobile_ProjectedSnapshot_Index"></a>

### Index


```csharp
public required IReadOnlyList<ProjectedNode> Index { get; init; }
```


Every node in document order, parents before children.

**Value:** [IReadOnlyList&lt;ProjectedNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_ProjectedSnapshot_RefsGeneration_"></a>
<a id="E2E_Mobile_ProjectedSnapshot_RefsGeneration"></a>

### RefsGeneration


```csharp
public long? RefsGeneration { get; init; }
```


The agent-device capture the refs were issued from; null from one that reports none.

**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Mobile_ProjectedSnapshot_Roots_"></a>
<a id="E2E_Mobile_ProjectedSnapshot_Roots"></a>

### Roots


```csharp
public required IReadOnlyList<SemanticNode> Roots { get; init; }
```


The device's top-level elements (windows, the application node); the surface wraps them in one root.

**Value:** [IReadOnlyList&lt;SemanticNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_ProjectedSnapshot_Viewport_"></a>
<a id="E2E_Mobile_ProjectedSnapshot_Viewport"></a>

### Viewport


```csharp
public ViewportSize? Viewport { get; init; }
```


**Value:** `ViewportSize?`
