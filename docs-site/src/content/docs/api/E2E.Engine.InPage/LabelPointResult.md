---
title: "LabelPointResult"
description: "A viewport point, as scrollTarget answers one."
editUrl: false
prev: false
next: false
sidebar:
  label: "LabelPointResult"
  hidden: true
---

<a id="E2E_Engine_InPage_LabelPointResult"></a>

Namespace: [E2E.Engine.InPage](/api/E2E.Engine.InPage/)


```csharp
public sealed record LabelPointResult : IEquatable<LabelPointResult>
```


A viewport point, as `scrollTarget` answers one.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;LabelPointResult&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/InPage/NodeOps.cs)

## Properties

<a id="E2E_Engine_InPage_LabelPointResult_X_"></a>
<a id="E2E_Engine_InPage_LabelPointResult_X"></a>

### X


```csharp
[JsonPropertyName("x")]
public double X { get; init; }
```


X in the viewport.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_InPage_LabelPointResult_Y_"></a>
<a id="E2E_Engine_InPage_LabelPointResult_Y"></a>

### Y


```csharp
[JsonPropertyName("y")]
public double Y { get; init; }
```


Y in the viewport.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
