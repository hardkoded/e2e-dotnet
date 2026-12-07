---
title: "AttemptFinishedEvent"
description: "Upstream's attempt-finished fact: an attempt of an ordinary or setup test ended, before the next retry starts and before the test's test-finished, which carr..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AttemptFinishedEvent"
  hidden: true
---

<a id="E2E_Reports_AttemptFinishedEvent"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record AttemptFinishedEvent : RunEventFact, IEquatable<RunEventFact>, IEquatable<AttemptFinishedEvent>
```


Upstream's `attempt-finished` fact: an attempt of an ordinary or setup test ended, before the next retry starts and before the test's
`test-finished`, which carries every attempt in full. An attempt has none when it never began, as when a `beforeAll` hook
failed before the test's session opened; the final report records that skip.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [RunEventFact](/api/E2E.Reports/RunEventFact/)

**Implements:** [IEquatable&lt;RunEventFact&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;AttemptFinishedEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_AttemptFinishedEvent__ctor_"></a>
<a id="E2E_Reports_AttemptFinishedEvent__ctor_System_String_System_String_System_Int32_System_String_E2E_Reports_RunEventAttempt_"></a>

### AttemptFinishedEvent(string, string, int, string, RunEventAttempt)


```csharp
public AttemptFinishedEvent(string TestId, string Agent, int Repeat, string Target, RunEventAttempt Attempt)
```


Upstream's `attempt-finished` fact: an attempt of an ordinary or setup test ended, before the next retry starts and before the test's
`test-finished`, which carries every attempt in full. An attempt has none when it never began, as when a `beforeAll` hook
failed before the test's session opened; the final report records that skip.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `TestId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Agent` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Repeat` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Target` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Attempt` | [RunEventAttempt](/api/E2E.Reports/RunEventAttempt/) |  |

## Properties

<a id="E2E_Reports_AttemptFinishedEvent_Agent_"></a>
<a id="E2E_Reports_AttemptFinishedEvent_Agent"></a>

### Agent


```csharp
public string Agent { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_AttemptFinishedEvent_Attempt_"></a>
<a id="E2E_Reports_AttemptFinishedEvent_Attempt"></a>

### Attempt


```csharp
public RunEventAttempt Attempt { get; init; }
```


**Value:** [RunEventAttempt](/api/E2E.Reports/RunEventAttempt/)

<a id="E2E_Reports_AttemptFinishedEvent_Repeat_"></a>
<a id="E2E_Reports_AttemptFinishedEvent_Repeat"></a>

### Repeat


```csharp
public int Repeat { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_AttemptFinishedEvent_Target_"></a>
<a id="E2E_Reports_AttemptFinishedEvent_Target"></a>

### Target


```csharp
public string Target { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_AttemptFinishedEvent_TestId_"></a>
<a id="E2E_Reports_AttemptFinishedEvent_TestId"></a>

### TestId


```csharp
public string TestId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
