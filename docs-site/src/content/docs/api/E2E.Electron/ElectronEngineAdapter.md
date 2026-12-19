---
title: "ElectronEngineAdapter"
description: ".NET-only (removed with IEngine, #2341 and #2790): the Electron engine as the in-tree IEngine contract the test base classes (ElectronTest) run, over the sam..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronEngineAdapter"
  hidden: true
---

<a id="E2E_Electron_ElectronEngineAdapter"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronEngineAdapter : IEngine<ElectronFixtures>, IDoctorEngine, IPreparableEngine, IEngine
```


.NET-only (removed with [IEngine](/api/E2E.Engine/IEngine/), #2341 and #2790): the Electron engine as the in-tree [IEngine](/api/E2E.Engine/IEngine/) contract the test
base classes (`ElectronTest`) run, over the same `ElectronSurface` that [Create(ElectronOptions)](/api/E2E.Electron/ElectronEngine/#E2E_Electron_ElectronEngine_Create_E2E_Electron_ElectronOptions_) hands to the
handle. Upstream has the handle only: its harness calls the surface's methods and the `electron` fixture factory itself. It contributes
the `Electron` fixture the way the web engine contributes `Browser`. A test launches the app with `app.open()`, on an
empty user-data directory of its attempt's own; `app.restart()` relaunches it on the same data, `context.storage.clear()` quits it and empties the data, leaving it closed until the next `app.open()`,
and every test ends with the app quit. Its windows are the tabs the agent and a window's [ActivateAsync(CancellationToken)](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) switch
between. The session each attempt gets is [ElectronSession](/api/E2E.Electron/ElectronSession/).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** `IEngine<ElectronFixtures>`, [IDoctorEngine](/api/E2E.Engine/IDoctorEngine/), [IPreparableEngine](/api/E2E.Engine/IPreparableEngine/), [IEngine](/api/E2E.Engine/IEngine/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronEngineAdapter.cs)

## Constructors

<a id="E2E_Electron_ElectronEngineAdapter__ctor_"></a>
<a id="E2E_Electron_ElectronEngineAdapter__ctor_E2E_Electron_ElectronOptions_"></a>

### ElectronEngineAdapter(ElectronOptions?)


```csharp
public ElectronEngineAdapter(ElectronOptions? options = null)
```


Creates the engine. Upstream's `electron(options)`, which is [Create(ElectronOptions)](/api/E2E.Electron/ElectronEngine/#E2E_Electron_ElectronEngine_Create_E2E_Electron_ElectronOptions_) here.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ElectronOptions](/api/E2E.Electron/ElectronOptions/) |  |

## Fields

<a id="E2E_Electron_ElectronEngineAdapter_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "0.1.0"
```


The version of the engine. Upstream's `version`, read from its `package.json`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronEngineAdapter_PlatformName"></a>

### PlatformName


```csharp
public const string PlatformName = "electron"
```


The platform the engine declares. Upstream's `platform: 'electron'`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Electron_ElectronEngineAdapter_ActionKinds_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_ActionKinds"></a>

### ActionKinds


```csharp
public IReadOnlyCollection<string> ActionKinds { get; }
```


The locator action kinds this engine declares. Upstream's `actions`.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Electron_ElectronEngineAdapter_ActiveSessions_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_ActiveSessions"></a>

### ActiveSessions


```csharp
public IReadOnlyList<ElectronSession> ActiveSessions { get; }
```


The sessions this engine started that have not ended: the attempts running on it right now. The framework adapters read the test's from it.

**Value:** [IReadOnlyList&lt;ElectronSession&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Electron_ElectronEngineAdapter_Capabilities_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_Capabilities"></a>

### Capabilities


```csharp
public EngineCapabilities Capabilities { get; }
```


The capabilities of a Chromium window driven over the DevTools protocol: observation, actions, location, a keyboard, the window swipe,
history, screenshots and video, tap modifiers, a pinned app (a launch, no URL), upload, viewport intersection, windows
as tabs, and the logs and errors of the windows and the main process.

**Value:** [EngineCapabilities](/api/E2E.Engine/EngineCapabilities/)

<a id="E2E_Electron_ElectronEngineAdapter_FixtureName_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_FixtureName"></a>

### FixtureName


```csharp
public string? FixtureName { get; }
```


The name of the fixture this engine's sessions contribute (`browser` on a web engine, `device` on a mobile one), known before a session
starts, so a handle can declare its factory up front as upstream's `fixtures` does (`run/fixtures.ts`). .NET-only and transitional,
removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). Null contributes none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronEngineAdapter_Name_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_Name"></a>

