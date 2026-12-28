---
title: "EngineStartOptions<TWorkerData>"
description: "Handed to Start, once per worker or host (upstream's EngineStartOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStartOptions<TWorkerData>"
  hidden: true
---

<a id="E2E_Engine_EngineStartOptions_1"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineStartOptions<TWorkerData> : IEquatable<EngineStartOptions<TWorkerData>>
```


Handed to `Start`, once per worker or host (upstream's `EngineStartOptions`).

**Type parameters**

| Name | Description |
| --- | --- |
| `TWorkerData` | Upstream's `WorkerData`. |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineStartOptions&lt;TWorkerData&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineStartOptions_1_App_"></a>
<a id="E2E_Engine_EngineStartOptions_1_App"></a>

### App


```csharp
public EngineAppInfo? App { get; init; }
```


The app the target declares, as upstream's `EngineStartOptions.app`: what an engine shared by two targets reads its target's build from.

**Value:** [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/)

<a id="E2E_Engine_EngineStartOptions_1_Env_"></a>
<a id="E2E_Engine_EngineStartOptions_1_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string?>? Env { get; init; }
```


The run's environment: the run's own variables (`LaunchOptions.Env`, `RunOptions.Env`, `E2EFixture.RunEnvironment`), or the
process environment when the run sets none. The web engine's worker hands it to its browser provider when it starts on its own, as
upstream's `process.env`. .NET-only: upstream's `EngineStartOptions` carries no environment.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EngineStartOptions_1_GetReservedResources_"></a>
<a id="E2E_Engine_EngineStartOptions_1_GetReservedResources"></a>

### GetReservedResources


```csharp
public Func<CancellationToken, Task<IReadOnlyList<string>>>? GetReservedResources { get; init; }
```


Returns IDs currently reserved for this engine. Call it with the start's signal each time an extra resource is needed. Upstream's
`getReservedResources`.

**Value:** [Func&lt;CancellationToken, Task&lt;IReadOnlyList&lt;string&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineStartOptions_1_Headed_"></a>
<a id="E2E_Engine_EngineStartOptions_1_Headed"></a>

### Headed


```csharp
public bool Headed { get; init; }
```


The run asked for a visible surface (`--headed`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineStartOptions_1_OnEvent_"></a>
<a id="E2E_Engine_EngineStartOptions_1_OnEvent"></a>

### OnEvent


```csharp
public required Action<EngineEvent.Notice> OnEvent { get; init; }
```


One `notice`: a line of progress, streamed to the reporter. Keep secrets out of it.

**Value:** [Action&lt;EngineEvent.Notice&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EngineStartOptions_1_Overrides_"></a>
<a id="E2E_Engine_EngineStartOptions_1_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


Settings for a dedicated runtime only; shared runtimes use the engine defaults. Upstream's `EngineStartOptions.overrides`.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EngineStartOptions_1_ProjectRoot_"></a>
<a id="E2E_Engine_EngineStartOptions_1_ProjectRoot"></a>

### ProjectRoot


```csharp
public string? ProjectRoot { get; init; }
```


Directory relative paths in options resolve against.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_1_Signal_"></a>
<a id="E2E_Engine_EngineStartOptions_1_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Aborts on interrupt and when the start exceeds the launch timeout.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Engine_EngineStartOptions_1_Worker_"></a>
<a id="E2E_Engine_EngineStartOptions_1_Worker"></a>

### Worker


```csharp
public TWorkerData? Worker { get; init; }
```


This worker's entry of `Workers`; a replacement worker gets the same one. Default when `Prepare` returned none.

**Value:** `TWorkerData`
