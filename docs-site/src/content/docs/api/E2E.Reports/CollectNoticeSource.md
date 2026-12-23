---
title: "CollectNoticeSource"
description: "A test file the run skipped because it failed to load (upstream's { kind: 'collect' })."
editUrl: false
prev: false
next: false
sidebar:
  label: "CollectNoticeSource"
  hidden: true
---

<a id="E2E_Reports_CollectNoticeSource"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record CollectNoticeSource : NoticeSource, IEquatable<NoticeSource>, IEquatable<CollectNoticeSource>
```


A test file the run skipped because it failed to load (upstream's `{ kind: 'collect' }`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [NoticeSource](/api/E2E.Reports/NoticeSource/)

**Implements:** [IEquatable&lt;NoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;CollectNoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)
