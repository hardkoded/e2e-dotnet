---
title: "VideoFile"
description: "A recorded video the session keeps."
editUrl: false
prev: false
next: false
sidebar:
  label: "VideoFile"
  hidden: true
---

<a id="E2E_Engine_VideoFile"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record VideoFile : VideoSegment, IEquatable<VideoSegment>, IEquatable<VideoFile>
```


A recorded video the session keeps.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [VideoSegment](/api/E2E.Engine/VideoSegment/)

**Implements:** [IEquatable&lt;VideoSegment&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;VideoFile&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/ProviderRecording.cs)

## Properties

<a id="E2E_Engine_VideoFile_Data_"></a>
<a id="E2E_Engine_VideoFile_Data"></a>

### Data


```csharp
public required Blob Data { get; init; }
```


The video, typed `video/webm` or `video/mp4`, which names the file's extension. A file on disk is handed over with
`OpenAsBlob`, which the session streams to the attempt's folder without reading it into memory; keep such a
file until the handle is disposed.

**Value:** [Blob](/api/E2E.Engine/Blob/)
