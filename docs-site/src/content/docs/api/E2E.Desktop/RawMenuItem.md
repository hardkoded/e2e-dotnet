---
title: "RawMenuItem"
description: "One item of an app's menu bar, as MenuBarAsync answers. Port of upstream's RawMenuItem in driver.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "RawMenuItem"
  hidden: true
---

<a id="E2E_Desktop_RawMenuItem"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record RawMenuItem : IEquatable<RawMenuItem>
```


One item of an app's menu bar, as `MenuBarAsync` answers. Port of upstream's `RawMenuItem` in `driver.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RawMenuItem&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_RawMenuItem__ctor_"></a>
<a id="E2E_Desktop_RawMenuItem__ctor_System_String_System_Boolean_System_Boolean_System_String_System_Collections_Generic_IReadOnlyList_E2E_Desktop_RawMenuItem__"></a>

### `RawMenuItem(string, bool, bool, string?, IReadOnlyList<RawMenuItem>?)`


```csharp
public RawMenuItem(string Title, bool Enabled, bool Checked, string? Shortcut = null, IReadOnlyList<RawMenuItem>? Submenu = null)
```


One item of an app's menu bar, as `MenuBarAsync` answers. Port of upstream's `RawMenuItem` in `driver.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Title` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The item's title. |
| `Enabled` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the item is enabled. |
| `Checked` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the item shows a mark: a check, a dot, or a dash. |
| `Shortcut` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Its key equivalent in the `press` grammar (`Shift+Meta+D`), when the driver can name it. |
| `Submenu` | [IReadOnlyList&lt;RawMenuItem&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | The items of its submenu; null for an item that runs something. |

## Properties

<a id="E2E_Desktop_RawMenuItem_Checked_"></a>
<a id="E2E_Desktop_RawMenuItem_Checked"></a>

### Checked


```csharp
public bool Checked { get; init; }
```


Whether the item shows a mark: a check, a dot, or a dash.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawMenuItem_Enabled_"></a>
<a id="E2E_Desktop_RawMenuItem_Enabled"></a>

### Enabled


```csharp
public bool Enabled { get; init; }
```


Whether the item is enabled.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawMenuItem_Shortcut_"></a>
<a id="E2E_Desktop_RawMenuItem_Shortcut"></a>

### Shortcut


```csharp
public string? Shortcut { get; init; }
```


Its key equivalent in the `press` grammar (`Shift+Meta+D`), when the driver can name it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawMenuItem_Submenu_"></a>
<a id="E2E_Desktop_RawMenuItem_Submenu"></a>

### Submenu


```csharp
public IReadOnlyList<RawMenuItem>? Submenu { get; init; }
```


The items of its submenu; null for an item that runs something.

**Value:** [IReadOnlyList&lt;RawMenuItem&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_RawMenuItem_Title_"></a>
<a id="E2E_Desktop_RawMenuItem_Title"></a>

### Title


```csharp
public string Title { get; init; }
```


The item's title.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
