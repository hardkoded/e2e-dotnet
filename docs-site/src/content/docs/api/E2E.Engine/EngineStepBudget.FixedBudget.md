---
title: "EngineStepBudget.FixedBudget"
description: "A fixed time."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStepBudget.FixedBudget"
  hidden: true
---

<a id="E2E_Engine_EngineStepBudget_FixedBudget"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineStepBudget.FixedBudget : EngineStepBudget, IEquatable<EngineStepBudget>, IEquatable<EngineStepBudget.FixedBudget>
```


A fixed time.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineStepBudget](/api/E2E.Engine/EngineStepBudget/)

**Implements:** [IEquatable&lt;EngineStepBudget&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineStepBudget.FixedBudget&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtension.cs)

## Constructors

<a id="E2E_Engine_EngineStepBudget_FixedBudget__ctor_"></a>
<a id="E2E_Engine_EngineStepBudget_FixedBudget__ctor_System_TimeSpan_"></a>

### FixedBudget(TimeSpan)


```csharp
public FixedBudget(TimeSpan Timeout)
```


A fixed time.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |

## Properties

<a id="E2E_Engine_EngineStepBudget_FixedBudget_Timeout_"></a>
<a id="E2E_Engine_EngineStepBudget_FixedBudget_Timeout"></a>

### Timeout


```csharp
public TimeSpan Timeout { get; init; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)
