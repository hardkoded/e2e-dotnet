---
title: "TargetConfig"
description: "One entry of targets. The port drives the web, ios, and android platforms."
editUrl: false
prev: false
next: false
sidebar:
  label: "TargetConfig"
  hidden: true
---

<a id="E2E_TargetConfig"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class TargetConfig
```


One entry of `targets`. The port drives the `web`, `ios`, and `android` platforms.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/E2EConfig.cs)

## Properties

<a id="E2E_TargetConfig_App_"></a>
<a id="E2E_TargetConfig_App"></a>

### App


```csharp
public required AppConfig App { get; init; }
```


**Value:** [AppConfig](/api/E2E/AppConfig/)

<a id="E2E_TargetConfig_AppIdentity_"></a>
<a id="E2E_TargetConfig_AppIdentity"></a>

### AppIdentity


```csharp
public string? AppIdentity { get; init; }
```


Names the app under test (upstream's `appIdentity`): recordings and saved sessions are reused only for the same app. Unset, the
engine names it: the URL's origin and path, `service:<name>`, or a bundle id or build path. Never share one across apps.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TargetConfig_Engine_"></a>
<a id="E2E_TargetConfig_Engine"></a>

### Engine


```csharp
public IEngineDefinition? Engine { get; init; }
```


The v2 engine this target runs, when it was set in code with `E2EConfig.WithTarget(string, Engine{TWorkerData})`.
Null for a JSON target, whose engine its platform chooses.

**Value:** [IEngineDefinition](/api/E2E.Engine/IEngineDefinition/)

<a id="E2E_TargetConfig_EngineHandle_"></a>
<a id="E2E_TargetConfig_EngineHandle"></a>

### EngineHandle


```csharp
public EngineHandle? EngineHandle { get; init; }
```


The engine handle this target runs (upstream's `engine` of a target, `defineEngine(...)`); null for a JSON
target, whose engine its platform chooses. `WithTarget` sets it. The runner,
`E2EFixture`, and `E2EHost.OpenAsync` run it as it is. Explore, mcp, and doctor drive it as it is (doctor runs its
[Doctor](/api/E2E.Engine/EngineHandle/#E2E_Engine_EngineHandle_Doctor)); `Launch.LaunchAsync` takes it as its first argument too.
.NET-only name: `Engine` is also the namespace of the engine types.

**Value:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

<a id="E2E_TargetConfig_Environment_"></a>
<a id="E2E_TargetConfig_Environment"></a>

### Environment


```csharp
public string Environment { get; init; }
```


What the target is: `test`, `staging`, or `production` (upstream's `environment`). Defaults to `test`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TargetConfig_FailOnAppError_"></a>
<a id="E2E_TargetConfig_FailOnAppError"></a>

### FailOnAppError


```csharp
public bool FailOnAppError { get; init; }
```


Whether a test on this target fails when the app threw an error nothing caught (upstream's `failOnAppError` resolved): the target's
own, else the config's, else false. A test's or group's own wins over it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_TargetConfig_Name_"></a>
<a id="E2E_TargetConfig_Name"></a>

### Name


```csharp
public required string Name { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TargetConfig_Needs_"></a>
<a id="E2E_TargetConfig_Needs"></a>

### Needs


```csharp
public IReadOnlyList<string> Needs { get; init; }
```


The names of `services` this target uses (upstream's `needs`): a service with `autoStart: false` starts only when a target lists its name here, and only this target sees its value.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

The service [Service](/api/E2E/AppConfig/#E2E_AppConfig_Service) names is needed too, and listed first (upstream's `resolveNeeds`).

<a id="E2E_TargetConfig_Platform_"></a>
<a id="E2E_TargetConfig_Platform"></a>

### Platform


```csharp
public required string Platform { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TargetConfig_Trace_"></a>
<a id="E2E_TargetConfig_Trace"></a>

### Trace


```csharp
public ResolvedRecording Trace { get; init; }
```


Which attempts write `trace.md`: `E2E_TRACE`, else this target's `trace`, else the config's, else `retain-on-failure`.

**Value:** [ResolvedRecording](/api/E2E/ResolvedRecording/)

<a id="E2E_TargetConfig_Video_"></a>
<a id="E2E_TargetConfig_Video"></a>

### Video


```csharp
public ResolvedRecording Video { get; init; }
```


Which attempts record a video: `E2E_VIDEO`, else this target's `video`, else the config's, else `off`.

**Value:** [ResolvedRecording](/api/E2E/ResolvedRecording/)
