---
title: "CollectedTestInfo"
description: "Upstream's CollectedTestInfo: one test on one target, as the collected fact lists it."
editUrl: false
prev: false
next: false
sidebar:
  label: "CollectedTestInfo"
  hidden: true
---

<a id="E2E_Reports_CollectedTestInfo"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record CollectedTestInfo : IEquatable<CollectedTestInfo>
```


Upstream's `CollectedTestInfo`: one test on one target, as the `collected` fact lists it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CollectedTestInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Properties

<a id="E2E_Reports_CollectedTestInfo_Agent_"></a>
<a id="E2E_Reports_CollectedTestInfo_Agent"></a>

### Agent


```csharp
public string Agent { get; init; }
```


The configured agent this pair runs as.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CollectedTestInfo_Disposition_"></a>
<a id="E2E_Reports_CollectedTestInfo_Disposition"></a>

### Disposition


```csharp
public required Disposition Disposition { get; init; }
```


**Value:** [Disposition](/api/E2E/Disposition/)

<a id="E2E_Reports_CollectedTestInfo_File_"></a>
<a id="E2E_Reports_CollectedTestInfo_File"></a>

### File


```csharp
public required string File { get; init; }
```


The test file; the full name of the test class under a test framework.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CollectedTestInfo_Kind_"></a>
<a id="E2E_Reports_CollectedTestInfo_Kind"></a>

### Kind


```csharp
public required TestKind Kind { get; init; }
```


**Value:** [TestKind](/api/E2E/TestKind/)

<a id="E2E_Reports_CollectedTestInfo_Reason_"></a>
<a id="E2E_Reports_CollectedTestInfo_Reason"></a>

### Reason


```csharp
public string? Reason { get; init; }
```


Why it is skipped or filtered, when the run gave a reason.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CollectedTestInfo_SerialId_"></a>
<a id="E2E_Reports_CollectedTestInfo_SerialId"></a>

### SerialId


```csharp
public string? SerialId { get; init; }
```


Set when the test belongs to a serial group.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CollectedTestInfo_Source_"></a>
<a id="E2E_Reports_CollectedTestInfo_Source"></a>

### Source


```csharp
public ReportSource? Source { get; init; }
```


Where the test is declared; null when it recorded none.

**Value:** [ReportSource](/api/E2E.Reports/ReportSource/)

<a id="E2E_Reports_CollectedTestInfo_Tags_"></a>
<a id="E2E_Reports_CollectedTestInfo_Tags"></a>

### Tags


```csharp
public IReadOnlyList<string> Tags { get; init; }
```


Declared tags with registered secrets masked.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Reports_CollectedTestInfo_Target_"></a>
<a id="E2E_Reports_CollectedTestInfo_Target"></a>

### Target


```csharp
public required string Target { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CollectedTestInfo_TestId_"></a>
<a id="E2E_Reports_CollectedTestInfo_TestId"></a>

### TestId


```csharp
public required string TestId { get; init; }
```


Stable test id (`<file>::<titles>`), the id of this test's events and results.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CollectedTestInfo_Title_"></a>
<a id="E2E_Reports_CollectedTestInfo_Title"></a>

### Title


```csharp
public required string Title { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CollectedTestInfo_TitlePath_"></a>
<a id="E2E_Reports_CollectedTestInfo_TitlePath"></a>

### TitlePath


```csharp
public required IReadOnlyList<string> TitlePath { get; init; }
```


The describe titles, then the test title.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