### Name


```csharp
public string Name { get; }
```


The engine's name, which the report records in `run.targets[].engine` and the trace cache keys on (upstream's `engine.name`).
Defaults to [Platform](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_Platform), so an engine that does not name itself keeps compiling and keeps its cache key.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronEngineAdapter_Options_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_Options"></a>

### Options


```csharp
public ResolvedElectronOptions Options { get; }
```


The options with defaults applied.

**Value:** [ResolvedElectronOptions](/api/E2E.Electron/ResolvedElectronOptions/)

<a id="E2E_Electron_ElectronEngineAdapter_Platform_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_Platform"></a>

### Platform


```csharp
public string Platform { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronEngineAdapter_PointerActionKinds_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_PointerActionKinds"></a>

### PointerActionKinds


```csharp
public IReadOnlyCollection<string> PointerActionKinds { get; }
```


The pointer action kinds this engine declares. Upstream's `pointerActions`.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Electron_ElectronEngineAdapter_Version_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_Version"></a>

### Version


```csharp
public string Version { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_ElectronEngineAdapter_CreateFixtures_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_CreateFixtures_E2E_Engine_IEngineSession_E2E_Context_"></a>

### CreateFixtures(IEngineSession, Context)


```csharp
public ElectronFixtures CreateFixtures(IEngineSession session, Context context)
```


The fixtures of a session on this engine: nothing of its own. A session no Electron engine started is a `WORKER_PROTOCOL` failure.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [IEngineSession](/api/E2E.Engine/IEngineSession/) |  |
| `context` | [Context](/api/E2E/Context/) |  |

**Returns:** [ElectronFixtures](/api/E2E.Electron/ElectronFixtures/)

<a id="E2E_Electron_ElectronEngineAdapter_DoctorAsync_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_DoctorAsync_E2E_Engine_EngineDoctorInfo_System_Threading_CancellationToken_"></a>

### DoctorAsync(EngineDoctorInfo, CancellationToken)


```csharp
public Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(EngineDoctorInfo info, CancellationToken cancellationToken)
```


The doctor of the Electron engine. Upstream's `doctor`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EngineDoctorInfo](/api/E2E.Engine/EngineDoctorInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;EngineDoctorCheck&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronEngineAdapter_FinishAsync_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_FinishAsync_E2E_Engine_EngineFinishInfo_System_Threading_CancellationToken_"></a>

### FinishAsync(EngineFinishInfo, CancellationToken)


```csharp
public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken)
```


Nothing outlives an attempt on this engine: each session quits its app and removes its data directory. .NET-only: upstream's engine has no `finish`, and [IPreparableEngine](/api/E2E.Engine/IPreparableEngine/) declares it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EngineFinishInfo](/api/E2E.Engine/EngineFinishInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronEngineAdapter_PrepareAsync_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_PrepareAsync_E2E_Engine_EnginePrepareInfo_System_Threading_CancellationToken_"></a>

### PrepareAsync(EnginePrepareInfo, CancellationToken)


```csharp
public Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
```


Downloads the project's Electron binary once in the runner, so a missing one fails before any test starts. Upstream's `prepare`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EnginePrepareInfo](/api/E2E.Engine/EnginePrepareInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EnginePrepareResult&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronEngineAdapter_StartAsync_"></a>
<a id="E2E_Electron_ElectronEngineAdapter_StartAsync_E2E_Engine_EngineStartOptions_System_Threading_CancellationToken_"></a>

### StartAsync(EngineStartOptions, CancellationToken)


```csharp
public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
```


Starts one attempt: a session over a surface of its own. The app is launched by `app.open()`. Upstream's `init` and `startAttempt`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineStartOptions](/api/E2E.Engine/EngineStartOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IEngineSession&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
