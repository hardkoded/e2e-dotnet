---
title: "ElectronDownload"
description: "A download the app finished: the file the app saved itself, which the test reads. The result of WaitForDownloadAsync."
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


A download the app finished: the file the app saved itself, which the test reads. The result of `WaitForDownloadAsync`.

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


A download the app finished: the file the app saved itself, which the test reads. The result of `WaitForDownloadAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Path` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The app's own file, as an absolute path: the same as `AbsolutePath`. |
| `AbsolutePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Where the file is on this machine. |
| `SuggestedFilename` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The name the server or the link gave the download. |

## Properties

<a id="E2E_Electron_ElectronDownload_AbsolutePath_"></a>
<a id="E2E_Electron_ElectronDownload_AbsolutePath"></a>

### AbsolutePath


```csharp
public string AbsolutePath { get; init; }
```


Where the file is on this machine.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronDownload_Path_"></a>
<a id="E2E_Electron_ElectronDownload_Path"></a>

### Path


```csharp
public string Path { get; init; }
```


The app's own file, as an absolute path: the same as `AbsolutePath`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronDownload_SuggestedFilename_"></a>
<a id="E2E_Electron_ElectronDownload_SuggestedFilename"></a>

### SuggestedFilename


```csharp
public string SuggestedFilename { get; init; }
```


The name the server or the link gave the download.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
