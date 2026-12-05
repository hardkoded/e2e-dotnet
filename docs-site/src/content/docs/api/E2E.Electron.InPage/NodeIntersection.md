---
title: "NodeIntersection"
description: "What viewportIntersection answers."
editUrl: false
prev: false
next: false
sidebar:
  label: "NodeIntersection"
  hidden: true
---

<a id="E2E_Electron_InPage_NodeIntersection"></a>

Namespace: [E2E.Electron.InPage](/api/E2E.Electron.InPage/)


```csharp
public sealed record NodeIntersection : IEquatable<NodeIntersection>
```


What `viewportIntersection` answers.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;NodeIntersection&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InPage/NodeOps.cs)

## Properties

<a id="E2E_Electron_InPage_NodeIntersection_Intersects_"></a>
<a id="E2E_Electron_InPage_NodeIntersection_Intersects"></a>

### Intersects


```csharp
[JsonPropertyName("intersects")]
public bool Intersects { get; init; }
```


Whether any of the box is inside the window.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_InPage_NodeIntersection_Ratio_"></a>
<a id="E2E_Electron_InPage_NodeIntersection_Ratio"></a>

### Ratio


```csharp
[JsonPropertyName("ratio")]
public double Ratio { get; init; }
```


How much of the box is inside the window, 0 to 1.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
