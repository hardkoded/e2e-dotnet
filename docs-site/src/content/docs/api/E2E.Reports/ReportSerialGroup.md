---
title: "ReportSerialGroup"
description: "A serial group over all its attempts (upstream's ReportSerialGroup)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReportSerialGroup"
  hidden: true
---

<a id="E2E_Reports_ReportSerialGroup"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ReportSerialGroup : IEquatable<ReportSerialGroup>
```


A serial group over all its attempts (upstream's `ReportSerialGroup`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReportSerialGroup&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Properties

<a id="E2E_Reports_ReportSerialGroup_Agent_"></a>
<a id="E2E_Reports_ReportSerialGroup_Agent"></a>

### Agent


```csharp
public string? Agent { get; init; }
```


The configured agent this variant of the group ran as. Null in older reports.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportSerialGroup_Attempts_"></a>
<a id="E2E_Reports_ReportSerialGroup_Attempts"></a>

### Attempts


```csharp
public IReadOnlyList<ReportSerialAttempt> Attempts { get; init; }
```


**Value:** [IReadOnlyList&lt;ReportSerialAttempt&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportSerialGroup_DeclarationIndex_"></a>
<a id="E2E_Reports_ReportSerialGroup_DeclarationIndex"></a>

### DeclarationIndex


```csharp
public int DeclarationIndex { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_ReportSerialGroup_File_"></a>
<a id="E2E_Reports_ReportSerialGroup_File"></a>

### File


```csharp
public string File { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportSerialGroup_Id_"></a>
<a id="E2E_Reports_ReportSerialGroup_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportSerialGroup_MemberTestIds_"></a>
<a id="E2E_Reports_ReportSerialGroup_MemberTestIds"></a>

### MemberTestIds


```csharp
public IReadOnlyList<string> MemberTestIds { get; init; }
```


**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportSerialGroup_Platform_"></a>
<a id="E2E_Reports_ReportSerialGroup_Platform"></a>

### Platform


```csharp
public string Platform { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportSerialGroup_Repeat_"></a>
<a id="E2E_Reports_ReportSerialGroup_Repeat"></a>

### Repeat


```csharp
public int? Repeat { get; init; }
```


Which run of the group this is under repeated runs: 0 for the first. Null in older reports.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_ReportSerialGroup_SerialId_"></a>
<a id="E2E_Reports_ReportSerialGroup_SerialId"></a>

### SerialId


```csharp
public string SerialId { get; init; }
```


The id the group keeps over its targets, agents, and repeats.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportSerialGroup_Skip_"></a>
<a id="E2E_Reports_ReportSerialGroup_Skip"></a>

### Skip


```csharp
public SkipInfo? Skip { get; init; }
```


Why the whole group skipped; present only when [Status](#E2E_Reports_ReportSerialGroup_Status) is [Skipped](/api/E2E.Reports/ResultStatus/#E2E_Reports_ResultStatus_Skipped).

**Value:** [SkipInfo](/api/E2E.Reports/SkipInfo/)

<a id="E2E_Reports_ReportSerialGroup_Source_"></a>
<a id="E2E_Reports_ReportSerialGroup_Source"></a>

### Source


```csharp
public ReportSource Source { get; init; }
```


**Value:** [ReportSource](/api/E2E.Reports/ReportSource/)

<a id="E2E_Reports_ReportSerialGroup_Status_"></a>
<a id="E2E_Reports_ReportSerialGroup_Status"></a>

### Status


```csharp
public ResultStatus Status { get; init; }
```


**Value:** [ResultStatus](/api/E2E.Reports/ResultStatus/)

<a id="E2E_Reports_ReportSerialGroup_TargetId_"></a>
<a id="E2E_Reports_ReportSerialGroup_TargetId"></a>

### TargetId


```csharp
public string TargetId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportSerialGroup_TitlePath_"></a>
<a id="E2E_Reports_ReportSerialGroup_TitlePath"></a>

### TitlePath


```csharp
public IReadOnlyList<string> TitlePath { get; init; }
```


**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
