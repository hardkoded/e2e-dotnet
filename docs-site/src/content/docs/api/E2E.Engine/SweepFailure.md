---
title: "SweepFailure"
description: "A lease whose release failed in ReleaseEachAsync, with its error's message (upstream SweepOutcome.failed)."
editUrl: false
prev: false
next: false
sidebar:
  label: "SweepFailure"
  hidden: true
---

<a id="E2E_Engine_SweepFailure"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record SweepFailure : IEquatable<SweepFailure>
```


A lease whose release failed in `ReleaseEachAsync`, with its error's message (upstream `SweepOutcome.failed`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;SweepFailure&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Sweep.cs)

## Constructors

<a id="E2E_Engine_SweepFailure__ctor_"></a>
<a id="E2E_Engine_SweepFailure__ctor_System_String_System_String_"></a>

### SweepFailure(string, string)


```csharp
public SweepFailure(string Id, string Reason)
```


A lease whose release failed in `ReleaseEachAsync`, with its error's message (upstream `SweepOutcome.failed`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Id` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Reason` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Engine_SweepFailure_Id_"></a>
<a id="E2E_Engine_SweepFailure_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SweepFailure_Reason_"></a>
<a id="E2E_Engine_SweepFailure_Reason"></a>

### Reason


```csharp
public string Reason { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
