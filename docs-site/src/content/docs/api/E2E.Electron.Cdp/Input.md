---
title: "Input"
description: "Trusted input over Input.: a keyboard, a mouse, and a touchscreen for one page, sharing what context.keyboard.down and context.mouse.down hold across the app..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Input"
  hidden: true
---

<a id="E2E_Electron_Cdp_Input"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public static class Input
```


Trusted input over `Input.*`: a keyboard, a mouse, and a touchscreen for one page, sharing what `context.keyboard.down` and
`context.mouse.down` hold across the app's windows while keeping a gesture's own chords and presses on its page. Port of
upstream's `cdp/input.ts`; this holder carries its free functions (`hasKey`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Input.cs)

## Methods

<a id="E2E_Electron_Cdp_Input_HasKey_"></a>
<a id="E2E_Electron_Cdp_Input_HasKey_System_String_"></a>

### HasKey(string)


```csharp
public static bool HasKey(string key)
```


Whether the keyboard has a key by this name: a key code (`Enter`, `Space`) or a character of the US layout. Upstream's `hasKey`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
