---
title: "DesktopEngineAdapter"
description: "The desktop engine for e2e: a desktop body that implements the core engine contract, validated by the same rules and graded by the same capabilities as any o..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopEngineAdapter"
  hidden: true
---

<a id="E2E_Desktop_DesktopEngineAdapter"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopEngineAdapter : IEngine<DesktopFixtures>, IDoctorEngine, IPreparableEngine, IEngine
```


The desktop engine for e2e: a desktop body that implements the core engine contract, validated by the same rules and graded by the same
capabilities as any other engine. It drives the target's macOS or Windows app on this machine, one worker at a time. A test launches the app with
`app.open()`; every test ends with the app quit. A run that includes this target stops before any test starts on any OS but macOS and Windows.
Port of upstream's `desktop()` in `@e2e-dev/desktop` (`engine.ts`); the session each attempt gets is [DesktopSession](/api/E2E.Desktop/DesktopSession/).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** `IEngine&lt;DesktopFixtures&gt;`, [IDoctorEngine](/api/E2E.Engine/IDoctorEngine/), [IPreparableEngine](/api/E2E.Engine/IPreparableEngine/), [IEngine](/api/E2E.Engine/IEngine/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopEngineAdapter.cs)

## Constructors

<a id="E2E_Desktop_DesktopEngineAdapter__ctor_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter__ctor_E2E_Desktop_DesktopOptions_"></a>

### DesktopEngineAdapter(DesktopOptions?)


```csharp
public DesktopEngineAdapter(DesktopOptions? options = null)
```


Creates the engine. Upstream's `desktop(options)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DesktopOptions](/api/E2E.Desktop/DesktopOptions/) |  |

## Fields

<a id="E2E_Desktop_DesktopEngineAdapter_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "0.0.1"
```


The version of the engine. Upstream's `version`, read from its `package.json`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Desktop_DesktopEngineAdapter_ActionKinds_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_ActionKinds"></a>

### ActionKinds


```csharp
public IReadOnlyCollection<string> ActionKinds { get; }
```


The locator action kinds this engine declares. Upstream's `actions`.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Desktop_DesktopEngineAdapter_ActiveSessions_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_ActiveSessions"></a>

### ActiveSessions


```csharp
public IReadOnlyList<DesktopSession> ActiveSessions { get; }
```


The sessions this engine started that have not ended: the attempts running on it right now. The framework adapters read the test's from it.

**Value:** [IReadOnlyList&lt;DesktopSession&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_DesktopEngineAdapter_Capabilities_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_Capabilities"></a>

### Capabilities


```csharp
public EngineCapabilities Capabilities { get; }
```


Observation, actions, location, a keyboard, the window swipe, screenshots, and the pinned app. No history: a desktop app has no back stack the
engine can see. No video. No tap modifiers: an accessibility press holds no keys.

**Value:** [EngineCapabilities](/api/E2E.Engine/EngineCapabilities/)

<a id="E2E_Desktop_DesktopEngineAdapter_FixtureName_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_FixtureName"></a>

### FixtureName


```csharp
public string? FixtureName { get; }
```


The name of the fixture this engine's sessions contribute (`browser` on a web engine, `device` on a mobile one), known before a session
starts, so a handle can declare its factory up front as upstream's `fixtures` does (`run/fixtures.ts`). .NET-only and transitional,
removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). Null contributes none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DesktopEngineAdapter_Name_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_Name"></a>

### Name


```csharp
public string Name { get; }
```


The engine's name, which the report records in `run.targets[].engine` and the trace cache keys on (upstream's `engine.name`).
Defaults to [Platform](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_Platform), so an engine that does not name itself keeps compiling and keeps its cache key.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DesktopEngineAdapter_Options_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_Options"></a>

### Options


```csharp
public ResolvedDesktopOptions Options { get; }
```


The options with defaults applied.

**Value:** [ResolvedDesktopOptions](/api/E2E.Desktop/ResolvedDesktopOptions/)

<a id="E2E_Desktop_DesktopEngineAdapter_Platform_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_Platform"></a>

### Platform


```csharp
public string Platform { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

The OS the engine drives, `macos` or `windows`. Off both, the label is never used: the run stops in `prepare`.

<a id="E2E_Desktop_DesktopEngineAdapter_PointerActionKinds_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_PointerActionKinds"></a>

### PointerActionKinds


```csharp
public IReadOnlyCollection<string> PointerActionKinds { get; }
```


The pointer action kinds this engine declares: only with `PhysicalInput`. Upstream's `pointerActions`.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Desktop_DesktopEngineAdapter_Version_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_Version"></a>

### Version


```csharp
public string Version { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Desktop_DesktopEngineAdapter_CreateFixtures_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_CreateFixtures_E2E_Engine_IEngineSession_E2E_Session_"></a>

### CreateFixtures(IEngineSession, Session)


```csharp
public DesktopFixtures CreateFixtures(IEngineSession session, Session controls)
```


The fixtures of a session on this engine: nothing of its own. A session no desktop engine started is a `WORKER_PROTOCOL` failure.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [IEngineSession](/api/E2E.Engine/IEngineSession/) |  |
| `controls` | [Session](/api/E2E/Session/) |  |

**Returns:** [DesktopFixtures](/api/E2E.Desktop/DesktopFixtures/)

<a id="E2E_Desktop_DesktopEngineAdapter_DoctorAsync_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_DoctorAsync_E2E_Engine_EngineDoctorInfo_System_Threading_CancellationToken_"></a>

### DoctorAsync(EngineDoctorInfo, CancellationToken)


```csharp
public Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(EngineDoctorInfo info, CancellationToken cancellationToken)
```


The doctor of the desktop engine. Upstream's `doctor`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EngineDoctorInfo](/api/E2E.Engine/EngineDoctorInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;EngineDoctorCheck&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_DesktopEngineAdapter_FinishAsync_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_FinishAsync_E2E_Engine_EngineFinishInfo_System_Threading_CancellationToken_"></a>

### FinishAsync(EngineFinishInfo, CancellationToken)


```csharp
public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken)
```


Nothing outlives an attempt on this engine: each session quits its app and removes its state directory. .NET-only: upstream's engine has no `finish`, and [IPreparableEngine](/api/E2E.Engine/IPreparableEngine/) declares it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EngineFinishInfo](/api/E2E.Engine/EngineFinishInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Desktop_DesktopEngineAdapter_PrepareAsync_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_PrepareAsync_E2E_Engine_EnginePrepareInfo_System_Threading_CancellationToken_"></a>

### PrepareAsync(EnginePrepareInfo, CancellationToken)


```csharp
public Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
```


Loads the native driver once in the runner, so a machine without it fails before any test starts. Upstream's `prepare`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EnginePrepareInfo](/api/E2E.Engine/EnginePrepareInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EnginePrepareResult&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_DesktopEngineAdapter_StartAsync_"></a>
<a id="E2E_Desktop_DesktopEngineAdapter_StartAsync_E2E_Engine_EngineStartOptions_System_Threading_CancellationToken_"></a>

### StartAsync(EngineStartOptions, CancellationToken)


```csharp
public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
```


Starts one attempt: a session over a surface of its own. The app is launched by `app.open()`, as on a device. Upstream's `init` and `startAttempt`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineStartOptions](/api/E2E.Engine/EngineStartOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IEngineSession&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
