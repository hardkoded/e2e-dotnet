---
title: "Engine<TWorkerData>"
description: "The body of one target under contract v2 (upstream's Engine, engine/index.ts): static facts, run setup, and an optional Start. What a target can do is graded..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Engine<TWorkerData>"
  hidden: true
---

<a id="E2E_Engine_Engine_1"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record Engine<TWorkerData> : IEquatable<Engine<TWorkerData>>
```


The body of one target under contract v2 (upstream's `Engine`, `engine/index.ts`): static facts, run setup, and an optional
`Start`. What a target can do is graded from the handle [Open](/api/E2E.Engine/EngineWorker/#E2E_Engine_EngineWorker_Open) returns. `Validate` and `Doctor`
arrive with their own ports (#3281).

**Type parameters**

| Name | Description |
| --- | --- |
| `TWorkerData` | Upstream's `WorkerData`. |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;Engine&lt;TWorkerData&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_Engine_1_Name_"></a>
<a id="E2E_Engine_Engine_1_Name"></a>

### Name


```csharp
public required string Name { get; init; }
```


Engine name, for diagnostics.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_Engine_1_Platform_"></a>
<a id="E2E_Engine_Engine_1_Platform"></a>

### Platform


```csharp
public required string Platform { get; init; }
```


Platform label this engine drives (`web`, `ios`, `android`, or a label of the engine's own).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_Engine_1_Prepare_"></a>
<a id="E2E_Engine_Engine_1_Prepare"></a>

### Prepare


```csharp
public Func<EnginePrepareOptions, Task<EnginePrepareResult<TWorkerData>>>? Prepare { get; init; }
```


Gets ready before any worker starts: download a browser, build a device pool, lease cloud resources. Outside every budget and the run's clock.
A `Prepare` that throws part-way cleans up its own partial leases before it rethrows.

**Value:** [Func&lt;EnginePrepareOptions, Task&lt;EnginePrepareResult&lt;TWorkerData&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_Engine_1_Start_"></a>
<a id="E2E_Engine_Engine_1_Start"></a>

### Start


```csharp
public Func<EngineStartOptions<TWorkerData>, Task<EngineWorker>>? Start { get; init; }
```


Starts one worker or host scope. Core calls it once per worker (or `launch()` host, MCP session), opens isolated handles through
[Open](/api/E2E.Engine/EngineWorker/#E2E_Engine_EngineWorker_Open), and calls [Dispose](/api/E2E.Engine/EngineWorker/#E2E_Engine_EngineWorker_Dispose) when the worker or host ends. Left out, every handle declares
nothing beside `Dispose`: an engine for tests that drive no UI ([StartEmpty()](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_StartEmpty)).

**Value:** [Func&lt;EngineStartOptions&lt;TWorkerData&gt;, Task&lt;EngineWorker&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_Engine_1_Version_"></a>
<a id="E2E_Engine_Engine_1_Version"></a>

### Version


```csharp
public required string Version { get; init; }
```


Implementation version, recorded as provenance and part of the trace cache identity.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
