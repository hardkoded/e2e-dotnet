---
title: "ElectronDownload"
description: "A download the app finished, copied into the attempt's artifacts. The shape of upstream's waitForDownload result."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronDownload"
  hidden: true
---

<a id="E2E_Electron_ElectronDownload"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record ElectronDownload : IEquatable<ElectronDownload>
```


A download the app finished, copied into the attempt's artifacts. The shape of upstream's `waitForDownload` result.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ElectronDownload&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronSurface.cs)

## Constructors

<a id="E2E_Electron_ElectronDownload__ctor_"></a>
<a id="E2E_Electron_ElectronDownload__ctor_System_String_System_String_System_String_"></a>

### ElectronDownload(string, string, string)


```csharp
public ElectronDownload(string Path, string AbsolutePath, string SuggestedFilename)
```


A download the app finished, copied into the attempt's artifacts. The shape of upstream's `waitForDownload` result.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Path` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The file's path, relative to the attempt's artifacts. |
| `AbsolutePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The file's absolute path. |
| `SuggestedFilename` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The name the server or the link gave the download. |

## Properties

<a id="E2E_Electron_ElectronDownload_AbsolutePath_"></a>
<a id="E2E_Electron_ElectronDownload_AbsolutePath"></a>

### AbsolutePath


```csharp
public string AbsolutePath { get; init; }
```


The file's absolute path.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronDownload_Path_"></a>
<a id="E2E_Electron_ElectronDownload_Path"></a>

### Path


```csharp
public string Path { get; init; }
```


The file's path, relative to the attempt's artifacts.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronDownload_SuggestedFilename_"></a>
<a id="E2E_Electron_ElectronDownload_SuggestedFilename"></a>

### SuggestedFilename


```csharp
public string SuggestedFilename { get; init; }
```


The name the server or the link gave the download.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
