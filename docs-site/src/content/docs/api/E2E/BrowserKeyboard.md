---
title: "BrowserKeyboard"
description: "Keyboard input for whatever holds focus in the active tab, by Playwright's key names: Enter, Digit5, ControlOrMeta+KeyA. An unknown key or modifier throws IN..."
editUrl: false
prev: false
next: false
sidebar:
  label: "BrowserKeyboard"
  hidden: true
---

<a id="E2E_BrowserKeyboard"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class BrowserKeyboard
```


Keyboard input for whatever holds focus in the active tab, by Playwright's key names: `Enter`, `Digit5`,
`ControlOrMeta+KeyA`. An unknown key or modifier throws `INVALID_ARGUMENT`, without the key in the message. A call the page does not
answer within the action timeout fails with `ACTION_MAY_HAVE_COMMITTED`: the input may have reached the page.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Browser.cs)

## Methods

<a id="E2E_BrowserKeyboard_DownAsync_"></a>
<a id="E2E_BrowserKeyboard_DownAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### DownAsync(Secret, CancellationToken)


```csharp
public Task DownAsync(Secret secret, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`, as `PressAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_BrowserKeyboard_DownAsync_System_String_System_Threading_CancellationToken_"></a>

### DownAsync(string, CancellationToken)


```csharp
public Task DownAsync(string key, CancellationToken cancellationToken = default)
```


Holds one key until `UpAsync`; a repeated down sends a repeat event.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT`: a key or modifier Playwright does not know, without the key in the message. |

<a id="E2E_BrowserKeyboard_PressAsync_"></a>
<a id="E2E_BrowserKeyboard_PressAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### PressAsync(Secret, CancellationToken)


```csharp
public Task PressAsync(Secret secret, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`: a secret is filled into a field, never typed. Upstream's `guardKeyboard`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_BrowserKeyboard_PressAsync_System_String_System_Threading_CancellationToken_"></a>

### PressAsync(string, CancellationToken)


```csharp
public Task PressAsync(string key, CancellationToken cancellationToken = default)
```


Sends one key, such as `Enter` or `Control+A`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT`: a key or modifier Playwright does not know, without the key in the message. |

<a id="E2E_BrowserKeyboard_TypeAsync_"></a>
<a id="E2E_BrowserKeyboard_TypeAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### TypeAsync(Secret, CancellationToken)


```csharp
public Task TypeAsync(Secret secret, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`, as `PressAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_BrowserKeyboard_TypeAsync_System_String_System_Threading_CancellationToken_"></a>

### TypeAsync(string, CancellationToken)


```csharp
public Task TypeAsync(string text, CancellationToken cancellationToken = default)
```


Types plain text.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_BrowserKeyboard_UpAsync_"></a>
<a id="E2E_BrowserKeyboard_UpAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### UpAsync(Secret, CancellationToken)


```csharp
public Task UpAsync(Secret secret, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`, as `PressAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_BrowserKeyboard_UpAsync_System_String_System_Threading_CancellationToken_"></a>

### UpAsync(string, CancellationToken)


```csharp
public Task UpAsync(string key, CancellationToken cancellationToken = default)
```


Releases a held key.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT`: a key or modifier Playwright does not know, without the key in the message. |
