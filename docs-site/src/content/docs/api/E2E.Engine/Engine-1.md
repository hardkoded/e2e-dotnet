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
public sealed record Engine<TWorkerData> : IEngineDefinition, IEquatable<Engine<TWorkerData>>
```


The body of one target under contract v2 (upstream's `Engine`, `engine/index.ts`): static facts, run setup, and an optional
`Start`. What a target can do is graded from the handle [Open](/api/E2E.Engine/EngineWorker/#E2E_Engine_EngineWorker_Open) returns.

**Type parameters**

| Name | Description |
| --- | --- |
| `TWorkerData` | Upstream's `WorkerData`. |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEngineDefinition](/api/E2E.Engine/IEngineDefinition/), [IEquatable&lt;Engine&lt;TWorkerData&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_Engine_1_AppIdentity_"></a>
<a id="E2E_Engine_Engine_1_AppIdentity"></a>

### AppIdentity


```csharp
public required Func<EngineAppDeclaration, string, string> AppIdentity { get; init; }
```


Names the app under test when the target or `launch()` sets no `appIdentity`, from the declared app and the project root; see
`AppIdentity`. Upstream's `appIdentity`.

**Value:** [Func&lt;EngineAppDeclaration, string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_Engine_1_Doctor_"></a>
<a id="E2E_Engine_Engine_1_Doctor"></a>

### Doctor


```csharp
public Func<EngineDoctorInfo, Task<IReadOnlyList<EngineDoctorCheck>>>? Doctor { get; init; }
```


Read-only checks of this machine for `e2e doctor`: never install, launch, lease, or start anything a check could instead look up. A
check that cannot tell reports nothing rather than guess. A throw is reported as one failed check of the target.

**Value:** [Func&lt;EngineDoctorInfo, Task&lt;IReadOnlyList&lt;EngineDoctorCheck&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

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

<a id="E2E_Engine_Engine_1_ReplayProfile_"></a>
<a id="E2E_Engine_Engine_1_ReplayProfile"></a>

### ReplayProfile


```csharp
public Func<object?, JsonObject?>? ReplayProfile { get; init; }
```


Effective non-secret settings that distinguish replays, including factory defaults: return a plain object of the values that change
what the agent sees, or null for the default settings. Upstream's `replayProfile`. It only affects agent replay; it does not
restrict storage transfer. Left unset, the launch overrides are the profile.

**Value:** [Func&lt;object, JsonObject&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_Engine_1_Secrets_"></a>
<a id="E2E_Engine_Engine_1_Secrets"></a>

### Secrets


```csharp
public IReadOnlyList<Secret>? Secrets { get; init; }
```


The secrets the engine's options hold, as handles; each name is kept once (upstream's `secrets`, `engine/index.ts`).

**Value:** [IReadOnlyList&lt;Secret&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_Engine_1_Sibling_"></a>
<a id="E2E_Engine_Engine_1_Sibling"></a>

### Sibling


```csharp
public Func<Engine<TWorkerData>>? Sibling { get; init; }
```


.NET-only: a fresh engine with the same options, so a host on it is isolated from this one's (upstream's `sibling` lives on the engine
handle `defineEngine` returns; here the engine is the handle). `context.create()` hosts the context it makes on one. Without it the
engine cannot host a second context beside the test's.

**Value:** [Func&lt;Engine&lt;TWorkerData&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1)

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

<a id="E2E_Engine_Engine_1_Validate_"></a>
<a id="E2E_Engine_Engine_1_Validate"></a>

### Validate


```csharp
public Action<EngineAppDeclaration, EngineValidateOptions>? Validate { get; init; }
```


Checks the app a target declares, at config load. Throw `INVALID_CONFIG` for a field the platform needs and the target left out, or one
it cannot drive.

**Value:** [Action&lt;EngineAppDeclaration, EngineValidateOptions&gt;](https://learn.microsoft.com/dotnet/api/system.action-2)

<a id="E2E_Engine_Engine_1_Version_"></a>
<a id="E2E_Engine_Engine_1_Version"></a>

### Version


```csharp
public required string Version { get; init; }
```


Implementation version, recorded as provenance and part of the trace cache identity.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
