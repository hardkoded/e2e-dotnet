---
title: "ElectronScreenMembers"
description: "What this engine adds to each screen of a context: the window's own URL, a CSS locator in it, code run in its page, and its reload. The harness makes one per..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronScreenMembers"
  hidden: true
---

<a id="E2E_Electron_ElectronScreenMembers"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronScreenMembers
```


What this engine adds to each `screen` of a `context`: the window's own URL, a CSS locator in it, code run in its page, and its reload.
The harness makes one per screen, over a context whose operations name that window. Upstream's `ElectronScreenMembers`
(`screen-members.ts`), whose `createScreenMembers` is `Create`. Upstream's harness copies these onto the core screen; C#
objects take no members at run time, so a test reads them as `screen.Members<ElectronScreenMembers>()` (`Members&lt;T&gt;`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ScreenMembers.cs)

## Methods

<a id="E2E_Electron_ElectronScreenMembers_EvaluateAsync_"></a>
<a id="E2E_Electron_ElectronScreenMembers_EvaluateAsync_System_String_System_Object_System_Threading_CancellationToken_"></a>

### EvaluateAsync(string, object?, CancellationToken)


```csharp
public Task<object?> EvaluateAsync(string function, object? arg = null, CancellationToken cancellationToken = default)
```


Runs `function` in the window's page, with the app's own globals, and returns what it returns as plain data: JSON, or null
when it returns nothing. `function` is the source of a function expression, `(arg) => ...`: it cannot close over the
test's variables, so pass them as `arg`. Rejects with `ACTION_FAILED` in the states [UrlAsync(CancellationToken)](#E2E_Electron_ElectronScreenMembers_UrlAsync_System_Threading_CancellationToken_) does.
Upstream's `evaluate(fn, arg)`, whose `fn` is sent as source text too; C# cannot print a function's source, so the source is the parameter.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `function` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronScreenMembers_Locator_"></a>
<a id="E2E_Electron_ElectronScreenMembers_Locator_System_String_"></a>

### Locator(string)


```csharp
public Locator Locator(string selector)
```


A locator for a CSS selector in this window, for an element no role, label, text, or test id names. It matches as `electron.locator` does. Upstream's `locator()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Electron_ElectronScreenMembers_ReloadAsync_"></a>
<a id="E2E_Electron_ElectronScreenMembers_ReloadAsync_System_Threading_CancellationToken_"></a>

### ReloadAsync(CancellationToken)


```csharp
public Task ReloadAsync(CancellationToken cancellationToken = default)
```


Reloads the window's document and resolves once it has loaded again. Rejects with `ACTION_FAILED` in the states [UrlAsync(CancellationToken)](#E2E_Electron_ElectronScreenMembers_UrlAsync_System_Threading_CancellationToken_) does. Upstream's `reload()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronScreenMembers_UrlAsync_"></a>
<a id="E2E_Electron_ElectronScreenMembers_UrlAsync_System_Threading_CancellationToken_"></a>

### UrlAsync(CancellationToken)


```csharp
public Task<string> UrlAsync(CancellationToken cancellationToken = default)
```


The window's page's current URL. Rejects with `ACTION_FAILED` once the window has closed, and on `screen` while the app has no open window or is not running, as `title()` does. Upstream's `url()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
