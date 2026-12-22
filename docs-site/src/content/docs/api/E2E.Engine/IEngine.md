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

**Derived:** [DesktopEngineAdapter](/api/E2E.Desktop/DesktopEngineAdapter/), [ElectronEngineAdapter](/api/E2E.Electron/ElectronEngineAdapter/), [WebEngine](/api/E2E.Engine/WebEngine/), [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/)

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

<a id="E2E_Engine_IEngine_ContextFactory_"></a>
<a id="E2E_Engine_IEngine_ContextFactory"></a>

### ContextFactory


```csharp
Func<ContextInit, Context>? ContextFactory { get; }
```


Builds the `context` a test reads ([ContextFactory](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_ContextFactory)), for an engine whose context has a type of its own, such
as a mobile engine's `MobileContext`. .NET-only and transitional, removed with [IEngine](./) (#2341). The default builds the core context.

**Value:** [Func&lt;ContextInit, Context&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_IEngine_ContextMembers_"></a>
<a id="E2E_Engine_IEngine_ContextMembers"></a>

### ContextMembers


```csharp
Func<IEngineSession, EngineFixtureContext, object>? ContextMembers { get; }
```


What this engine adds to the `context` ([Context](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_Context)): given the session and the context, the object a test reads as
`context.Members<T>()`. .NET-only and transitional, removed with [IEngine](./) (#2341). The default adds none.

**Value:** [Func&lt;IEngineSession, EngineFixtureContext, object&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_IEngine_Extend_"></a>
<a id="E2E_Engine_IEngine_Extend"></a>

### Extend


```csharp
Func<IEngineSession, EngineStepFactory, Screen, EngineExtension>? Extend { get; }
```


What this engine adds over an attempt ([Extend](/api/E2E.Engine/EngineSpec/#E2E_Engine_EngineSpec_Extend)), given the started session as well because the in-tree adapter knows it only
once the attempt starts. .NET-only and transitional, removed with [IEngine](./) (#2341). The default adds none.

**Value:** [Func&lt;IEngineSession, EngineStepFactory, Screen, EngineExtension&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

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

<a id="E2E_Engine_IEngine_GrantsAllPermissions_"></a>
<a id="E2E_Engine_IEngine_GrantsAllPermissions"></a>

### GrantsAllPermissions


```csharp
bool GrantsAllPermissions { get; }
```


The engine grants `app.permissions: 'all'`, which reaches it as [AllPermissions](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_AllPermissions). Without it the harness
refuses `'all'` at config load, so an engine that predates the value never receives it. Upstream's `EngineHandle.grantsAllPermissions`.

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

<a id="E2E_Engine_IEngine_OpenApp_"></a>
<a id="E2E_Engine_IEngine_OpenApp"></a>

### OpenApp


```csharp
Func<IEngineSession, object?, OperationContext, Task>? OpenApp { get; }
```


Launches or foregrounds the app for `App.OpenAsync(options)` ([OpenApp](/api/E2E.Engine/EngineSessionSpec/#E2E_Engine_EngineSessionSpec_OpenApp)), given the started session as
the in-tree adapter knows it only then. .NET-only and transitional, removed with [IEngine](./) (#2341). The default adds none.

**Value:** [Func&lt;IEngineSession, object, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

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

<a id="E2E_Engine_IEngine_ReplayProfile_"></a>
<a id="E2E_Engine_IEngine_ReplayProfile_System_Object_"></a>

### ReplayProfile(object?)


```csharp
JsonObject? ReplayProfile(object? overrides = null)
```


Effective non-secret settings that distinguish replays, including factory defaults: a plain object of the values that change what the
agent sees, or null for the default settings (upstream's `replayProfile`). It only affects agent replay.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `overrides` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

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

<a id="E2E_Engine_IEngine_Validate_"></a>
<a id="E2E_Engine_IEngine_Validate_E2E_Engine_EngineAppDeclaration_E2E_Engine_EngineValidateOptions_"></a>

### Validate(EngineAppDeclaration, EngineValidateOptions)


```csharp
EngineValidateResult? Validate(EngineAppDeclaration app, EngineValidateOptions options)
```


Checks the app a target declares against what this engine can drive, at config load, synchronously: throw `INVALID_CONFIG`
for a field the platform needs and the target left out (a URL, a bundle id) or one it cannot drive; the harness prefixes the
target's name. Core checks `url`, `basicAuth`, `identity`, and `environment` and passes every other field through
as written (`linkBase` among them), so this is the only check they get. `basicAuth.password` arrives as a placeholder: the
password itself reaches the engine's start. May return a stable, non-secret [AppIdentity](/api/E2E.Engine/EngineValidateResult/#E2E_Engine_EngineValidateResult_AppIdentity) (a bundle
id, a resolved build path) that binds saved sessions when the app has no `url`, and names the pinned app `app.open()` launches.
Upstream's optional `validate`; the default checks nothing and returns null, as upstream's `void`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppDeclaration](/api/E2E.Engine/EngineAppDeclaration/) |  |
| `options` | [EngineValidateOptions](/api/E2E.Engine/EngineValidateOptions/) |  |

**Returns:** [EngineValidateResult](/api/E2E.Engine/EngineValidateResult/)
