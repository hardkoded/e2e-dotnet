---
title: "Electron"
description: "The electron fixture: what a test asks of the Electron app itself rather than of a control in a window. Each call is recorded as an electron.<method> step bo..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Electron"
  hidden: true
---

<a id="E2E_Electron_Electron"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class Electron
```


The `electron` fixture: what a test asks of the Electron app itself rather than of a control in a window. Each call is recorded as an
`electron.<method>` step bounded by the action timeout. Upstream's `Electron` interface (`fixtures.ts`) and
`createElectronFixture` (`electron.ts`); the port's fixture is a class, and each method reads the cancellation token of its own call,
so a fixture follows a harness from the test body into its teardown.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Electron.cs)

## Properties

<a id="E2E_Electron_Electron_Expect_"></a>
<a id="E2E_Electron_Electron_Expect"></a>

### Expect


```csharp
public IElectronExpectation Expect { get; }
```


The matchers of `expect(electron)`: the active window's URL, title, and one node's class, each polled until the assertion timeout.
Upstream's `expect(electron)`; the port has no `expect` to extend, so the matchers are a member of the fixture.

**Value:** [IElectronExpectation](/api/E2E.Electron/IElectronExpectation/)

<a id="E2E_Electron_Electron_Keyboard_"></a>
<a id="E2E_Electron_Electron_Keyboard"></a>

### Keyboard


```csharp
public ElectronKeyboard Keyboard { get; }
```


Keyboard input to the active window.

**Value:** [ElectronKeyboard](/api/E2E.Electron/ElectronKeyboard/)

<a id="E2E_Electron_Electron_Menu_"></a>
<a id="E2E_Electron_Electron_Menu"></a>

### Menu


```csharp
public ElectronMenu Menu { get; }
```


The app's menu bar, on macOS.

**Value:** [ElectronMenu](/api/E2E.Electron/ElectronMenu/)

<a id="E2E_Electron_Electron_Mouse_"></a>
<a id="E2E_Electron_Electron_Mouse"></a>

### Mouse


```csharp
public ElectronMouse Mouse { get; }
```


Pointer input to the active window.

**Value:** [ElectronMouse](/api/E2E.Electron/ElectronMouse/)

<a id="E2E_Electron_Electron_UserDataDir_"></a>
<a id="E2E_Electron_Electron_UserDataDir"></a>

### UserDataDir


```csharp
public string UserDataDir { get; }
```


The directory the app keeps its data in for this test, empty until the app writes to it. It exists before the app is launched, so a test
can put data in it first, or pass it on with `LaunchAsync`'s `Env`. Upstream's `userDataDir`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_Electron_ActiveWindow_"></a>
<a id="E2E_Electron_Electron_ActiveWindow"></a>

### ActiveWindow()


```csharp
public ElectronWindow ActiveWindow()
```


The active window, the one the `electron` fixture, `expect`, and the agent act on. Throws `INVALID_STATE` when the app has no open window. Upstream's `activeWindow()`.

**Returns:** [ElectronWindow](/api/E2E.Electron/ElectronWindow/)

<a id="E2E_Electron_Electron_EvaluateAsync_"></a>
<a id="E2E_Electron_Electron_EvaluateAsync_System_String_System_Object_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_Electron_LaunchAsync_"></a>
<a id="E2E_Electron_Electron_LaunchAsync_E2E_Electron_ElectronLaunchOptions_System_Threading_CancellationToken_"></a>

### LaunchAsync(ElectronLaunchOptions?, CancellationToken)


```csharp
public Task LaunchAsync(ElectronLaunchOptions? options = null, CancellationToken cancellationToken = default)
```


Launches the app fresh, as `app.open()` does, with arguments and variables of this test's own added to the target's. They stay for
the rest of the test: `app.open()`, `app.restart()`, and `app.clearState()` launch with them too. Another launch replaces
them; it does not add to them. Upstream's `launch`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ElectronLaunchOptions](/api/E2E.Electron/ElectronLaunchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Electron_Locator_"></a>
<a id="E2E_Electron_Electron_Locator_System_String_"></a>

### Locator(string)


```csharp
public Locator Locator(string selector)
```


A locator for a CSS selector in the active window, for an element no role, label, text, or test id names. It matches in the
window's document and in each open shadow root, one root at a time, and never enters a frame. Upstream's `locator`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Electron_Electron_OnDialogAsync_"></a>
<a id="E2E_Electron_Electron_OnDialogAsync_E2E_Electron_DialogHandler_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_Electron_WaitForDownloadAsync_"></a>
<a id="E2E_Electron_Electron_WaitForDownloadAsync_System_Func_System_Threading_Tasks_Task__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_Electron_WaitForUrlAsync_"></a>
<a id="E2E_Electron_Electron_WaitForUrlAsync_E2E_TextMatch_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_Electron_WaitForWindowAsync_"></a>
<a id="E2E_Electron_Electron_WaitForWindowAsync_System_Func_System_Threading_Tasks_Task__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForWindowAsync(Func<Task>, TimeSpan?, CancellationToken)`


```csharp
public Task<ElectronWindow> WaitForWindowAsync(Func<Task> trigger, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Runs a trigger and waits for the window it opens, then returns that window once it is the active one. Throws `ACTION_FAILED` when no
window opens within `timeout`, or else the action timeout. Upstream's `waitForWindow`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ElectronWindow&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_Electron_WindowAsync_"></a>
<a id="E2E_Electron_Electron_WindowAsync_E2E_Electron_WindowMatcher_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WindowAsync(WindowMatcher, TimeSpan?, CancellationToken)


```csharp
public Task<ElectronWindow> WindowAsync(WindowMatcher which, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


The first open window whose title or URL matches, waiting for it to open up to `timeout` or else the action timeout: for
a window the app opens on its own. It does not become active; call [ActivateAsync(CancellationToken)](/api/E2E.Electron/ElectronWindow/#E2E_Electron_ElectronWindow_ActivateAsync_System_Threading_CancellationToken_). Upstream's `window`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `which` | [WindowMatcher](/api/E2E.Electron/WindowMatcher/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ElectronWindow&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_Electron_Windows_"></a>
<a id="E2E_Electron_Electron_Windows"></a>

### Windows()


```csharp
public IReadOnlyList<ElectronWindow> Windows()
```


The app's open windows, in the order the engine registered them: each once it has a renderer, after it started loading its first page.
This is not strictly load-start order: two windows that start loading at about the same time can come in either order. Upstream's `windows()`.

**Returns:** [IReadOnlyList&lt;ElectronWindow&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
