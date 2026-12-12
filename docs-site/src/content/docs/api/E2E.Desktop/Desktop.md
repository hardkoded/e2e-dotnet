---
title: "Desktop"
description: "The desktop fixture: what a test asks of the desktop itself rather than of a control on screen. Each call is recorded as a desktop.<method> step bounded by t..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Desktop"
  hidden: true
---

<a id="E2E_Desktop_Desktop"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class Desktop
```


The `desktop` fixture: what a test asks of the desktop itself rather than of a control on screen. Each call is recorded as a
`desktop.<method>` step bounded by the action timeout. Upstream's `Desktop` interface and `createDesktopFixture` in
`desktop.ts`; the port's fixture is a class, and each method reads the cancellation token of its own call, so a fixture follows a harness
from the test body into its teardown.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/Desktop.cs)

## Properties

<a id="E2E_Desktop_Desktop_Keyboard_"></a>
<a id="E2E_Desktop_Desktop_Keyboard"></a>

### Keyboard


```csharp
public DesktopKeyboard Keyboard { get; }
```


The keyboard, for whatever has focus in the active window.

**Value:** [DesktopKeyboard](/api/E2E.Desktop/DesktopKeyboard/)

<a id="E2E_Desktop_Desktop_Platform_"></a>
<a id="E2E_Desktop_Desktop_Platform"></a>

### Platform


```csharp
public string Platform { get; }
```


The OS the app runs on: `macos` or `windows`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Desktop_Desktop_CloseAppAsync_"></a>
<a id="E2E_Desktop_Desktop_CloseAppAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Desktop_Desktop_WaitForWindowAsync_"></a>
<a id="E2E_Desktop_Desktop_WaitForWindowAsync_System_Func_System_Threading_Tasks_Task__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForWindowAsync(Func<Task>, TimeSpan?, CancellationToken)`


```csharp
public Task<DesktopWindow> WaitForWindowAsync(Func<Task> trigger, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Runs a trigger and waits for the window it opens, then returns that window once it is the active one. Throws `ACTION_FAILED` when no
window opens within `timeout`, or else the action timeout. Upstream's `waitForWindow`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;DesktopWindow&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Desktop_WindowAsync_"></a>
<a id="E2E_Desktop_Desktop_WindowAsync_E2E_Desktop_WindowMatcher_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WindowAsync(WindowMatcher, TimeSpan?, CancellationToken)


```csharp
public Task<DesktopWindow> WindowAsync(WindowMatcher which, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


The first open window whose title matches, waiting for it to open up to `timeout` or else the action timeout. It does not
become active; call [ActivateAsync(CancellationToken)](/api/E2E.Desktop/DesktopWindow/#E2E_Desktop_DesktopWindow_ActivateAsync_System_Threading_CancellationToken_). Upstream's `window`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `which` | [WindowMatcher](/api/E2E.Desktop/WindowMatcher/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;DesktopWindow&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Desktop_WindowsAsync_"></a>
<a id="E2E_Desktop_Desktop_WindowsAsync_System_Threading_CancellationToken_"></a>

### WindowsAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<DesktopWindow>> WindowsAsync(CancellationToken cancellationToken = default)
```


The app's open windows.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;DesktopWindow&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
