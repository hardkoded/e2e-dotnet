---
title: "PlaywrightLiveSurface"
description: "The live Playwright surface of a Firefox or WebKit web context (SurfaceOf(object)), for test code that needs the driver itself. Direct Playwright calls bypas..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PlaywrightLiveSurface"
  hidden: true
---

<a id="E2E_Engine_PlaywrightLiveSurface"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class PlaywrightLiveSurface
```


The live Playwright surface of a Firefox or WebKit web context ([SurfaceOf(object)](/api/E2E.Engine/WebEngineAdapter/#E2E_Engine_WebEngineAdapter_SurfaceOf_System_Object_)), for test code that needs the
driver itself. Direct Playwright calls bypass action authorization and replay. Upstream's `PlaywrightLiveSurface` (`web/engine.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebEngine.cs)

## Methods

<a id="E2E_Engine_PlaywrightLiveSurface_Context_"></a>
<a id="E2E_Engine_PlaywrightLiveSurface_Context"></a>

### Context()


```csharp
public IBrowserContext Context()
```


The context's `IBrowserContext`. Fails with `INVALID_STATE` once the context is closed.

**Returns:** `IBrowserContext`

<a id="E2E_Engine_PlaywrightLiveSurface_Page_"></a>
<a id="E2E_Engine_PlaywrightLiveSurface_Page"></a>

### Page()


```csharp
public IPage Page()
```


The active page of the context. Fails with `INVALID_STATE` once the context is closed or while no page is open.

**Returns:** `IPage`
