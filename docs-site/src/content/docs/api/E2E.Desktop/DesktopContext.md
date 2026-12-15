---
title: "DesktopContext"
description: "The context of a desktop target: the app, with every window it has open as a screen, and what the desktop does, flat on it: context.CloseAppAsync(), context...."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopContext"
  hidden: true
---

<a id="E2E_Desktop_DesktopContext"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopContext : WindowContext, IAsyncDisposable
```


The context of a desktop target: the app, with every window it has open as a screen, and what the desktop does, flat on it:
`context.CloseAppAsync()`, `context.Keyboard.PressAsync()`. The window calls are left out, since `ScreensAsync` and
`WaitForScreenAsync` replace them. Each call is a `context.<method>` step. Upstream's `DesktopContext`
(`desktop/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Context](/api/E2E/Context/) → [WindowContext](/api/E2E/WindowContext/)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopContext.cs)

## Properties

<a id="E2E_Desktop_DesktopContext_Keyboard_"></a>
<a id="E2E_Desktop_DesktopContext_Keyboard"></a>

### Keyboard


```csharp
public DesktopKeyboard Keyboard { get; }
```


The keyboard, for whatever has focus in the active window.

**Value:** [DesktopKeyboard](/api/E2E.Desktop/DesktopKeyboard/)

<a id="E2E_Desktop_DesktopContext_Metadata_"></a>
<a id="E2E_Desktop_DesktopContext_Metadata"></a>

### Metadata


```csharp
public override DesktopMetadata Metadata { get; }
```


The version of the native driver. Reads the running driver, and fails with `INVALID_STATE` once the attempt has ended.

**Value:** [DesktopMetadata](/api/E2E.Desktop/DesktopMetadata/)

## Methods

<a id="E2E_Desktop_DesktopContext_CloseAppAsync_"></a>
<a id="E2E_Desktop_DesktopContext_CloseAppAsync_System_Threading_CancellationToken_"></a>

### CloseAppAsync(CancellationToken)


```csharp
public Task CloseAppAsync(CancellationToken cancellationToken = default)
```


Quits the app. `app.open()` launches it again; every test ends with it quit.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
