---
title: "RawMenuLevelItem"
description: "One item of one menu, as MenuLevelAsync(MenuLevelRequest) answers: what a path is matched against, with no shortcut and no submenu read. Port of upstream's R..."
editUrl: false
prev: false
next: false
sidebar:
  label: "RawMenuLevelItem"
  hidden: true
---

<a id="E2E_Desktop_RawMenuLevelItem"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record RawMenuLevelItem : IEquatable<RawMenuLevelItem>
```


One item of one menu, as [MenuLevelAsync(MenuLevelRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MenuLevelAsync_E2E_Desktop_MenuLevelRequest_) answers: what a path is matched against, with no shortcut and no submenu read. Port of upstream's `RawMenuLevelItem`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RawMenuLevelItem&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_RawMenuLevelItem__ctor_"></a>
<a id="E2E_Desktop_RawMenuLevelItem__ctor_System_String_System_Boolean_System_Boolean_"></a>

### RawMenuLevelItem(string, bool, bool)


```csharp
public RawMenuLevelItem(string Title, bool Enabled, bool HasSubmenu)
```


One item of one menu, as [MenuLevelAsync(MenuLevelRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MenuLevelAsync_E2E_Desktop_MenuLevelRequest_) answers: what a path is matched against, with no shortcut and no submenu read. Port of upstream's `RawMenuLevelItem`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Title` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The item's title. |
| `Enabled` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the item is enabled. |
| `HasSubmenu` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the item opens a submenu. |

## Properties

<a id="E2E_Desktop_RawMenuLevelItem_Enabled_"></a>
<a id="E2E_Desktop_RawMenuLevelItem_Enabled"></a>

### Enabled


```csharp
public bool Enabled { get; init; }
```


Whether the item is enabled.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawMenuLevelItem_HasSubmenu_"></a>
<a id="E2E_Desktop_RawMenuLevelItem_HasSubmenu"></a>

### HasSubmenu


```csharp
public bool HasSubmenu { get; init; }
```


Whether the item opens a submenu.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawMenuLevelItem_Title_"></a>
<a id="E2E_Desktop_RawMenuLevelItem_Title"></a>

### Title


```csharp
public string Title { get; init; }
```


The item's title.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
