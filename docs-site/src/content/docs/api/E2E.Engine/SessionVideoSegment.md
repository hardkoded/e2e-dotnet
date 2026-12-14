---
title: "SessionVideoSegment"
description: "A video segment as the session hands it on (upstream's SessionVideoSegment): a file under the attempt's artifact directory, by relative path, or a link."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionVideoSegment"
  hidden: true
---

<a id="E2E_Engine_SessionVideoSegment"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public abstract record SessionVideoSegment : IEquatable<SessionVideoSegment>
```


A video segment as the session hands it on (upstream's `SessionVideoSegment`): a file under the attempt's artifact directory, by relative path, or a link.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;SessionVideoSegment&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [SessionVideoSegmentFile](/api/E2E.Engine/SessionVideoSegmentFile/), [SessionVideoSegmentLink](/api/E2E.Engine/SessionVideoSegmentLink/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Surface.cs)

## Properties

<a id="E2E_Engine_SessionVideoSegment_StartedAt_"></a>
<a id="E2E_Engine_SessionVideoSegment_StartedAt"></a>

### StartedAt


```csharp
public required string StartedAt { get; init; }
```


When the segment started recording, as an ISO timestamp.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
