---
title: "HeldInput"
description: "Keys and mouse buttons electron.keyboard.down and electron.mouse.down hold across an app's windows. Upstream's HeldInput."
editUrl: false
prev: false
next: false
sidebar:
  label: "HeldInput"
  hidden: true
---

<a id="E2E_Electron_Cdp_HeldInput"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public sealed class HeldInput
```


Keys and mouse buttons `electron.keyboard.down` and `electron.mouse.down` hold across an app's windows. Upstream's `HeldInput`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Input.cs)

## Properties

<a id="E2E_Electron_Cdp_HeldInput_Buttons_"></a>
<a id="E2E_Electron_Cdp_HeldInput_Buttons"></a>

### Buttons


```csharp
public Dictionary<MouseButton, HashSet<IInputTarget>> Buttons { get; }
```


The buttons held, with the pages holding each.

**Value:** [Dictionary&lt;MouseButton, HashSet&lt;IInputTarget&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.dictionary-2)

<a id="E2E_Electron_Cdp_HeldInput_Keys_"></a>
<a id="E2E_Electron_Cdp_HeldInput_Keys"></a>

### Keys


```csharp
public Dictionary<string, HashSet<IInputTarget>> Keys { get; }
```


The key codes held, with the pages holding each.

**Value:** [Dictionary&lt;string, HashSet&lt;IInputTarget&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.dictionary-2)

<a id="E2E_Electron_Cdp_HeldInput_LastButton_"></a>
<a id="E2E_Electron_Cdp_HeldInput_LastButton"></a>

### LastButton


```csharp
public MouseButton? LastButton { get; }
```


The button of the newest press, or `null` (upstream's `none`) after a release.

**Value:** `MouseButton?`

<a id="E2E_Electron_Cdp_HeldInput_Modifiers_"></a>
<a id="E2E_Electron_Cdp_HeldInput_Modifiers"></a>

### Modifiers


```csharp
public Dictionary<Modifier, HashSet<IInputTarget>> Modifiers { get; }
```


The modifiers held, with the pages holding each.

**Value:** [Dictionary&lt;Modifier, HashSet&lt;IInputTarget&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.dictionary-2)

## Methods

<a id="E2E_Electron_Cdp_HeldInput_IsLastWrite_"></a>
<a id="E2E_Electron_Cdp_HeldInput_IsLastWrite_System_Int32_"></a>

### IsLastWrite(int)


```csharp
public bool IsLastWrite(int write)
```


Whether no write came after the one numbered `write`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `write` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_Cdp_HeldInput_SetLastButton_"></a>
<a id="E2E_Electron_Cdp_HeldInput_SetLastButton_System_Nullable_E2E_Electron_Cdp_MouseButton__"></a>

### SetLastButton(MouseButton?)


```csharp
public int SetLastButton(MouseButton? button)
```


Sets the last button and returns the write's number, which a failed press compares to undo only its own write.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `button` | `MouseButton?` |  |

**Returns:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
