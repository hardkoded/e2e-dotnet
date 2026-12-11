---
title: "EnginePointerActions"
description: "What PerformAt honors (upstream's EnginePointerActions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EnginePointerActions"
  hidden: true
---

<a id="E2E_Engine_EnginePointerActions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EnginePointerActions : IEquatable<EnginePointerActions>
```


What [PerformAt](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_PerformAt) honors (upstream's `EnginePointerActions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EnginePointerActions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EnginePointerActions_Kinds_"></a>
<a id="E2E_Engine_EnginePointerActions_Kinds"></a>

### Kinds


```csharp
public required IReadOnlyList<string> Kinds { get; init; }
```


The pointer action kinds [PerformAt](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_PerformAt) honors.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
