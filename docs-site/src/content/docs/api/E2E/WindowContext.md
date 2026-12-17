---
title: "WindowContext"
description: "The context of an engine with more than one screen: the web, Electron, and the desktop. Upstream's WindowContext."
editUrl: false
prev: false
next: false
sidebar:
  label: "WindowContext"
  hidden: true
---

<a id="E2E_WindowContext"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class WindowContext : Context, IAsyncDisposable
```


The context of an engine with more than one screen: the web, Electron, and the desktop. Upstream's `WindowContext`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Context](/api/E2E/Context/)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

**Derived:** [BidiContext](/api/E2E.Bidi/BidiContext/), [DesktopContext](/api/E2E.Desktop/DesktopContext/), [ElectronContext](/api/E2E.Electron/ElectronContext/), [WebContext](/api/E2E/WebContext/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Context.cs)

## Constructors

<a id="E2E_WindowContext__ctor_"></a>
<a id="E2E_WindowContext__ctor_E2E_ContextInit_"></a>

### WindowContext(ContextInit)


```csharp
protected WindowContext(ContextInit init)
```


Makes the window context an engine's [ContextFactory](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_ContextFactory) builds, over what the harness made for the attempt. .NET-only,
as `#ctor` is.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `init` | [ContextInit](/api/E2E/ContextInit/) |  |

## Properties

<a id="E2E_WindowContext_CanOpenScreens_"></a>
<a id="E2E_WindowContext_CanOpenScreens"></a>

### CanOpenScreens


```csharp
public bool CanOpenScreens { get; }
```


Whether the engine opens a blank screen on request, which `NewScreenAsync` needs. .NET-only: see `NewScreenAsync`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_WindowContext_Screen_"></a>
<a id="E2E_WindowContext_Screen"></a>

### Screen


```csharp
public WindowScreen Screen { get; }
```


The first screen of this context, for the whole test.

**Value:** [WindowScreen](/api/E2E/WindowScreen/)

## Methods

<a id="E2E_WindowContext_NewScreenAsync_"></a>
<a id="E2E_WindowContext_NewScreenAsync_System_String_System_Threading_CancellationToken_"></a>

### NewScreenAsync(string?, CancellationToken)


```csharp
public Task<WindowScreen> NewScreenAsync(string? url = null, CancellationToken cancellationToken = default)
```


Opens a screen, blank or at `url` (as `screen.navigate` resolves it), which becomes neither the active one nor the first. A screen
that fails to open at `url` is closed before the error is thrown. Throws `APP_NOT_OPEN` before `App.OpenAsync` and after the app closed, and `UNSUPPORTED_CAPABILITY` where only the app opens screens
([CanOpenScreens](#E2E_WindowContext_CanOpenScreens) says where that is). Upstream's `newScreen(url?)` exists only where the engine opens screens; C# has no optional member.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WindowScreen&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WindowContext_ScreensAsync_"></a>
<a id="E2E_WindowContext_ScreensAsync_E2E_ScreenMatcher_System_Threading_CancellationToken_"></a>

### ScreensAsync(ScreenMatcher?, CancellationToken)


```csharp
public Task<IReadOnlyList<WindowScreen>> ScreensAsync(ScreenMatcher? match = null, CancellationToken cancellationToken = default)
```


The open screens: [Screen](#E2E_WindowContext_Screen) first while it is open, then the others in the order they opened; with `match`, only the
ones it picks.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `match` | [ScreenMatcher](/api/E2E/ScreenMatcher/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;WindowScreen&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WindowContext_WaitForScreenAsync_"></a>
<a id="E2E_WindowContext_WaitForScreenAsync_E2E_ScreenMatcher_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### WaitForScreenAsync(ScreenMatcher, ActionOptions?, CancellationToken)


```csharp
public Task<WindowScreen> WaitForScreenAsync(ScreenMatcher match, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Resolves with the first open screen `match` picks, waiting for one to open: for a screen the app opens on its own. It does not become
the active one. Throws `ACTION_FAILED` when none is open in time.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `match` | [ScreenMatcher](/api/E2E/ScreenMatcher/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WindowScreen&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WindowContext_WaitForScreenAsync_System_Func_System_Threading_Tasks_Task__E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### `WaitForScreenAsync(Func<Task>, ActionOptions?, CancellationToken)`


```csharp
public Task<WindowScreen> WaitForScreenAsync(Func<Task> trigger, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Runs `trigger` and resolves with the screen it opened: a popup, a new window. The new screen does not become the active one, and
[Screen](#E2E_WindowContext_Screen) stays the first. Throws `ACTION_FAILED` when none opens in time. [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) runs from the call and
never cuts `trigger` short, whose calls keep their own timeouts: once `trigger` returns, the screen is looked for at
least once, and waited for only for what is left.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WindowScreen&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
