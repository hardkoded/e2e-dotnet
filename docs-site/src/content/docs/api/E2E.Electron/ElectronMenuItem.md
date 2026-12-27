---
title: "ElectronMenuItem"
description: "One item of the app's menu bar, as ItemsAsync(CancellationToken) reads it. Upstream's ElectronMenuItem in fixtures.ts. A Shortcut or Submenu the item does no..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronMenuItem"
  hidden: true
---

<a id="E2E_Electron_ElectronMenuItem"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record ElectronMenuItem : IEquatable<ElectronMenuItem>
```


One item of the app's menu bar, as [ItemsAsync(CancellationToken)](/api/E2E.Electron/ElectronMenu/#E2E_Electron_ElectronMenu_ItemsAsync_System_Threading_CancellationToken_) reads it. Upstream's `ElectronMenuItem` in
`fixtures.ts`. A [Shortcut](#E2E_Electron_ElectronMenuItem_Shortcut) or [Submenu](#E2E_Electron_ElectronMenuItem_Submenu) the item does not have is null, as upstream leaves the
property out.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ElectronMenuItem&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Constructors

<a id="E2E_Electron_ElectronMenuItem__ctor_"></a>
<a id="E2E_Electron_ElectronMenuItem__ctor_System_String_System_Boolean_System_Boolean_System_String_System_Collections_Generic_IReadOnlyList_E2E_Electron_ElectronMenuItem__"></a>

### `ElectronMenuItem(string, bool, bool, string?, IReadOnlyList<ElectronMenuItem>?)`


```csharp
public ElectronMenuItem(string Label, bool Enabled, bool Checked, string? Shortcut = null, IReadOnlyList<ElectronMenuItem>? Submenu = null)
```


One item of the app's menu bar, as [ItemsAsync(CancellationToken)](/api/E2E.Electron/ElectronMenu/#E2E_Electron_ElectronMenu_ItemsAsync_System_Threading_CancellationToken_) reads it. Upstream's `ElectronMenuItem` in
`fixtures.ts`. A [Shortcut](#E2E_Electron_ElectronMenuItem_Shortcut) or [Submenu](#E2E_Electron_ElectronMenuItem_Submenu) the item does not have is null, as upstream leaves the
property out.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The item's label. |
| `Enabled` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the item is enabled. |
| `Checked` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the item shows a mark: a checkbox or radio item that is checked, or, in the Window menu macOS adds, its own mark on a window. Electron updates the mark up to a second after a click changed it: poll for it with `Expect.Poll`. |
| `Shortcut` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Its accelerator as `screen.keyboard.press(shortcut, new ElectronPressOptions { Native = true })` presses it, in the `press` grammar such as `Shift+Meta+D`; null for a key a native press cannot press: `+`, shifted punctuation such as `?`, a character this Mac's keyboard layout has no unshifted key for, a shortcut that needs the Fn key, and one that quits, logs out, or force-quits, such as `Meta+Q`. |
| `Submenu` | [IReadOnlyList&lt;ElectronMenuItem&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | The items of its submenu; null for an item that runs something. |

## Properties

<a id="E2E_Electron_ElectronMenuItem_Checked_"></a>
<a id="E2E_Electron_ElectronMenuItem_Checked"></a>

### Checked


```csharp
public bool Checked { get; init; }
```


Whether the item shows a mark: a checkbox or radio item that is checked, or, in the Window menu macOS adds, its own mark on a window. Electron updates the mark up to a second after a click changed it: poll for it with `Expect.Poll`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_ElectronMenuItem_Enabled_"></a>
<a id="E2E_Electron_ElectronMenuItem_Enabled"></a>

### Enabled


```csharp
public bool Enabled { get; init; }
```


Whether the item is enabled.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_ElectronMenuItem_Label_"></a>
<a id="E2E_Electron_ElectronMenuItem_Label"></a>

### Label


```csharp
public string Label { get; init; }
```


The item's label.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronMenuItem_Shortcut_"></a>
<a id="E2E_Electron_ElectronMenuItem_Shortcut"></a>

### Shortcut


```csharp
public string? Shortcut { get; init; }
```


Its accelerator as `screen.keyboard.press(shortcut, new ElectronPressOptions { Native = true })` presses it, in the `press` grammar such as
`Shift+Meta+D`; null for a key a native press cannot press: `+`, shifted punctuation such as `?`, a character
this Mac's keyboard layout has no unshifted key for, a shortcut that needs the Fn key, and one that quits, logs out, or
force-quits, such as `Meta+Q`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronMenuItem_Submenu_"></a>
<a id="E2E_Electron_ElectronMenuItem_Submenu"></a>

### Submenu


```csharp
public IReadOnlyList<ElectronMenuItem>? Submenu { get; init; }
```


The items of its submenu; null for an item that runs something.

**Value:** [IReadOnlyList&lt;ElectronMenuItem&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
