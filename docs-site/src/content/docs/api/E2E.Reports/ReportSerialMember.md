---
title: "ReportSerialMember"
description: "One member of a serial group in one attempt of the group (upstream's ReportSerialMember)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReportSerialMember"
  hidden: true
---

<a id="E2E_Reports_ReportSerialMember"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ReportSerialMember : IEquatable<ReportSerialMember>
```


One member of a serial group in one attempt of the group (upstream's `ReportSerialMember`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReportSerialMember&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Properties

<a id="E2E_Reports_ReportSerialMember_AppLog_"></a>
<a id="E2E_Reports_ReportSerialMember_AppLog"></a>

### AppLog


```csharp
public IReadOnlyList<AppLogRecord>? AppLog { get; init; }
```


What the app logged during the member, as on an attempt. Null when it logged nothing.

**Value:** [IReadOnlyList&lt;AppLogRecord&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportSerialMember_DurationMs_"></a>
<a id="E2E_Reports_ReportSerialMember_DurationMs"></a>

### DurationMs


```csharp
public long DurationMs { get; init; }
```


**Value:** [long](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Reports_ReportSerialMember_Error_"></a>
<a id="E2E_Reports_ReportSerialMember_Error"></a>

### Error


```csharp
public ReportError? Error { get; init; }
```


**Value:** [ReportError](/api/E2E.Reports/ReportError/)

<a id="E2E_Reports_ReportSerialMember_Failure_"></a>
<a id="E2E_Reports_ReportSerialMember_Failure"></a>

### Failure


```csharp
public FailureEvidence? Failure { get; init; }
```


What the runner saw when the member's failure landed.

**Value:** [FailureEvidence](/api/E2E.Reports/FailureEvidence/)

<a id="E2E_Reports_ReportSerialMember_Id_"></a>
<a id="E2E_Reports_ReportSerialMember_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportSerialMember_Index_"></a>
<a id="E2E_Reports_ReportSerialMember_Index"></a>

### Index


```csharp
public int Index { get; init; }
```


The order of the member in the group, from 0.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_ReportSerialMember_Ran_"></a>
<a id="E2E_Reports_ReportSerialMember_Ran"></a>

### Ran


```csharp
[JsonIgnore]
public bool Ran { get; }
```


Whether the member's record is a run of its body: every record but a skip the runner wrote for a member it never started. A member that
skipped itself started its body (upstream's `memberRan`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Reports_ReportSerialMember_SecondaryErrors_"></a>
<a id="E2E_Reports_ReportSerialMember_SecondaryErrors"></a>

### SecondaryErrors


```csharp
public IReadOnlyList<ReportError> SecondaryErrors { get; init; }
```


**Value:** [IReadOnlyList&lt;ReportError&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportSerialMember_Skip_"></a>
<a id="E2E_Reports_ReportSerialMember_Skip"></a>

### Skip


```csharp
public SkipInfo? Skip { get; init; }
```


**Value:** [SkipInfo](/api/E2E.Reports/SkipInfo/)

<a id="E2E_Reports_ReportSerialMember_StartedAt_"></a>
<a id="E2E_Reports_ReportSerialMember_StartedAt"></a>

### StartedAt


```csharp
public DateTimeOffset StartedAt { get; init; }
```


**Value:** [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

<a id="E2E_Reports_ReportSerialMember_Status_"></a>
<a id="E2E_Reports_ReportSerialMember_Status"></a>

### Status


```csharp
public AttemptStatus Status { get; init; }
```


**Value:** [AttemptStatus](/api/E2E.Reports/AttemptStatus/)

<a id="E2E_Reports_ReportSerialMember_Steps_"></a>
<a id="E2E_Reports_ReportSerialMember_Steps"></a>

### Steps


```csharp
public IReadOnlyList<ReportStep> Steps { get; init; }
```


The steps the member ran; a member skipped at selection has none.

**Value:** [IReadOnlyList&lt;ReportStep&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportSerialMember_TestId_"></a>
<a id="E2E_Reports_ReportSerialMember_TestId"></a>

### TestId


```csharp
public string TestId { get; init; }
```


The id of the member's test ([TestId](/api/E2E.Reports/ReportResult/#E2E_Reports_ReportResult_TestId)).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
