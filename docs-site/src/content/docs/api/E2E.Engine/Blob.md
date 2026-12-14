---
title: "Blob"
description: "Binary data an engine hands over with a media type and no file path: the .NET equivalent of the Blob upstream's engine contract uses for screenshots, video s..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Blob"
  hidden: true
---

<a id="E2E_Engine_Blob"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class Blob
```


Binary data an engine hands over with a media type and no file path: the .NET equivalent of the `Blob` upstream's engine
contract uses for screenshots, video segments, and saved state. Backed by bytes in memory, or by a file the harness streams
without reading it whole (upstream's `openAsBlob`); an engine keeps such a file until its handle is disposed.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Blob.cs)

## Properties

<a id="E2E_Engine_Blob_Size_"></a>
<a id="E2E_Engine_Blob_Size"></a>

### Size


```csharp
public long Size { get; }
```


The length in bytes, as it was when the blob was made.

**Value:** [long](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Engine_Blob_Type_"></a>
<a id="E2E_Engine_Blob_Type"></a>

### Type


```csharp
public string Type { get; }
```


The media type, as the engine gave it: `video/webm`, or `video/webm;codecs=vp9`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Engine_Blob_FromBytes_"></a>
<a id="E2E_Engine_Blob_FromBytes_System_Byte___System_String_"></a>

### FromBytes(byte[], string)


```csharp
public static Blob FromBytes(byte[] bytes, string type = "")
```


A blob over a copy of `bytes`, as upstream's `Blob` takes its parts.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `bytes` | [byte\[\]](https://learn.microsoft.com/dotnet/api/system.byte) |  |
| `type` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Blob](./)

<a id="E2E_Engine_Blob_OpenAsBlob_"></a>
<a id="E2E_Engine_Blob_OpenAsBlob_System_String_System_String_"></a>

### OpenAsBlob(string, string)


```csharp
public static Blob OpenAsBlob(string file, string type = "")
```


A blob over the file at `file`, read when it is streamed (upstream's `openAsBlob`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `file` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `type` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Blob](./)

<a id="E2E_Engine_Blob_OpenRead_"></a>
<a id="E2E_Engine_Blob_OpenRead"></a>

### OpenRead()


```csharp
public Stream OpenRead()
```


A stream over the blob's bytes, which the caller disposes.

**Returns:** [Stream](https://learn.microsoft.com/dotnet/api/system.io.stream)

<a id="E2E_Engine_Blob_ToArrayAsync_"></a>
<a id="E2E_Engine_Blob_ToArrayAsync_System_Threading_CancellationToken_"></a>

### ToArrayAsync(CancellationToken)


```csharp
public Task<byte[]> ToArrayAsync(CancellationToken cancellationToken = default)
```


A copy of every byte of the blob, read into memory.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;byte\[\]&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
