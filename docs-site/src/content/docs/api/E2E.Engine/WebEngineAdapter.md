---
title: "WebEngineAdapter"
description: "Browser engine for the web target. It drives Chromium, Firefox, or WebKit through Playwright, reads a semantic tree (role, name, text, test id, state), and p..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebEngineAdapter"
  hidden: true
---

<a id="E2E_Engine_WebEngineAdapter"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebEngineAdapter : IEngine<WebFixtures>, IDoctorEngine, IAsyncDisposable, IDisposableEngine, IEngine
```


Browser engine for the web target. It drives Chromium, Firefox, or WebKit through Playwright,
reads a semantic tree (role, name, text, test id, state), and performs the
same node actions the document engine does. Install browsers once with
`playwright.ps1 install chromium` (or `firefox`, `webkit`) from this project's build output.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** `IEngine<WebFixtures>`, [IDoctorEngine](/api/E2E.Engine/IDoctorEngine/), [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable), [IDisposableEngine](/api/E2E.Engine/IDisposableEngine/), [IEngine](/api/E2E.Engine/IEngine/)

## Constructors

<a id="E2E_Engine_WebEngineAdapter__ctor_"></a>
<a id="E2E_Engine_WebEngineAdapter__ctor_E2E_Engine_WebEngineOptions_"></a>

### WebEngineAdapter(WebEngineOptions)


```csharp
public WebEngineAdapter(WebEngineOptions options)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [WebEngineOptions](/api/E2E.Engine/WebEngineOptions/) |  |

<a id="E2E_Engine_WebEngineAdapter__ctor_System_Nullable_System_Boolean__"></a>

### WebEngineAdapter(bool?)


