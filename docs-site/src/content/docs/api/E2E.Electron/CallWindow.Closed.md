---
title: "CallWindow.Closed"
description: "The window the call names is no longer open."
editUrl: false
prev: false
next: false
sidebar:
  label: "CallWindow.Closed"
  hidden: true
---

<a id="E2E_Electron_CallWindow_Closed"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record CallWindow.Closed : CallWindow, IEquatable<CallWindow>, IEquatable<CallWindow.Closed>
```


The window the call names is no longer open.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [CallWindow](/api/E2E.Electron/CallWindow/)

**Implements:** [IEquatable&lt;CallWindow&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;CallWindow.Closed&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Windows.cs)

## Constructors

<a id="E2E_Electron_CallWindow_Closed__ctor_"></a>
<a id="E2E_Electron_CallWindow_Closed__ctor_System_String_"></a>

### Closed(string)


```csharp
public Closed(string Screen)
```


The window the call names is no longer open.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Screen` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Electron_CallWindow_Closed_Screen_"></a>
<a id="E2E_Electron_CallWindow_Closed_Screen"></a>

### Screen


```csharp
public string Screen { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
