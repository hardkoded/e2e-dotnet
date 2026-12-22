---
title: "StepEventNetwork"
description: "A request the app made during a step (upstream's StepEventNetwork)."
editUrl: false
prev: false
next: false
sidebar:
  label: "StepEventNetwork"
  hidden: true
---

<a id="E2E_Reports_StepEventNetwork"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record StepEventNetwork : IEquatable<StepEventNetwork>
```


A request the app made during a step (upstream's `StepEventNetwork`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;StepEventNetwork&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Properties

<a id="E2E_Reports_StepEventNetwork_ContentType_"></a>
<a id="E2E_Reports_StepEventNetwork_ContentType"></a>

### ContentType


```csharp
public string? ContentType { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_StepEventNetwork_Error_"></a>
<a id="E2E_Reports_StepEventNetwork_Error"></a>

### Error


```csharp
public string? Error { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_StepEventNetwork_Method_"></a>
<a id="E2E_Reports_StepEventNetwork_Method"></a>

### Method


```csharp
public string Method { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_StepEventNetwork_ResourceType_"></a>
<a id="E2E_Reports_StepEventNetwork_ResourceType"></a>

### ResourceType


```csharp
public string? ResourceType { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_StepEventNetwork_ResponseBody_"></a>
<a id="E2E_Reports_StepEventNetwork_ResponseBody"></a>

### ResponseBody


```csharp
public string? ResponseBody { get; init; }
```


The redacted, clipped body of a 4xx or 5xx response, in an attempt that keeps its trace; never kept for any other status.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_StepEventNetwork_ResponseBytes_"></a>
<a id="E2E_Reports_StepEventNetwork_ResponseBytes"></a>

### ResponseBytes


```csharp
public long? ResponseBytes { get; init; }
```


**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Reports_StepEventNetwork_Status_"></a>
<a id="E2E_Reports_StepEventNetwork_Status"></a>

### Status


```csharp
public int? Status { get; init; }
```


**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Reports_StepEventNetwork_Url_"></a>
<a id="E2E_Reports_StepEventNetwork_Url"></a>

### Url


```csharp
public string Url { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
