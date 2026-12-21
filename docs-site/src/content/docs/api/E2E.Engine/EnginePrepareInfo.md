---
title: "EnginePrepareInfo"
description: "The facts handed to an engine's prepare (PrepareAsync), once per run and target in the runner process, before any worker exists. Upstream's EnginePrepareInfo."
editUrl: false
prev: false
next: false
sidebar:
  label: "EnginePrepareInfo"
  hidden: true
---

<a id="E2E_Engine_EnginePrepareInfo"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EnginePrepareInfo : IEquatable<EnginePrepareInfo>
```


The facts handed to an engine's prepare (`PrepareAsync`), once per run and target in the runner
process, before any worker exists. Upstream's `EnginePrepareInfo`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EnginePrepareInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Properties

<a id="E2E_Engine_EnginePrepareInfo_App_"></a>
<a id="E2E_Engine_EnginePrepareInfo_App"></a>

### App


```csharp
public EngineAppInfo? App { get; init; }
```


The app the target declares, as upstream's `EnginePrepareInfo.app`: where an engine reads the build it installs
([AppPath](/api/E2E.Engine/EngineAppInfo/#E2E_Engine_EngineAppInfo_AppPath), relative to [ProjectRoot](#E2E_Engine_EnginePrepareInfo_ProjectRoot)). Null for a caller that supplies none.

**Value:** [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/)

<a id="E2E_Engine_EnginePrepareInfo_Env_"></a>
<a id="E2E_Engine_EnginePrepareInfo_Env"></a>

### Env


```csharp
public required IReadOnlyDictionary<string, string?> Env { get; init; }
```


The run's environment: what every worker is started with. A host may hand the run an environment other than the process's own,
so anything provisioned here that a worker later looks up by environment must be resolved against this, not the process
environment.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EnginePrepareInfo_Headed_"></a>
<a id="E2E_Engine_EnginePrepareInfo_Headed"></a>

### Headed


```csharp
public bool Headed { get; init; }
```


Whether the run would show the surface (`--headed`). Upstream's `headed`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EnginePrepareInfo_HostId_"></a>
<a id="E2E_Engine_EnginePrepareInfo_HostId"></a>

### HostId


```csharp
public string? HostId { get; init; }
```


Set when a `launch()` host holds the target: a token no other host has. Upstream's `hostId`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EnginePrepareInfo_Log_"></a>
<a id="E2E_Engine_EnginePrepareInfo_Log"></a>

### Log


```csharp
public required Action<string> Log { get; init; }
```


Reports one line of progress. A run streams it as a notice to the reporter; the standalone host of `e2e explore` and
`e2e mcp` has no reporter, so it drops the line.

**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EnginePrepareInfo_Overrides_"></a>
<a id="E2E_Engine_EnginePrepareInfo_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


The engine-specific settings of the client this prepare is for, as upstream's `EngineProvisionOptions.overrides`.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EnginePrepareInfo_ProjectRoot_"></a>
<a id="E2E_Engine_EnginePrepareInfo_ProjectRoot"></a>

### ProjectRoot


```csharp
public string? ProjectRoot { get; init; }
```


The directory relative paths in the config resolve against: where an engine resolves a relative option, such as a build to install.
Null leaves it to the working directory. Upstream's `projectRoot`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EnginePrepareInfo_ReservedResources_"></a>
<a id="E2E_Engine_EnginePrepareInfo_ReservedResources"></a>

### ReservedResources


```csharp
public IReadOnlyList<string> ReservedResources { get; init; }
```


Resource ids reserved for this engine across the run (device ids other targets or workers hold), so prepare picks none of them.
Upstream's `reservedResources` of `EngineProvisionOptions`. Empty when nothing is reserved.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_EnginePrepareInfo_RunId_"></a>
<a id="E2E_Engine_EnginePrepareInfo_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


The run id.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EnginePrepareInfo_Signal_"></a>
<a id="E2E_Engine_EnginePrepareInfo_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Upstream's `signal`: aborts when the host abandons the call. Set when the info crosses the engine protocol; a hook the host calls
in process takes its own token, and this stays the default, never canceled.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Engine_EnginePrepareInfo_Slots_"></a>
<a id="E2E_Engine_EnginePrepareInfo_Slots"></a>

### Slots


```csharp
public required int Slots { get; init; }
```


The worker slots the run will start for this target, `0` to [Slots](#E2E_Engine_EnginePrepareInfo_Slots) minus one. Provision for exactly these slots
(boot that many devices of a pool); the workers then find them ready. A standalone attempt, as `e2e explore` and
`e2e mcp` open, prepares one slot.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_EnginePrepareInfo_TargetName_"></a>
<a id="E2E_Engine_EnginePrepareInfo_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


The target being prepared.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
