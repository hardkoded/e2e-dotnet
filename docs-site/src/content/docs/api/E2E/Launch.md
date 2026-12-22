---
title: "Launch"
description: "launch from @e2e-dev/core: drive a browser or a device from plain code, with no test runner, config file, or report. It prepares the engine, starts one worke..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Launch"
  hidden: true
---

<a id="E2E_Launch"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public static class Launch
```


`launch` from `@e2e-dev/core`: drive a browser or a device from plain code, with no test runner, config file, or report. It prepares
the engine, starts one worker, and opens the first context on it; [CreateAsync(ContextOptions)](/api/E2E/Context/#E2E_Context_CreateAsync_E2E_ContextOptions_) opens siblings beside it, any number
at once, on the same worker. Each context closes alone; the engine ends with the last context to close. Upstream's `core/launch.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/Launch.cs)

## Methods

<a id="E2E_Launch_LaunchAsync_"></a>
<a id="E2E_Launch_LaunchAsync_E2E_Engine_EngineHandle_E2E_LaunchOptions_System_Threading_CancellationToken_"></a>

### LaunchAsync(EngineHandle, LaunchOptions?, CancellationToken)


```csharp
public static Task<Context> LaunchAsync(EngineHandle engine, LaunchOptions? options = null, CancellationToken cancellationToken = default)
```


