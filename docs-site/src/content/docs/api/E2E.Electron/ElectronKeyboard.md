---
title: "ElectronKeyboard"
description: "Keyboard input to the active window, for whatever holds focus there. Upstream's ElectronKeyboard."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronKeyboard"
  hidden: true
---

<a id="E2E_Electron_ElectronKeyboard"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronKeyboard
```


Keyboard input to the active window, for whatever holds focus there. Upstream's `ElectronKeyboard`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Electron.cs)

## Methods

<a id="E2E_Electron_ElectronKeyboard_DownAsync_"></a>
<a id="E2E_Electron_ElectronKeyboard_DownAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### DownAsync(Secret, CancellationToken)


```csharp
public Task DownAsync(Secret key, CancellationToken cancellationToken = default)
```


Refused: a secret never reaches the keyboard. Upstream's `plainText` refusal of `down`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_DownAsync_System_String_System_Threading_CancellationToken_"></a>

### DownAsync(string, CancellationToken)


```csharp
public Task DownAsync(string key, CancellationToken cancellationToken = default)
```


Holds one key until `UpAsync`; a held modifier applies to the keys and mouse events after it. Upstream's `down`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_InsertTextAsync_"></a>
<a id="E2E_Electron_ElectronKeyboard_InsertTextAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### InsertTextAsync(Secret, CancellationToken)


```csharp
public Task InsertTextAsync(Secret text, CancellationToken cancellationToken = default)
```


Refused: a secret never reaches the keyboard. Upstream's `plainText` refusal of `insertText`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_InsertTextAsync_System_String_System_Threading_CancellationToken_"></a>

### InsertTextAsync(string, CancellationToken)


```csharp
public Task InsertTextAsync(string text, CancellationToken cancellationToken = default)
```


Inserts text as an input method's commit would: input events and no key events. Upstream's `insertText`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_PressAsync_"></a>
<a id="E2E_Electron_ElectronKeyboard_PressAsync_E2E_Secret_System_Boolean_System_Threading_CancellationToken_"></a>

### PressAsync(Secret, bool, CancellationToken)


```csharp
public Task PressAsync(Secret key, bool native = false, CancellationToken cancellationToken = default)
```


Refused: a secret never reaches the keyboard. Fill it into a field with `locator.FillAsync`. Upstream's `plainText` refusal of `press`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [Secret](/api/E2E/Secret/) |  |
| `native` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_PressAsync_System_String_System_Boolean_System_Threading_CancellationToken_"></a>

### PressAsync(string, bool, CancellationToken)


```csharp
public Task PressAsync(string key, bool native = false, CancellationToken cancellationToken = default)
```


Presses one key, with its modifiers: `Escape`, `ControlOrMeta+A`, `Shift+Tab`. With
`native`, the key goes through macOS to the active window's OS window, as a keyboard's would, so the
app's menu takes its accelerators and `before-input-event` sees it; macOS only, with Accessibility permission, and
the window must be shown. Upstream's `press(key, { native })`, whose option bag is this parameter, as
`TypeAsync` takes `delay`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `native` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_TypeAsync_"></a>
<a id="E2E_Electron_ElectronKeyboard_TypeAsync_E2E_Secret_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### TypeAsync(Secret, TimeSpan?, CancellationToken)


```csharp
public Task TypeAsync(Secret text, TimeSpan? delay = null, CancellationToken cancellationToken = default)
```


Refused: a secret never reaches the keyboard. Upstream's `plainText` refusal of `type`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [Secret](/api/E2E/Secret/) |  |
| `delay` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_TypeAsync_System_String_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### TypeAsync(string, TimeSpan?, CancellationToken)


```csharp
public Task TypeAsync(string text, TimeSpan? delay = null, CancellationToken cancellationToken = default)
```


Types plain text key by key, `delay` apart; a positive delay runs on the test timeout instead of the action timeout.
Upstream's `type`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `delay` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_UpAsync_"></a>
<a id="E2E_Electron_ElectronKeyboard_UpAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### UpAsync(Secret, CancellationToken)


```csharp
public Task UpAsync(Secret key, CancellationToken cancellationToken = default)
```


Refused: a secret never reaches the keyboard. Upstream's `plainText` refusal of `up`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_UpAsync_System_String_System_Threading_CancellationToken_"></a>

### UpAsync(string, CancellationToken)


```csharp
public Task UpAsync(string key, CancellationToken cancellationToken = default)
```


Releases a held key. Upstream's `up`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
