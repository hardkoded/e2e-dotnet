---
title: "EngineHandle"
description: "Upstream's engine handle (defineEngine's result, engine/manifest.ts): the validated engine with its capability set. A handle is only built by DefineEngine(En..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineHandle"
  hidden: true
---

<a id="E2E_Engine_EngineHandle"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class EngineHandle
```


Upstream's engine handle (`defineEngine`'s result, `engine/manifest.ts`): the validated engine with its capability set. A handle
is only built by [DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Manifest.cs)

## Properties

<a id="E2E_Engine_EngineHandle_Actions_"></a>
<a id="E2E_Engine_EngineHandle_Actions"></a>

### Actions


```csharp
public IReadOnlyList<string>? Actions { get; }
```


The action kinds [Perform](#E2E_Engine_EngineHandle_Perform) honors, or null without the actions capability.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_EngineHandle_AppIdentity_"></a>
<a id="E2E_Engine_EngineHandle_AppIdentity"></a>

### AppIdentity


```csharp
public Func<EngineAppDeclaration, string, string> AppIdentity { get; }
```


**Value:** [Func&lt;EngineAppDeclaration, string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineHandle_Artifacts_"></a>
<a id="E2E_Engine_EngineHandle_Artifacts"></a>

### Artifacts


```csharp
public EngineArtifactsSpec? Artifacts { get; }
```


**Value:** [EngineArtifactsSpec](/api/E2E.Engine/EngineArtifactsSpec/)

<a id="E2E_Engine_EngineHandle_Capabilities_"></a>
<a id="E2E_Engine_EngineHandle_Capabilities"></a>

### Capabilities


```csharp
public IReadOnlySet<string> Capabilities { get; }
```


The capabilities the spec declares: `observation`, `actions`, `location`, `viewport-intersection`, `pointer`, `keyboard`, `state`, `artifacts`, and each fixture name.

**Value:** [IReadOnlySet&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlyset-1)

<a id="E2E_Engine_EngineHandle_Dispose_"></a>
<a id="E2E_Engine_EngineHandle_Dispose"></a>

### Dispose


```csharp
public Func<EngineDisposeContext, Task>? Dispose { get; }
```


**Value:** [Func&lt;EngineDisposeContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_Doctor_"></a>
<a id="E2E_Engine_EngineHandle_Doctor"></a>

### Doctor


```csharp
public Func<EngineDoctorInfo, Task<IReadOnlyList<EngineDoctorCheck>>>? Doctor { get; }
```


**Value:** [Func&lt;EngineDoctorInfo, Task&lt;IReadOnlyList&lt;EngineDoctorCheck&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_DomClasses_"></a>
<a id="E2E_Engine_EngineHandle_DomClasses"></a>

### DomClasses


```csharp
public bool? DomClasses { get; }
```


True when the engine declares its located nodes are DOM elements.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineHandle_EndAttempt_"></a>
<a id="E2E_Engine_EngineHandle_EndAttempt"></a>

### EndAttempt


```csharp
public Func<EngineCleanupContext, Task>? EndAttempt { get; }
```


**Value:** [Func&lt;EngineCleanupContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_Errors_"></a>
<a id="E2E_Engine_EngineHandle_Errors"></a>

### Errors


```csharp
public bool? Errors { get; }
```


Whether the handle reports the errors the app did not catch; null when the spec does not declare it.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineHandle_Extend_"></a>
<a id="E2E_Engine_EngineHandle_Extend"></a>

### Extend


```csharp
public Func<EngineStepFactory, Screen, EngineExtension>? Extend { get; }
```


What this engine adds over an attempt ([Extend](/api/E2E.Engine/EngineSpec/#E2E_Engine_EngineSpec_Extend)); null when it adds none.

**Value:** [Func&lt;EngineStepFactory, Screen, EngineExtension&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineHandle_Finish_"></a>
<a id="E2E_Engine_EngineHandle_Finish"></a>

### Finish


```csharp
public Func<EngineFinishInfo, Task>? Finish { get; }
```


**Value:** [Func&lt;EngineFinishInfo, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_Fixtures_"></a>
<a id="E2E_Engine_EngineHandle_Fixtures"></a>

### Fixtures


```csharp
public IReadOnlyDictionary<string, Delegate>? Fixtures { get; }
```


**Value:** [IReadOnlyDictionary&lt;string, Delegate&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EngineHandle_GrantsAllPermissions_"></a>
<a id="E2E_Engine_EngineHandle_GrantsAllPermissions"></a>

### GrantsAllPermissions


```csharp
public bool? GrantsAllPermissions { get; }
```


Whether the engine grants `app.permissions: 'all'`; null when the spec does not declare it.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineHandle_Init_"></a>
<a id="E2E_Engine_EngineHandle_Init"></a>

### Init


```csharp
public Func<EngineInitInfo, Task>? Init { get; }
```


**Value:** [Func&lt;EngineInitInfo, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_Isolation_"></a>
<a id="E2E_Engine_EngineHandle_Isolation"></a>

### Isolation


```csharp
public string? Isolation { get; }
```


[Worker](/api/E2E.Engine/EngineIsolation/#E2E_Engine_EngineIsolation_Worker) when the engine's fixtures, app, and screen outlive an attempt; null for the default, [Attempt](/api/E2E.Engine/EngineIsolation/#E2E_Engine_EngineIsolation_Attempt).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineHandle_Keyboard_"></a>
<a id="E2E_Engine_EngineHandle_Keyboard"></a>

### Keyboard


```csharp
public EngineKeyboardSpec? Keyboard { get; }
```


**Value:** [EngineKeyboardSpec](/api/E2E.Engine/EngineKeyboardSpec/)

<a id="E2E_Engine_EngineHandle_Locate_"></a>
<a id="E2E_Engine_EngineHandle_Locate"></a>

### Locate


```csharp
public Func<LocatorExpression, OperationContext, Task<IReadOnlyList<SemanticNode>>>? Locate { get; }
```


**Value:** [Func&lt;LocatorExpression, OperationContext, Task&lt;IReadOnlyList&lt;SemanticNode&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineHandle_Logs_"></a>
<a id="E2E_Engine_EngineHandle_Logs"></a>

### Logs


```csharp
public bool? Logs { get; }
```


Whether the handle reports the app's console; null when the spec does not declare it.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineHandle_Members_"></a>
<a id="E2E_Engine_EngineHandle_Members"></a>

### Members


```csharp
public EngineMembersSpec? Members { get; }
```


What the engine adds to the core `context` and to each `screen`; null when it adds none.

**Value:** [EngineMembersSpec](/api/E2E.Engine/EngineMembersSpec/)

<a id="E2E_Engine_EngineHandle_Name_"></a>
<a id="E2E_Engine_EngineHandle_Name"></a>

### Name


```csharp
public string Name { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineHandle_Observe_"></a>
<a id="E2E_Engine_EngineHandle_Observe"></a>

### Observe


```csharp
public Func<OperationContext, ObserveOptions?, Task<EngineSnapshot>>? Observe { get; }
```


**Value:** [Func&lt;OperationContext, ObserveOptions, Task&lt;EngineSnapshot&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineHandle_Perform_"></a>
<a id="E2E_Engine_EngineHandle_Perform"></a>

### Perform


```csharp
public Func<NodeRef, LocatorAction, OperationContext, Task>? Perform { get; }
```


**Value:** [Func&lt;NodeRef, LocatorAction, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

<a id="E2E_Engine_EngineHandle_PerformAt_"></a>
<a id="E2E_Engine_EngineHandle_PerformAt"></a>

### PerformAt


```csharp
public Func<Point, PointerAction, OperationContext, Task>? PerformAt { get; }
```


**Value:** [Func&lt;Point, PointerAction, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

<a id="E2E_Engine_EngineHandle_Platform_"></a>
<a id="E2E_Engine_EngineHandle_Platform"></a>

### Platform


```csharp
public string Platform { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineHandle_PointerActions_"></a>
<a id="E2E_Engine_EngineHandle_PointerActions"></a>

### PointerActions


```csharp
public IReadOnlyList<string>? PointerActions { get; }
```


The pointer action kinds [PerformAt](#E2E_Engine_EngineHandle_PerformAt) honors, or null without the pointer capability.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_EngineHandle_Prepare_"></a>
<a id="E2E_Engine_EngineHandle_Prepare"></a>

### Prepare


```csharp
public Func<EnginePrepareInfo, Task<EnginePrepareResult?>>? Prepare { get; }
```


**Value:** [Func&lt;EnginePrepareInfo, Task&lt;EnginePrepareResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_ReplayProfile_"></a>
<a id="E2E_Engine_EngineHandle_ReplayProfile"></a>

### ReplayProfile


```csharp
public Func<object?, JsonObject?>? ReplayProfile { get; }
```


Effective non-secret settings that distinguish replays; unset, the launch overrides are the profile. Upstream's `replayProfile`.

**Value:** [Func&lt;object, JsonObject&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_Screens_"></a>
<a id="E2E_Engine_EngineHandle_Screens"></a>

### Screens


```csharp
public EngineScreensSpec? Screens { get; }
```


The session's tabs or windows, each addressable (capability `screens`); null when the engine declares none.

**Value:** [EngineScreensSpec](/api/E2E.Engine/EngineScreensSpec/)

<a id="E2E_Engine_EngineHandle_Secrets_"></a>
<a id="E2E_Engine_EngineHandle_Secrets"></a>

### Secrets


```csharp
public IReadOnlyList<Secret>? Secrets { get; }
```


The secrets the engine holds, each name once; null when the spec declares none.

**Value:** [IReadOnlyList&lt;Secret&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_EngineHandle_SelectsDevice_"></a>
<a id="E2E_Engine_EngineHandle_SelectsDevice"></a>

### SelectsDevice


```csharp
public bool? SelectsDevice { get; }
```


Whether `Prepare` binds the device `--device` names; null when the spec does not declare it.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineHandle_Session_"></a>
<a id="E2E_Engine_EngineHandle_Session"></a>

### Session


```csharp
public EngineSessionSpec? Session { get; }
```


**Value:** [EngineSessionSpec](/api/E2E.Engine/EngineSessionSpec/)

<a id="E2E_Engine_EngineHandle_SettleAttempt_"></a>
<a id="E2E_Engine_EngineHandle_SettleAttempt"></a>

### SettleAttempt


```csharp
public Func<EngineCleanupContext, Task>? SettleAttempt { get; }
```


**Value:** [Func&lt;EngineCleanupContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_Sibling_"></a>
<a id="E2E_Engine_EngineHandle_Sibling"></a>

### Sibling


```csharp
public Func<EngineHandle>? Sibling { get; }
```


A fresh handle with the same options, for a second isolated host; null when the engine cannot host one.

**Value:** [Func&lt;EngineHandle&gt;](https://learn.microsoft.com/dotnet/api/system.func-1)

<a id="E2E_Engine_EngineHandle_StartAttempt_"></a>
<a id="E2E_Engine_EngineHandle_StartAttempt"></a>

### StartAttempt


```csharp
public Func<EngineAttemptContext, Task>? StartAttempt { get; }
```


**Value:** [Func&lt;EngineAttemptContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineHandle_State_"></a>
<a id="E2E_Engine_EngineHandle_State"></a>

### State


```csharp
public EngineStateSpec? State { get; }
```


**Value:** [EngineStateSpec](/api/E2E.Engine/EngineStateSpec/)

<a id="E2E_Engine_EngineHandle_TapModifiers_"></a>
<a id="E2E_Engine_EngineHandle_TapModifiers"></a>

### TapModifiers


```csharp
public bool? TapModifiers { get; }
```


Whether the tap actions take modifier keys; null when the spec does not declare it.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineHandle_Validate_"></a>
<a id="E2E_Engine_EngineHandle_Validate"></a>

### Validate


```csharp
public Action<EngineAppDeclaration, EngineValidateOptions>? Validate { get; }
```


**Value:** [Action&lt;EngineAppDeclaration, EngineValidateOptions&gt;](https://learn.microsoft.com/dotnet/api/system.action-2)

<a id="E2E_Engine_EngineHandle_Version_"></a>
<a id="E2E_Engine_EngineHandle_Version"></a>

### Version


```csharp
public string Version { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineHandle_ViewportIntersection_"></a>
<a id="E2E_Engine_EngineHandle_ViewportIntersection"></a>

### ViewportIntersection


```csharp
public Func<NodeRef, OperationContext, Task<ViewportIntersection>>? ViewportIntersection { get; }
```


**Value:** [Func&lt;NodeRef, OperationContext, Task&lt;ViewportIntersection&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineHandle_Workers_"></a>
<a id="E2E_Engine_EngineHandle_Workers"></a>

### Workers


```csharp
public int? Workers { get; }
```


**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)
