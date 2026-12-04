---
title: "ReportShard"
description: "One shard of a run split Total ways, Index counted from 1 (upstream's ReportShard)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReportShard"
  hidden: true
---

<a id="E2E_Reports_ReportShard"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ReportShard : IEquatable<ReportShard>
```


One shard of a run split [Total](#E2E_Reports_ReportShard_Total) ways, [Index](#E2E_Reports_ReportShard_Index) counted from 1 (upstream's `ReportShard`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReportShard&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Constructors

<a id="E2E_Reports_ReportShard__ctor_"></a>
<a id="E2E_Reports_ReportShard__ctor_System_Int32_System_Int32_"></a>

### ReportShard(int, int)


```csharp
public ReportShard(int Index, int Total)
```


One shard of a run split [Total](#E2E_Reports_ReportShard_Total) ways, [Index](#E2E_Reports_ReportShard_Index) counted from 1 (upstream's `ReportShard`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | One-based shard index. |
| `Total` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | How many shards the run was split into. |

## Properties

<a id="E2E_Reports_ReportShard_Index_"></a>
<a id="E2E_Reports_ReportShard_Index"></a>

### Index


```csharp
public int Index { get; init; }
```


One-based shard index.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_ReportShard_Total_"></a>
<a id="E2E_Reports_ReportShard_Total"></a>

### Total


```csharp
public int Total { get; init; }
```


How many shards the run was split into.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
