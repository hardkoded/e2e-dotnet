---
title: "PrepareNoticeSource"
description: "An engine getting Target ready before the tests (upstream's { kind: 'prepare', target })."
editUrl: false
prev: false
next: false
sidebar:
  label: "PrepareNoticeSource"
  hidden: true
---

<a id="E2E_Reports_PrepareNoticeSource"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record PrepareNoticeSource : NoticeSource, IEquatable<NoticeSource>, IEquatable<PrepareNoticeSource>
```


An engine getting `Target` ready before the tests (upstream's `{ kind: 'prepare', target }`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [NoticeSource](/api/E2E.Reports/NoticeSource/)

**Implements:** [IEquatable&lt;NoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;PrepareNoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_PrepareNoticeSource__ctor_"></a>
<a id="E2E_Reports_PrepareNoticeSource__ctor_System_String_"></a>

### PrepareNoticeSource(string)


```csharp
public PrepareNoticeSource(string Target)
```


An engine getting `Target` ready before the tests (upstream's `{ kind: 'prepare', target }`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Target` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Reports_PrepareNoticeSource_Target_"></a>
<a id="E2E_Reports_PrepareNoticeSource_Target"></a>

### Target


```csharp
public string Target { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
