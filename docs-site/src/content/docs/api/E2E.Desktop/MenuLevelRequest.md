---
title: "MenuLevelRequest"
description: "The options of MenuLevelAsync(MenuLevelRequest)."
editUrl: false
prev: false
next: false
sidebar:
  label: "MenuLevelRequest"
  hidden: true
---

<a id="E2E_Desktop_MenuLevelRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record MenuLevelRequest : IEquatable<MenuLevelRequest>
```


The options of [MenuLevelAsync(MenuLevelRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MenuLevelAsync_E2E_Desktop_MenuLevelRequest_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MenuLevelRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_MenuLevelRequest__ctor_"></a>
<a id="E2E_Desktop_MenuLevelRequest__ctor_System_Int32_System_Collections_Generic_IReadOnlyList_System_String__System_Int32_"></a>

### `MenuLevelRequest(int, IReadOnlyList<string>, int)`


```csharp
public MenuLevelRequest(int Pid, IReadOnlyList<string> Path, int TimeoutMs)
```


The options of [MenuLevelAsync(MenuLevelRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MenuLevelAsync_E2E_Desktop_MenuLevelRequest_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The process whose menu bar is read. |
| `Path` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | One title per level from the menu bar down, each matched exactly; empty for the menu bar's own items. |
| `TimeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | How long the read may take. |

## Properties

<a id="E2E_Desktop_MenuLevelRequest_Path_"></a>
<a id="E2E_Desktop_MenuLevelRequest_Path"></a>

### Path


```csharp
public IReadOnlyList<string> Path { get; init; }
```


One title per level from the menu bar down, each matched exactly; empty for the menu bar's own items.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_MenuLevelRequest_Pid_"></a>
<a id="E2E_Desktop_MenuLevelRequest_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


The process whose menu bar is read.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_MenuLevelRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_MenuLevelRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


How long the read may take.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
