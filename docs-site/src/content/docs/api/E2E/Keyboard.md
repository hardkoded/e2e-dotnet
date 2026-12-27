---
title: "Keyboard"
description: "Keyboard input to one screen: keys go to whatever holds focus on it, not to a locator's element (a locator has no keyboard; PressAsync and FillAsync send key..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Keyboard"
  hidden: true
---

<a id="E2E_Keyboard"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class Keyboard
```


Keyboard input to one screen: keys go to whatever holds focus on it, not to a locator's element (a locator has no keyboard; `PressAsync`
and `FillAsync` send keys to that element). Upstream's `Keyboard`
(`screen.keyboard`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [ElectronKeyboard](/api/E2E.Electron/ElectronKeyboard/), [WebKeyboard](/api/E2E.Engine/WebKeyboard/), [MobileKeyboard](/api/E2E.Mobile/MobileKeyboard/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Locator/Keyboard.cs)

## Constructors

<a id="E2E_Keyboard__ctor_"></a>
<a id="E2E_Keyboard__ctor_E2E_Keyboard_"></a>

### Keyboard(Keyboard)


```csharp
protected Keyboard(Keyboard core)
```


A keyboard over the same screen as `core`: what an engine's [Keyboard](/api/E2E.Engine/EngineExtension/#E2E_Engine_EngineExtension_Keyboard) derives to change or add a
key (upstream spreads the core keyboard, `{ ...core, press }`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `core` | [Keyboard](./) |  |

## Properties

<a id="E2E_Keyboard_CanDismiss_"></a>
<a id="E2E_Keyboard_CanDismiss"></a>

### CanDismiss


```csharp
public virtual bool CanDismiss { get; }
```


Whether the engine has an on-screen keyboard `DismissAsync` hides. .NET-only: see `DismissAsync`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

## Methods

<a id="E2E_Keyboard_DismissAsync_"></a>
<a id="E2E_Keyboard_DismissAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### DismissAsync(ActionOptions?, CancellationToken)


```csharp
public virtual Task DismissAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Hides the on-screen keyboard. Upstream's `dismiss` exists only where the engine declares it; C# has no optional member, so
[CanDismiss](#E2E_Keyboard_CanDismiss) says whether it does, and a call without it throws `UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Keyboard_PressAsync_"></a>
<a id="E2E_Keyboard_PressAsync_E2E_Secret_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### PressAsync(Secret, ActionOptions?, CancellationToken)


```csharp
public virtual Task PressAsync(Secret secret, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`, as `TypeAsync` does.
Upstream's `guardKeyboard` on `screen.keyboard.press`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Keyboard_PressAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### PressAsync(string, ActionOptions?, CancellationToken)


```csharp
public virtual Task PressAsync(string key, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Sends one key or chord: `Enter`, `Escape`, `Shift+Tab`, a character. Throws `UNSUPPORTED_CAPABILITY` on an engine that
declares no keyboard.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Keyboard_TypeAsync_"></a>
<a id="E2E_Keyboard_TypeAsync_E2E_Secret_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### TypeAsync(Secret, ActionOptions?, CancellationToken)


```csharp
public virtual Task TypeAsync(Secret secret, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Refuses a [Secret](/api/E2E/Secret/) with `POLICY_DENIED`: a secret is filled into a field with
`FillAsync`, never typed. Upstream's `guardKeyboard` on
`screen.keyboard.type`; the task faults, as an async function that throws does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `secret` | [Secret](/api/E2E/Secret/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Keyboard_TypeAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### TypeAsync(string, ActionOptions?, CancellationToken)


```csharp
public virtual Task TypeAsync(string text, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Types plain text into whatever holds focus, as keystrokes. A secret goes through `FillAsync`,
which never types it. Throws `UNSUPPORTED_CAPABILITY` on an engine that declares no keyboard.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
