---
title: "CollectedEvent"
description: "Upstream's collected fact: the tests the run collected, emitted once right after plan. Total and Files are plan's; Tests lists every collected test of every..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CollectedEvent"
  hidden: true
---

<a id="E2E_Reports_CollectedEvent"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record CollectedEvent : RunEventFact, IEquatable<RunEventFact>, IEquatable<CollectedEvent>
```


Upstream's `collected` fact: the tests the run collected, emitted once right after `plan`. `Total` and `Files` are
`plan`'s; `Tests` lists every collected test of every target, the ones left out included. `RepeatEach` is how many times each test runs.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [RunEventFact](/api/E2E.Reports/RunEventFact/)

**Implements:** [IEquatable&lt;RunEventFact&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;CollectedEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_CollectedEvent__ctor_"></a>
<a id="E2E_Reports_CollectedEvent__ctor_System_Int32_System_Collections_Generic_IReadOnlyList_System_ValueTuple_System_String_System_String_System_Int32___System_Int32_System_Collections_Generic_IReadOnlyList_E2E_Reports_CollectedTestInfo__"></a>

### `CollectedEvent(int, IReadOnlyList<(string File, string Target, int Tests)>, int, IReadOnlyList<CollectedTestInfo>)`


```csharp
public CollectedEvent(int Total, IReadOnlyList<(string File, string Target, int Tests)> Files, int RepeatEach, IReadOnlyList<CollectedTestInfo> Tests)
```


Upstream's `collected` fact: the tests the run collected, emitted once right after `plan`. `Total` and `Files` are
`plan`'s; `Tests` lists every collected test of every target, the ones left out included. `RepeatEach` is how many times each test runs.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Total` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Files` | [IReadOnlyList&lt;(string File, string Target, int Tests)&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `RepeatEach` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Tests` | [IReadOnlyList&lt;CollectedTestInfo&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

## Properties

<a id="E2E_Reports_CollectedEvent_Files_"></a>
<a id="E2E_Reports_CollectedEvent_Files"></a>

### Files


```csharp
[JsonConverter(typeof(PlannedFilesJsonConverter))]
public IReadOnlyList<(string File, string Target, int Tests)> Files { get; init; }
```


**Value:** [IReadOnlyList&lt;(string File, string Target, int Tests)&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_CollectedEvent_RepeatEach_"></a>
<a id="E2E_Reports_CollectedEvent_RepeatEach"></a>

### RepeatEach


```csharp
public int RepeatEach { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_CollectedEvent_Tests_"></a>
<a id="E2E_Reports_CollectedEvent_Tests"></a>

### Tests


```csharp
public IReadOnlyList<CollectedTestInfo> Tests { get; init; }
```


**Value:** [IReadOnlyList&lt;CollectedTestInfo&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_CollectedEvent_Total_"></a>
<a id="E2E_Reports_CollectedEvent_Total"></a>

### Total


```csharp
public int Total { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
