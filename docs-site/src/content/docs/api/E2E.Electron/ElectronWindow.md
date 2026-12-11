---
title: "ElectronWindow"
description: "One window of the running app: a BrowserWindow, a WebContentsView, or a <webview> guest. The same window is the same object for as long as the app runs. Each..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronWindow"
  hidden: true
---

<a id="E2E_Electron_ElectronWindow"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronWindow
```


One window of the running app: a `BrowserWindow`, a `WebContentsView`, or a `<webview>` guest. The same window is the same
object for as long as the app runs. Each call is recorded as an `electron.window.<method>` step. Upstream's `ElectronWindow`
(`fixtures.ts`); its `electron.ts` builds the handle.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Electron.cs)

## Properties

<a id="E2E_Electron_ElectronWindow_IsActive_"></a>
<a id="E2E_Electron_ElectronWindow_IsActive"></a>

### IsActive


```csharp
public bool IsActive { get; }
```


Whether this is the active window, the one the `electron` fixture and the agent act on. A test's `screen` stays on the first window. Upstream's `isActive()`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_ElectronWindow_IsClosed_"></a>
<a id="E2E_Electron_ElectronWindow_IsClosed"></a>

### IsClosed


```csharp
public bool IsClosed { get; }
```


Whether the window has closed. Upstream's `isClosed()`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

## Methods

<a id="E2E_Electron_ElectronWindow_ActivateAsync_"></a>
<a id="E2E_Electron_ElectronWindow_ActivateAsync_System_Threading_CancellationToken_"></a>

### ActivateAsync(CancellationToken)


```csharp
public Task ActivateAsync(CancellationToken cancellationToken = default)
```


Makes this the active window. Throws `ACTION_FAILED` when it has closed. Upstream's `activate()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronWindow_CloseAsync_"></a>
<a id="E2E_Electron_ElectronWindow_CloseAsync_System_Threading_CancellationToken_"></a>

### CloseAsync(CancellationToken)


```csharp
public Task CloseAsync(CancellationToken cancellationToken = default)
```


Closes the window, past any `beforeunload` guard. When it was the active window, the window that opened it is active again, else the
one active before it. Upstream's `close()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronWindow_EvaluateAsync_"></a>
<a id="E2E_Electron_ElectronWindow_EvaluateAsync_System_String_System_Object_System_Threading_CancellationToken_"></a>

### EvaluateAsync(string, object?, CancellationToken)


```csharp
public Task<object?> EvaluateAsync(string function, object? arg = null, CancellationToken cancellationToken = default)
```


Runs `function` in the window's page, with the app's own globals, and returns what it returns, which must be JSON.
`function` is the source of a function expression, `(arg) => ...`: it cannot close over the test's variables, so
pass them as `arg`. Upstream's `evaluate(fn, arg)`, whose `fn` is sent as source text too; C# cannot print a
function's source, so the source is the parameter.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `function` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronWindow_ReloadAsync_"></a>
<a id="E2E_Electron_ElectronWindow_ReloadAsync_System_Threading_CancellationToken_"></a>

### ReloadAsync(CancellationToken)


```csharp
public Task ReloadAsync(CancellationToken cancellationToken = default)
```


Reloads the window's document and completes once it has loaded again. Upstream's `reload()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronWindow_TitleAsync_"></a>
<a id="E2E_Electron_ElectronWindow_TitleAsync_System_Threading_CancellationToken_"></a>

### TitleAsync(CancellationToken)


```csharp
public Task<string> TitleAsync(CancellationToken cancellationToken = default)
```


The document's current title, or the OS window's when the document has none. Upstream's `title()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronWindow_UrlAsync_"></a>
<a id="E2E_Electron_ElectronWindow_UrlAsync_System_Threading_CancellationToken_"></a>

### UrlAsync(CancellationToken)


```csharp
public Task<string> UrlAsync(CancellationToken cancellationToken = default)
```


The page's current URL. Upstream's `url()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
