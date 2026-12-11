---
title: "IEngine"
description: "The body of one target. Core knows this contract and never an engine's internals. Version is the engine version. It is not part of the replay cache key: a re..."
editUrl: false
prev: false
next: false
sidebar:
  label: "IEngine"
  hidden: true
---

<a id="E2E_Engine_IEngine"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public interface IEngine
```


The body of one target. Core knows this contract and never an engine's internals.
[Version](#E2E_Engine_IEngine_Version) is the engine version. It is not part of the replay cache key:
a recording re-finds its nodes at replay.

**Derived:** [DesktopEngineAdapter](/api/E2E.Desktop/DesktopEngineAdapter/), [ElectronEngineAdapter](/api/E2E.Electron/ElectronEngineAdapter/), [WebEngine](/api/E2E.Engine/WebEngine/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Properties

<a id="E2E_Engine_IEngine_ActionKinds_"></a>
<a id="E2E_Engine_IEngine_ActionKinds"></a>

### ActionKinds


```csharp
IReadOnlyCollection<string> ActionKinds { get; }
```


The locator action kinds every session of this engine declares ([ActionKinds](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ActionKinds)), known before a session starts, so an
[EngineHandle](/api/E2E.Engine/EngineHandle/) built over the engine ([EngineHandleAdapter](/api/E2E.Engine/EngineHandleAdapter/)) can declare them up front as upstream's `actions` does.
.NET-only and transitional, removed with [IEngine](./) (#2341). The default declares every kind.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Engine_IEngine_AddressesScreens_"></a>
<a id="E2E_Engine_IEngine_AddressesScreens"></a>

### AddressesScreens


```csharp
bool AddressesScreens { get; }
```


Whether every session of this engine lists, activates, and closes its screens (`ScreensAsync`), known before a
session starts, so a handle can declare [Screens](/api/E2E.Engine/EngineSpec/#E2E_Engine_EngineSpec_Screens) up front. .NET-only and transitional, removed with
[IEngine](./) (#2341). The default is false. A desktop engine opens no screen of its own: only the app opens a window.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_IEngine_CanDismissKeyboard_"></a>
<a id="E2E_Engine_IEngine_CanDismissKeyboard"></a>

### CanDismissKeyboard


```csharp
bool CanDismissKeyboard { get; }
```


Whether every session of this engine hides an on-screen keyboard ([CanDismissKeyboard](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_CanDismissKeyboard)), known before a session starts,
so a handle can define `keyboard.dismiss` up front. .NET-only and transitional, removed with [IEngine](./) (#2341). The default is false.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_IEngine_Capabilities_"></a>
<a id="E2E_Engine_IEngine_Capabilities"></a>

### Capabilities


```csharp
EngineCapabilities Capabilities { get; }
```


**Value:** [EngineCapabilities](/api/E2E.Engine/EngineCapabilities/)

<a id="E2E_Engine_IEngine_ContextMembers_"></a>
<a id="E2E_Engine_IEngine_ContextMembers"></a>

### ContextMembers


```csharp
Func<IEngineSession, EngineFixtureContext, object>? ContextMembers { get; }
```


What this engine adds to the `context` ([Context](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_Context)): given the session and the context, the object a test reads as
`context.Members<T>()`. .NET-only and transitional, removed with [IEngine](./) (#2341). The default adds none.

**Value:** [Func&lt;IEngineSession, EngineFixtureContext, object&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_IEngine_FileApps_"></a>
<a id="E2E_Engine_IEngine_FileApps"></a>

### FileApps


```csharp
bool FileApps { get; }
```


The engine opens an app whose `url` is a `file:` URL, reading the file from the disk of the machine the harness runs on.
The harness checks every file navigation against that disk, so an engine whose surface may read another one must not declare this, or
must refuse such a target in `ValidateApp` ([FileApp](/api/E2E.Engine/EngineAppCheckInfo/#E2E_Engine_EngineAppCheckInfo_FileApp)). Without it the harness refuses a
file `app.url` at config load. The harness checks only [Location](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Location), so `ObserveAsync` must report the
location of the top-level document it read, and leave out a child document unless both the document read and the browser's URL for it
after the read are the app's. A URL taken before the read decides nothing. Upstream's `Engine.fileApps`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_IEngine_FixtureName_"></a>
<a id="E2E_Engine_IEngine_FixtureName"></a>

### FixtureName


```csharp
string? FixtureName { get; }
```


The name of the fixture this engine's sessions contribute (`browser` on a web engine, `device` on a mobile one), known before a session
starts, so a handle can declare its factory up front as upstream's `fixtures` does (`run/fixtures.ts`). .NET-only and transitional,
removed with [IEngine](./) (#2341). Null contributes none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_IEngine_FullPageScreenshots_"></a>
<a id="E2E_Engine_IEngine_FullPageScreenshots"></a>

### FullPageScreenshots


```csharp
bool FullPageScreenshots { get; }
```


The engine captures the whole scrollable page: `ScreenshotArtifactAsync`
honors [EngineScreenshotOptions](/api/E2E.Engine/EngineScreenshotOptions/), and `ObserveAsync` honors
[FullPage](/api/E2E.Engine/ObserveOptions/#E2E_Engine_ObserveOptions_FullPage) beside [Pixels](/api/E2E.Engine/ObserveOptions/#E2E_Engine_ObserveOptions_Pixels), for `App.ScreenshotAsync(new AppScreenshotOptions { FullPage = true })` and
`ToHaveScreenshotAsync(new ScreenScreenshotOptions { FullPage = true })`. Requires [Screenshot](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Screenshot). A full-page
capture masks every secure field on the page, not only those in the viewport. Without it the harness fails a full-page capture with
`UNSUPPORTED_CAPABILITY` before it reaches the engine. Upstream's `Engine.fullPageScreenshots`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_IEngine_GrantsAllPermissions_"></a>
<a id="E2E_Engine_IEngine_GrantsAllPermissions"></a>

### GrantsAllPermissions


```csharp
bool GrantsAllPermissions { get; }
```


The engine grants `app.permissions: 'all'`, which reaches it as [AllPermissions](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_AllPermissions). Without it the harness
refuses `'all'` at config load, so an engine that predates the value never receives it. Upstream's `EngineHandle.grantsAllPermissions`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_IEngine_LaunchArgumentValues_"></a>
<a id="E2E_Engine_IEngine_LaunchArgumentValues"></a>

### LaunchArgumentValues


```csharp
bool LaunchArgumentValues { get; }
```


Whether the engine reads the object form of `app.launchArguments` from [LaunchArgumentValues](/api/E2E.Engine/EngineAppInfo/#E2E_Engine_EngineAppInfo_LaunchArgumentValues) (upstream's
`EngineHandle.launchArgumentValues`). Without it the harness refuses an object at config load, and the engine only ever receives a list in
[LaunchArguments](/api/E2E.Engine/EngineAppInfo/#E2E_Engine_EngineAppInfo_LaunchArguments). The default is false, so an engine that predates the object form keeps compiling.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_IEngine_Name_"></a>
<a id="E2E_Engine_IEngine_Name"></a>

### Name


```csharp
string Name { get; }
```


The engine's name, which the report records in `run.targets[].engine` and the trace cache keys on (upstream's `engine.name`).
Defaults to [Platform](#E2E_Engine_IEngine_Platform), so an engine that does not name itself keeps compiling and keeps its cache key.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_IEngine_OpensScreens_"></a>
<a id="E2E_Engine_IEngine_OpensScreens"></a>

### OpensScreens


```csharp
bool OpensScreens { get; }
```


Whether `OpenScreenAsync` opens a blank screen; false where only the app opens screens. Upstream's `screens.open` being defined.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_IEngine_Platform_"></a>
<a id="E2E_Engine_IEngine_Platform"></a>

### Platform


```csharp
string Platform { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_IEngine_PointerActionKinds_"></a>
<a id="E2E_Engine_IEngine_PointerActionKinds"></a>

### PointerActionKinds


```csharp
IReadOnlyCollection<string> PointerActionKinds { get; }
```


The pointer action kinds every session of this engine declares ([PointerActionKinds](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_PointerActionKinds)), known before a session starts, so an
[EngineHandle](/api/E2E.Engine/EngineHandle/) built over the engine can declare `performAt` and `pointerActions` up front as upstream does. .NET-only and
transitional, removed with [IEngine](./) (#2341). The default declares none.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Engine_IEngine_ScreenMembers_"></a>
<a id="E2E_Engine_IEngine_ScreenMembers"></a>

### ScreenMembers


```csharp
Func<IEngineSession, EngineFixtureContext, object>? ScreenMembers { get; }
```


What this engine adds to each screen of a session ([Screen](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_Screen)): given the session and the context of the screen, the
object a test reads as `screen.Members<T>()`. .NET-only and transitional, removed with [IEngine](./) (#2341). The default
adds none.

**Value:** [Func&lt;IEngineSession, EngineFixtureContext, object&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_IEngine_Secrets_"></a>
<a id="E2E_Engine_IEngine_Secrets"></a>

### Secrets


```csharp
IReadOnlyList<Secret> Secrets { get; }
```


Every secret the engine's options hold (a `Secrets.Get` handle that went into an engine option), so the
config can check each against `secrets`. Upstream's `EngineHandle.secrets`. The default holds none, so an engine without a secret option keeps compiling.

**Value:** [IReadOnlyList&lt;Secret&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_IEngine_Version_"></a>
<a id="E2E_Engine_IEngine_Version"></a>

### Version


```csharp
string Version { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Engine_IEngine_StartAsync_"></a>
<a id="E2E_Engine_IEngine_StartAsync_E2E_Engine_EngineStartOptions_System_Threading_CancellationToken_"></a>

### StartAsync(EngineStartOptions, CancellationToken)


```csharp
Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineStartOptions](/api/E2E.Engine/EngineStartOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IEngineSession&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_IEngine_ValidateApp_"></a>
<a id="E2E_Engine_IEngine_ValidateApp_E2E_Engine_EngineAppDeclaration_E2E_Engine_EngineAppCheckInfo_"></a>

### ValidateApp(EngineAppDeclaration, EngineAppCheckInfo)


```csharp
EngineValidateResult? ValidateApp(EngineAppDeclaration app, EngineAppCheckInfo info)
```


Checks the app a target declares against what this engine can drive, at config load, synchronously: throw `INVALID_CONFIG`
naming [TargetName](/api/E2E.Engine/EngineAppCheckInfo/#E2E_Engine_EngineAppCheckInfo_TargetName) for a field the platform needs and the target left out (a URL, a bundle id) or one
it cannot drive. The harness has already checked every field's shape. May return the stable, non-secret identity of the app this
engine pins (a bundle id, a resolved build path), which binds saved sessions when the app has no URL and names the pinned app a
session launches; null returns none, as upstream's `void`. Upstream's optional `validate`; the default checks nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppDeclaration](/api/E2E.Engine/EngineAppDeclaration/) |  |
| `info` | [EngineAppCheckInfo](/api/E2E.Engine/EngineAppCheckInfo/) |  |

**Returns:** [EngineValidateResult?](/api/E2E.Engine/EngineValidateResult/)
