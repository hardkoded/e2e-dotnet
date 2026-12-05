---
title: "AppDownload"
description: "A download the app started: the name the server or the link gave it, where it is saved, and Electron's state for it. Upstream's AppDownload."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppDownload"
  hidden: true
---

<a id="E2E_Electron_AppDownload"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record AppDownload : IEquatable<AppDownload>
```


A download the app started: the name the server or the link gave it, where it is saved, and Electron's state for it. Upstream's `AppDownload`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AppDownload&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/AppProcess.cs)

## Constructors

<a id="E2E_Electron_AppDownload__ctor_"></a>
<a id="E2E_Electron_AppDownload__ctor_System_String_System_String_System_String_"></a>

### AppDownload(string, string, string)


```csharp
public AppDownload(string Filename, string Path, string State)
```


A download the app started: the name the server or the link gave it, where it is saved, and Electron's state for it. Upstream's `AppDownload`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Filename` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The name the server or the link gave it. |
| `Path` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Where it is saved. |
| `State` | [string](https://learn.microsoft.com/dotnet/api/system.string) | `progressing`, `completed`, `cancelled` or `interrupted`. |

## Properties

<a id="E2E_Electron_AppDownload_Filename_"></a>
<a id="E2E_Electron_AppDownload_Filename"></a>

### Filename


```csharp
public string Filename { get; init; }
```


The name the server or the link gave it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_AppDownload_Path_"></a>
<a id="E2E_Electron_AppDownload_Path"></a>

### Path


```csharp
public string Path { get; init; }
```


Where it is saved.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_AppDownload_State_"></a>
<a id="E2E_Electron_AppDownload_State"></a>

### State


```csharp
public string State { get; init; }
```


`progressing`, `completed`, `cancelled` or `interrupted`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
