---
title: "BidiKeyboard"
description: "Viewport-level keyboard for the shown tab, for whatever has focus. Upstream's keyboard object of BidiBrowser."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiKeyboard"
  hidden: true
---

<a id="E2E_Bidi_BidiKeyboard"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed class BidiKeyboard
```


Viewport-level keyboard for the shown tab, for whatever has focus. Upstream's `keyboard` object of `BidiBrowser`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Browser.cs)

## Methods

<a id="E2E_Bidi_BidiKeyboard_DownAsync_"></a>
<a id="E2E_Bidi_BidiKeyboard_DownAsync_System_String_System_Threading_CancellationToken_"></a>

### DownAsync(string, CancellationToken)


```csharp
public Task DownAsync(string key, CancellationToken cancellationToken = default)
```


Holds one key until `UpAsync`. Upstream's `down`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiKeyboard_PressAsync_"></a>
<a id="E2E_Bidi_BidiKeyboard_PressAsync_System_String_System_Threading_CancellationToken_"></a>

### PressAsync(string, CancellationToken)


```csharp
public Task PressAsync(string key, CancellationToken cancellationToken = default)
```


Sends one key, with its modifiers: `Escape`, `ControlOrMeta+A`, `Shift+Tab`. Upstream's `press`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiKeyboard_TypeAsync_"></a>
<a id="E2E_Bidi_BidiKeyboard_TypeAsync_System_String_System_Threading_CancellationToken_"></a>

### TypeAsync(string, CancellationToken)


```csharp
public Task TypeAsync(string text, CancellationToken cancellationToken = default)
```


Types plain text. Never a secret: fill one with `locator.fill`. Upstream's `type`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiKeyboard_UpAsync_"></a>
<a id="E2E_Bidi_BidiKeyboard_UpAsync_System_String_System_Threading_CancellationToken_"></a>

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
