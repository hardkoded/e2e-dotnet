---
title: "Keyboard"
description: "A page's keyboard. Upstream's Keyboard."
editUrl: false
prev: false
next: false
sidebar:
  label: "Keyboard"
  hidden: true
---

<a id="E2E_Electron_Cdp_Keyboard"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public sealed class Keyboard
```


A page's keyboard. Upstream's `Keyboard`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Input.cs)

## Constructors

<a id="E2E_Electron_Cdp_Keyboard__ctor_"></a>
<a id="E2E_Electron_Cdp_Keyboard__ctor_E2E_Electron_Cdp_IInputTarget_E2E_Electron_Cdp_HeldInput_"></a>

### Keyboard(IInputTarget, HeldInput)


```csharp
public Keyboard(IInputTarget target, HeldInput shared)
```


A page's keyboard. Upstream's `Keyboard`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [IInputTarget](/api/E2E.Electron.Cdp/IInputTarget/) |  |
| `shared` | [HeldInput](/api/E2E.Electron.Cdp/HeldInput/) |  |

## Methods

<a id="E2E_Electron_Cdp_Keyboard_DownAsync_"></a>
<a id="E2E_Electron_Cdp_Keyboard_DownAsync_System_String_System_Boolean_"></a>

### DownAsync(string, bool)


```csharp
public Task DownAsync(string key, bool local = false)
```


Presses a key down and leaves it held; `local` keeps a gesture's own press on this page alone.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `local` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Keyboard_Forget_"></a>
<a id="E2E_Electron_Cdp_Keyboard_Forget_System_String_"></a>

### Forget(string)


```csharp
public void Forget(string key)
```


Forgets a shared hold on a key pressed and released outside this keyboard (a native press through the OS), sending
nothing: the key went up there, as [PressAsync(string)](#E2E_Electron_Cdp_Keyboard_PressAsync_System_String_) releases it here. Upstream's `forget`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Electron_Cdp_Keyboard_Holds_"></a>
<a id="E2E_Electron_Cdp_Keyboard_Holds_System_String_"></a>

### Holds(string)


```csharp
public bool Holds(string modifier)
```


Whether a modifier is held now, by any name it is pressed by (`ControlOrMeta` too).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `modifier` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_Cdp_Keyboard_InsertTextAsync_"></a>
<a id="E2E_Electron_Cdp_Keyboard_InsertTextAsync_System_String_"></a>

### InsertTextAsync(string)


```csharp
public Task InsertTextAsync(string text)
```


Inserts text as an input method's commit would: input events and no key events.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Keyboard_Modifiers_"></a>
<a id="E2E_Electron_Cdp_Keyboard_Modifiers"></a>

### Modifiers()


```csharp
public IReadOnlySet<Modifier> Modifiers()
```


The modifiers held now, across the app and by an in-flight gesture on this page.

**Returns:** [IReadOnlySet&lt;Modifier&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlyset-1)

<a id="E2E_Electron_Cdp_Keyboard_PinModifier_"></a>
<a id="E2E_Electron_Cdp_Keyboard_PinModifier_System_String_"></a>

### PinModifier(string)


```csharp
public void PinModifier(string modifier)
```


Keeps an already-held modifier active on this page for the duration of a chord, even if another window closes.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `modifier` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Electron_Cdp_Keyboard_PressAsync_"></a>
<a id="E2E_Electron_Cdp_Keyboard_PressAsync_System_String_"></a>

### PressAsync(string)


```csharp
public Task PressAsync(string key)
```


Presses a key down and releases it on this page, releasing a shared hold on that key once the press answers.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Keyboard_Reset_"></a>
<a id="E2E_Electron_Cdp_Keyboard_Reset"></a>

### Reset()


```csharp
public void Reset()
```


Forgets the keys held on this page once it closes or its renderer crashes.

<a id="E2E_Electron_Cdp_Keyboard_TypeAsync_"></a>
<a id="E2E_Electron_Cdp_Keyboard_TypeAsync_System_String_"></a>

### TypeAsync(string)


```csharp
public Task TypeAsync(string character)
```


Types one character: its key when the layout has one, else the character inserted as text.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `character` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Keyboard_UnpinModifier_"></a>
<a id="E2E_Electron_Cdp_Keyboard_UnpinModifier_System_String_"></a>

### UnpinModifier(string)


```csharp
public void UnpinModifier(string modifier)
```


Releases the chord pin placed by [PinModifier(string)](#E2E_Electron_Cdp_Keyboard_PinModifier_System_String_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `modifier` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Electron_Cdp_Keyboard_UpAsync_"></a>
<a id="E2E_Electron_Cdp_Keyboard_UpAsync_System_String_System_Boolean_"></a>

### UpAsync(string, bool)


```csharp
public Task UpAsync(string key, bool local = false)
```


Releases a key `DownAsync` pressed. A shared release commits before its event is sent, as one keyboard's would: a
send that fails on a closing window still releases the key everywhere, as a send that lands does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `local` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
