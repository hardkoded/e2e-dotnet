---
title: "ScrollTargetResult"
description: "What scrollTarget answers. Upstream's return shape of scrollTarget."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScrollTargetResult"
  hidden: true
---

<a id="E2E_Electron_InPage_ScrollTargetResult"></a>

Namespace: [E2E.Electron.InPage](/api/E2E.Electron.InPage/)


```csharp
public sealed record ScrollTargetResult : IEquatable<ScrollTargetResult>
```


What `scrollTarget` answers. Upstream's return shape of `scrollTarget`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ScrollTargetResult&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InPage/NodeOps.cs)

## Properties

<a id="E2E_Electron_InPage_ScrollTargetResult_Blocked_"></a>
<a id="E2E_Electron_InPage_ScrollTargetResult_Blocked"></a>

### Blocked


```csharp
[JsonPropertyName("blocked")]
public bool Blocked { get; init; }
```


Whether a `touch-action` stops the pan where the finger starts.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_InPage_ScrollTargetResult_Extent_"></a>
<a id="E2E_Electron_InPage_ScrollTargetResult_Extent"></a>

### Extent


```csharp
[JsonPropertyName("extent")]
public double Extent { get; init; }
```


The client size along the swipe axis of the container that scrolls there.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Electron_InPage_ScrollTargetResult_HasContainer_"></a>
<a id="E2E_Electron_InPage_ScrollTargetResult_HasContainer"></a>

### HasContainer


```csharp
[JsonPropertyName("hasContainer")]
public bool HasContainer { get; init; }
```


Whether a container scrolls at the anchor.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_InPage_ScrollTargetResult_InFrame_"></a>
<a id="E2E_Electron_InPage_ScrollTargetResult_InFrame"></a>

### InFrame


```csharp
[JsonPropertyName("inFrame")]
public bool InFrame { get; init; }
```


Whether a frame takes the touch at the anchor.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_InPage_ScrollTargetResult_Start_"></a>
<a id="E2E_Electron_InPage_ScrollTargetResult_Start"></a>

### Start


```csharp
[JsonPropertyName("start")]
public LabelPointResult? Start { get; init; }
```


The point the finger goes down at, or null when a page-only swipe cannot start there.

**Value:** [LabelPointResult](/api/E2E.Electron.InPage/LabelPointResult/)
