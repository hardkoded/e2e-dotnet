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

<a id="E2E_Engine_Cdp_Keys"></a>

Namespace: [E2E.Engine.Cdp](/api/E2E.Engine.Cdp/)


```csharp
public static class Keys
```


The keys of a US keyboard as Chromium's `Input.dispatchKeyEvent` takes them, and the editing commands macOS runs only when a
key event names them. Characters outside this layout have no key: they are inserted as text. Port of upstream's
`cdp/keys.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Cdp/Keys.cs)

## Properties

<a id="E2E_Engine_Cdp_Keys_KeyLayout_"></a>
<a id="E2E_Engine_Cdp_Keys_KeyLayout"></a>

### KeyLayout


```csharp
public static IReadOnlyDictionary<string, KeyDescription> KeyLayout { get; }
```


Every key the keyboard has, by each name it is pressed by. Upstream's `KEY_LAYOUT`.

**Value:** [IReadOnlyDictionary&lt;string, KeyDescription&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
