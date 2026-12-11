---
title: "RawNode"
description: "One node of a driver snapshot. Port of upstream's RawNode."
editUrl: false
prev: false
next: false
sidebar:
  label: "RawNode"
  hidden: true
---

<a id="E2E_Desktop_RawNode"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record RawNode : IEquatable<RawNode>
```


One node of a driver snapshot. Port of upstream's `RawNode`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RawNode&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_RawNode_AvailableActions_"></a>
<a id="E2E_Desktop_RawNode_AvailableActions"></a>

### AvailableActions


```csharp
public IReadOnlyList<string>? AvailableActions { get; init; }
```


**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_RawNode_Bounds_"></a>
<a id="E2E_Desktop_RawNode_Bounds"></a>

### Bounds


```csharp
public Rect? Bounds { get; init; }
```


**Value:** `Rect?`

<a id="E2E_Desktop_RawNode_Children_"></a>
<a id="E2E_Desktop_RawNode_Children"></a>

### Children


```csharp
public IReadOnlyList<RawNode>? Children { get; init; }
```


**Value:** [IReadOnlyList&lt;RawNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_RawNode_ChildrenCount_"></a>
<a id="E2E_Desktop_RawNode_ChildrenCount"></a>

### ChildrenCount


```csharp
public int? ChildrenCount { get; init; }
```


How many children the element has, when the read stopped at the depth limit and listed none of them.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_RawNode_Description_"></a>
<a id="E2E_Desktop_RawNode_Description"></a>

### Description


```csharp
public string? Description { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawNode_Elided_"></a>
<a id="E2E_Desktop_RawNode_Elided"></a>

### Elided


```csharp
[JsonInclude]
public int? Elided { get; }
```


How many children of a long list the read left out because each lies wholly out of view, so none is drawn.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_RawNode_Hint_"></a>
<a id="E2E_Desktop_RawNode_Hint"></a>

### Hint


```csharp
public string? Hint { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawNode_Level_"></a>
<a id="E2E_Desktop_RawNode_Level"></a>

### Level


```csharp
public int? Level { get; init; }
```


A heading's level, from the app's `AXHeadingLevel`.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_RawNode_Name_"></a>
<a id="E2E_Desktop_RawNode_Name"></a>

### Name


```csharp
public string? Name { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawNode_NativeId_"></a>
<a id="E2E_Desktop_RawNode_NativeId"></a>

### NativeId


```csharp
public NativeId? NativeId { get; init; }
```


**Value:** [NativeId](/api/E2E.Desktop/NativeId/)

<a id="E2E_Desktop_RawNode_Placeholder_"></a>
<a id="E2E_Desktop_RawNode_Placeholder"></a>

### Placeholder


```csharp
public string? Placeholder { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawNode_RefId_"></a>
<a id="E2E_Desktop_RawNode_RefId"></a>

### RefId


```csharp
public string? RefId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawNode_Role_"></a>
<a id="E2E_Desktop_RawNode_Role"></a>

### Role


```csharp
public required string Role { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawNode_ScrollAxes_"></a>
<a id="E2E_Desktop_RawNode_ScrollAxes"></a>

### ScrollAxes


```csharp
public IReadOnlyList<string>? ScrollAxes { get; init; }
```


The axes a node offered `Scroll` scrolls along.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_RawNode_States_"></a>
<a id="E2E_Desktop_RawNode_States"></a>

### States


```csharp
public IReadOnlyList<string>? States { get; init; }
```


**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_RawNode_SubtreeTruncated_"></a>
<a id="E2E_Desktop_RawNode_SubtreeTruncated"></a>

### SubtreeTruncated


```csharp
public bool? SubtreeTruncated { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawNode_Value_"></a>
<a id="E2E_Desktop_RawNode_Value"></a>

### Value


```csharp
public string? Value { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
