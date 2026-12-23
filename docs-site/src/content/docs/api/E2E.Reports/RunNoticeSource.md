---
title: "RunNoticeSource"
description: "The run itself (upstream's { kind: 'run' })."
editUrl: false
prev: false
next: false
sidebar:
  label: "RunNoticeSource"
  hidden: true
---

<a id="E2E_Reports_RunNoticeSource"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record RunNoticeSource : NoticeSource, IEquatable<NoticeSource>, IEquatable<RunNoticeSource>
```


The run itself (upstream's `{ kind: 'run' }`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [NoticeSource](/api/E2E.Reports/NoticeSource/)

**Implements:** [IEquatable&lt;NoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;RunNoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)
