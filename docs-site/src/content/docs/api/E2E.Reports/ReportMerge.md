---
title: "ReportMerge"
description: "Source-shard provenance on a report produced by e2e merge-reports (upstream's ReportMerge)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReportMerge"
  hidden: true
---

<a id="E2E_Reports_ReportMerge"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ReportMerge : IEquatable<ReportMerge>
```


Source-shard provenance on a report produced by `e2e merge-reports` (upstream's `ReportMerge`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReportMerge&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Properties

<a id="E2E_Reports_ReportMerge_ShardDurationMs_"></a>
<a id="E2E_Reports_ReportMerge_ShardDurationMs"></a>

### ShardDurationMs


```csharp
public long ShardDurationMs { get; init; }
```


Sum of each source shard's elapsed duration in milliseconds.

**Value:** [long](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Reports_ReportMerge_Shards_"></a>
<a id="E2E_Reports_ReportMerge_Shards"></a>

### Shards


```csharp
public IReadOnlyList<ReportMergeShard> Shards { get; init; }
```


Source shards in ascending index order.

**Value:** [IReadOnlyList&lt;ReportMergeShard&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
