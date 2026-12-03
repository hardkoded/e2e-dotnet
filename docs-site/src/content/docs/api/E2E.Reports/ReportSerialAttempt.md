---
title: "ReportSerialAttempt"
description: "One attempt of a serial group, with the attempt of each member in it (upstream's ReportSerialAttempt)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReportSerialAttempt"
  hidden: true
---

<a id="E2E_Reports_ReportSerialAttempt"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ReportSerialAttempt : IEquatable<ReportSerialAttempt>
```


One attempt of a serial group, with the attempt of each member in it (upstream's `ReportSerialAttempt`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReportSerialAttempt&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Properties

<a id="E2E_Reports_ReportSerialAttempt_Artifacts_"></a>
<a id="E2E_Reports_ReportSerialAttempt_Artifacts"></a>

### Artifacts


```csharp
public IReadOnlyList<ArtifactRecord> Artifacts { get; init; }
```


**Value:** [IReadOnlyList&lt;ArtifactRecord&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportSerialAttempt_Cleanup_"></a>
<a id="E2E_Reports_ReportSerialAttempt_Cleanup"></a>

### Cleanup


```csharp
public AttemptCleanup Cleanup { get; init; }
```


**Value:** [AttemptCleanup](/api/E2E.Reports/AttemptCleanup/)

<a id="E2E_Reports_ReportSerialAttempt_CutRetry_"></a>
<a id="E2E_Reports_ReportSerialAttempt_CutRetry"></a>

### CutRetry


```csharp
public bool CutRetry { get; init; }
```


The retry was interrupted, or it never reached its members, so the member records are not the verdict. False in older reports.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Reports_ReportSerialAttempt_DurationMs_"></a>
<a id="E2E_Reports_ReportSerialAttempt_DurationMs"></a>

### DurationMs


```csharp
public long DurationMs { get; init; }
```


**Value:** [long](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Reports_ReportSerialAttempt_Environment_"></a>
<a id="E2E_Reports_ReportSerialAttempt_Environment"></a>

### Environment


```csharp
public IReadOnlyDictionary<string, string>? Environment { get; init; }
```


What the engine said the attempt ran on. Null when it said nothing.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Reports_ReportSerialAttempt_Error_"></a>
<a id="E2E_Reports_ReportSerialAttempt_Error"></a>

### Error


```csharp
public ReportError? Error { get; init; }
```


**Value:** [ReportError](/api/E2E.Reports/ReportError/)

<a id="E2E_Reports_ReportSerialAttempt_Id_"></a>
<a id="E2E_Reports_ReportSerialAttempt_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


A UUID version 7.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportSerialAttempt_Index_"></a>
<a id="E2E_Reports_ReportSerialAttempt_Index"></a>

### Index


```csharp
public int Index { get; init; }
```


Zero-based.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_ReportSerialAttempt_Members_"></a>
<a id="E2E_Reports_ReportSerialAttempt_Members"></a>

### Members


```csharp
public IReadOnlyList<ReportSerialMember> Members { get; init; }
```


**Value:** [IReadOnlyList&lt;ReportSerialMember&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportSerialAttempt_SecondaryErrors_"></a>
<a id="E2E_Reports_ReportSerialAttempt_SecondaryErrors"></a>

### SecondaryErrors


```csharp
public IReadOnlyList<ReportError> SecondaryErrors { get; init; }
```


**Value:** [IReadOnlyList&lt;ReportError&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportSerialAttempt_StartedAt_"></a>
<a id="E2E_Reports_ReportSerialAttempt_StartedAt"></a>

### StartedAt


```csharp
public DateTimeOffset StartedAt { get; init; }
```


**Value:** [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

<a id="E2E_Reports_ReportSerialAttempt_Status_"></a>
<a id="E2E_Reports_ReportSerialAttempt_Status"></a>

### Status


```csharp
public AttemptStatus Status { get; init; }
```


**Value:** [AttemptStatus](/api/E2E.Reports/AttemptStatus/)
