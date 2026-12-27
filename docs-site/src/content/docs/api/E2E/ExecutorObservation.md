---
title: "ExecutorObservation"
description: "A redacted, size-bounded observation an executor may show its model."
editUrl: false
prev: false
next: false
sidebar:
  label: "ExecutorObservation"
  hidden: true
---

<a id="E2E_ExecutorObservation"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ExecutorObservation : IEquatable<ExecutorObservation>
```


A redacted, size-bounded observation an executor may show its model.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ExecutorObservation&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Executor.cs)

## Constructors

<a id="E2E_ExecutorObservation__ctor_"></a>
<a id="E2E_ExecutorObservation__ctor_System_String_"></a>

### ExecutorObservation(string)


```csharp
public ExecutorObservation(string Text)
```


A redacted, size-bounded observation an executor may show its model.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | One node per line as `#id role "name" ...`, already secret-redacted. |

## Properties

<a id="E2E_ExecutorObservation_KeyboardVisible_"></a>
<a id="E2E_ExecutorObservation_KeyboardVisible"></a>

### KeyboardVisible


```csharp
public bool? KeyboardVisible { get; init; }
```


Whether an on-screen keyboard is showing. The engine can infer true from visible keys or dock buttons in the tree; only a
platform reading can establish false. Null when visibility is unknown (the web engine never measures it): the tree's
`keyboard` and `key` nodes, or a screenshot, are then the evidence.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_ExecutorObservation_Path_"></a>
<a id="E2E_ExecutorObservation_Path"></a>

### Path


```csharp
public string? Path { get; init; }
```


Where the screen is, redacted (upstream's `path`): the path, query and fragment of the engine's [Location](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Location)
(a secret marker inside the query reads percent-encoded, `%3Csecret:NAME%3E`), or the location as it is when it is not a URL.
An engine that reports only a route ([Route](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Route)) gives that route, redacted. Null on a screen the executor
reads without either.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExecutorObservation_Pixels_"></a>
<a id="E2E_ExecutorObservation_Pixels"></a>

### Pixels


```csharp
public ExecutorPixels? Pixels { get; init; }
```


The masked pixels. Present when the call asked for them with [Pixels](/api/E2E/ExecutorObserveOptions/#E2E_ExecutorObserveOptions_Pixels) and they were granted.

**Value:** [ExecutorPixels](/api/E2E/ExecutorPixels/)

<a id="E2E_ExecutorObservation_PixelsWithheld_"></a>
<a id="E2E_ExecutorObservation_PixelsWithheld"></a>

### PixelsWithheld


```csharp
public VisionDegradation? PixelsWithheld { get; init; }
```


Why requested pixels were withheld.

**Value:** `VisionDegradation?`

<a id="E2E_ExecutorObservation_Revision_"></a>
<a id="E2E_ExecutorObservation_Revision"></a>

### Revision


```csharp
public string? Revision { get; init; }
```


The revision of the capture ([Revision](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Revision)), `b<n>` for the attempt's n-th. Null when the capture carries none. Upstream's `revision`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExecutorObservation_Tabs_"></a>
<a id="E2E_ExecutorObservation_Tabs"></a>

### Tabs


```csharp
public ExecutorTabs? Tabs { get; init; }
```


The open tabs when there is more than one (upstream's `tabs`): how many, and the one this screen shows, numbered from 1 in the order
they opened. Null with one tab, and on an engine without tabs.

**Value:** [ExecutorTabs](/api/E2E/ExecutorTabs/)

<a id="E2E_ExecutorObservation_Text_"></a>
<a id="E2E_ExecutorObservation_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


One node per line as `#id role "name" ...`, already secret-redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExecutorObservation_Tree_"></a>
<a id="E2E_ExecutorObservation_Tree"></a>

### Tree


```csharp
public IReadOnlyList<ExecutorNode>? Tree { get; init; }
```


The redacted node tree. Present when the call asked for it with [Tree](/api/E2E/ExecutorObserveOptions/#E2E_ExecutorObserveOptions_Tree).

**Value:** [IReadOnlyList&lt;ExecutorNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ExecutorObservation_TreeUnavailable_"></a>
<a id="E2E_ExecutorObservation_TreeUnavailable"></a>

### TreeUnavailable


```csharp
public bool TreeUnavailable { get; init; }
```


Semantic capture failed: use the accompanying pixels, and never read the listing as evidence of absence.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_ExecutorObservation_Truncated_"></a>
<a id="E2E_ExecutorObservation_Truncated"></a>

### Truncated


```csharp
public bool Truncated { get; init; }
```


True when the engine left nodes out to stay within its budget. Scrolling brings them in.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
