---
title: "EngineEvent.Download"
description: "A file the app downloaded. Core writes it into the attempt's folder, a text file redacted first. Keep a file-backed blob (see OpenAsBlob) until the handle is..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.Download"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_Download"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.Download : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.Download>
```


A file the app downloaded. Core writes it into the attempt's folder, a text file redacted first. Keep a file-backed blob (see
`OpenAsBlob`) until the handle is disposed. Upstream's `{ type: 'download' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Download&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Download__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Download__ctor_E2E_Engine_Blob_System_String_"></a>

### Download(Blob, string?)


```csharp
public Download(Blob Data, string? SuggestedFilename = null)
```


A file the app downloaded. Core writes it into the attempt's folder, a text file redacted first. Keep a file-backed blob (see
`OpenAsBlob`) until the handle is disposed. Upstream's `{ type: 'download' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Data` | [Blob](/api/E2E.Engine/Blob/) | The downloaded file. |
| `SuggestedFilename` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The name the app suggested; core keeps only its extension, and only a known one. |

## Properties

<a id="E2E_Engine_EngineEvent_Download_Data_"></a>
<a id="E2E_Engine_EngineEvent_Download_Data"></a>

### Data


```csharp
public Blob Data { get; init; }
```


The downloaded file.

**Value:** [Blob](/api/E2E.Engine/Blob/)

<a id="E2E_Engine_EngineEvent_Download_SuggestedFilename_"></a>
<a id="E2E_Engine_EngineEvent_Download_SuggestedFilename"></a>

### SuggestedFilename


```csharp
public string? SuggestedFilename { get; init; }
```


The name the app suggested; core keeps only its extension, and only a known one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
