---
title: "AttemptStartedEvent"
description: "Upstream's attempt-started fact: an attempt of an ordinary or setup test began, the first or a retry, after test-started. A serial group's members report thr..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AttemptStartedEvent"
  hidden: true
---

<a id="E2E_Reports_AttemptStartedEvent"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record AttemptStartedEvent : RunEventFact, IEquatable<RunEventFact>, IEquatable<AttemptStartedEvent>
```


Upstream's `attempt-started` fact: an attempt of an ordinary or setup test began, the first or a retry, after `test-started`. A
serial group's members report through [SerialGroupEvent](/api/E2E.Reports/SerialGroupEvent/) instead. `Index` is counted from 0, as the attempt's
`Index` in the result.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [RunEventFact](/api/E2E.Reports/RunEventFact/)

**Implements:** [IEquatable&lt;RunEventFact&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;AttemptStartedEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_AttemptStartedEvent__ctor_"></a>
<a id="E2E_Reports_AttemptStartedEvent__ctor_System_String_System_String_System_Int32_System_String_System_Int32_"></a>

### AttemptStartedEvent(string, string, int, string, int)


```csharp
public AttemptStartedEvent(string TestId, string Agent, int Repeat, string Target, int Index)
```


Upstream's `attempt-started` fact: an attempt of an ordinary or setup test began, the first or a retry, after `test-started`. A
serial group's members report through [SerialGroupEvent](/api/E2E.Reports/SerialGroupEvent/) instead. `Index` is counted from 0, as the attempt's
`Index` in the result.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `TestId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Agent` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Repeat` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Target` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

## Properties

<a id="E2E_Reports_AttemptStartedEvent_Agent_"></a>
<a id="E2E_Reports_AttemptStartedEvent_Agent"></a>

### Agent


```csharp
public string Agent { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_AttemptStartedEvent_Index_"></a>
<a id="E2E_Reports_AttemptStartedEvent_Index"></a>

### Index


```csharp
public int Index { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_AttemptStartedEvent_Repeat_"></a>
<a id="E2E_Reports_AttemptStartedEvent_Repeat"></a>

### Repeat


```csharp
public int Repeat { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_AttemptStartedEvent_Target_"></a>
<a id="E2E_Reports_AttemptStartedEvent_Target"></a>

### Target


```csharp
public string Target { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_AttemptStartedEvent_TestId_"></a>
<a id="E2E_Reports_AttemptStartedEvent_TestId"></a>

### TestId


```csharp
public string TestId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
