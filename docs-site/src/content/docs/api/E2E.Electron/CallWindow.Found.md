---
title: "CallWindow.Found"
description: "The open window the call goes to."
editUrl: false
prev: false
next: false
sidebar:
  label: "CallWindow.Found"
  hidden: true
---

<a id="E2E_Electron_CallWindow_Found"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record CallWindow.Found : CallWindow, IEquatable<CallWindow>, IEquatable<CallWindow.Found>
```


The open window the call goes to.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [CallWindow](/api/E2E.Electron/CallWindow/)

**Implements:** [IEquatable&lt;CallWindow&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;CallWindow.Found&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Windows.cs)

## Constructors

<a id="E2E_Electron_CallWindow_Found__ctor_"></a>
<a id="E2E_Electron_CallWindow_Found__ctor_E2E_Electron_AppWindow_"></a>

### Found(AppWindow)


```csharp
public Found(AppWindow Window)
```


The open window the call goes to.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |

## Properties

<a id="E2E_Electron_CallWindow_Found_Window_"></a>
<a id="E2E_Electron_CallWindow_Found_Window"></a>

### Window


```csharp
public AppWindow Window { get; init; }
```


**Value:** [AppWindow](/api/E2E.Electron/AppWindow/)
