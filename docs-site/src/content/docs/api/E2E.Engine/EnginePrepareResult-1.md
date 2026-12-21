---
title: "EnginePrepareResult<TWorkerData>"
description: "What Prepare provisioned (upstream's EnginePrepareResult)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EnginePrepareResult<TWorkerData>"
  hidden: true
---

<a id="E2E_Engine_EnginePrepareResult_1"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EnginePrepareResult<TWorkerData> : IEquatable<EnginePrepareResult<TWorkerData>>
```


What `Prepare` provisioned (upstream's `EnginePrepareResult`).

**Type parameters**

| Name | Description |
| --- | --- |
| `TWorkerData` | Upstream's `WorkerData`. |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EnginePrepareResult&lt;TWorkerData&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EnginePrepareResult_1_Dispose_"></a>
<a id="E2E_Engine_EnginePrepareResult_1_Dispose"></a>

### Dispose


```csharp
public Func<EngineDisposeOptions, Task>? Dispose { get; init; }
```


Called after the last worker is gone, on every exit path.

**Value:** [Func&lt;EngineDisposeOptions, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EnginePrepareResult_1_Limit_"></a>
<a id="E2E_Engine_EnginePrepareResult_1_Limit"></a>

### Limit


```csharp
public int? Limit { get; init; }
```


The most runtimes this target runs at once, from `0` up, across the run and every dedicated host. Null when the engine has no
known limit. A dedicated host refuses when the limit is full: `UNSUPPORTED_CAPABILITY` when the run's scheduled workers fill it, or
a retryable `ENGINE_FAILURE` when another dedicated host holds the last slot. Upstream's `limit` of `EngineProvisionResult`.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_EnginePrepareResult_1_ReservedResources_"></a>
<a id="E2E_Engine_EnginePrepareResult_1_ReservedResources"></a>

### ReservedResources


```csharp
public IReadOnlyList<string>? ReservedResources { get; init; }
```


Resource ids this prepare reserved for the engine across the run. Upstream's `reservedResources` of `EngineProvisionResult`.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_EnginePrepareResult_1_Workers_"></a>
<a id="E2E_Engine_EnginePrepareResult_1_Workers"></a>

### Workers


```csharp
public IReadOnlyList<TWorkerData>? Workers { get; init; }
```


One entry per worker this engine can serve this run, at most [MaxWorkers](/api/E2E.Engine/EnginePrepareOptions/#E2E_Engine_EnginePrepareOptions_MaxWorkers): the device that worker drives,
the cloud browser it leased. Core hands worker `n` entry `n` as `Worker`. Null when the
engine is unbounded and has nothing to hand over.

**Value:** [IReadOnlyList&lt;TWorkerData&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
