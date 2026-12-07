---
title: "CiInfo"
description: "The CI run the tests ran in (upstream's CiInfo, internal/ci.ts): present in CI mode or when a provider names its run, empty when none does. The jobs of one C..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CiInfo"
  hidden: true
---

<a id="E2E_Reports_CiInfo"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record CiInfo : IEquatable<CiInfo>
```


The CI run the tests ran in (upstream's `CiInfo`, `internal/ci.ts`): present in CI mode or when a provider names its run, empty
when none does. The jobs of one CI run share [RunId](#E2E_Reports_CiInfo_RunId).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CiInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Properties

<a id="E2E_Reports_CiInfo_Attempt_"></a>
<a id="E2E_Reports_CiInfo_Attempt"></a>

### Attempt


```csharp
public int? Attempt { get; init; }
```


Which attempt of the run this is, from 1, on GitHub Actions. A rerun of failed jobs raises it on those jobs only.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_CiInfo_Job_"></a>
<a id="E2E_Reports_CiInfo_Job"></a>

### Job


```csharp
public string? Job { get; init; }
```


The job's name in the pipeline.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CiInfo_Provider_"></a>
<a id="E2E_Reports_CiInfo_Provider"></a>

### Provider


```csharp
public string? Provider { get; init; }
```


The CI service the port recognized, such as `github-actions`; null on another CI. An open set: more names may appear.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CiInfo_PullRequest_"></a>
<a id="E2E_Reports_CiInfo_PullRequest"></a>

### PullRequest


```csharp
public int? PullRequest { get; init; }
```


The pull or merge request the run is for.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_CiInfo_RunId_"></a>
<a id="E2E_Reports_CiInfo_RunId"></a>

### RunId


```csharp
public string? RunId { get; init; }
```


The CI run the jobs of one pipeline share: a workflow run, pipeline, workflow, or build id. Present with [Provider](#E2E_Reports_CiInfo_Provider).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CiInfo_Url_"></a>
<a id="E2E_Reports_CiInfo_Url"></a>

### Url


```csharp
public string? Url { get; init; }
```


The CI page of the run.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
