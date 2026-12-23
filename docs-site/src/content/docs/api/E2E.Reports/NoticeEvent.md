---
title: "NoticeEvent"
description: "Upstream's notice fact: one line of run-level progress or a warning from outside the tests. Target is the target the line is about, service for a service and..."
editUrl: false
prev: false
next: false
sidebar:
  label: "NoticeEvent"
  hidden: true
---

<a id="E2E_Reports_NoticeEvent"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record NoticeEvent : RunEventFact, IEquatable<RunEventFact>, IEquatable<NoticeEvent>
```


Upstream's `notice` fact: one line of run-level progress or a warning from outside the tests. `Target` is the target the
line is about, `service` for a service and `filter` for a test filter. `Source` says where the line came from, and
`Message` is the line without that name or its `Level` in front.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [RunEventFact](/api/E2E.Reports/RunEventFact/)

**Implements:** [IEquatable&lt;RunEventFact&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;NoticeEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_NoticeEvent__ctor_"></a>
<a id="E2E_Reports_NoticeEvent__ctor_System_String_E2E_Reports_NoticeLevel_E2E_Reports_NoticeSource_System_String_"></a>

### NoticeEvent(string, NoticeLevel, NoticeSource, string)


```csharp
public NoticeEvent(string Target, NoticeLevel Level, NoticeSource Source, string Message)
```


Upstream's `notice` fact: one line of run-level progress or a warning from outside the tests. `Target` is the target the
line is about, `service` for a service and `filter` for a test filter. `Source` says where the line came from, and
`Message` is the line without that name or its `Level` in front.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Target` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Level` | [NoticeLevel](/api/E2E.Reports/NoticeLevel/) |  |
| `Source` | [NoticeSource](/api/E2E.Reports/NoticeSource/) |  |
| `Message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Reports_NoticeEvent_Level_"></a>
<a id="E2E_Reports_NoticeEvent_Level"></a>

### Level


```csharp
public NoticeLevel Level { get; init; }
```


**Value:** [NoticeLevel](/api/E2E.Reports/NoticeLevel/)

<a id="E2E_Reports_NoticeEvent_Message_"></a>
<a id="E2E_Reports_NoticeEvent_Message"></a>

### Message


```csharp
public string Message { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_NoticeEvent_Source_"></a>
<a id="E2E_Reports_NoticeEvent_Source"></a>

### Source


```csharp
public NoticeSource Source { get; init; }
```


**Value:** [NoticeSource](/api/E2E.Reports/NoticeSource/)

<a id="E2E_Reports_NoticeEvent_Target_"></a>
<a id="E2E_Reports_NoticeEvent_Target"></a>

### Target


```csharp
public string Target { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
