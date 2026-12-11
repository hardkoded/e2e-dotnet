---
title: "EngineArtifacts"
description: "Upstream's EngineArtifacts: screenshots and videos."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineArtifacts"
  hidden: true
---

<a id="E2E_Engine_EngineArtifacts"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineArtifacts : IEquatable<EngineArtifacts>
```


Upstream's `EngineArtifacts`: screenshots and videos.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineArtifacts&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineArtifacts_Screenshot_"></a>
<a id="E2E_Engine_EngineArtifacts_Screenshot"></a>

### Screenshot


```csharp
public Func<EngineScreenshotOptions?, EngineCall, Task<byte[]>>? Screenshot { get; init; }
```


A PNG screenshot with secure fields masked at the source. Required. The bytes stand for upstream's `Blob`.

**Value:** [Func&lt;EngineScreenshotOptions, EngineCall, Task&lt;byte\[\]&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineArtifacts_StartVideo_"></a>
<a id="E2E_Engine_EngineArtifacts_StartVideo"></a>

### StartVideo


```csharp
public Func<EngineCall, Task>? StartVideo { get; init; }
```


Starts recording the surface. Declared with [StopVideo](#E2E_Engine_EngineArtifacts_StopVideo).

**Value:** [Func&lt;EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineArtifacts_StopVideo_"></a>
<a id="E2E_Engine_EngineArtifacts_StopVideo"></a>

### StopVideo


```csharp
public Func<EngineCall, Task<IReadOnlyList<VideoSegment>>>? StopVideo { get; init; }
```


Stops recording and returns every segment written, in order. Declared with [StartVideo](#E2E_Engine_EngineArtifacts_StartVideo).

**Value:** [Func&lt;EngineCall, Task&lt;IReadOnlyList&lt;VideoSegment&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)
