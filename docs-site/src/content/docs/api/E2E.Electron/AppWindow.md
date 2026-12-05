---
title: "AppWindow"
description: "One open window of the app: its page and the serial its node ids carry. Upstream's AppWindow."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppWindow"
  hidden: true
---

<a id="E2E_Electron_AppWindow"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record AppWindow : IEquatable<AppWindow>
```


One open window of the app: its page and the serial its node ids carry. Upstream's `AppWindow`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AppWindow&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Windows.cs)

## Constructors

<a id="E2E_Electron_AppWindow__ctor_"></a>
<a id="E2E_Electron_AppWindow__ctor_E2E_Electron_PageTarget_System_Int32_"></a>

### AppWindow(PageTarget, int)


```csharp
public AppWindow(PageTarget Page, int Serial)
```


One open window of the app: its page and the serial its node ids carry. Upstream's `AppWindow`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |
| `Serial` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

## Properties

<a id="E2E_Electron_AppWindow_Page_"></a>
<a id="E2E_Electron_AppWindow_Page"></a>

### Page


```csharp
public PageTarget Page { get; init; }
```


**Value:** [PageTarget](/api/E2E.Electron/PageTarget/)

<a id="E2E_Electron_AppWindow_Serial_"></a>
<a id="E2E_Electron_AppWindow_Serial"></a>

### Serial


```csharp
public int Serial { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
