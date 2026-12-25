---
title: "EngineStartOptions"
description: "Passed to StartAsync once per test attempt."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStartOptions"
  hidden: true
---

<a id="E2E_Engine_EngineStartOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class EngineStartOptions
```


Passed to `StartAsync` once per test attempt.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Properties

<a id="E2E_Engine_EngineStartOptions_ActionTimeout_"></a>
<a id="E2E_Engine_EngineStartOptions_ActionTimeout"></a>

### ActionTimeout


```csharp
public TimeSpan ActionTimeout { get; init; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Engine_EngineStartOptions_AllPermissions_"></a>
<a id="E2E_Engine_EngineStartOptions_AllPermissions"></a>

### AllPermissions


```csharp
public bool AllPermissions { get; init; }
```


`app.permissions: 'all'`: grant every permission the engine can grant, in place of [Permissions](#E2E_Engine_EngineStartOptions_Permissions) (upstream's
`EngineAppInfo.allPermissions`). Only an engine whose [GrantsAllPermissions](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_GrantsAllPermissions) is true receives it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineStartOptions_AppLog_"></a>
<a id="E2E_Engine_EngineStartOptions_AppLog"></a>

### AppLog


```csharp
public Action<AppLogEntry>? AppLog { get; init; }
```


Takes one line of what the app did on its own, such as console output, an exception nothing caught, or a failed request, for
the attempt's trace. Upstream's `EngineAttemptContext.appLog`. An engine may report from the moment it starts, before any
step records; the harness redacts and bounds each line, and a sink that throws never fails the attempt.

**Value:** [Action&lt;AppLogEntry&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EngineStartOptions_AppPath_"></a>
<a id="E2E_Engine_EngineStartOptions_AppPath"></a>

### AppPath


```csharp
public string? AppPath { get; init; }
```


The build to install, as the target declared it, relative to [ProjectRoot](#E2E_Engine_EngineStartOptions_ProjectRoot) (upstream's `EngineAppInfo.appPath`).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_ArtifactsDir_"></a>
<a id="E2E_Engine_EngineStartOptions_ArtifactsDir"></a>

### ArtifactsDir


```csharp
public string? ArtifactsDir { get; init; }
```


The attempt's artifact directory: where a recording of the attempt is written, under `video`. Upstream's
`EngineAttemptContext.artifactsDir`. An engine that records video needs it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_AttemptId_"></a>
<a id="E2E_Engine_EngineStartOptions_AttemptId"></a>

### AttemptId


```csharp
public string? AttemptId { get; init; }
```


The attempt's id, for naming what an engine leases for it at a hosted service. Defaults to a new one per start.
Upstream's `EngineAttemptContext.attemptId`. [E2ESession](/api/E2E/E2ESession/) sets it, and the same id is the [AttemptId](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_AttemptId)
of every call that takes a context.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_BaseUrl_"></a>
<a id="E2E_Engine_EngineStartOptions_BaseUrl"></a>

### BaseUrl


```csharp
public string? BaseUrl { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_BasicAuth_"></a>
<a id="E2E_Engine_EngineStartOptions_BasicAuth"></a>

### BasicAuth


```csharp
public EngineBasicAuth? BasicAuth { get; init; }
```


The target's `app.basicAuth`: the credentials an engine answers a challenge from the app's origin with. The harness hands
them to the start alone, resolved: a [Secret](/api/E2E/Secret/) password is replaced by its plaintext before the engine sees it, and
the password is registered for redaction under its secret's name (a plain password as `<target>.basicAuth.password`).
[EngineAppInfo](/api/E2E.Engine/EngineAppInfo/) and the declaration `Validate` reads never carry it. Upstream's
`EngineOpenOptions.basicAuth`.

**Value:** [EngineBasicAuth](/api/E2E.Engine/EngineBasicAuth/)

<a id="E2E_Engine_EngineStartOptions_BundleId_"></a>
<a id="E2E_Engine_EngineStartOptions_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


The installed app to launch, as the target declared it (upstream's `EngineAppInfo.bundleId`). Unset for a target without one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_Download_"></a>
<a id="E2E_Engine_EngineStartOptions_Download"></a>

### Download


```csharp
public Func<EngineDownload, Task>? Download { get; init; }
```


Takes a download the app finished, for the attempt's report. Upstream's `{ type: 'download' }` engine event. Null when the
attempt keeps no report; an engine then reports none.

**Value:** [Func&lt;EngineDownload, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineStartOptions_Env_"></a>
<a id="E2E_Engine_EngineStartOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string?>? Env { get; init; }
```


The run's environment: where a hosted service's provider reads its token from, with what the engine's prepare left in it.
An engine that leases for the one attempt it starts, as [WebEngineAdapter](/api/E2E.Engine/WebEngineAdapter/) does, reads it to prepare that run; it defaults
to the process environment.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EngineStartOptions_Environment_"></a>
<a id="E2E_Engine_EngineStartOptions_Environment"></a>

### Environment


```csharp
public Action<IReadOnlyDictionary<string, string>>? Environment { get; init; }
```


Takes the facts the engine learns about what the attempt runs on, such as the browser and its user agent, for the attempt's
trace. Upstream's `EngineAttemptContext.environment`. An engine tells it at most a few times an attempt, and never
fails the attempt for it.

**Value:** [Action&lt;IReadOnlyDictionary&lt;string, string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EngineStartOptions_Headed_"></a>
<a id="E2E_Engine_EngineStartOptions_Headed"></a>

### Headed


```csharp
public bool Headed { get; init; }
```


Whether the run asked for a visible surface (`--headed`). .NET-only place: upstream hands it to `init` ([Headed](/api/E2E.Engine/EngineInitInfo/#E2E_Engine_EngineInitInfo_Headed)),
which the port does not call per worker, so a session start carries it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineStartOptions_HostId_"></a>
<a id="E2E_Engine_EngineStartOptions_HostId"></a>

### HostId


```csharp
public string? HostId { get; init; }
```


The `launch()` host this worker belongs to; hosts name their targets alike, so this keeps them apart. Upstream's `EngineInitInfo.hostId`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_LaunchArgumentValues_"></a>
<a id="E2E_Engine_EngineStartOptions_LaunchArgumentValues"></a>

### LaunchArgumentValues


```csharp
public IReadOnlyDictionary<string, LaunchArgumentValue>? LaunchArgumentValues { get; init; }
```


Arguments every fresh launch passes the app, when the target declared them as an object of argument name to value (upstream's
`EngineAppInfo.launchArgumentValues`); the engine spells them for its launch command.

**Value:** [IReadOnlyDictionary&lt;string, LaunchArgumentValue&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EngineStartOptions_LaunchArguments_"></a>
<a id="E2E_Engine_EngineStartOptions_LaunchArguments"></a>

### LaunchArguments


```csharp
public IReadOnlyList<string>? LaunchArguments { get; init; }
```


Arguments every fresh launch passes the app (upstream's `EngineAppInfo.launchArguments`).

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_EngineStartOptions_LinkBase_"></a>
<a id="E2E_Engine_EngineStartOptions_LinkBase"></a>

### LinkBase


```csharp
public string? LinkBase { get; init; }
```


The link base `app.open(path)` joins a path to on a device, as the target declared it (upstream's `app.linkBase`). Unset for a target without one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_Log_"></a>
<a id="E2E_Engine_EngineStartOptions_Log"></a>

### Log


```csharp
public Action<string>? Log { get; init; }
```


Takes a progress line the engine logs while it starts, as [Log](/api/E2E.Engine/EngineInitInfo/#E2E_Engine_EngineInitInfo_Log) does. .NET-only place, as [Headed](#E2E_Engine_EngineStartOptions_Headed):
upstream's `init` takes it.

**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EngineStartOptions_Navigation_"></a>
<a id="E2E_Engine_EngineStartOptions_Navigation"></a>

### Navigation


```csharp
public Action<string>? Navigation { get; init; }
```


Takes one line saying where the app went on its own, such as `navigated to /checkout` or `the app opened a new tab at /help`.
Upstream's `EngineAttemptContext.navigation`. A navigation the engine started itself is not told: its step says it.

**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EngineStartOptions_OnEvent_"></a>
<a id="E2E_Engine_EngineStartOptions_OnEvent"></a>

### OnEvent


```csharp
public Action<EngineEvent>? OnEvent { get; init; }
```


Takes what the handle reports as it runs (`notice`, `error`, and the app's events), as [OnEvent](/api/E2E.Engine/EngineOpenOptions/#E2E_Engine_EngineOpenOptions_OnEvent)
does. .NET-only, temporary: an in-tree engine reports beside its other sinks until it moves onto [EngineSessionHandle](/api/E2E.Engine/EngineSessionHandle/), which
opens with [OnEvent](/api/E2E.Engine/EngineOpenOptions/#E2E_Engine_EngineOpenOptions_OnEvent) alone. A sink that throws never fails the attempt.

**Value:** [Action&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EngineStartOptions_OnTiming_"></a>
<a id="E2E_Engine_EngineStartOptions_OnTiming"></a>

### OnTiming


```csharp
public Action<string, double>? OnTiming { get; init; }
```


Takes one completed phase in milliseconds, named with a fixed `mobile.*`-style label, when the run is debugging
(`E2E_DEBUG`, the port's `--debug`). Null otherwise. Upstream's `EngineOpenOptions.onTiming`. Keep arguments and
app content out of phase names.

**Value:** [Action&lt;string, double&gt;](https://learn.microsoft.com/dotnet/api/system.action-2)

<a id="E2E_Engine_EngineStartOptions_Overrides_"></a>
<a id="E2E_Engine_EngineStartOptions_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


The engine-specific settings of the client this attempt starts, as upstream's `EngineLaunchOptions.overrides`.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EngineStartOptions_Permissions_"></a>
<a id="E2E_Engine_EngineStartOptions_Permissions"></a>

### Permissions


```csharp
public IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; init; }
```


The permissions the app holds, by name: the target's `app.permissions` (upstream's `EngineAppInfo.permissions`). What each
state means is the engine's. A browser grants each name to every page of the attempt and takes `grant` only.

**Value:** [IReadOnlyDictionary&lt;string, AppPermissionState&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EngineStartOptions_ProjectRoot_"></a>
<a id="E2E_Engine_EngineStartOptions_ProjectRoot"></a>

### ProjectRoot


```csharp
public string? ProjectRoot { get; init; }
```


Anchors the files the engine options name, such as an init script's `Path`. Defaults to the working directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_RunId_"></a>
<a id="E2E_Engine_EngineStartOptions_RunId"></a>

### RunId


```csharp
public string? RunId { get; init; }
```


The id of the run the attempt belongs to. Upstream's `EngineAttemptContext.runId`. [E2ESession](/api/E2E/E2ESession/) sets it; the same id is the [RunId](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_RunId) of every call that takes a context.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStartOptions_Screen_"></a>
<a id="E2E_Engine_EngineStartOptions_Screen"></a>

### Screen


```csharp
public Action<Observation>? Screen { get; init; }
```


Takes the screen an action left, for the attempt's trace. Upstream's `EngineAttemptContext.screen`. Null when the
attempt keeps no trace, and an engine then takes no screen. An engine may read the screen on the action's path; it never
fails the action for it, and a sink that throws never fails the attempt.

**Value:** [Action&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Engine_EngineStartOptions_TargetName_"></a>
<a id="E2E_Engine_EngineStartOptions_TargetName"></a>

### TargetName


```csharp
public string? TargetName { get; init; }
```


The target's name, for the errors an engine raises about its `app`. Upstream's `EngineInitContext.targetName`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
