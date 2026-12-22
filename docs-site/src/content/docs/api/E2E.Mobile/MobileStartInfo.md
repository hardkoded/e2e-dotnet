---
title: "MobileStartInfo"
description: "What a worker's start is given: which target and worker slot it serves, and the environment prepare left."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileStartInfo"
  hidden: true
---

<a id="E2E_Mobile_MobileStartInfo"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobileStartInfo : IEquatable<MobileStartInfo>
```


What a worker's start is given: which target and worker slot it serves, and the environment `prepare` left.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobileStartInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileEngineAdapter.cs)

## Properties

<a id="E2E_Mobile_MobileStartInfo_ActionTimeout_"></a>
<a id="E2E_Mobile_MobileStartInfo_ActionTimeout"></a>

### ActionTimeout


```csharp
public TimeSpan ActionTimeout { get; init; }
```


The budget of one input. Upstream reads it per call, from `operation.timeoutMs`; see `ActionTimeout`.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Mobile_MobileStartInfo_ArtifactsDir_"></a>
<a id="E2E_Mobile_MobileStartInfo_ArtifactsDir"></a>

### ArtifactsDir


```csharp
public string? ArtifactsDir { get; init; }
```


The attempt's artifact directory: where a video is written. Null for a worker started without one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileStartInfo_AttemptId_"></a>
<a id="E2E_Mobile_MobileStartInfo_AttemptId"></a>

### AttemptId


```csharp
public string AttemptId { get; init; }
```


The attempt's id, which a provider that records names the recording by. Upstream's `EngineAttemptContext.attemptId`. Defaults to a new one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileStartInfo_Env_"></a>
<a id="E2E_Mobile_MobileStartInfo_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string?> Env { get; init; }
```


The environment the worker reads its binding from, never the process environment.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobileStartInfo_Environment_"></a>
<a id="E2E_Mobile_MobileStartInfo_Environment"></a>

### Environment


```csharp
public Action<IReadOnlyDictionary<string, string>>? Environment { get; init; }
```


Takes the facts about what the attempt runs on. Upstream's `EngineAttemptContext.environment`.

**Value:** [Action&lt;IReadOnlyDictionary&lt;string, string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Mobile_MobileStartInfo_HostId_"></a>
<a id="E2E_Mobile_MobileStartInfo_HostId"></a>

### HostId


```csharp
public string? HostId { get; init; }
```


The `launch()` host this worker belongs to; the target is held by one host.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileStartInfo_Log_"></a>
<a id="E2E_Mobile_MobileStartInfo_Log"></a>

### Log


```csharp
public Action<string> Log { get; init; }
```


**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Mobile_MobileStartInfo_OnTiming_"></a>
<a id="E2E_Mobile_MobileStartInfo_OnTiming"></a>

### OnTiming


```csharp
public Action<string, double>? OnTiming { get; init; }
```


Takes one completed phase in milliseconds, named `mobile.*`, with `E2E_DEBUG`. Upstream's `EngineOpenOptions.onTiming`.

**Value:** [Action&lt;string, double&gt;](https://learn.microsoft.com/dotnet/api/system.action-2)

<a id="E2E_Mobile_MobileStartInfo_Overrides_"></a>
<a id="E2E_Mobile_MobileStartInfo_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


Engine-specific settings for this launch, as upstream's `EngineLaunchOptions.overrides`: [Device](/api/E2E.Mobile/MobileLaunchOptions/#E2E_Mobile_MobileLaunchOptions_Device) names a local device.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Mobile_MobileStartInfo_ProjectRoot_"></a>
<a id="E2E_Mobile_MobileStartInfo_ProjectRoot"></a>

### ProjectRoot


```csharp
public string ProjectRoot { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileStartInfo_ReceiptDir_"></a>
<a id="E2E_Mobile_MobileStartInfo_ReceiptDir"></a>

### ReceiptDir


```csharp
public string? ReceiptDir { get; init; }
```


The directory the worker keeps its storage cleanup receipts in, shared by the workers of a run and by a replacement worker. Upstream's `MobileResource.receiptDir`. Default: the one `prepare` made, else one of the worker's own.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileStartInfo_RunId_"></a>
<a id="E2E_Mobile_MobileStartInfo_RunId"></a>

### RunId


```csharp
public string RunId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileStartInfo_Screen_"></a>
<a id="E2E_Mobile_MobileStartInfo_Screen"></a>

### Screen


```csharp
public Action<Observation>? Screen { get; init; }
```


Takes the screen a locate matched against, for the attempt's trace. Upstream's `EngineAttemptContext.screen`.

**Value:** [Action&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Mobile_MobileStartInfo_TargetName_"></a>
<a id="E2E_Mobile_MobileStartInfo_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileStartInfo_WorkerSlot_"></a>
<a id="E2E_Mobile_MobileStartInfo_WorkerSlot"></a>

### WorkerSlot


```csharp
public int WorkerSlot { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
