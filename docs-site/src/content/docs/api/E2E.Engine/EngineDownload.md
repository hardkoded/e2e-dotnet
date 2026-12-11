---
title: "EngineDownload"
description: "A download the engine reports to the attempt's report (upstream's { type: 'download', data, suggestedFilename } event). .NET-only shape: Path names the engin..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineDownload"
  hidden: true
---

<a id="E2E_Engine_EngineDownload"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineDownload : IEquatable<EngineDownload>
```


A download the engine reports to the attempt's report (upstream's `{ type: 'download', data, suggestedFilename }` event). .NET-only
shape: [Path](#E2E_Engine_EngineDownload_Path) names the engine's own copy, which stays readable until the engine's attempt ends, where upstream's `data` is a `Blob` over it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineDownload&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/SpiContract.cs)

## Constructors

<a id="E2E_Engine_EngineDownload__ctor_"></a>
<a id="E2E_Engine_EngineDownload__ctor_System_String_System_String_"></a>

### EngineDownload(string, string)


```csharp
public EngineDownload(string Path, string SuggestedFilename)
```


A download the engine reports to the attempt's report (upstream's `{ type: 'download', data, suggestedFilename }` event). .NET-only
shape: [Path](#E2E_Engine_EngineDownload_Path) names the engine's own copy, which stays readable until the engine's attempt ends, where upstream's `data` is a `Blob` over it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Path` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The engine's own copy of the file, readable until the attempt ends however the test treats the app's file. |
| `SuggestedFilename` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The name the server or the link gave the download. |

## Properties

<a id="E2E_Engine_EngineDownload_Path_"></a>
<a id="E2E_Engine_EngineDownload_Path"></a>

### Path


```csharp
public string Path { get; init; }
```


The engine's own copy of the file, readable until the attempt ends however the test treats the app's file.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineDownload_SuggestedFilename_"></a>
<a id="E2E_Engine_EngineDownload_SuggestedFilename"></a>

### SuggestedFilename


```csharp
public string SuggestedFilename { get; init; }
```


The name the server or the link gave the download.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
