---
title: "EngineActions"
description: "What EngineActions says Perform honors (upstream's EngineActions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineActions"
  hidden: true
---

<a id="E2E_Engine_EngineActions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineActions : IEquatable<EngineActions>
```


What [EngineActions](./) says [Perform](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Perform) honors (upstream's `EngineActions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineActions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineActions_Kinds_"></a>
<a id="E2E_Engine_EngineActions_Kinds"></a>

### Kinds


```csharp
public required IReadOnlyList<string> Kinds { get; init; }
```


The action kinds [Perform](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Perform) honors. Core offers the agent and `screen` exactly these.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_EngineActions_Modifiers_"></a>
<a id="E2E_Engine_EngineActions_Modifiers"></a>

### Modifiers


```csharp
public bool? Modifiers { get; init; }
```


The tap kinds (`tap`, `doubleTap`, `multiTap`, `secondaryTap`) honor modifiers.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
