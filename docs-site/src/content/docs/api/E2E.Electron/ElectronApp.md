---
title: "ElectronApp"
description: "The app of an Electron target, what App.Members<ElectronApp>() reads: the directory it keeps its data in, its menu bar, and code run in its main process. Eac..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronApp"
  hidden: true
---

<a id="E2E_Electron_ElectronApp"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronApp
```


The app of an Electron target, what `App.Members<ElectronApp>()` reads: the directory it keeps its data in, its menu bar, and code run
in its main process. Each async call is an `app.<method>` step. Upstream's `ElectronApp` (`fixtures.ts`), whose
`open` and `close` are the core app's, with [ElectronAppOpenOptions](/api/E2E.Electron/ElectronAppOpenOptions/).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_ElectronApp_Menu_"></a>
<a id="E2E_Electron_ElectronApp_Menu"></a>

### Menu


```csharp
public ElectronMenu Menu { get; }
```


The app's menu bar, on macOS.

**Value:** [ElectronMenu](/api/E2E.Electron/ElectronMenu/)

<a id="E2E_Electron_ElectronApp_UserDataDir_"></a>
<a id="E2E_Electron_ElectronApp_UserDataDir"></a>

### UserDataDir


```csharp
public string UserDataDir { get; }
```


The directory the app keeps its data in for this context, empty until the app writes to it. It exists before the app is launched, so a test
can put data in it first, or pass it on with [Env](/api/E2E.Electron/ElectronAppOpenOptions/#E2E_Electron_ElectronAppOpenOptions_Env). Upstream's `userDataDir`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_ElectronApp_EvaluateAsync_"></a>
<a id="E2E_Electron_ElectronApp_EvaluateAsync_System_String_System_Object_System_Threading_CancellationToken_"></a>

### EvaluateAsync(string, object?, CancellationToken)


```csharp
public Task<object?> EvaluateAsync(string function, object? arg = null, CancellationToken cancellationToken = default)
```


Runs `function` in the app's main process and returns what it returns, which must be serializable. `function` is the
source of a function expression, `(electron, arg) => ...`, taking the main process's `electron` module: it cannot close over the
test's variables, so pass them as `arg`. Code with the main process's full authority, as trusted as the test itself.
Upstream's `evaluate`, whose function is sent as source text too; C# cannot print a function's source, so the source is the parameter
(upstream's `ElectronMainModule` type has no C# counterpart).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `function` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
