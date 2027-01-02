---
title: "StableBoxResult"
description: "What stableBox answers."
editUrl: false
prev: false
next: false
sidebar:
  label: "StableBoxResult"
  hidden: true
---

<a id="E2E_Engine_InPage_StableBoxResult"></a>

Namespace: [E2E.Engine.InPage](/api/E2E.Engine.InPage/)


```csharp
public sealed record StableBoxResult : IEquatable<StableBoxResult>
```


What `stableBox` answers.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;StableBoxResult&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/InPage/NodeOps.cs)

## Properties

<a id="E2E_Engine_InPage_StableBoxResult_Box_"></a>
<a id="E2E_Engine_InPage_StableBoxResult_Box"></a>

### Box


```csharp
[JsonPropertyName("box")]
public NodeBox? Box { get; init; }
```


The box a pointer reaches the node through; null when it has none.

**Value:** [NodeBox](/api/E2E.Engine.InPage/NodeBox/)

<a id="E2E_Engine_InPage_StableBoxResult_Moving_"></a>
<a id="E2E_Engine_InPage_StableBoxResult_Moving"></a>

### Moving


```csharp
[JsonPropertyName("moving")]
public bool Moving { get; init; }
```


Whether the box still moved between the frames it was read in.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
