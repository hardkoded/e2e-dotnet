---
title: "ElectronKeyboard"
description: "The keyboard of one window of an Electron app: core's keyboard whose PressAsync takes ElectronPressOptions and TypeAsync takes ElectronTypeOptions, with Down..."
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
public sealed class ElectronKeyboard : Keyboard
```


The keyboard of one window of an Electron app: core's keyboard whose `PressAsync` takes [ElectronPressOptions](/api/E2E.Electron/ElectronPressOptions/) and
`TypeAsync` takes [ElectronTypeOptions](/api/E2E.Electron/ElectronTypeOptions/), with `DownAsync`,
`UpAsync` and `InsertTextAsync`. Keys go to the screen's own
window, for whatever holds focus there. Read it as `(ElectronKeyboard)screen.Keyboard`. Each call is a
`screen.keyboard.<method>` step. Upstream's `ElectronKeyboard` (`fixtures.ts`), built by `createKeyboard` of
`input-members.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Keyboard](/api/E2E/Keyboard/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InputMembers.cs)

## Methods

<a id="E2E_Electron_ElectronKeyboard_DownAsync_"></a>
<a id="E2E_Electron_ElectronKeyboard_DownAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### DownAsync(Secret, CancellationToken)


```csharp
public Task DownAsync(Secret secret, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`: a secret is filled into a field, never keyed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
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
public Task InsertTextAsync(Secret secret, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`, as `DownAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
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
<a id="E2E_Electron_ElectronKeyboard_PressAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### PressAsync(string, ActionOptions?, CancellationToken)


```csharp
public override Task PressAsync(string key, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Presses one key, with its modifiers: `Escape`, `ControlOrMeta+A`, `Shift+Tab`. Pass an
[ElectronPressOptions](/api/E2E.Electron/ElectronPressOptions/) for a [Native](/api/E2E.Electron/ElectronPressOptions/#E2E_Electron_ElectronPressOptions_Native) press. Upstream's `press`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_TypeAsync_"></a>
<a id="E2E_Electron_ElectronKeyboard_TypeAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### TypeAsync(string, ActionOptions?, CancellationToken)


```csharp
public override Task TypeAsync(string text, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Types plain text key by key. Pass an [ElectronTypeOptions](/api/E2E.Electron/ElectronTypeOptions/) with [Delay](/api/E2E.Electron/ElectronTypeOptions/#E2E_Electron_ElectronTypeOptions_Delay) to wait between keys; a
paced type runs on the test's timeout instead of the action timeout. Upstream's `type`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronKeyboard_UpAsync_"></a>
<a id="E2E_Electron_ElectronKeyboard_UpAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

### UpAsync(Secret, CancellationToken)


```csharp
public Task UpAsync(Secret secret, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`, as `DownAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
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
