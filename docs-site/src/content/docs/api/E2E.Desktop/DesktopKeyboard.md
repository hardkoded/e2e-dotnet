---
title: "DesktopKeyboard"
description: "The keyboard of the desktop fixture, for whatever has focus in the active window. Upstream's Desktop.keyboard."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopKeyboard"
  hidden: true
---

<a id="E2E_Desktop_DesktopKeyboard"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopKeyboard
```


The keyboard of the `desktop` fixture, for whatever has focus in the active window. Upstream's `Desktop.keyboard`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/Desktop.cs)

## Methods

<a id="E2E_Desktop_DesktopKeyboard_PressAsync_"></a>
<a id="E2E_Desktop_DesktopKeyboard_PressAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### PressAsync(Secret, CancellationToken)


```csharp
public Task PressAsync(Secret key, CancellationToken cancellationToken = default)
```


Refused: a secret never reaches the keyboard. Upstream's refusal of `keyboard.press` in `core/internal/keys.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Desktop_DesktopKeyboard_PressAsync_System_String_System_Threading_CancellationToken_"></a>

### PressAsync(string, CancellationToken)


```csharp
public Task PressAsync(string key, CancellationToken cancellationToken = default)
```


Presses one key, or a combo such as `ControlOrMeta+2`: for an app with no control that takes keyboard focus. Without
`PhysicalInput` the active window must be the app's key window. Upstream's `keyboard.press`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Desktop_DesktopKeyboard_TypeAsync_"></a>
<a id="E2E_Desktop_DesktopKeyboard_TypeAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### TypeAsync(Secret, CancellationToken)


```csharp
public Task TypeAsync(Secret text, CancellationToken cancellationToken = default)
```


Refused: a secret never reaches the keyboard. Upstream's refusal of `keyboard.type` in `core/internal/keys.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Desktop_DesktopKeyboard_TypeAsync_System_String_System_Threading_CancellationToken_"></a>

### TypeAsync(string, CancellationToken)


```csharp
public Task TypeAsync(string text, CancellationToken cancellationToken = default)
```


Types text into the focused field, key by key. Upstream's `keyboard.type`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
