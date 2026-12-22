---
title: "MobileEngineAdapter"
description: "The agent-device engine for e2e: a mobile body that implements the core engine contract, one device session per worker, over an IDeviceClient. A test launche..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileEngineAdapter"
  hidden: true
---

<a id="E2E_Mobile_MobileEngineAdapter"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class MobileEngineAdapter : IPreparableEngine, IDisposableEngine, IDoctorEngine, IEngine<MobileFixtures>, IEngine
```


The agent-device engine for e2e: a mobile body that implements the core engine contract, one device session per
worker, over an [IDeviceClient](/api/E2E.Mobile/IDeviceClient/). A test launches the pinned app with `app.open()`, which is the
fresh launch of the pinned app. The device is a simulator, an emulator, or a connected phone, named by the options,
discovered, or leased from an [IDeviceProvider](/api/E2E.Mobile/IDeviceProvider/).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IPreparableEngine](/api/E2E.Engine/IPreparableEngine/), [IDisposableEngine](/api/E2E.Engine/IDisposableEngine/), [IDoctorEngine](/api/E2E.Engine/IDoctorEngine/), `IEngine<MobileFixtures>`, [IEngine](/api/E2E.Engine/IEngine/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileEngineAdapter.cs)

## Constructors

<a id="E2E_Mobile_MobileEngineAdapter__ctor_"></a>
<a id="E2E_Mobile_MobileEngineAdapter__ctor_E2E_Mobile_MobileOptions_"></a>

### MobileEngineAdapter(MobileOptions)


```csharp
public MobileEngineAdapter(MobileOptions options)
```


Creates the engine over the local agent-device daemon, or the daemon a lease names. Needs Node 22.12 or newer at
run time. A provider that implements [IDeviceClientSource](/api/E2E.Mobile/IDeviceClientSource/) makes the clients itself instead.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [MobileOptions](/api/E2E.Mobile/MobileOptions/) |  |

## Fields

<a id="E2E_Mobile_MobileEngineAdapter_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "0.11.0"
```


The version of the engine, as upstream's `@e2e-dev/mobile` numbers the surface this one follows.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Mobile_MobileEngineAdapter_ActionKinds_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_ActionKinds"></a>

### ActionKinds


```csharp
public IReadOnlyCollection<string> ActionKinds { get; }
```


The locator action kinds every session of this engine declares ([ActionKinds](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ActionKinds)), known before a session starts, so an
[EngineHandle](/api/E2E.Engine/EngineHandle/) built over the engine ([EngineHandleAdapter](/api/E2E.Engine/EngineHandleAdapter/)) can declare them up front as upstream's `actions` does.
.NET-only and transitional, removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). The default declares every kind.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Mobile_MobileEngineAdapter_ActiveSessions_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_ActiveSessions"></a>

### ActiveSessions


```csharp
public IReadOnlyList<DeviceSession> ActiveSessions { get; }
```


The sessions this engine started that have not closed: the attempts running on it right now.

**Value:** [IReadOnlyList&lt;DeviceSession&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_MobileEngineAdapter_CanDismissKeyboard_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_CanDismissKeyboard"></a>

### CanDismissKeyboard


```csharp
public bool CanDismissKeyboard { get; }
```


Whether every session of this engine hides an on-screen keyboard ([CanDismissKeyboard](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_CanDismissKeyboard)), known before a session starts,
so a handle can define `keyboard.dismiss` up front. .NET-only and transitional, removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). The default is false.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_MobileEngineAdapter_Capabilities_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_Capabilities"></a>

### Capabilities


```csharp
public EngineCapabilities Capabilities { get; }
```


**Value:** [EngineCapabilities](/api/E2E.Engine/EngineCapabilities/)

<a id="E2E_Mobile_MobileEngineAdapter_ContextFactory_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_ContextFactory"></a>

### ContextFactory


```csharp
public Func<ContextInit, Context>? ContextFactory { get; }
```


Builds the `context` a test reads ([ContextFactory](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_ContextFactory)), for an engine whose context has a type of its own, such
as a mobile engine's `MobileContext`. .NET-only and transitional, removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). The default builds the core context.

