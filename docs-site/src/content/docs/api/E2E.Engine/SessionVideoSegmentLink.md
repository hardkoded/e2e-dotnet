---
title: "SessionVideoSegmentLink"
description: "A recording a hosted service keeps, by URL: the report links to it and the runner never downloads it."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionVideoSegmentLink"
  hidden: true
---

<a id="E2E_Engine_SessionVideoSegmentLink"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record SessionVideoSegmentLink : SessionVideoSegment, IEquatable<SessionVideoSegment>, IEquatable<SessionVideoSegmentLink>
```


A recording a hosted service keeps, by URL: the report links to it and the runner never downloads it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionVideoSegment](/api/E2E.Engine/SessionVideoSegment/)

**Implements:** [IEquatable&lt;SessionVideoSegment&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionVideoSegmentLink&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Surface.cs)

## Properties

<a id="E2E_Engine_SessionVideoSegmentLink_MediaType_"></a>
<a id="E2E_Engine_SessionVideoSegmentLink_MediaType"></a>

### MediaType


```csharp
public required string MediaType { get; init; }
```


Media type of what the URL serves: `video/mp4`, or `text/html` for a player page.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SessionVideoSegmentLink_Url_"></a>
<a id="E2E_Engine_SessionVideoSegmentLink_Url"></a>

### Url


```csharp
public required string Url { get; init; }
```


`http(s)` URL of the recording.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
