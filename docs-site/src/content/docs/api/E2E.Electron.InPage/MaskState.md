---
title: "MaskState"
description: "What the masks cover: how many elements, and where each one is. Upstream's MaskState."
editUrl: false
prev: false
next: false
sidebar:
  label: "MaskState"
  hidden: true
---

<a id="E2E_Electron_InPage_MaskState"></a>

Namespace: [E2E.Electron.InPage](/api/E2E.Electron.InPage/)


```csharp
public sealed record MaskState : IEquatable<MaskState>
```


What the masks cover: how many elements, and where each one is. Upstream's `MaskState`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MaskState&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InPage/Masks.cs)

## Properties

<a id="E2E_Electron_InPage_MaskState_Boxes_"></a>
<a id="E2E_Electron_InPage_MaskState_Boxes"></a>

### Boxes


```csharp
[JsonPropertyName("boxes")]
public string Boxes { get; init; }
```


The masked elements' boxes in the viewport, as one comparable string.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_MaskState_Count_"></a>
<a id="E2E_Electron_InPage_MaskState_Count"></a>

### Count


```csharp
[JsonPropertyName("count")]
public int Count { get; init; }
```


How many elements the masks cover.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_InPage_MaskState_Placed_"></a>
<a id="E2E_Electron_InPage_MaskState_Placed"></a>

### Placed


```csharp
[JsonPropertyName("placed")]
public bool Placed { get; init; }
```


Whether the masks were in place, whole, on top, and over every element: false once their document is gone, or the page took one away.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