**Value:** [Func&lt;ContextInit, Context&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Mobile_MobileEngineAdapter_ContextMembers_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_ContextMembers"></a>

### ContextMembers


```csharp
public Func<IEngineSession, EngineFixtureContext, object>? ContextMembers { get; }
```


What this engine adds to the `context` ([Context](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_Context)): given the session and the context, the object a test reads as
`context.Members<T>()`. .NET-only and transitional, removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). The default adds none.

**Value:** [Func&lt;IEngineSession, EngineFixtureContext, object&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Mobile_MobileEngineAdapter_Extend_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_Extend"></a>

### Extend


```csharp
public Func<IEngineSession, EngineStepFactory, Screen, EngineExtension>? Extend { get; }
```


What this engine adds over an attempt ([Extend](/api/E2E.Engine/EngineSpec/#E2E_Engine_EngineSpec_Extend)), given the started session as well because the in-tree adapter knows it only
once the attempt starts. .NET-only and transitional, removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). The default adds none.

**Value:** [Func&lt;IEngineSession, EngineStepFactory, Screen, EngineExtension&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

<a id="E2E_Mobile_MobileEngineAdapter_FixtureName_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_FixtureName"></a>

### FixtureName


```csharp
public string? FixtureName { get; }
```


The name of the fixture this engine's sessions contribute (`browser` on a web engine, `device` on a mobile one), known before a session
starts, so a handle can declare its factory up front as upstream's `fixtures` does (`run/fixtures.ts`). .NET-only and transitional,
removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). Null contributes none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileEngineAdapter_GrantsAllPermissions_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_GrantsAllPermissions"></a>

### GrantsAllPermissions


```csharp
public bool GrantsAllPermissions { get; }
```


The device engine grants `app.permissions: 'all'` as one agent-device `all` grant.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_MobileEngineAdapter_Name_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_Name"></a>

### Name


```csharp
public string Name { get; }
```


The engine's name, which the report records in `run.targets[].engine` and the trace cache keys on (upstream's `engine.name`).
Defaults to [Platform](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_Platform), so an engine that does not name itself keeps compiling and keeps its cache key.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileEngineAdapter_OpenApp_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_OpenApp"></a>

### OpenApp


```csharp
public Func<IEngineSession, object?, OperationContext, Task>? OpenApp { get; }
```


Launches or foregrounds the app for `App.OpenAsync(options)` ([OpenApp](/api/E2E.Engine/EngineSessionSpec/#E2E_Engine_EngineSessionSpec_OpenApp)), given the started session as
the in-tree adapter knows it only then. .NET-only and transitional, removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). The default adds none.

**Value:** [Func&lt;IEngineSession, object, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

<a id="E2E_Mobile_MobileEngineAdapter_Options_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_Options"></a>

### Options


```csharp
public MobileOptions Options { get; }
```


**Value:** [MobileOptions](/api/E2E.Mobile/MobileOptions/)

<a id="E2E_Mobile_MobileEngineAdapter_Platform_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_Platform"></a>

### Platform


```csharp
public string Platform { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileEngineAdapter_PointerActionKinds_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_PointerActionKinds"></a>

### PointerActionKinds


```csharp
public IReadOnlyCollection<string> PointerActionKinds { get; }
```


The pointer action kinds every session of this engine declares ([PointerActionKinds](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_PointerActionKinds)), known before a session starts, so an
[EngineHandle](/api/E2E.Engine/EngineHandle/) built over the engine can declare `performAt` and `pointerActions` up front as upstream does. .NET-only and
transitional, removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). The default declares none.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Mobile_MobileEngineAdapter_Pool_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_Pool"></a>

### Pool


```csharp
public DevicePool Pool { get; }
```


The target's devices, one per worker slot.

**Value:** [DevicePool](/api/E2E.Mobile/DevicePool/)

<a id="E2E_Mobile_MobileEngineAdapter_Version_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_Version"></a>

### Version


```csharp
public string Version { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Mobile_MobileEngineAdapter_CreateFixtures_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_CreateFixtures_E2E_Engine_IEngineSession_E2E_Context_"></a>

### CreateFixtures(IEngineSession, Context)


```csharp
public MobileFixtures CreateFixtures(IEngineSession session, Context context)
```


The fixtures of a session on this engine: its [MobileContext](/api/E2E.Mobile/MobileContext/) and [Screen](/api/E2E/Screen/). A session no device engine started is a `WORKER_PROTOCOL` failure.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [IEngineSession](/api/E2E.Engine/IEngineSession/) |  |
| `context` | [Context](/api/E2E/Context/) |  |

**Returns:** [MobileFixtures](/api/E2E.Mobile/MobileFixtures/)

<a id="E2E_Mobile_MobileEngineAdapter_DisposeAsync_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_DisposeAsync_System_TimeSpan_System_Threading_CancellationToken_"></a>

### DisposeAsync(TimeSpan, CancellationToken)


```csharp
public Task DisposeAsync(TimeSpan timeout, CancellationToken cancellationToken)
```


Closes the sessions this engine started, within the cleanup budget. Upstream's worker-level `dispose` without reuse. Cold, with no
attempt running, it is a no-op.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileEngineAdapter_DoctorAsync_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_DoctorAsync_E2E_Engine_EngineDoctorInfo_System_Threading_CancellationToken_"></a>

### DoctorAsync(EngineDoctorInfo, CancellationToken)


```csharp
public Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(EngineDoctorInfo info, CancellationToken cancellationToken)
```


Checks this machine for what a run on the target needs. Read-only and quick: never install, launch, lease, or start anything a
check could instead look up, and never call `PrepareAsync`. A check that cannot tell reports nothing
rather than guess. A throw is reported as one failed `engine` check of the target. `e2e doctor` gives the call 30 seconds
and cancels `cancellationToken` then, or when it is interrupted; return within 15 seconds of it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EngineDoctorInfo](/api/E2E.Engine/EngineDoctorInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;EngineDoctorCheck&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_MobileEngineAdapter_EndAttemptAsync_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_EndAttemptAsync_System_TimeSpan_System_Threading_CancellationToken_"></a>

### EndAttemptAsync(TimeSpan, CancellationToken)


```csharp
public Task EndAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken)
```


Ends the attempts running on this engine, within the cleanup budget: each one's dangling recording is stopped and its slot freed. The
workers stay booted for the next attempt on their slot. Upstream's worker-level `endAttempt`. Cold, with no attempt running, it is a
no-op.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileEngineAdapter_FinishAsync_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_FinishAsync_E2E_Mobile_MobileFinishInfo_System_Threading_CancellationToken_"></a>

### FinishAsync(MobileFinishInfo, CancellationToken)


```csharp
public Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken)
```


Closes the sessions the run kept open across its attempts, then the sessions prepare opened, and releases the leases, once per run and
target. The kept workers close first, each within the finish's cleanup budget; a close that outlives it is abandoned, as a hung hook is, and the release follows.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [MobileFinishInfo](/api/E2E.Mobile/MobileFinishInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileEngineAdapter_PrepareAsync_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_PrepareAsync_E2E_Mobile_MobilePrepareInfo_System_Threading_CancellationToken_"></a>

### PrepareAsync(MobilePrepareInfo, CancellationToken)


```csharp
public Task<MobilePrepareResult> PrepareAsync(MobilePrepareInfo info, CancellationToken cancellationToken)
```


Binds a device to every worker slot the run will use and warms each, once per run and target, before any worker
starts. See `PrepareAsync`. The result's environment is what the workers read.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [MobilePrepareInfo](/api/E2E.Mobile/MobilePrepareInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;MobilePrepareResult&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_MobileEngineAdapter_StartAsync_"></a>
<a id="E2E_Mobile_MobileEngineAdapter_StartAsync_E2E_Engine_EngineStartOptions_System_Threading_CancellationToken_"></a>

### StartAsync(EngineStartOptions, CancellationToken)


```csharp
public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
```


Starts one attempt: the worker of slot 0, on the device prepare bound for the target. A host that starts the engine on its own, as
`e2e explore` and `e2e mcp` do, calls `PrepareAsync` and `FinishAsync`
around it, as upstream's `openStandaloneAttempt` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineStartOptions](/api/E2E.Engine/EngineStartOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IEngineSession&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_MobileEngineAdapter_StartAsync_E2E_Mobile_MobileStartInfo_System_Threading_CancellationToken_"></a>

### StartAsync(MobileStartInfo, CancellationToken)


```csharp
public Task<DeviceSession> StartAsync(MobileStartInfo info, CancellationToken cancellationToken)
```


Starts the worker of one slot: boots its device under its session and resumes the session prepare opened there.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [MobileStartInfo](/api/E2E.Mobile/MobileStartInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;DeviceSession&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
