---
title: "Keys"
description: "The keys of a US keyboard as Chromium's Input.dispatchKeyEvent takes them, and the editing commands macOS runs only when a key event names them. Characters o..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Keys"
  hidden: true
---

<a id="E2E_Electron_Cdp_Keys"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public static class Keys
```


The keys of a US keyboard as Chromium's `Input.dispatchKeyEvent` takes them, and the editing commands macOS runs only when a
key event names them. Characters outside this layout have no key: they are inserted as text. Port of upstream's
`cdp/keys.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Keys.cs)

## Properties

<a id="E2E_Electron_Cdp_Keys_KeyLayout_"></a>
<a id="E2E_Electron_Cdp_Keys_KeyLayout"></a>

### KeyLayout


```csharp
public static IReadOnlyDictionary<string, KeyDescription> KeyLayout { get; }
```


Every key the keyboard has, by each name it is pressed by. Upstream's `KEY_LAYOUT`.

**Value:** [IReadOnlyDictionary&lt;string, KeyDescription&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Electron_Cdp_Keys_MacEditingCommands_"></a>
<a id="E2E_Electron_Cdp_Keys_MacEditingCommands"></a>

### MacEditingCommands


```csharp
public static IReadOnlyDictionary<string, string[]> MacEditingCommands { get; }
```


Editing commands macOS Chromium only runs when the key event names them; `insert*` commands are left to `text`.
Upstream's `MAC_EDITING_COMMANDS`.

**Value:** [IReadOnlyDictionary&lt;string, string\[\]&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
