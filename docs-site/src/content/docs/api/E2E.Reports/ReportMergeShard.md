---
title: "ReportMergeShard"
description: "One source shard combined into a merged report, in ascending shard index order (upstream's ReportMergeShard)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReportMergeShard"
  hidden: true
---

<a id="E2E_Reports_ReportMergeShard"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ReportMergeShard : IEquatable<ReportMergeShard>
```


One source shard combined into a merged report, in ascending shard index order (upstream's `ReportMergeShard`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReportMergeShard&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Properties

<a id="E2E_Reports_ReportMergeShard_Changes_"></a>
<a id="E2E_Reports_ReportMergeShard_Changes"></a>

### Changes


```csharp
public ReportChanges? Changes { get; init; }
```


The source shard's `run.changes`, when present.

**Value:** [ReportChanges](/api/E2E.Reports/ReportChanges/)

<a id="E2E_Reports_ReportMergeShard_ConfigDigest_"></a>
<a id="E2E_Reports_ReportMergeShard_ConfigDigest"></a>

### ConfigDigest


```csharp
public string ConfigDigest { get; init; }
```


The source shard's `run.project.configDigest`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportMergeShard_ExitCode_"></a>
<a id="E2E_Reports_ReportMergeShard_ExitCode"></a>

### ExitCode


```csharp
public int ExitCode { get; init; }
```


The source shard run's exit code.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_ReportMergeShard_Filters_"></a>
<a id="E2E_Reports_ReportMergeShard_Filters"></a>

### Filters


```csharp
public IReadOnlyList<ReportFilter>? Filters { get; init; }
```


The source shard's `run.filters`, when present.

**Value:** [IReadOnlyList&lt;ReportFilter&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_ReportMergeShard_Id_"></a>
<a id="E2E_Reports_ReportMergeShard_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


The source shard run's `run.id`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportMergeShard_Index_"></a>
<a id="E2E_Reports_ReportMergeShard_Index"></a>

### Index


```csharp
public int Index { get; init; }
```


One-based shard index (`--shard index/total`).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_ReportMergeShard_Status_"></a>
<a id="E2E_Reports_ReportMergeShard_Status"></a>

### Status


```csharp
public ReportRunStatus Status { get; init; }
```


The source shard run's final status.

**Value:** [ReportRunStatus](/api/E2E/ReportRunStatus/)
