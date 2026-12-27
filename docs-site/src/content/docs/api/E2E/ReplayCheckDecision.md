---
title: "ReplayCheckDecision"
description: "What a RecordChecks proposal answers: the checks it accepted, or why the proposal was rejected (upstream's ReplayCheck[] | string)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReplayCheckDecision"
  hidden: true
---

<a id="E2E_ReplayCheckDecision"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public readonly record struct ReplayCheckDecision : IEquatable<ReplayCheckDecision>
```


What a [RecordChecks](/api/E2E/StepExecutorContext/#E2E_StepExecutorContext_RecordChecks) proposal answers: the checks it accepted, or why the proposal was rejected
(upstream's `ReplayCheck[] | string`).

**Implements:** [IEquatable&lt;ReplayCheckDecision&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Executor.cs)

## Constructors

<a id="E2E_ReplayCheckDecision__ctor_"></a>
<a id="E2E_ReplayCheckDecision__ctor_System_Collections_Generic_IReadOnlyList_E2E_ReplayCheck__System_String_"></a>

### `ReplayCheckDecision(IReadOnlyList<ReplayCheck>?, string?)`


```csharp
public ReplayCheckDecision(IReadOnlyList<ReplayCheck>? Checks, string? Rejection = null)
```


What a [RecordChecks](/api/E2E/StepExecutorContext/#E2E_StepExecutorContext_RecordChecks) proposal answers: the checks it accepted, or why the proposal was rejected
(upstream's `ReplayCheck[] | string`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Checks` | [IReadOnlyList&lt;ReplayCheck&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `Rejection` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_ReplayCheckDecision_Checks_"></a>
<a id="E2E_ReplayCheckDecision_Checks"></a>

### Checks


```csharp
public IReadOnlyList<ReplayCheck>? Checks { get; init; }
```


**Value:** [IReadOnlyList&lt;ReplayCheck&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ReplayCheckDecision_Rejection_"></a>
<a id="E2E_ReplayCheckDecision_Rejection"></a>

### Rejection


```csharp
public string? Rejection { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_ReplayCheckDecision_Reject_"></a>
<a id="E2E_ReplayCheckDecision_Reject_System_String_"></a>

### Reject(string)


```csharp
public static ReplayCheckDecision Reject(string rejection)
```


A proposal the session rejected, with the reason the agent reads.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `rejection` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [ReplayCheckDecision](./)
