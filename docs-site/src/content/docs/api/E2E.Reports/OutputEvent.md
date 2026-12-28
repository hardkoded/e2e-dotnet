---
title: "OutputEvent"
description: "Upstream's output fact: text user code wrote to Out or Error while a reporter listens, redacted. Text is a chunk of the redacted stream, whose boundaries nee..."
editUrl: false
prev: false
next: false
sidebar:
  label: "OutputEvent"
  hidden: true
---

<a id="E2E_Reports_OutputEvent"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record OutputEvent : RunEventFact, IEquatable<RunEventFact>, IEquatable<OutputEvent>
```


Upstream's `output` fact: text user code wrote to [Out](https://learn.microsoft.com/dotnet/api/system.console.out) or [Error](https://learn.microsoft.com/dotnet/api/system.console.error) while a reporter listens,
redacted. `Text` is a chunk of the redacted stream, whose boundaries need not match the writes: what could be the start of a
secret is held until the next write. A test's is what it wrote on `Target`; `Pair` is the test executing at
the time, or null for output between tests. The runner process's own while the run is underway (a test filter's, a reporter's while it is
told of an event) has no `Target` and no pair; what a reporter prints while it is told of output reaches only the
interactive reporters. The list reporter prints both above its live window. The test framework still gets a test's text as it was written.
What is written outside an e2e session in a test framework's process, other than by a reporter or a test filter, is not told.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [RunEventFact](/api/E2E.Reports/RunEventFact/)

**Implements:** [IEquatable&lt;RunEventFact&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;OutputEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_OutputEvent__ctor_"></a>
<a id="E2E_Reports_OutputEvent__ctor_System_String_E2E_Reports_OutputPair_E2E_Reports_OutputStream_System_String_"></a>

### OutputEvent(string?, OutputPair?, OutputStream, string)


```csharp
public OutputEvent(string? Target, OutputPair? Pair, OutputStream Stream, string Text)
```


Upstream's `output` fact: text user code wrote to [Out](https://learn.microsoft.com/dotnet/api/system.console.out) or [Error](https://learn.microsoft.com/dotnet/api/system.console.error) while a reporter listens,
redacted. `Text` is a chunk of the redacted stream, whose boundaries need not match the writes: what could be the start of a
secret is held until the next write. A test's is what it wrote on `Target`; `Pair` is the test executing at
the time, or null for output between tests. The runner process's own while the run is underway (a test filter's, a reporter's while it is
told of an event) has no `Target` and no pair; what a reporter prints while it is told of output reaches only the
interactive reporters. The list reporter prints both above its live window. The test framework still gets a test's text as it was written.
What is written outside an e2e session in a test framework's process, other than by a reporter or a test filter, is not told.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Target` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Pair` | [OutputPair](/api/E2E.Reports/OutputPair/) |  |
| `Stream` | [OutputStream](/api/E2E.Reports/OutputStream/) |  |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Reports_OutputEvent_Pair_"></a>
<a id="E2E_Reports_OutputEvent_Pair"></a>

### Pair


```csharp
public OutputPair? Pair { get; init; }
```


**Value:** [OutputPair](/api/E2E.Reports/OutputPair/)

<a id="E2E_Reports_OutputEvent_Stream_"></a>
<a id="E2E_Reports_OutputEvent_Stream"></a>

### Stream


```csharp
public OutputStream Stream { get; init; }
```


**Value:** [OutputStream](/api/E2E.Reports/OutputStream/)

<a id="E2E_Reports_OutputEvent_Target_"></a>
<a id="E2E_Reports_OutputEvent_Target"></a>

### Target


```csharp
public string? Target { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_OutputEvent_Text_"></a>
<a id="E2E_Reports_OutputEvent_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
