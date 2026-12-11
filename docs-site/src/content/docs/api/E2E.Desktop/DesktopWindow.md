---
title: "DesktopWindow"
description: "One window of the running app. The same window is the same object for as long as it stays open. Its reads ask the OS, so each is a task. Upstream's DesktopWi..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopWindow"
  hidden: true
---

<a id="E2E_Desktop_DesktopWindow"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopWindow
```


One window of the running app. The same window is the same object for as long as it stays open. Its reads ask the OS, so each is a task.
Upstream's `DesktopWindow` (`desktop.ts`); each call is recorded as a `window.<method>` step.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/Desktop.cs)

## Methods

<a id="E2E_Desktop_DesktopWindow_ActivateAsync_"></a>
<a id="E2E_Desktop_DesktopWindow_ActivateAsync_System_Threading_CancellationToken_"></a>

### ActivateAsync(CancellationToken)


```csharp
public Task ActivateAsync(CancellationToken cancellationToken = default)
```


Makes this the active window, whichever window has focus, until it closes or the app quits. Throws `ACTION_FAILED` when it has closed.
Upstream's `activate()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Desktop_DesktopWindow_CloseAsync_"></a>
<a id="E2E_Desktop_DesktopWindow_CloseAsync_System_Threading_CancellationToken_"></a>

### CloseAsync(CancellationToken)


```csharp
public Task CloseAsync(CancellationToken cancellationToken = default)
```


Closes the window as its close button does. When it was the active window, `screen` reads the focused window again. Throws
`ACTION_FAILED` when the window has no close button or stays open, as one that asks to save its changes does: its button was pressed.
Upstream's `close()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Desktop_DesktopWindow_IsActiveAsync_"></a>
<a id="E2E_Desktop_DesktopWindow_IsActiveAsync_System_Threading_CancellationToken_"></a>

### IsActiveAsync(CancellationToken)


```csharp
public Task<bool> IsActiveAsync(CancellationToken cancellationToken = default)
```


Whether this is the active window, the one the `desktop` fixture and the agent act on. A test's `screen` stays on the app's first window. Upstream's `isActive()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_DesktopWindow_IsClosedAsync_"></a>
<a id="E2E_Desktop_DesktopWindow_IsClosedAsync_System_Threading_CancellationToken_"></a>

### IsClosedAsync(CancellationToken)


```csharp
public Task<bool> IsClosedAsync(CancellationToken cancellationToken = default)
```


Whether the window has closed. Upstream's `isClosed()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_DesktopWindow_TitleAsync_"></a>
<a id="E2E_Desktop_DesktopWindow_TitleAsync_System_Threading_CancellationToken_"></a>

### TitleAsync(CancellationToken)


```csharp
public Task<string> TitleAsync(CancellationToken cancellationToken = default)
```


The window's current title. Throws `ACTION_FAILED` when it has closed. Upstream's `title()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