```csharp
public WebEngineAdapter(bool? headless = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `headless` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Fields

<a id="E2E_Engine_WebEngineAdapter_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "1.1.0"
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Engine_WebEngineAdapter_ActionKinds_"></a>
<a id="E2E_Engine_WebEngineAdapter_ActionKinds"></a>

### ActionKinds


```csharp
public IReadOnlyCollection<string> ActionKinds { get; }
```


The locator action kinds every session of this engine declares ([ActionKinds](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ActionKinds)), known before a session starts, so an
[EngineHandle](/api/E2E.Engine/EngineHandle/) built over the engine ([EngineHandleAdapter](/api/E2E.Engine/EngineHandleAdapter/)) can declare them up front as upstream's `actions` does.
.NET-only and transitional, removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). The default declares every kind.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Engine_WebEngineAdapter_Capabilities_"></a>
<a id="E2E_Engine_WebEngineAdapter_Capabilities"></a>

### Capabilities


```csharp
public EngineCapabilities Capabilities { get; }
```


**Value:** [EngineCapabilities](/api/E2E.Engine/EngineCapabilities/)

<a id="E2E_Engine_WebEngineAdapter_FixtureName_"></a>
<a id="E2E_Engine_WebEngineAdapter_FixtureName"></a>

### FixtureName


```csharp
public string? FixtureName { get; }
```


The name of the fixture this engine's sessions contribute (`browser` on a web engine, `device` on a mobile one), known before a session
starts, so a handle can declare its factory up front as upstream's `fixtures` does (`run/fixtures.ts`). .NET-only and transitional,
removed with [IEngine](/api/E2E.Engine/IEngine/) (#2341). Null contributes none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebEngineAdapter_GrantsAllPermissions_"></a>
<a id="E2E_Engine_WebEngineAdapter_GrantsAllPermissions"></a>

### GrantsAllPermissions


```csharp
public bool GrantsAllPermissions { get; }
```


The web engine grants `app.permissions: 'all'`: each permission its browser takes (`GrantedPermissions`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_WebEngineAdapter_Platform_"></a>
<a id="E2E_Engine_WebEngineAdapter_Platform"></a>

### Platform


```csharp
public string Platform { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebEngineAdapter_PointerActionKinds_"></a>
<a id="E2E_Engine_WebEngineAdapter_PointerActionKinds"></a>

### PointerActionKinds


```csharp
public IReadOnlyCollection<string> PointerActionKinds { get; }
```


A page takes every pointer action of the contract at a bare point too.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Engine_WebEngineAdapter_Secrets_"></a>
<a id="E2E_Engine_WebEngineAdapter_Secrets"></a>

### Secrets


```csharp
public IReadOnlyList<Secret> Secrets { get; }
```


No secret: the app's `basicAuth` password is the target's to declare and the harness's to resolve, not an engine option's.

**Value:** [IReadOnlyList&lt;Secret&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_WebEngineAdapter_Version_"></a>
<a id="E2E_Engine_WebEngineAdapter_Version"></a>

### Version


```csharp
public string Version { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Engine_WebEngineAdapter_CreateFixtures_"></a>
<a id="E2E_Engine_WebEngineAdapter_CreateFixtures_E2E_Engine_IEngineSession_E2E_Context_"></a>

### CreateFixtures(IEngineSession, Context)


```csharp
public WebFixtures CreateFixtures(IEngineSession session, Context context)
```


The fixtures of a session on this engine: its `Browser` and its `App` with the base URL set. A web target always declares `app.url`, so a session with none is a `WORKER_PROTOCOL` failure.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [IEngineSession](/api/E2E.Engine/IEngineSession/) |  |
| `context` | [Context](/api/E2E/Context/) |  |

**Returns:** [WebFixtures](/api/E2E.Engine/WebFixtures/)

<a id="E2E_Engine_WebEngineAdapter_DisposeAsync_"></a>
<a id="E2E_Engine_WebEngineAdapter_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Worker shutdown (upstream's `dispose`): closes the sessions still open, then the browser the engine's connection holds and stops its driver, then releases the
replacement lease the worker acquired for itself, within the cleanup timeout. What prepare leased is the runner's to release. The engine can start
again afterwards.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask)

<a id="E2E_Engine_WebEngineAdapter_DoctorAsync_"></a>
<a id="E2E_Engine_WebEngineAdapter_DoctorAsync_E2E_Engine_EngineDoctorInfo_System_Threading_CancellationToken_"></a>

### DoctorAsync(EngineDoctorInfo, CancellationToken)


```csharp
public Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(EngineDoctorInfo info, CancellationToken cancellationToken)
```


The checks of `e2e doctor`: the init scripts a start reads, and the browser, which only a local launch needs on this machine.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EngineDoctorInfo](/api/E2E.Engine/EngineDoctorInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;EngineDoctorCheck&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_WebEngineAdapter_FinishAsync_"></a>
<a id="E2E_Engine_WebEngineAdapter_FinishAsync_E2E_Engine_EngineFinishInfo_System_Threading_CancellationToken_"></a>

### FinishAsync(EngineFinishInfo, CancellationToken)


```csharp
public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken)
```


Releases the browsers `PrepareAsync` leased, once per run and target, then has the provider sweep up the
leases a worker that died left open. Call it after every worker ended, on every exit path, with a cleanup budget in
`cancellationToken`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EngineFinishInfo](/api/E2E.Engine/EngineFinishInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebEngineAdapter_Init_"></a>
<a id="E2E_Engine_WebEngineAdapter_Init_E2E_Engine_EngineInitInfo_"></a>

### Init(EngineInitInfo)


```csharp
public void Init(EngineInitInfo info)
```


Starts the worker of one slot: records the run it serves and, in [Worker](/api/E2E.Engine/BrowserProviderScope/#E2E_Engine_BrowserProviderScope_Worker) scope, the
lease its slot was handed in the environment. Every `StartAsync` after it rides that lease, or a replacement once its browser
dropped. It can be called again on a disposed engine.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EngineInitInfo](/api/E2E.Engine/EngineInitInfo/) |  |

<a id="E2E_Engine_WebEngineAdapter_PrepareAsync_"></a>
<a id="E2E_Engine_WebEngineAdapter_PrepareAsync_E2E_Engine_EnginePrepareInfo_System_Threading_CancellationToken_"></a>

### PrepareAsync(EnginePrepareInfo, CancellationToken)


```csharp
public Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
```


Leases one browser per worker slot the run will use from the provider, once per run and target, before any worker
starts. The result's environment is what the workers read in [Init(EngineInitInfo)](#E2E_Engine_WebEngineAdapter_Init_E2E_Engine_EngineInitInfo_). An engine with no provider has
nothing to prepare.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [EnginePrepareInfo](/api/E2E.Engine/EnginePrepareInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EnginePrepareResult&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_WebEngineAdapter_ReplayProfile_"></a>
<a id="E2E_Engine_WebEngineAdapter_ReplayProfile_System_Object_"></a>

### ReplayProfile(object?)


```csharp
public JsonObject? ReplayProfile(object? overrides = null)
```


The browser, viewport, locale, timezone, touchscreen, color scheme, and reduced motion of this engine, which change what the agent sees,
so a replay recorded with one never serves another. Null for the default settings. Upstream's `replayProfile` of
`defineWebEngine`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `overrides` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

<a id="E2E_Engine_WebEngineAdapter_StartAsync_"></a>
<a id="E2E_Engine_WebEngineAdapter_StartAsync_E2E_Engine_EngineStartOptions_System_Threading_CancellationToken_"></a>

### StartAsync(EngineStartOptions, CancellationToken)


```csharp
public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineStartOptions](/api/E2E.Engine/EngineStartOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IEngineSession&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_WebEngineAdapter_SurfaceOf_"></a>
<a id="E2E_Engine_WebEngineAdapter_SurfaceOf_System_Object_"></a>

### SurfaceOf(object?)


```csharp
public static PlaywrightLiveSurface? SurfaceOf(object? context)
```


The live Playwright surface bound to a Firefox or WebKit web context, a test's own or one `launch` opened. Null for a Chromium
context, whose upstream counterpart drives the browser without Playwright, and for every other value. Passing the engine itself
is an error. Upstream's `surfaceOf` (`web/engine.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [PlaywrightLiveSurface](/api/E2E.Engine/PlaywrightLiveSurface/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [ConfigurationException](/api/E2E/ConfigurationException/) | `INVALID_CONFIG`: `context` is a web engine. |
