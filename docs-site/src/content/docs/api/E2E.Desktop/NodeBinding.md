---
title: "NodeBinding"
description: "What an action needs to know about a node, kept beside the node the harness sees. Upstream's NodeBinding."
editUrl: false
prev: false
next: false
sidebar:
  label: "NodeBinding"
  hidden: true
---

<a id="E2E_Desktop_NodeBinding"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record NodeBinding : IEquatable<NodeBinding>
```


What an action needs to know about a node, kept beside the node the harness sees. Upstream's `NodeBinding`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;NodeBinding&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopNodes.cs)

## Properties

<a id="E2E_Desktop_NodeBinding_Actions_"></a>
<a id="E2E_Desktop_NodeBinding_Actions"></a>

### Actions


```csharp
public required IReadOnlyList<string> Actions { get; init; }
```


The actions the driver says the element takes (`Click`, `SetValue`, `Expand`, ...).

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_NodeBinding_Id_"></a>
<a id="E2E_Desktop_NodeBinding_Id"></a>

### Id


```csharp
public required string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_NodeBinding_Interactive_"></a>
<a id="E2E_Desktop_NodeBinding_Interactive"></a>

### Interactive


```csharp
public bool Interactive { get; init; }
```


Read with `-i`, whose ids and look-alike counts a check of the same control must read the same way to compare.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_NodeBinding_Likeness_"></a>
<a id="E2E_Desktop_NodeBinding_Likeness"></a>

### Likeness


```csharp
public required string Likeness { get; init; }
```


How many look-alikes the node and each of its ancestors have among their siblings, root first (`/1/2/1`): a look-alike found again by
its role and place is the same one only if no twin around it came or went.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_NodeBinding_Name_"></a>
<a id="E2E_Desktop_NodeBinding_Name"></a>

### Name


```csharp
public string? Name { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_NodeBinding_OffscreenItems_"></a>
<a id="E2E_Desktop_NodeBinding_OffscreenItems"></a>

### OffscreenItems


```csharp
public bool OffscreenItems { get; init; }
```


Read with the out-of-view items of long lists listed (a locator's read), which a check of the same control must read the same way to compare.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_NodeBinding_Rect_"></a>
<a id="E2E_Desktop_NodeBinding_Rect"></a>

### Rect


```csharp
public Rect? Rect { get; init; }
```


The node's box in the window, which finds it again where its id cannot (a look-alike's).

**Value:** `Rect?`

<a id="E2E_Desktop_NodeBinding_Ref_"></a>
<a id="E2E_Desktop_NodeBinding_Ref"></a>

### Ref


```csharp
public string? Ref { get; init; }
```


The driver's snapshot-qualified ref (`@s8f3k2p9:e3`); null for a node it gives none, such as static text.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_NodeBinding_Role_"></a>
<a id="E2E_Desktop_NodeBinding_Role"></a>

### Role


```csharp
public string? Role { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_NodeBinding_ScrolledOut_"></a>
<a id="E2E_Desktop_NodeBinding_ScrolledOut"></a>

### ScrolledOut


```csharp
public bool ScrolledOut { get; init; }
```


Hidden only because a scroll area holds it out of view, which a scroll into view can undo; one in a minimized window, under a hidden
ancestor, or with no size stays hidden whatever scrolls.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_NodeBinding_Stable_"></a>
<a id="E2E_Desktop_NodeBinding_Stable"></a>

### Stable


```csharp
public bool Stable { get; init; }
```


Whether the id comes from the node's identity and every ancestor's, and so names it in the next snapshot too; a look-alike's, or one inside
a look-alike, is new in every snapshot.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_NodeBinding_States_"></a>
<a id="E2E_Desktop_NodeBinding_States"></a>

### States


```csharp
public required NodeStates States { get; init; }
```


**Value:** [NodeStates](/api/E2E.Engine/NodeStates/)

<a id="E2E_Desktop_NodeBinding_TestId_"></a>
<a id="E2E_Desktop_NodeBinding_TestId"></a>

### TestId


```csharp
public string? TestId { get; init; }
```


The developer id (`AXIdentifier`), which a look-alike found again by its place must still carry.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_NodeBinding_WindowId_"></a>
<a id="E2E_Desktop_NodeBinding_WindowId"></a>

### WindowId


```csharp
public string? WindowId { get; init; }
```


The window the snapshot read the node in.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
