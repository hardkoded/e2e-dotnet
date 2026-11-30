---
title: "ScrollTargets"
description: "The first scrollable node along each axis, which the observation root's swipe in that direction scrolls."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScrollTargets"
  hidden: true
---

<a id="E2E_Desktop_ScrollTargets"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ScrollTargets : IEquatable<ScrollTargets>
```


The first scrollable node along each axis, which the observation root's swipe in that direction scrolls.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ScrollTargets&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopNodes.cs)

## Constructors

<a id="E2E_Desktop_ScrollTargets__ctor_"></a>
<a id="E2E_Desktop_ScrollTargets__ctor_System_String_System_String_"></a>

### ScrollTargets(string?, string?)


```csharp
public ScrollTargets(string? Vertical, string? Horizontal)
```


The first scrollable node along each axis, which the observation root's swipe in that direction scrolls.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Vertical` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Horizontal` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Desktop_ScrollTargets_Horizontal_"></a>
<a id="E2E_Desktop_ScrollTargets_Horizontal"></a>

### Horizontal


```csharp
public string? Horizontal { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_ScrollTargets_Vertical_"></a>
<a id="E2E_Desktop_ScrollTargets_Vertical"></a>

### Vertical


```csharp
public string? Vertical { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
