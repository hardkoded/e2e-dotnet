---
title: "ReportTarget"
description: "One target of the run (upstream's ReportTarget)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReportTarget"
  hidden: true
---

<a id="E2E_Reports_ReportTarget"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ReportTarget : IEquatable<ReportTarget>
```


One target of the run (upstream's `ReportTarget`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReportTarget&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Properties

<a id="E2E_Reports_ReportTarget_AppIdentity_"></a>
<a id="E2E_Reports_ReportTarget_AppIdentity"></a>

### AppIdentity


```csharp
public string AppIdentity { get; init; }
```


The app the target ran against: its `appIdentity`, else its engine's default.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportTarget_Engine_"></a>
<a id="E2E_Reports_ReportTarget_Engine"></a>

### Engine


```csharp
public ReportEngine Engine { get; init; }
```


**Value:** [ReportEngine](/api/E2E.Reports/ReportEngine/)

<a id="E2E_Reports_ReportTarget_Environment_"></a>
<a id="E2E_Reports_ReportTarget_Environment"></a>

### Environment


```csharp
public TargetEnvironment Environment { get; init; }
```


**Value:** [TargetEnvironment](/api/E2E.Reports/TargetEnvironment/)

<a id="E2E_Reports_ReportTarget_Id_"></a>
<a id="E2E_Reports_ReportTarget_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportTarget_Index_"></a>
<a id="E2E_Reports_ReportTarget_Index"></a>

### Index


```csharp
public int Index { get; init; }
```


Its place in the config's targets.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_ReportTarget_Platform_"></a>
<a id="E2E_Reports_ReportTarget_Platform"></a>

### Platform


```csharp
public string Platform { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
