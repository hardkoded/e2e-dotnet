---
title: "ProjectedScreen"
description: "A snapshot as the engine keeps it: the tree the harness sees, and a binding for every node in it. Upstream's ProjectedScreen."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProjectedScreen"
  hidden: true
---

<a id="E2E_Desktop_ProjectedScreen"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ProjectedScreen : IEquatable<ProjectedScreen>
```


A snapshot as the engine keeps it: the tree the harness sees, and a binding for every node in it. Upstream's `ProjectedScreen`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ProjectedScreen&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopNodes.cs)

## Properties

<a id="E2E_Desktop_ProjectedScreen_BindingOrder_"></a>
<a id="E2E_Desktop_ProjectedScreen_BindingOrder"></a>

### BindingOrder


```csharp
public required IReadOnlyList<string> BindingOrder { get; init; }
```


The ids of [Bindings](#E2E_Desktop_ProjectedScreen_Bindings) in the order the nodes were projected, which a dictionary does not keep (.NET-only: a JavaScript Map does).

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_ProjectedScreen_Bindings_"></a>
<a id="E2E_Desktop_ProjectedScreen_Bindings"></a>

### Bindings


```csharp
public required IReadOnlyDictionary<string, NodeBinding> Bindings { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, NodeBinding&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Desktop_ProjectedScreen_CutShort_"></a>
<a id="E2E_Desktop_ProjectedScreen_CutShort"></a>

### CutShort


```csharp
public bool CutShort { get; init; }
```


The read was cut short by its deadline, a stall, or the node budget (`complete: false`, `truncated`), which the next read may not be; a
tree cut only at its depth limit is cut the same way every time.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ProjectedScreen_Elided_"></a>
<a id="E2E_Desktop_ProjectedScreen_Elided"></a>

### Elided


```csharp
public bool Elided { get; init; }
```


A long list in the window lists only some of its items: the rest lie out of view, so the read still holds everything the window shows.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ProjectedScreen_Root_"></a>
<a id="E2E_Desktop_ProjectedScreen_Root"></a>

### Root


```csharp
public required SemanticNode Root { get; init; }
```


**Value:** [SemanticNode](/api/E2E.Engine/SemanticNode/)

<a id="E2E_Desktop_ProjectedScreen_RootUnread_"></a>
<a id="E2E_Desktop_ProjectedScreen_RootUnread"></a>

### RootUnread


```csharp
public bool RootUnread { get; init; }
```


The app did not answer for the window itself (`root_unread`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ProjectedScreen_ScrollTargets_"></a>
<a id="E2E_Desktop_ProjectedScreen_ScrollTargets"></a>

### ScrollTargets


```csharp
public ScrollTargets? ScrollTargets { get; init; }
```


**Value:** [ScrollTargets](/api/E2E.Desktop/ScrollTargets/)

<a id="E2E_Desktop_ProjectedScreen_SecureRects_"></a>
<a id="E2E_Desktop_ProjectedScreen_SecureRects"></a>

### SecureRects


```csharp
public IReadOnlyList<Rect>? SecureRects { get; init; }
```


Rects of the secure fields, in the viewport's points, for masking. Null when a secure field has no bounds to mask.

**Value:** [IReadOnlyList&lt;Rect&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_ProjectedScreen_Sheet_"></a>
<a id="E2E_Desktop_ProjectedScreen_Sheet"></a>

### Sheet


```csharp
public string? Sheet { get; init; }
```


Set by the surface: the sheet on the window that held its focus when the window was read (see `SheetKey`).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_ProjectedScreen_TimedOut_"></a>
<a id="E2E_Desktop_ProjectedScreen_TimedOut"></a>

### TimedOut


```csharp
public bool TimedOut { get; init; }
```


The deadline stopped the read: the caller's time ran out before the window was read whole.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ProjectedScreen_Title_"></a>
<a id="E2E_Desktop_ProjectedScreen_Title"></a>

### Title


```csharp
public string? Title { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_ProjectedScreen_Truncated_"></a>
<a id="E2E_Desktop_ProjectedScreen_Truncated"></a>

### Truncated


```csharp
public bool Truncated { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ProjectedScreen_ViewportHeight_"></a>
<a id="E2E_Desktop_ProjectedScreen_ViewportHeight"></a>

### ViewportHeight


```csharp
public required double ViewportHeight { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Desktop_ProjectedScreen_ViewportWidth_"></a>
<a id="E2E_Desktop_ProjectedScreen_ViewportWidth"></a>

### ViewportWidth


```csharp
public required double ViewportWidth { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Desktop_ProjectedScreen_Window_"></a>
<a id="E2E_Desktop_ProjectedScreen_Window"></a>

### Window


```csharp
public required Rect Window { get; init; }
```


The window, in screen points: the viewport every node's rect is measured from.

**Value:** [Rect](/api/E2E.Desktop/Rect/)

<a id="E2E_Desktop_ProjectedScreen_WindowId_"></a>
<a id="E2E_Desktop_ProjectedScreen_WindowId"></a>

### WindowId


```csharp
public string? WindowId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_ProjectedScreen_WindowRead_"></a>
<a id="E2E_Desktop_ProjectedScreen_WindowRead"></a>

### WindowRead


```csharp
public ProjectedScreen? WindowRead { get; init; }
```


The window as it was read, before the app's status items joined it: a screenshot is of the window alone, so only its own read says
whether it can be masked. Upstream's `windowRead`.

**Value:** [ProjectedScreen](./)
