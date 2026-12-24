---
title: "WebKeyboard"
description: "The keyboard of a web screen: core's keyboard whose PressAsync takes Playwright's key names and TypeAsync takes WebTypeOptions, so a Delay types plain text k..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebKeyboard"
  hidden: true
---

<a id="E2E_Engine_WebKeyboard"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebKeyboard : Keyboard
```


The keyboard of a web screen: core's keyboard whose `PressAsync` takes Playwright's key names and `TypeAsync` takes
[WebTypeOptions](/api/E2E.Engine/WebTypeOptions/), so a [Delay](/api/E2E.Engine/WebTypeOptions/#E2E_Engine_WebTypeOptions_Delay) types plain text key by key, that many milliseconds apart; it adds
`DownAsync`, `UpAsync` and
`InsertTextAsync`. Keys go to one tab, for whatever holds focus there, whichever tab is active.
None takes a secret: fill one with `Locator.FillAsync`. On a web target `Screen.Keyboard` is a `WebKeyboard`: read it through
`((WebKeyboard)Screen.Keyboard)`. Upstream's `WebKeyboard` (`web/fixtures.ts`), built by `tabKeyboard` of
`web/page-members.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Keyboard](/api/E2E/Keyboard/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebFixtures.cs)

## Methods

<a id="E2E_Engine_WebKeyboard_DownAsync_"></a>
<a id="E2E_Engine_WebKeyboard_DownAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Engine_WebKeyboard_DownAsync_System_String_System_Threading_CancellationToken_"></a>

### DownAsync(string, CancellationToken)


```csharp
public Task DownAsync(string key, CancellationToken cancellationToken = default)
```


Holds a key until `UpAsync` or a `PressAsync` that includes it; repeated calls send a repeat event. Upstream's `WebKeyboard.down`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebKeyboard_InsertTextAsync_"></a>
<a id="E2E_Engine_WebKeyboard_InsertTextAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Engine_WebKeyboard_InsertTextAsync_System_String_System_Threading_CancellationToken_"></a>

### InsertTextAsync(string, CancellationToken)


```csharp
public Task InsertTextAsync(string text, CancellationToken cancellationToken = default)
```


Inserts text as an input method's commit would: an `input` event and no key events. Upstream's `WebKeyboard.insertText`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebKeyboard_PressAsync_"></a>
<a id="E2E_Engine_WebKeyboard_PressAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### PressAsync(string, ActionOptions?, CancellationToken)


```csharp
public override Task PressAsync(string key, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Sends one key or chord to whatever holds focus on this screen, by Playwright's names: `Enter`, `Digit5`, `NumpadEnter`,
`Shift+Numpad1`, `ControlOrMeta+KeyA`, and a character off the US layout. An unknown key is `INVALID_ARGUMENT`. Upstream's
`WebKeyboard.press`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebKeyboard_TypeAsync_"></a>
<a id="E2E_Engine_WebKeyboard_TypeAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### TypeAsync(string, ActionOptions?, CancellationToken)


```csharp
public override Task TypeAsync(string text, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Types plain text into whatever holds focus on this screen, as keystrokes. Pass a [WebTypeOptions](/api/E2E.Engine/WebTypeOptions/) with
[Delay](/api/E2E.Engine/WebTypeOptions/#E2E_Engine_WebTypeOptions_Delay) to wait between keys; a paced type runs on the test's timeout instead of the action timeout. A secret
goes through `FillAsync`. Upstream's `WebKeyboard.type`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebKeyboard_UpAsync_"></a>
<a id="E2E_Engine_WebKeyboard_UpAsync_E2E_Secret_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Engine_WebKeyboard_UpAsync_System_String_System_Threading_CancellationToken_"></a>

### UpAsync(string, CancellationToken)


```csharp
public Task UpAsync(string key, CancellationToken cancellationToken = default)
```


Releases a held key. Upstream's `WebKeyboard.up`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
