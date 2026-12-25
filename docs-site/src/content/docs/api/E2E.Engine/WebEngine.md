---
title: "WebEngine"
description: "The web engine for e2e. Create(WebEngineOptions) is upstream's web() (web/engine.ts): an engine handle built by DefineEngine(EngineSpec). WebEngineAdapter ho..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebEngine"
  hidden: true
---

<a id="E2E_Engine_WebEngine"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class WebEngine
```


The web engine for e2e. [Create(WebEngineOptions)](#E2E_Engine_WebEngine_Create_E2E_Engine_WebEngineOptions_) is upstream's `web()` (`web/engine.ts`): an engine handle built by
[DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_). [WebEngineAdapter](/api/E2E.Engine/WebEngineAdapter/) holds its implementation, and is what the
[IEngine](/api/E2E.Engine/IEngine/) paths (`Launch`, a test fixture's `CreateEngine`) take until [IEngine](/api/E2E.Engine/IEngine/) is removed.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebEngineFactory.cs)

## Methods

<a id="E2E_Engine_WebEngine_Create_"></a>
<a id="E2E_Engine_WebEngine_Create_E2E_Engine_WebEngineOptions_"></a>

### Create(WebEngineOptions?)


```csharp
public static EngineHandle Create(WebEngineOptions? options = null)
```


Creates one web engine handle. It declares what [WebEngineAdapter](/api/E2E.Engine/WebEngineAdapter/) declares, and serves one attempt at a time.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [WebEngineOptions](/api/E2E.Engine/WebEngineOptions/) | The engine's options. |

**Returns:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

<a id="E2E_Engine_WebEngine_SurfaceOf_"></a>
<a id="E2E_Engine_WebEngine_SurfaceOf_System_Object_"></a>

### SurfaceOf(object?)


```csharp
public static PlaywrightLiveSurface? SurfaceOf(object? context)
```


The live Playwright surface bound to a Firefox or WebKit web context, or null. Upstream's `surfaceOf`
(`web/engine.ts`): see [SurfaceOf(object)](/api/E2E.Engine/WebEngineAdapter/#E2E_Engine_WebEngineAdapter_SurfaceOf_System_Object_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [object](https://learn.microsoft.com/dotnet/api/system.object) | A test's context, or one `launch` opened. |

**Returns:** [PlaywrightLiveSurface](/api/E2E.Engine/PlaywrightLiveSurface/)
