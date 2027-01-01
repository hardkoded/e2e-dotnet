---
title: "NodeBox"
description: "A node's box in viewport CSS pixels, as stableBox answers it."
editUrl: false
prev: false
next: false
sidebar:
  label: "NodeBox"
  hidden: true
---

<a id="E2E_Engine_InPage_NodeBox"></a>

Namespace: [E2E.Engine.InPage](/api/E2E.Engine.InPage/)


```csharp
public sealed record NodeBox : IEquatable<NodeBox>
```


A node's box in viewport CSS pixels, as `stableBox` answers it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;NodeBox&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/InPage/NodeOps.cs)

## Properties

<a id="E2E_Engine_InPage_NodeBox_Height_"></a>
<a id="E2E_Engine_InPage_NodeBox_Height"></a>

### Height


```csharp
[JsonPropertyName("height")]
public double Height { get; init; }
```


The box's height.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_InPage_NodeBox_Width_"></a>
<a id="E2E_Engine_InPage_NodeBox_Width"></a>

### Width


```csharp
[JsonPropertyName("width")]
public double Width { get; init; }
```


The box's width.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_InPage_NodeBox_X_"></a>
<a id="E2E_Engine_InPage_NodeBox_X"></a>

### X


```csharp
[JsonPropertyName("x")]
public double X { get; init; }
```


X in the viewport.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_InPage_NodeBox_Y_"></a>
<a id="E2E_Engine_InPage_NodeBox_Y"></a>

### Y


```csharp
[JsonPropertyName("y")]
public double Y { get; init; }
```


Y in the viewport.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
