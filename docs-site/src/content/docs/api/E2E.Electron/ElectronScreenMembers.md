---
title: "ElectronScreenMembers"
description: "What this engine adds to each screen of a context: the window's own URL and a wait for it, a CSS locator in it, code run in its page, its reload, and its mou..."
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


What this engine adds to each `screen` of a `context`: the window's own URL and a wait for it, a CSS locator in it, code run in its
page, its reload, and its mouse. Its keys are [ElectronKeyboard](/api/E2E.Electron/ElectronKeyboard/), its `screen.Keyboard`. The harness makes one per screen, with a
step builder whose calls name that window. `Expect.Of<IElectronExpectation>(members)` asserts on the window. Upstream's
`ElectronScreenMembers` (`screen-members.ts`). Upstream's harness copies these onto the core screen; C# objects take no members at run
time, so a test reads them as `screen.Members<ElectronScreenMembers>()` (`Members<T>`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ScreenMembers.cs)

## Properties

<a id="E2E_Electron_ElectronScreenMembers_Mouse_"></a>
<a id="E2E_Electron_ElectronScreenMembers_Mouse"></a>

### Mouse


```csharp
public ElectronMouse Mouse { get; }
```


Pointer input to this window, in viewport CSS pixels. Upstream's `mouse`.

**Value:** [ElectronMouse](/api/E2E.Electron/ElectronMouse/)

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


A locator for a CSS selector in this window, for an element no role, label, text, or test id names. It matches in the window's document and in each shadow root (an open one, or a closed one a script attached), one root at a time, and never enters a frame. Upstream's `locator()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Electron_ElectronScreenMembers_ReloadAsync_"></a>
<a id="E2E_Electron_ElectronScreenMembers_ReloadAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### ReloadAsync(ActionOptions?, CancellationToken)


```csharp
public Task ReloadAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Reloads the window's document and resolves once it has loaded again. Rejects with `ACTION_FAILED` in the states [UrlAsync(CancellationToken)](#E2E_Electron_ElectronScreenMembers_UrlAsync_System_Threading_CancellationToken_) does. Upstream's `reload()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronScreenMembers_UrlAsync_"></a>
<a id="E2E_Electron_ElectronScreenMembers_UrlAsync_System_Threading_CancellationToken_"></a>

### UrlAsync(CancellationToken)


```csharp
public Task<string> UrlAsync(CancellationToken cancellationToken = default)
```


The window's page's current URL. Rejects with `ACTION_FAILED` once the window has closed, and on `screen` while the app has no open window; an app that is not running is `APP_NOT_OPEN`. Upstream's `url()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronScreenMembers_WaitForUrlAsync_"></a>
<a id="E2E_Electron_ElectronScreenMembers_WaitForUrlAsync_E2E_TextMatch_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForUrlAsync(TextMatch, TimeSpan?, CancellationToken)


```csharp
public Task WaitForUrlAsync(TextMatch url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for this window's URL to match: a string is an absolute URL, never a glob or a path; a [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex)
is tested against it. Rejects with `ASSERTION_FAILED` after `timeout`, or else the remaining test timeout. Upstream's
`waitForURL`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [TextMatch](/api/E2E/TextMatch/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