Launches an engine handle ([DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_)), as upstream's `launch` takes the handle `defineEngine`
returns: see `LaunchAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [EngineHandle](/api/E2E.Engine/EngineHandle/) |  |
| `options` | [LaunchOptions](/api/E2E/LaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Launch_LaunchAsync_E2E_Engine_IEngine_E2E_LaunchOptions_System_Threading_CancellationToken_"></a>

### LaunchAsync(IEngine, LaunchOptions?, CancellationToken)


```csharp
public static Task<Context> LaunchAsync(IEngine engine, LaunchOptions? options = null, CancellationToken cancellationToken = default)
```


Launches `engine`: prepares it (a first-run browser download, a device lease), starts one worker scope, and opens the first
[Context](/api/E2E/Context/) on it. [CreateAsync(ContextOptions)](/api/E2E/Context/#E2E_Context_CreateAsync_E2E_ContextOptions_) opens more beside it, any number at once, on the same worker. Contexts may share one
engine instance across calls: each call starts its own scope. Close the context with [CloseAsync()](/api/E2E/Context/#E2E_Context_CloseAsync), even inside a test:
each context closes alone, and the last one to close ends the engine. Its steps and videos stay out of the report. Upstream's `launch`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [IEngine](/api/E2E.Engine/IEngine/) |  |
| `options` | [LaunchOptions](/api/E2E/LaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Launch_LaunchAsync_E2E_PreparedEngine_E2E_ContextOptions_System_Threading_CancellationToken_"></a>

### LaunchAsync(PreparedEngine, ContextOptions?, CancellationToken)


```csharp
public static Task<Context> LaunchAsync(PreparedEngine engine, ContextOptions? options = null, CancellationToken cancellationToken = default)
```


Opens one isolated context on `engine`'s shared runtime, starting it if this is the first. Of `options`,
a client gives [Name](/api/E2E/ContextOptions/#E2E_ContextOptions_Name), [Storage](/api/E2E/ContextOptions/#E2E_ContextOptions_Storage), [Signal](/api/E2E/ContextOptions/#E2E_ContextOptions_Signal) and
[Overrides](/api/E2E/ContextOptions/#E2E_ContextOptions_Overrides); every other setting belongs to `Prepare`. Closing the context
leaves the runtime running. Upstream's `launch(prepared, options)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [PreparedEngine](/api/E2E/PreparedEngine/) |  |
| `options` | [ContextOptions](/api/E2E/ContextOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Launch_LaunchAsync__1_E2E_Engine_Engine___0__E2E_LaunchOptions_System_Threading_CancellationToken_"></a>

### `LaunchAsync<TWorkerData>(Engine<TWorkerData>, LaunchOptions?, CancellationToken)`


```csharp
public static Task<Context> LaunchAsync<TWorkerData>(Engine<TWorkerData> engine, LaunchOptions? options = null, CancellationToken cancellationToken = default)
```


Launches a v2 engine (`Engine<T>`), as upstream's `launch` takes the `Engine` a target declares: see
`LaunchAsync`. Its `Prepare` runs first, its `Start` opens one worker for the
contexts, and each context is a handle that worker opens.

**Type parameters**

| Name | Description |
| --- | --- |
| `TWorkerData` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | `Engine<TWorkerData>` |  |
| `options` | [LaunchOptions](/api/E2E/LaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Launch_LaunchAsync__1_E2E_Engine_IEngine___0__E2E_LaunchOptions_System_Threading_CancellationToken_"></a>

### `LaunchAsync<TFixtures>(IEngine<TFixtures>, LaunchOptions?, CancellationToken)`


```csharp
public static Task<Context> LaunchAsync<TFixtures>(IEngine<TFixtures> engine, LaunchOptions? options = null, CancellationToken cancellationToken = default) where TFixtures : class
```


Launches an engine that contributes fixtures (`IEngine<T>`), so each context it opens holds them as
`Members<T>`: upstream's `launch<Engine>`, whose context carries the engine's fixtures.

**Type parameters**

| Name | Description |
| --- | --- |
| `TFixtures` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | `IEngine<TFixtures>` |  |
| `options` | [LaunchOptions](/api/E2E/LaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Launch_Prepare_"></a>
<a id="E2E_Launch_Prepare_E2E_Engine_EngineHandle_E2E_PrepareOptions_"></a>

### Prepare(EngineHandle, PrepareOptions?)


```csharp
public static PreparedEngine Prepare(EngineHandle engine, PrepareOptions? options = null)
```


Prepares an engine handle ([DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_)): see `Prepare`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [EngineHandle](/api/E2E.Engine/EngineHandle/) |  |
| `options` | [PrepareOptions](/api/E2E/PrepareOptions/) |  |

**Returns:** [PreparedEngine](/api/E2E/PreparedEngine/)

<a id="E2E_Launch_Prepare_E2E_Engine_IEngine_E2E_PrepareOptions_"></a>

### Prepare(IEngine, PrepareOptions?)


```csharp
public static PreparedEngine Prepare(IEngine engine, PrepareOptions? options = null)
```


Shares one runtime across independent clients until the returned owner is disposed. Nothing starts before the first
`LaunchAsync`, which resolves `options` for every client. Upstream's `prepare`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [IEngine](/api/E2E.Engine/IEngine/) |  |
| `options` | [PrepareOptions](/api/E2E/PrepareOptions/) |  |

**Returns:** [PreparedEngine](/api/E2E/PreparedEngine/)

<a id="E2E_Launch_Prepare__1_E2E_Engine_Engine___0__E2E_PrepareOptions_"></a>

### `Prepare<TWorkerData>(Engine<TWorkerData>, PrepareOptions?)`


```csharp
public static PreparedEngine Prepare<TWorkerData>(Engine<TWorkerData> engine, PrepareOptions? options = null)
```


Prepares a v2 engine (`Engine<T>`): see `Prepare`.

**Type parameters**

| Name | Description |
| --- | --- |
| `TWorkerData` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | `Engine<TWorkerData>` |  |
| `options` | [PrepareOptions](/api/E2E/PrepareOptions/) |  |

**Returns:** [PreparedEngine](/api/E2E/PreparedEngine/)

<a id="E2E_Launch_Prepare__1_E2E_Engine_IEngine___0__E2E_PrepareOptions_"></a>

### `Prepare<TFixtures>(IEngine<TFixtures>, PrepareOptions?)`


```csharp
public static PreparedEngine Prepare<TFixtures>(IEngine<TFixtures> engine, PrepareOptions? options = null) where TFixtures : class
```


Prepares an engine that contributes fixtures, so each context launched on it holds them as `Members<T>`:
see `Prepare`.

**Type parameters**

| Name | Description |
| --- | --- |
| `TFixtures` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | `IEngine<TFixtures>` |  |
| `options` | [PrepareOptions](/api/E2E/PrepareOptions/) |  |

**Returns:** [PreparedEngine](/api/E2E/PreparedEngine/)
