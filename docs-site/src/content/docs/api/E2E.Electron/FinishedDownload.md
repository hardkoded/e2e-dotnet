---
title: "FinishedDownload"
description: "A download context.waitForDownload saw finish. Upstream's FinishedDownload."
editUrl: false
prev: false
next: false
sidebar:
  label: "FinishedDownload"
  hidden: true
---

<a id="E2E_Electron_FinishedDownload"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record FinishedDownload : IEquatable<FinishedDownload>
```


A download `context.waitForDownload` saw finish. Upstream's `FinishedDownload`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;FinishedDownload&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronSurface.cs)

## Constructors

<a id="E2E_Electron_FinishedDownload__ctor_"></a>
<a id="E2E_Electron_FinishedDownload__ctor_System_String_System_String_"></a>

### FinishedDownload(string, string)


```csharp
public FinishedDownload(string Path, string SuggestedFilename)
```


A download `context.waitForDownload` saw finish. Upstream's `FinishedDownload`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Path` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Where the app saved it, in the attempt's user-data directory unless the app chose another place. |
| `SuggestedFilename` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The name the server or the link gave the download. |

## Properties

<a id="E2E_Electron_FinishedDownload_Path_"></a>
<a id="E2E_Electron_FinishedDownload_Path"></a>

### Path


```csharp
public string Path { get; init; }
```


Where the app saved it, in the attempt's user-data directory unless the app chose another place.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_FinishedDownload_SuggestedFilename_"></a>
<a id="E2E_Electron_FinishedDownload_SuggestedFilename"></a>

### SuggestedFilename


```csharp
public string SuggestedFilename { get; init; }
```


The name the server or the link gave the download.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
