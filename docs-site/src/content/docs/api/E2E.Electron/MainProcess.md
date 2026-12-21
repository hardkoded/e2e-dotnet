---
title: "MainProcess"
description: "The app's main process, reached over the Node inspector it opens with --inspect: where context.evaluate runs, and where the main process's console is read. A..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MainProcess"
  hidden: true
---

<a id="E2E_Electron_MainProcess"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class MainProcess
```


The app's main process, reached over the Node inspector it opens with `--inspect`: where `context.evaluate` runs, and where the
main process's console is read. An app that opens no inspector has none of this. Port of upstream's `main-process.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/MainProcess.cs)

## Methods

<a id="E2E_Electron_MainProcess_BindAsync_"></a>
<a id="E2E_Electron_MainProcess_BindAsync_System_String_System_Action_System_String__"></a>

### `BindAsync(string, Action<string>)`


```csharp
public Task BindAsync(string name, Action<string> handler)
```


Registers a runtime binding in the main process: `handler` gets each payload the app sends to it. Upstream's `bind`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `handler` | [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_MainProcess_Close_"></a>
<a id="E2E_Electron_MainProcess_Close"></a>

### Close()


```csharp
public void Close()
```


Disconnects. Node waits for its inspector's clients before it exits, so a quitting app is let go of here. Upstream's `close`.

<a id="E2E_Electron_MainProcess_ConnectAsync_"></a>
<a id="E2E_Electron_MainProcess_ConnectAsync_System_Uri_System_TimeSpan_E2E_Electron_MainConsole_"></a>

### ConnectAsync(Uri, TimeSpan, MainConsole)


```csharp
public static Task<MainProcess> ConnectAsync(Uri url, TimeSpan timeout, MainConsole onConsole)
```


Connects to the inspector at `url` and starts reading the main process's console. Upstream's `connect`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [Uri](https://learn.microsoft.com/dotnet/api/system.uri) |  |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `onConsole` | [MainConsole](/api/E2E.Electron/MainConsole/) |  |

**Returns:** [Task&lt;MainProcess&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_MainProcess_EvaluateAsync_"></a>
<a id="E2E_Electron_MainProcess_EvaluateAsync_System_String_System_Object_"></a>

### EvaluateAsync(string, object?)


```csharp
public Task<object?> EvaluateAsync(string function, object? arg)
```


Runs `function` in the main process with its `electron` module and `arg`, and returns what it
returns as plain data ([PlainData](/api/E2E.Electron/Evaluate/#E2E_Electron_Evaluate_PlainData)). The function is sent as source text (a function expression such as
`({ app }, arg) => ...`), and the argument as JSON. .NET-only: C# has no function to turn into source, so the caller names the
source. Upstream's `evaluate`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `function` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
