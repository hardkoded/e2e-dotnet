---
title: "EngineSessionSpec"
description: "Upstream's session hooks of an engine: opening, navigating back, resizing, switching and closing tabs, restarting, and resetting the app."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineSessionSpec"
  hidden: true
---

<a id="E2E_Engine_EngineSessionSpec"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineSessionSpec : IEquatable<EngineSessionSpec>
```


Upstream's `session` hooks of an engine: opening, navigating back, resizing, switching and closing tabs, restarting, and resetting the app.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineSessionSpec&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Manifest.cs)

## Properties

<a id="E2E_Engine_EngineSessionSpec_Back_"></a>
<a id="E2E_Engine_EngineSessionSpec_Back"></a>

### Back


```csharp
public Func<OperationContext, Task>? Back { get; init; }
```


**Value:** [Func&lt;OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionSpec_CloseApp_"></a>
<a id="E2E_Engine_EngineSessionSpec_CloseApp"></a>

### CloseApp


```csharp
public Func<OperationContext, Task>? CloseApp { get; init; }
```


Closes the app and keeps the context: a browser ends its tabs, a device, Electron, or desktop app quits. Storage, cookies, and
routes stay, and the next open starts the app fresh. Upstream's `engine.closeApp` (`session.app.close`).

**Value:** [Func&lt;OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionSpec_CloseTab_"></a>
<a id="E2E_Engine_EngineSessionSpec_CloseTab"></a>

### CloseTab


```csharp
public Func<int, OperationContext, Task>? CloseTab { get; init; }
```


Closes the open tab at a zero-based index, counted as [SwitchTab](#E2E_Engine_EngineSessionSpec_SwitchTab) counts them. When it was the tab shown, the engine shows
another, such as the tab that opened it. An index with no open tab, or the last open tab, is an `ACTION_FAILED` the model reads.

**Value:** [Func&lt;int, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionSpec_Navigate_"></a>
<a id="E2E_Engine_EngineSessionSpec_Navigate"></a>

### Navigate


```csharp
public Func<EngineNavigateOptions, OperationContext, Task>? Navigate { get; init; }
```


Opens [Url](/api/E2E.Engine/EngineNavigateOptions/#E2E_Engine_EngineNavigateOptions_Url) as the test wrote it and takes the engine-specific
[Options](/api/E2E.Engine/EngineNavigateOptions/#E2E_Engine_EngineNavigateOptions_Options) of `Screen.NavigateAsync(url, options)`. When set it replaces [Open](#E2E_Engine_EngineSessionSpec_Open) and
[OpenLink](#E2E_Engine_EngineSessionSpec_OpenLink) as the engine's navigate; without it, `Options` is refused with `INVALID_ARGUMENT`, since the
engine takes none. Upstream's `navigate` of the session handle.

**Value:** [Func&lt;EngineNavigateOptions, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionSpec_Open_"></a>
<a id="E2E_Engine_EngineSessionSpec_Open"></a>

### Open


```csharp
public Func<string, OperationContext, Task>? Open { get; init; }
```


**Value:** [Func&lt;string, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionSpec_OpenApp_"></a>
<a id="E2E_Engine_EngineSessionSpec_OpenApp"></a>

### OpenApp


```csharp
public Func<object?, OperationContext, Task>? OpenApp { get; init; }
```


Launches or foregrounds the pinned app for `App.OpenAsync(options)`: the options object is the test's options object (a
[AppOpenOptions](/api/E2E/AppOpenOptions/) or an engine's subclass) and the hook handles restart, another app, or an engine's own options. Upstream's
`openApp` of the session handle.

**Value:** [Func&lt;object, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionSpec_OpenLink_"></a>
<a id="E2E_Engine_EngineSessionSpec_OpenLink"></a>

### OpenLink


```csharp
public Func<string, OperationContext, Task>? OpenLink { get; init; }
```


Opens a link in the app under test, as a deep link or a universal link would: `Screen.NavigateAsync(path)` on a target that declares
`app.linkBase` lands here with the link joined and its scheme checked. A device engine's hook; a target whose engine lacks it
cannot declare `linkBase`. Upstream's `session.openLink`.

**Value:** [Func&lt;string, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionSpec_Reset_"></a>
<a id="E2E_Engine_EngineSessionSpec_Reset"></a>

### Reset


```csharp
public Func<OperationContext, Task>? Reset { get; init; }
```


**Value:** [Func&lt;OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionSpec_Resize_"></a>
<a id="E2E_Engine_EngineSessionSpec_Resize"></a>

### Resize


```csharp
public Func<ViewportSize, OperationContext, Task>? Resize { get; init; }
```


**Value:** [Func&lt;ViewportSize, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionSpec_Restart_"></a>
<a id="E2E_Engine_EngineSessionSpec_Restart"></a>

### Restart


```csharp
public Func<OperationContext, Task>? Restart { get; init; }
```


**Value:** [Func&lt;OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionSpec_SwitchTab_"></a>
<a id="E2E_Engine_EngineSessionSpec_SwitchTab"></a>

### SwitchTab


```csharp
public Func<int, OperationContext, Task>? SwitchTab { get; init; }
```


Shows the open tab at a zero-based index, in the order the tabs opened, as [Tabs](/api/E2E.Engine/EngineSnapshot/#E2E_Engine_EngineSnapshot_Tabs) counts them. An index with
no open tab is an `ACTION_FAILED` the model reads.

**Value:** [Func&lt;int, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)
