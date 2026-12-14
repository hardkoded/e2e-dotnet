---
title: "SessionVideoSegmentFile"
description: "A video file under the attempt's artifact directory."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionVideoSegmentFile"
  hidden: true
---

<a id="E2E_Engine_SessionVideoSegmentFile"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record SessionVideoSegmentFile : SessionVideoSegment, IEquatable<SessionVideoSegment>, IEquatable<SessionVideoSegmentFile>
```


A video file under the attempt's artifact directory.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionVideoSegment](/api/E2E.Engine/SessionVideoSegment/)

**Implements:** [IEquatable&lt;SessionVideoSegment&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionVideoSegmentFile&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Surface.cs)

## Properties

<a id="E2E_Engine_SessionVideoSegmentFile_Path_"></a>
<a id="E2E_Engine_SessionVideoSegmentFile_Path"></a>

### Path


```csharp
public required string Path { get; init; }
```


Path relative to the attempt artifact directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
