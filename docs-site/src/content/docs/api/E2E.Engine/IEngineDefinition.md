---
title: "IEngineDefinition"
description: "The static facts of a v2 Engine<T>: its name, version and platform, the secrets its options hold, and its optional Validate and Doctor. A Engine<T> implement..."
editUrl: false
prev: false
next: false
sidebar:
  label: "IEngineDefinition"
  hidden: true
---

<a id="E2E_Engine_IEngineDefinition"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public interface IEngineDefinition
```


The static facts of a v2 `Engine<T>`: its name, version and platform, the secrets its options hold,
and its optional `Validate` and `Doctor`. A
`Engine<T>` implements it, so a target can carry an engine without naming its worker data type.

**Derived:** [Engine&lt;TWorkerData&gt;](/api/E2E.Engine/Engine-1/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngineDefinition.cs)

## Properties

<a id="E2E_Engine_IEngineDefinition_AppIdentity_"></a>
<a id="E2E_Engine_IEngineDefinition_AppIdentity"></a>

### AppIdentity


```csharp
Func<EngineAppDeclaration, string, string> AppIdentity { get; }
```


Names the app under test; see `AppIdentity`.

**Value:** [Func&lt;EngineAppDeclaration, string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_IEngineDefinition_Doctor_"></a>
<a id="E2E_Engine_IEngineDefinition_Doctor"></a>

### Doctor


```csharp
Func<EngineDoctorInfo, Task<IReadOnlyList<EngineDoctorCheck>>>? Doctor { get; }
```


Read-only checks of this machine for `e2e doctor`.

**Value:** [Func&lt;EngineDoctorInfo, Task&lt;IReadOnlyList&lt;EngineDoctorCheck&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_IEngineDefinition_Name_"></a>
<a id="E2E_Engine_IEngineDefinition_Name"></a>

### Name


```csharp
string Name { get; }
```


Engine name, for diagnostics.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_IEngineDefinition_Platform_"></a>
<a id="E2E_Engine_IEngineDefinition_Platform"></a>

### Platform


```csharp
string Platform { get; }
```


Platform label this engine drives (`web`, `ios`, `android`, or a label of the engine's own).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_IEngineDefinition_ReplayProfile_"></a>
<a id="E2E_Engine_IEngineDefinition_ReplayProfile"></a>

### ReplayProfile


```csharp
Func<object?, JsonObject?>? ReplayProfile { get; }
```


Effective non-secret settings that distinguish replays; unset, the launch overrides are the profile. Upstream's `replayProfile`.

**Value:** [Func&lt;object, JsonObject&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_IEngineDefinition_Secrets_"></a>
<a id="E2E_Engine_IEngineDefinition_Secrets"></a>

### Secrets


```csharp
IReadOnlyList<Secret>? Secrets { get; }
```


The secrets the engine's options hold, as handles; each name is kept once.

**Value:** [IReadOnlyList&lt;Secret&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_IEngineDefinition_Validate_"></a>
<a id="E2E_Engine_IEngineDefinition_Validate"></a>

### Validate


```csharp
Action<EngineAppDeclaration, EngineValidateOptions>? Validate { get; }
```


Checks the app a target declares, at config load.

**Value:** [Action&lt;EngineAppDeclaration, EngineValidateOptions&gt;](https://learn.microsoft.com/dotnet/api/system.action-2)

<a id="E2E_Engine_IEngineDefinition_Version_"></a>
<a id="E2E_Engine_IEngineDefinition_Version"></a>

### Version


```csharp
string Version { get; }
```


Implementation version, recorded as provenance and part of the trace cache identity.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
