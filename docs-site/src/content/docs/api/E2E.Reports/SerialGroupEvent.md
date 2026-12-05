---
title: "SerialGroupEvent"
description: "Upstream's serial-group fact: a finished serial group, emitted before its members' test-finished results. Member results carry SerialGroupId and no attempts..."
editUrl: false
prev: false
next: false
sidebar:
  label: "SerialGroupEvent"
  hidden: true
---

<a id="E2E_Reports_SerialGroupEvent"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record SerialGroupEvent : RunEventFact, IEquatable<RunEventFact>, IEquatable<SerialGroupEvent>
```


Upstream's `serial-group` fact: a finished serial group, emitted before its members' `test-finished` results. Member results carry
`SerialGroupId` and no attempts of their own: their steps, durations, and errors live in the group record.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [RunEventFact](/api/E2E.Reports/RunEventFact/)

**Implements:** [IEquatable&lt;RunEventFact&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SerialGroupEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_SerialGroupEvent__ctor_"></a>
<a id="E2E_Reports_SerialGroupEvent__ctor_E2E_Reports_ReportSerialGroup_"></a>

### SerialGroupEvent(ReportSerialGroup)


```csharp
public SerialGroupEvent(ReportSerialGroup Group)
```


Upstream's `serial-group` fact: a finished serial group, emitted before its members' `test-finished` results. Member results carry
`SerialGroupId` and no attempts of their own: their steps, durations, and errors live in the group record.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Group` | [ReportSerialGroup](/api/E2E.Reports/ReportSerialGroup/) |  |

## Properties

<a id="E2E_Reports_SerialGroupEvent_Group_"></a>
<a id="E2E_Reports_SerialGroupEvent_Group"></a>

### Group


```csharp
public ReportSerialGroup Group { get; init; }
```


**Value:** [ReportSerialGroup](/api/E2E.Reports/ReportSerialGroup/)
