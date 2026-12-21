---
title: "EngineHandleBridge"
description: ".NET-only, temporary (#3459): expresses an EngineHandle, which DefineEngine(EngineSpec) built over an IEngine, as the EngineSessionHandle contract v2 opens (..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineHandleBridge"
  hidden: true
---

<a id="E2E_Engine_EngineHandleBridge"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class EngineHandleBridge
```


.NET-only, temporary (#3459): expresses an [EngineHandle](/api/E2E.Engine/EngineHandle/), which [DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_) built over an
[IEngine](/api/E2E.Engine/IEngine/), as the [EngineSessionHandle](/api/E2E.Engine/EngineSessionHandle/) contract v2 opens (upstream's `EngineWorker.open`, `engine/index.ts`), so
core can open an in-tree engine the way it opens a v2 engine while the engines move to `Engine<T>` one per PR. It is removed
with [IEngine](/api/E2E.Engine/IEngine/) and [EngineHandle](/api/E2E.Engine/EngineHandle/). Every member maps one to one; the differences are named where they are bridged:

&lt;ul&gt;&lt;li&gt;One [EngineCall](/api/E2E.Engine/EngineCall/) replaces the [OperationContext](/api/E2E.Engine/OperationContext/): its [ScreenId](/api/E2E.Engine/EngineCall/#E2E_Engine_EngineCall_ScreenId) is the context's [Screen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_Screen).&lt;/li&gt;&lt;li&gt;[Navigate](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Navigate) is the engine's `Open`, or its `OpenLink` when it opens no URL (a device engine). An engine that declares [OpenApp](/api/E2E.Engine/EngineSessionSpec/#E2E_Engine_EngineSessionSpec_OpenApp) opens or foregrounds the app through it. A pinned app (no `Open`) keeps its legacy restart as [OpenApp](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_OpenApp) when it declares no `OpenApp`, so a pinned engine with a navigate beside it opens links.&lt;/li&gt;&lt;li&gt;[Flush](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Flush) settles the attempt and [Dispose](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Dispose) ends it, as `SettleAttempt` and `EndAttempt` do.&lt;/li&gt;&lt;li&gt;[Storage](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Storage) is the engine's `State`; the viewport intersection, keyboard, screens and artifacts keep their shape.&lt;/li&gt;&lt;li&gt;`SwitchTab` and `CloseTab` take a tab index, which contract v2 does not have: its screens are addressed by id ([EngineScreens](/api/E2E.Engine/EngineScreens/)). An engine that declares them is read as [Focus](/api/E2E.Engine/EngineScreens/#E2E_Engine_EngineScreens_Focus) and [Close](/api/E2E.Engine/EngineScreens/#E2E_Engine_EngineScreens_Close), so the handle declares them through its screens.&lt;/li&gt;&lt;/ul&gt;

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineHandleBridge.cs)

## Methods

<a id="E2E_Engine_EngineHandleBridge_ToSessionHandle_"></a>
<a id="E2E_Engine_EngineHandleBridge_ToSessionHandle_E2E_Engine_EngineHandle_System_String_System_String_"></a>

### ToSessionHandle(EngineHandle, string?, string?)


```csharp
public static EngineSessionHandle ToSessionHandle(EngineHandle engine, string? runId = null, string? attemptId = null)
```


Builds the handle `engine` opens: what it declares is what the handle declares. `runId` and
`attemptId` name the attempt the handle serves in every call the engine hears (.NET-only: upstream names it once, in
`EngineOpenOptions.attemptId`, and the port's hooks read it from the call).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [EngineHandle](/api/E2E.Engine/EngineHandle/) |  |
| `runId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `attemptId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [EngineSessionHandle](/api/E2E.Engine/EngineSessionHandle/)
