---
title: "WebKeyboard"
description: "The keyboard of a web screen: core's keyboard whose TypeAsync takes WebTypeOptions, so a Delay types plain text key by key, that many milliseconds apart. On..."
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


The keyboard of a web screen: core's keyboard whose `TypeAsync` takes [WebTypeOptions](/api/E2E.Engine/WebTypeOptions/), so a [Delay](/api/E2E.Engine/WebTypeOptions/#E2E_Engine_WebTypeOptions_Delay)
types plain text key by key, that many milliseconds apart. On a web target `Screen.Keyboard` is a `WebKeyboard`: read it through
`((WebKeyboard)Screen.Keyboard)`. Upstream's `WebKeyboard` (`web/fixtures.ts`), whose `type` is `tabKeyboard` of
`web/page-members.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Keyboard](/api/E2E/Keyboard/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebFixtures.cs)

## Methods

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
