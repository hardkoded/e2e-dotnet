---
title: "WorkerNoticeSource"
description: "A worker while tests run (upstream's { kind: 'worker', target })."
editUrl: false
prev: false
next: false
sidebar:
  label: "WorkerNoticeSource"
  hidden: true
---

<a id="E2E_Reports_WorkerNoticeSource"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record WorkerNoticeSource : NoticeSource, IEquatable<NoticeSource>, IEquatable<WorkerNoticeSource>
```


A worker while tests run (upstream's `{ kind: 'worker', target }`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [NoticeSource](/api/E2E.Reports/NoticeSource/)

**Implements:** [IEquatable&lt;NoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;WorkerNoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_WorkerNoticeSource__ctor_"></a>
<a id="E2E_Reports_WorkerNoticeSource__ctor_System_String_"></a>

### WorkerNoticeSource(string)


```csharp
public WorkerNoticeSource(string Target)
```


A worker while tests run (upstream's `{ kind: 'worker', target }`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Target` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Reports_WorkerNoticeSource_Target_"></a>
<a id="E2E_Reports_WorkerNoticeSource_Target"></a>

### Target


```csharp
public string Target { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
