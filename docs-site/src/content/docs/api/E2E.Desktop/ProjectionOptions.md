---
title: "ProjectionOptions"
description: "What ProjectSnapshot takes beside the snapshot. Upstream's options bag of projectSnapshot."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProjectionOptions"
  hidden: true
---

<a id="E2E_Desktop_ProjectionOptions"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ProjectionOptions : IEquatable<ProjectionOptions>
```


What `ProjectSnapshot` takes beside the snapshot. Upstream's options bag of `projectSnapshot`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ProjectionOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopNodes.cs)

## Properties

<a id="E2E_Desktop_ProjectionOptions_Interactive_"></a>
<a id="E2E_Desktop_ProjectionOptions_Interactive"></a>

### Interactive


```csharp
public bool Interactive { get; init; }
```


Marks the bindings of a read the driver pruned, whose tree, and so whose ids and look-alike counts, differ from a whole read's.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ProjectionOptions_Minimized_"></a>
<a id="E2E_Desktop_ProjectionOptions_Minimized"></a>

### Minimized


```csharp
public bool Minimized { get; init; }
```


Every node of a minimized window is hidden: accessibility still reads its controls, but nothing of it is on screen.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ProjectionOptions_OffscreenItems_"></a>
<a id="E2E_Desktop_ProjectionOptions_OffscreenItems"></a>

### OffscreenItems


```csharp
public bool OffscreenItems { get; init; }
```


Marks the bindings of a read that listed the items of long lists out of view, which an observation leaves out.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ProjectionOptions_OnLookAlike_"></a>
<a id="E2E_Desktop_ProjectionOptions_OnLookAlike"></a>

### OnLookAlike


```csharp
public Action<string>? OnLookAlike { get; init; }
```


Hears each identity a look-alike sibling made shared, for a caller that must retire it.

**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Desktop_ProjectionOptions_Origin_"></a>
<a id="E2E_Desktop_ProjectionOptions_Origin"></a>

### Origin


```csharp
public Rect? Origin { get; init; }
```


The point every rect is measured from, where it is not the tree's own root: the window a read of the status items is shown beside.

**Value:** `Rect?`

<a id="E2E_Desktop_ProjectionOptions_PriorIdOf_"></a>
<a id="E2E_Desktop_ProjectionOptions_PriorIdOf"></a>

### PriorIdOf


```csharp
public Func<string, string?>? PriorIdOf { get; init; }
```


Looks up the id an identity held before, without handing one out.

**Value:** [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)
