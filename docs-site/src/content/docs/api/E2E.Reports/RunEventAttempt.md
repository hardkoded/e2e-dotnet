---
title: "RunEventAttempt"
description: "What AttemptFinishedEvent carries of the attempt: its outcome, not its steps or artifacts (upstream's RunEventAttempt)."
editUrl: false
prev: false
next: false
sidebar:
  label: "RunEventAttempt"
  hidden: true
---

<a id="E2E_Reports_RunEventAttempt"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record RunEventAttempt : IEquatable<RunEventAttempt>
```


What [AttemptFinishedEvent](/api/E2E.Reports/AttemptFinishedEvent/) carries of the attempt: its outcome, not its steps or artifacts (upstream's `RunEventAttempt`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RunEventAttempt&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_RunEventAttempt__ctor_"></a>
<a id="E2E_Reports_RunEventAttempt__ctor_System_String_System_Int32_E2E_Reports_AttemptStatus_System_DateTimeOffset_System_Int64_E2E_Reports_ReportError_"></a>

### RunEventAttempt(string, int, AttemptStatus, DateTimeOffset, long, ReportError?)


```csharp
public RunEventAttempt(string Id, int Index, AttemptStatus Status, DateTimeOffset StartedAt, long DurationMs, ReportError? Error = null)
```


What [AttemptFinishedEvent](/api/E2E.Reports/AttemptFinishedEvent/) carries of the attempt: its outcome, not its steps or artifacts (upstream's `RunEventAttempt`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Id` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Status` | [AttemptStatus](/api/E2E.Reports/AttemptStatus/) |  |
| `StartedAt` | [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset) |  |
| `DurationMs` | [long](https://learn.microsoft.com/dotnet/api/system.int64) |  |
| `Error` | [ReportError](/api/E2E.Reports/ReportError/) |  |

## Properties

<a id="E2E_Reports_RunEventAttempt_DurationMs_"></a>
<a id="E2E_Reports_RunEventAttempt_DurationMs"></a>

### DurationMs


```csharp
public long DurationMs { get; init; }
```


**Value:** [long](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Reports_RunEventAttempt_Error_"></a>
<a id="E2E_Reports_RunEventAttempt_Error"></a>

### Error


```csharp
public ReportError? Error { get; init; }
```


**Value:** [ReportError](/api/E2E.Reports/ReportError/)

<a id="E2E_Reports_RunEventAttempt_Id_"></a>
<a id="E2E_Reports_RunEventAttempt_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_RunEventAttempt_Index_"></a>
<a id="E2E_Reports_RunEventAttempt_Index"></a>

### Index


```csharp
public int Index { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_RunEventAttempt_StartedAt_"></a>
<a id="E2E_Reports_RunEventAttempt_StartedAt"></a>

### StartedAt


```csharp
public DateTimeOffset StartedAt { get; init; }
```


**Value:** [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

<a id="E2E_Reports_RunEventAttempt_Status_"></a>
<a id="E2E_Reports_RunEventAttempt_Status"></a>

### Status


```csharp
public AttemptStatus Status { get; init; }
```


**Value:** [AttemptStatus](/api/E2E.Reports/AttemptStatus/)

## Methods

<a id="E2E_Reports_RunEventAttempt_Of_"></a>
<a id="E2E_Reports_RunEventAttempt_Of_E2E_Reports_ReportAttempt_"></a>

### Of(ReportAttempt)


```csharp
public static RunEventAttempt Of(ReportAttempt attempt)
```


The outcome of a finished attempt, as `attempt-finished` carries it (upstream's `toEventAttempt`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `attempt` | [ReportAttempt](/api/E2E.Reports/ReportAttempt/) |  |

**Returns:** [RunEventAttempt](./)
