---
title: "EngineStepBudget.HarnessBudget"
description: "One of the harness's budgets, by name."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStepBudget.HarnessBudget"
  hidden: true
---

<a id="E2E_Engine_EngineStepBudget_HarnessBudget"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineStepBudget.HarnessBudget : EngineStepBudget, IEquatable<EngineStepBudget>, IEquatable<EngineStepBudget.HarnessBudget>
```


One of the harness's budgets, by name.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineStepBudget](/api/E2E.Engine/EngineStepBudget/)

**Implements:** [IEquatable&lt;EngineStepBudget&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineStepBudget.HarnessBudget&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtension.cs)

## Constructors

<a id="E2E_Engine_EngineStepBudget_HarnessBudget__ctor_"></a>
<a id="E2E_Engine_EngineStepBudget_HarnessBudget__ctor_System_String_"></a>

### HarnessBudget(string)


```csharp
public HarnessBudget(string Name)
```


One of the harness's budgets, by name.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Engine_EngineStepBudget_HarnessBudget_Name_"></a>
<a id="E2E_Engine_EngineStepBudget_HarnessBudget_Name"></a>

### Name


```csharp
public string Name { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
