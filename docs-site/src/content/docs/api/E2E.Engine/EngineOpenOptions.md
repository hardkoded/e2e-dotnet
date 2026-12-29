---
title: "EngineOpenOptions"
description: "Handed to Open (upstream's EngineOpenOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineOpenOptions"
  hidden: true
---

<a id="E2E_Engine_EngineOpenOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineOpenOptions : IEquatable<EngineOpenOptions>
```


Handed to [Open](/api/E2E.Engine/EngineWorker/#E2E_Engine_EngineWorker_Open) (upstream's `EngineOpenOptions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineOpenOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineOpenOptions_AttemptId_"></a>
<a id="E2E_Engine_EngineOpenOptions_AttemptId"></a>

### AttemptId


```csharp
public string? AttemptId { get; init; }
```


The id of the attempt the handle serves. Name what the handle leases or records outside the machine by it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineOpenOptions_BasicAuth_"></a>
<a id="E2E_Engine_EngineOpenOptions_BasicAuth"></a>

### BasicAuth


```csharp
public EngineBasicAuth? BasicAuth { get; init; }
```


Resolved HTTP Basic credentials for the app's origin, when the target's app declares `basicAuth`.

**Value:** [EngineBasicAuth](/api/E2E.Engine/EngineBasicAuth/)

<a id="E2E_Engine_EngineOpenOptions_OnEvent_"></a>
<a id="E2E_Engine_EngineOpenOptions_OnEvent"></a>

### OnEvent


```csharp
public Action<EngineEvent>? OnEvent { get; init; }
```


Unprompted events on this handle: what the app did, where it went, what failed. Upstream's `onEvent`.

**Value:** [Action&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EngineOpenOptions_OnTiming_"></a>
<a id="E2E_Engine_EngineOpenOptions_OnTiming"></a>

### OnTiming


```csharp
public Action<string, double>? OnTiming { get; init; }
```


Takes one completed phase in milliseconds, named with a fixed `mobile.*`-style label, when the run is debugging
(`E2E_DEBUG`, the port's `--debug`). Null otherwise. Upstream's `EngineLaunchOptions.onTiming`. Keep arguments and
app content out of phase names.

**Value:** [Action&lt;string, double&gt;](https://learn.microsoft.com/dotnet/api/system.action-2)

<a id="E2E_Engine_EngineOpenOptions_Overrides_"></a>
<a id="E2E_Engine_EngineOpenOptions_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


The engine-specific settings for this client alone, as upstream's `EngineLaunchOptions.overrides`.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EngineOpenOptions_Signal_"></a>
<a id="E2E_Engine_EngineOpenOptions_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Aborts with the attempt, and when [Open](/api/E2E.Engine/EngineWorker/#E2E_Engine_EngineWorker_Open) exceeds the launch timeout. Upstream's `signal`.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Engine_EngineOpenOptions_Traced_"></a>
<a id="E2E_Engine_EngineOpenOptions_Traced"></a>

### Traced


```csharp
public bool Traced { get; init; }
```


The handle keeps a trace: the engine may emit `snapshot` events.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
