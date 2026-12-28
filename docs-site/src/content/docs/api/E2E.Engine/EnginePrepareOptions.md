---
title: "EnginePrepareOptions"
description: "Handed to Prepare, once per run and target in the orchestrator process (upstream's EnginePrepareOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EnginePrepareOptions"
  hidden: true
---

<a id="E2E_Engine_EnginePrepareOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EnginePrepareOptions : IEquatable<EnginePrepareOptions>
```


Handed to `Prepare`, once per run and target in the orchestrator process (upstream's `EnginePrepareOptions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EnginePrepareOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EnginePrepareOptions_App_"></a>
<a id="E2E_Engine_EnginePrepareOptions_App"></a>

### App


```csharp
public EngineAppInfo? App { get; init; }
```


The app the target declares, as upstream's `EnginePrepareOptions.app`.

**Value:** [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/)

<a id="E2E_Engine_EnginePrepareOptions_Env_"></a>
<a id="E2E_Engine_EnginePrepareOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string?>? Env { get; init; }
```


The run's environment: the run's own variables (`LaunchOptions.Env`, `RunOptions.Env`, `E2EFixture.RunEnvironment`), or the
process environment when the run sets none. The web engine's `Prepare` hands it to its browser provider, as upstream's
`process.env`. .NET-only: upstream's `EnginePrepareOptions` carries no environment.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EnginePrepareOptions_Headed_"></a>
<a id="E2E_Engine_EnginePrepareOptions_Headed"></a>

### Headed


```csharp
public bool Headed { get; init; }
```


The run asked for a visible surface (`--headed`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EnginePrepareOptions_MaxWorkers_"></a>
<a id="E2E_Engine_EnginePrepareOptions_MaxWorkers"></a>

### MaxWorkers


```csharp
public required int MaxWorkers { get; init; }
```


The most workers the run starts for this target. Provision for at most these.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_EnginePrepareOptions_OnEvent_"></a>
<a id="E2E_Engine_EnginePrepareOptions_OnEvent"></a>

### OnEvent


```csharp
public required Action<EngineEvent.Notice> OnEvent { get; init; }
```


One `notice`: a line of progress, streamed to the reporter.

**Value:** [Action&lt;EngineEvent.Notice&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EnginePrepareOptions_Overrides_"></a>
<a id="E2E_Engine_EnginePrepareOptions_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


The engine-specific settings of the client this prepare is for, as upstream's `EngineProvisionOptions.overrides`.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EnginePrepareOptions_ProjectRoot_"></a>
<a id="E2E_Engine_EnginePrepareOptions_ProjectRoot"></a>

### ProjectRoot


```csharp
public string? ProjectRoot { get; init; }
```


Directory relative paths in options resolve against.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EnginePrepareOptions_ReservedResources_"></a>
<a id="E2E_Engine_EnginePrepareOptions_ReservedResources"></a>

### ReservedResources


```csharp
public IReadOnlyList<string> ReservedResources { get; init; }
```


Resource ids reserved for this engine across the run. Upstream's `reservedResources` of `EngineProvisionOptions`.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_EnginePrepareOptions_RunId_"></a>
<a id="E2E_Engine_EnginePrepareOptions_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


Opaque run id, for a cloud provider's build names and sweep ledgers.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EnginePrepareOptions_Signal_"></a>
<a id="E2E_Engine_EnginePrepareOptions_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Aborts on interrupt only: provisioning has no budget.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Engine_EnginePrepareOptions_TargetName_"></a>
<a id="E2E_Engine_EnginePrepareOptions_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


The target being prepared.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
