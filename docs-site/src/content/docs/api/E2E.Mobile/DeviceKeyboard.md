---
title: "DeviceKeyboard"
description: "Keyboard: input to the focused field. Each call is a recorded step labelled without the typed text, so typed input never reaches the report."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceKeyboard"
  hidden: true
---

<a id="E2E_Mobile_DeviceKeyboard"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class DeviceKeyboard
```


`Keyboard`: input to the focused field. Each call is a recorded step labelled without the typed text, so typed
input never reaches the report.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Device.cs)

## Methods

<a id="E2E_Mobile_DeviceKeyboard_PressAsync_"></a>
<a id="E2E_Mobile_DeviceKeyboard_PressAsync_System_String_System_Threading_CancellationToken_"></a>

### PressAsync(string, CancellationToken)


```csharp
public Task PressAsync(string key, CancellationToken cancellationToken = default)
```


Presses one key on the focused field: `Enter` presses the soft keyboard's return key, `Backspace` deletes the
character before the cursor, and `Space` or one character is typed. Any other named key and any modifier is
`UNSUPPORTED_CAPABILITY`, since agent-device sends no other key event; a string outside the key grammar is
`INVALID_ARGUMENT`. On an Android device leased from BrowserStack, TestMu AI, or Revyl, Backspace is
`UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceKeyboard_TypeAsync_"></a>
<a id="E2E_Mobile_DeviceKeyboard_TypeAsync_System_String_System_Threading_CancellationToken_"></a>

### TypeAsync(string, CancellationToken)


```csharp
public Task TypeAsync(string text, CancellationToken cancellationToken = default)
```


Types plain text into the focused field through the device's text input. A `Secret` is never typed here: fill it into its
field with `FillAsync` on the locator.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
