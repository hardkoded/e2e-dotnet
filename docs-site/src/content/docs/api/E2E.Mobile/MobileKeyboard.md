---
title: "MobileKeyboard"
description: "The keyboard of a phone's screen: core's keyboard with IsShownAsync() beside it. Upstream's MobileKeyboard (mobile/fixtures.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileKeyboard"
  hidden: true
---

<a id="E2E_Mobile_MobileKeyboard"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class MobileKeyboard : Keyboard
```


The keyboard of a phone's screen: core's keyboard with [IsShownAsync()](#E2E_Mobile_MobileKeyboard_IsShownAsync) beside it. Upstream's `MobileKeyboard` (`mobile/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Keyboard](/api/E2E/Keyboard/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileFixtures.cs)

## Methods

<a id="E2E_Mobile_MobileKeyboard_IsShownAsync_"></a>
<a id="E2E_Mobile_MobileKeyboard_IsShownAsync"></a>

### IsShownAsync()


```csharp
public Task<bool> IsShownAsync()
```


Whether the soft keyboard is on screen, from a capture (taken again, within the action timeout, while the keyboard is still moving). It reads the
screen as it is now, so right after an action that opens or closes the keyboard, poll it with `Expect.Poll`. Changes nothing on the device.
Upstream's `isShown`.

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
