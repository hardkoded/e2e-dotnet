---
title: "ElectronContextMembers"
description: "What an Electron target adds to its context, read with context.Members<ElectronContextMembers>(): the dialogs and downloads the windows of one context share...."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronContextMembers"
  hidden: true
---

<a id="E2E_Electron_ElectronContextMembers"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronContextMembers
```


What an Electron target adds to its `context`, read with `context.Members<ElectronContextMembers>()`: the dialogs and downloads the
windows of one context share. Each call is a `context.<method>` step. Upstream's `ElectronContextMembers` (`fixtures.ts`);
upstream copies these onto `context`, which a C# object cannot take at run time.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Methods

<a id="E2E_Electron_ElectronContextMembers_OnDialogAsync_"></a>
<a id="E2E_Electron_ElectronContextMembers_OnDialogAsync_E2E_Electron_DialogHandler_System_Threading_CancellationToken_"></a>

### OnDialogAsync(DialogHandler, CancellationToken)


```csharp
public Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default)
```


Answers the `alert` and `confirm` dialogs the app opens from now on: [Accept](/api/E2E.Electron/DialogHandler/#E2E_Electron_DialogHandler_Accept),
[Dismiss](/api/E2E.Electron/DialogHandler/#E2E_Electron_DialogHandler_Dismiss), or a function that must call `AcceptAsync` or `DismissAsync`. The newest handler wins.
Returns what removes it. A dialog no handler takes is dismissed and fails the test's next step. Upstream's `onDialog`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [DialogHandler](/api/E2E.Electron/DialogHandler/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Func&lt;Task&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronContextMembers_WaitForDownloadAsync_"></a>
<a id="E2E_Electron_ElectronContextMembers_WaitForDownloadAsync_System_Func_System_Threading_Tasks_Task__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForDownloadAsync(Func<Task>, TimeSpan?, CancellationToken)`


```csharp
public Task<ElectronDownload> WaitForDownloadAsync(Func<Task> trigger, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Runs `trigger` and waits for the download it starts to finish, up to `timeout` or else the action
timeout. It returns the app's own file, which the test reads and may delete; the report keeps a copy of its own as a `download` artifact. Upstream's `waitForDownload`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ElectronDownload&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
