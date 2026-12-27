---
title: "NoticeSource"
description: "Where a NoticeEvent came from (upstream's NoticeSource)."
editUrl: false
prev: false
next: false
sidebar:
  label: "NoticeSource"
  hidden: true
---

<a id="E2E_Reports_NoticeSource"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ServiceNoticeSource), "service")]
[JsonDerivedType(typeof(FilterNoticeSource), "filter")]
[JsonDerivedType(typeof(PrepareNoticeSource), "prepare")]
[JsonDerivedType(typeof(CollectNoticeSource), "collect")]
[JsonDerivedType(typeof(WorkerNoticeSource), "worker")]
[JsonDerivedType(typeof(RunNoticeSource), "run")]
public abstract record NoticeSource : IEquatable<NoticeSource>
```


Where a [NoticeEvent](/api/E2E.Reports/NoticeEvent/) came from (upstream's `NoticeSource`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;NoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [CollectNoticeSource](/api/E2E.Reports/CollectNoticeSource/), [FilterNoticeSource](/api/E2E.Reports/FilterNoticeSource/), [PrepareNoticeSource](/api/E2E.Reports/PrepareNoticeSource/), [RunNoticeSource](/api/E2E.Reports/RunNoticeSource/), [ServiceNoticeSource](/api/E2E.Reports/ServiceNoticeSource/), [WorkerNoticeSource](/api/E2E.Reports/WorkerNoticeSource/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)
