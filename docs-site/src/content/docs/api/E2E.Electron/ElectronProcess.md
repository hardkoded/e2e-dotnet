---
title: "ElectronProcess"
description: "Starts the Electron binary and holds its process: the DevTools pipe to its windows, the address of its main process's inspector once it prints one, what it w..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronProcess"
  hidden: true
---

<a id="E2E_Electron_ElectronProcess"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronProcess
```


Starts the Electron binary and holds its process: the DevTools pipe to its windows, the address of its main process's inspector once it
prints one, what it wrote to stderr, and the kill that takes its whole process tree. Port of upstream's `launcher.ts`
(`ElectronProcess` and its free functions, here static members). The DevTools pipe is Unix-only for now: a .NET process cannot pass
the two extra descriptors Chromium reads, so the start goes through `sh`, which maps the child's stdin and stdout to fd 3 and 4.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

## Constructors

<a id="E2E_Electron_ElectronProcess__ctor_"></a>
<a id="E2E_Electron_ElectronProcess__ctor_E2E_Electron_LaunchCommand_"></a>

### ElectronProcess(LaunchCommand)


```csharp
public ElectronProcess(LaunchCommand command)
```


Starts `command`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `command` | [LaunchCommand](/api/E2E.Electron/LaunchCommand/) |  |

## Properties

<a id="E2E_Electron_ElectronProcess_Browser_"></a>
<a id="E2E_Electron_ElectronProcess_Browser"></a>

### Browser


```csharp
public Connection Browser { get; }
```


The DevTools protocol of the app's browser process, over the pipe.

**Value:** [Connection](/api/E2E.Electron.Cdp/Connection/)

<a id="E2E_Electron_ElectronProcess_Ended_"></a>
<a id="E2E_Electron_ElectronProcess_Ended"></a>

### Ended


```csharp
public ProcessExit? Ended { get; }
```


How the process ended, or null while it runs. Upstream's `ended`.

**Value:** [ProcessExit](/api/E2E.Electron/ProcessExit/)

<a id="E2E_Electron_ElectronProcess_Exited_"></a>
<a id="E2E_Electron_ElectronProcess_Exited"></a>

### Exited


```csharp
public Task<ProcessExit> Exited { get; }
```


Completes when the process ends, however it does; a binary that cannot be started ends at once.

**Value:** [Task&lt;ProcessExit&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronProcess_Inspector_"></a>
<a id="E2E_Electron_ElectronProcess_Inspector"></a>

### Inspector


```csharp
public Task<string> Inspector { get; }
```


The address of the main process's inspector, once it printed one; never completes for an app that opens none.

**Value:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronProcess_InspectorSeen_"></a>
<a id="E2E_Electron_ElectronProcess_InspectorSeen"></a>

### InspectorSeen


```csharp
public bool InspectorSeen { get; }
```


Whether the main process printed its inspector's address.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_ElectronProcess_Pid_"></a>
<a id="E2E_Electron_ElectronProcess_Pid"></a>

### Pid


```csharp
public int? Pid { get; }
```


The id of the process the binary started, the app's main process; null for a binary that could not be started. Upstream's `pid`.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_ElectronProcess_SpawnError_"></a>
<a id="E2E_Electron_ElectronProcess_SpawnError"></a>

### SpawnError


```csharp
public Exception? SpawnError { get; }
```


Why the binary could not be started at all.

**Value:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

## Methods

<a id="E2E_Electron_ElectronProcess_KillNow_"></a>
<a id="E2E_Electron_ElectronProcess_KillNow"></a>

### KillNow()


```csharp
public void KillNow()
```


Kills the process and every process it started, without waiting for them. Upstream's `killNow`.

<a id="E2E_Electron_ElectronProcess_OnWaitingForInspector_"></a>
<a id="E2E_Electron_ElectronProcess_OnWaitingForInspector_System_Action_"></a>

### OnWaitingForInspector(Action)


```csharp
public void OnWaitingForInspector(Action handler)
```


Runs `handler` when the process is done and waits only for the inspector's client to let go. Upstream's `onWaitingForInspector`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [Action](https://learn.microsoft.com/dotnet/api/system.action) |  |

<a id="E2E_Electron_ElectronProcess_ProcessArguments_"></a>
<a id="E2E_Electron_ElectronProcess_ProcessArguments_System_Collections_Generic_IReadOnlyList_System_String__System_String_"></a>

### `ProcessArguments(IReadOnlyList<string>, string?)`


```csharp
public static List<string> ProcessArguments(IReadOnlyList<string> args, string? platform = null)
```


The command line an app starts with: the engine's switches, the caller's own (the app path first), then the engine's for the OS. Upstream's `processArguments`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `args` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `platform` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [List&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.list-1)

<a id="E2E_Electron_ElectronProcess_StderrTail_"></a>
<a id="E2E_Electron_ElectronProcess_StderrTail_System_Int32_"></a>

### StderrTail(int)


```csharp
public List<string> StderrTail(int count)
```


The last lines the app wrote to stderr, each once, in order. Upstream's `stderrTail`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `count` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [List&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.list-1)
