---
title: "ElectronContext"
description: "The context of an Electron target: the app, each of its windows as a screen, and what the app does, flat on it: context.LaunchAsync(), context.EvaluateAsync(..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronContext"
  hidden: true
---

<a id="E2E_Electron_ElectronContext"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronContext : WindowContext, IAsyncDisposable
```


The context of an Electron target: the app, each of its windows as a screen, and what the app does, flat on it: `context.LaunchAsync()`,
`context.EvaluateAsync()`, `context.Expect`. The window calls are left out, since `ScreensAsync` and
`WaitForScreenAsync` replace them, and so is `Locator`: `screen.Locator()` queries one window. Each call is a
`context.<method>` step. Upstream's `ElectronContext` (`electron/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Context](/api/E2E/Context/) → [WindowContext](/api/E2E/WindowContext/)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronContext.cs)

## Properties

<a id="E2E_Electron_ElectronContext_Expect_"></a>
<a id="E2E_Electron_ElectronContext_Expect"></a>

### Expect


```csharp
public IElectronExpectation Expect { get; }
```


The matchers of `expect(electron)`: the active window's URL, title, and one node's class, each polled until the assertion timeout.
Upstream's `expect(electron)`; the port has no `expect` to extend, so the matchers are a member of the fixture.

**Value:** [IElectronExpectation](/api/E2E.Electron/IElectronExpectation/)

<a id="E2E_Electron_ElectronContext_Keyboard_"></a>
<a id="E2E_Electron_ElectronContext_Keyboard"></a>

### Keyboard


```csharp
public ElectronKeyboard Keyboard { get; }
```


Keyboard input to the active window.

**Value:** [ElectronKeyboard](/api/E2E.Electron/ElectronKeyboard/)

<a id="E2E_Electron_ElectronContext_Menu_"></a>
<a id="E2E_Electron_ElectronContext_Menu"></a>

### Menu


```csharp
public ElectronMenu Menu { get; }
```


The app's menu bar, on macOS.

**Value:** [ElectronMenu](/api/E2E.Electron/ElectronMenu/)

<a id="E2E_Electron_ElectronContext_Metadata_"></a>
<a id="E2E_Electron_ElectronContext_Metadata"></a>

### Metadata


```csharp
public override ElectronMetadata Metadata { get; }
```


The versions of the app: its last launch's, else the installed binary's. Read on each access.

**Value:** [ElectronMetadata](/api/E2E.Electron/ElectronMetadata/)

<a id="E2E_Electron_ElectronContext_Mouse_"></a>
<a id="E2E_Electron_ElectronContext_Mouse"></a>

### Mouse


```csharp
public ElectronMouse Mouse { get; }
```


Pointer input to the active window.

**Value:** [ElectronMouse](/api/E2E.Electron/ElectronMouse/)

<a id="E2E_Electron_ElectronContext_UserDataDir_"></a>
<a id="E2E_Electron_ElectronContext_UserDataDir"></a>

### UserDataDir


```csharp
public string UserDataDir { get; }
```


The directory the app keeps its data in for this test, empty until the app writes to it. It exists before the app is launched, so a test
can put data in it first, or pass it on with `LaunchAsync`'s `Env`. Upstream's `userDataDir`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_ElectronContext_EvaluateAsync_"></a>
<a id="E2E_Electron_ElectronContext_EvaluateAsync_System_String_System_Object_System_Threading_CancellationToken_"></a>

### EvaluateAsync(string, object?, CancellationToken)


```csharp
public Task<object?> EvaluateAsync(string fn, object? arg = null, CancellationToken cancellationToken = default)
```


Runs `fn` in the app's main process and returns what it returns, which must be serializable. `fn` is the
source of a function expression, `(electron, arg) => ...`, taking the main process's `electron` module: it cannot close over the
test's variables, so pass them as `arg`. Code with the main process's full authority, as trusted as the test itself.
Upstream's `evaluate`, whose function is sent as source text too; C# cannot print a function's source, so the source is the parameter
(upstream's `ElectronMainModule` type has no C# counterpart).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `fn` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronContext_LaunchAsync_"></a>
<a id="E2E_Electron_ElectronContext_LaunchAsync_E2E_Electron_ElectronLaunchOptions_System_Threading_CancellationToken_"></a>

### LaunchAsync(ElectronLaunchOptions?, CancellationToken)


```csharp
public Task LaunchAsync(ElectronLaunchOptions? options = null, CancellationToken cancellationToken = default)
```


Launches the app fresh, as `app.open()` does, with arguments and variables of this test's own added to the target's. They stay for
the rest of the test: `app.open()`, `app.restart()`, and `context.storage.clear()` launch with them too. Another launch replaces
them; it does not add to them. Upstream's `launch`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ElectronLaunchOptions](/api/E2E.Electron/ElectronLaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronContext_OnDialogAsync_"></a>
<a id="E2E_Electron_ElectronContext_OnDialogAsync_E2E_Electron_DialogHandler_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronContext_WaitForDownloadAsync_"></a>
<a id="E2E_Electron_ElectronContext_WaitForDownloadAsync_System_Func_System_Threading_Tasks_Task__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronContext_WaitForUrlAsync_"></a>
<a id="E2E_Electron_ElectronContext_WaitForUrlAsync_E2E_TextMatch_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForUrlAsync(TextMatch, TimeSpan?, CancellationToken)


```csharp
public Task WaitForUrlAsync(TextMatch url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for the active window's URL to match: a string is an absolute URL, never a glob or a path; a [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex)
is tested against it. Throws `ASSERTION_FAILED` after `timeout`, or else the assertion timeout. Upstream's `waitForURL`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [TextMatch](/api/E2E/TextMatch/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
