---
title: "Launch"
description: "launch from @e2e-dev/core: drive a browser or a device from plain code, with no test runner, config file, or report. A host is one worker on one engine insta..."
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


`launch` from `@e2e-dev/core`: drive a browser or a device from plain code, with no test runner, config file, or report. A host is
one worker on one engine instance: it prepares the engine, initializes it, and opens sessions on it one at a time. Parallel work is more hosts.
Upstream's `core/launch.ts`.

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
closing the first context closes every context the launch made, then the engine. Its steps and videos stay out of the report. Upstream's `launch`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [IEngine](/api/E2E.Engine/IEngine/) |  |
| `options` | [LaunchOptions](/api/E2E/LaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Launch_LaunchHostAsync_"></a>
<a id="E2E_Launch_LaunchHostAsync_E2E_Engine_EngineHandle_E2E_LaunchOptions_System_Threading_CancellationToken_"></a>

### LaunchHostAsync(EngineHandle, LaunchOptions?, CancellationToken)


```csharp
public static Task<Host> LaunchHostAsync(EngineHandle engine, LaunchOptions? options = null, CancellationToken cancellationToken = default)
```


Launches an engine handle ([DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_)), as upstream's `launch` takes the handle `defineEngine`
returns: prepares it, initializes one worker, and returns the host that opens sessions on it. The handle's own hooks run, its
[StartAttempt](/api/E2E.Engine/EngineHandle/#E2E_Engine_EngineHandle_StartAttempt) and [EndAttempt](/api/E2E.Engine/EngineHandle/#E2E_Engine_EngineHandle_EndAttempt) own each attempt, and a failed start still ends its
attempt. Hosts may share one handle: each starts a worker of its own.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [EngineHandle](/api/E2E.Engine/EngineHandle/) |  |
| `options` | [LaunchOptions](/api/E2E/LaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Host&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Launch_LaunchHostAsync_E2E_Engine_IEngine_E2E_LaunchOptions_System_Threading_CancellationToken_"></a>

### LaunchHostAsync(IEngine, LaunchOptions?, CancellationToken)


```csharp
public static Task<Host> LaunchHostAsync(IEngine engine, LaunchOptions? options = null, CancellationToken cancellationToken = default)
```


Launches `engine`: prepares it (a first-run browser download, a device lease), initializes one worker, and returns the host that
opens sessions on it. Hosts may share one engine instance: each starts a worker of its own.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [IEngine](/api/E2E.Engine/IEngine/) |  |
| `options` | [LaunchOptions](/api/E2E/LaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Host&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Launch_LaunchHostAsync__1_E2E_Engine_IEngine___0__E2E_LaunchOptions_System_Threading_CancellationToken_"></a>

### `LaunchHostAsync<TFixtures>(IEngine<TFixtures>, LaunchOptions?, CancellationToken)`


```csharp
public static Task<Host<TFixtures>> LaunchHostAsync<TFixtures>(IEngine<TFixtures> engine, LaunchOptions? options = null, CancellationToken cancellationToken = default) where TFixtures : class
```


Launches an engine that contributes fixtures (`IEngine&lt;T&gt;`), so each session of the host holds them as `Fixtures`.
Upstream's `launch<Fixtures>`.

**Type parameters**

| Name | Description |
| --- | --- |
| `TFixtures` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | `IEngine&lt;TFixtures&gt;` |  |
| `options` | [LaunchOptions](/api/E2E/LaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Host&lt;TFixtures&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
