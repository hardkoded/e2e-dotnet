---
title: "DriverFailure"
description: "A failure the driver reported, before translation, for a caller that tries another way when nothing was sent. Port of upstream's DriverFailure."
editUrl: false
prev: false
next: false
sidebar:
  label: "DriverFailure"
  hidden: true
---

<a id="E2E_Desktop_DriverFailure"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DriverFailure : Exception, ISerializable
```


A failure the driver reported, before translation, for a caller that tries another way when nothing was sent. Port of upstream's `DriverFailure`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

**Implements:** [ISerializable](https://learn.microsoft.com/dotnet/api/system.runtime.serialization.iserializable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriverCalls.cs)

## Constructors

<a id="E2E_Desktop_DriverFailure__ctor_"></a>
<a id="E2E_Desktop_DriverFailure__ctor_E2E_Desktop_DriverError_"></a>

### DriverFailure(DriverError)


```csharp
public DriverFailure(DriverError failure)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `failure` | [DriverError](/api/E2E.Desktop/DriverError/) |  |

## Properties

<a id="E2E_Desktop_DriverFailure_Code_"></a>
<a id="E2E_Desktop_DriverFailure_Code"></a>

### Code


```csharp
public string Code { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DriverFailure_Details_"></a>
<a id="E2E_Desktop_DriverFailure_Details"></a>

### Details


```csharp
public IReadOnlyDictionary<string, object?> Details { get; }
```


**Value:** [IReadOnlyDictionary&lt;string, object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Desktop_DriverFailure_NotDelivered_"></a>
<a id="E2E_Desktop_DriverFailure_NotDelivered"></a>

### NotDelivered


```csharp
public bool NotDelivered { get; }
```


Whether the driver says nothing reached the app, so another way may be tried.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_DriverFailure_RunningBefore_"></a>
<a id="E2E_Desktop_DriverFailure_RunningBefore"></a>

### RunningBefore


```csharp
public IReadOnlyList<int> RunningBefore { get; }
```


The copies of the app a failed launch says ran before it; none when it names none.

**Value:** [IReadOnlyList&lt;int&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
