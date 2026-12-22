---
title: "IEngine<TFixtures>"
description: "An engine that contributes fixtures to the contexts opened on it, which LaunchAsync<T> reads back as context.Members<TFixtures>(); the launched context itsel..."
editUrl: false
prev: false
next: false
sidebar:
  label: "IEngine<TFixtures>"
  hidden: true
---

<a id="E2E_Engine_IEngine_1"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public interface IEngine<out TFixtures> : IEngine where TFixtures : class
```


An engine that contributes fixtures to the contexts opened on it, which `LaunchAsync<T>` reads back as `context.Members<TFixtures>()`; the launched context itself is a plain `Context`.
Upstream's `EngineHandle<Fixtures>` (`defineEngine<Fixtures>`).

**Type parameters**

| Name | Description |
| --- | --- |
| `TFixtures` | What a session on this engine holds beside `Screen` and `App`, such as `Device` on a mobile engine. |

**Derived:** [DesktopEngineAdapter](/api/E2E.Desktop/DesktopEngineAdapter/), [ElectronEngineAdapter](/api/E2E.Electron/ElectronEngineAdapter/), [WebEngine](/api/E2E.Engine/WebEngine/), [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Methods

<a id="E2E_Engine_IEngine_1_CreateFixtures_"></a>
<a id="E2E_Engine_IEngine_1_CreateFixtures_E2E_Engine_IEngineSession_E2E_Context_"></a>

### CreateFixtures(IEngineSession, Context)


```csharp
TFixtures CreateFixtures(IEngineSession session, Context context)
```


The fixtures of one session, over the engine's own `session` and the `context` the harness built for it (its [App](/api/E2E/Context/#E2E_Context_App) and [Screen](/api/E2E/Context/#E2E_Context_Screen)). Upstream's engine fixtures read the context the same way.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [IEngineSession](/api/E2E.Engine/IEngineSession/) |  |
| `context` | [Context](/api/E2E/Context/) |  |

**Returns:** `TFixtures`
