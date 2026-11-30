---
title: "Envelope<T>"
description: "What a driver call resolves with: { ok, data } or { ok, error }. Port of upstream's Envelope."
editUrl: false
prev: false
next: false
sidebar:
  label: "Envelope<T>"
  hidden: true
---

<a id="E2E_Desktop_Envelope_1"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record Envelope<T> : IEquatable<Envelope<T>>
```


What a driver call resolves with: `{ ok, data }` or `{ ok, error }`. Port of upstream's `Envelope`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;Envelope&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_Envelope_1_Data_"></a>
<a id="E2E_Desktop_Envelope_1_Data"></a>

### Data


```csharp
public T? Data { get; init; }
```


**Value:** `T`

<a id="E2E_Desktop_Envelope_1_Error_"></a>
<a id="E2E_Desktop_Envelope_1_Error"></a>

### Error


```csharp
public DriverError? Error { get; init; }
```


**Value:** [DriverError](/api/E2E.Desktop/DriverError/)

<a id="E2E_Desktop_Envelope_1_Ok_"></a>
<a id="E2E_Desktop_Envelope_1_Ok"></a>

### Ok


```csharp
public bool Ok { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

## Methods

<a id="E2E_Desktop_Envelope_1_Failure_"></a>
<a id="E2E_Desktop_Envelope_1_Failure_E2E_Desktop_DriverError_"></a>

### Failure(DriverError)


```csharp
public static Envelope<T> Failure(DriverError error)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [DriverError](/api/E2E.Desktop/DriverError/) |  |

**Returns:** [Envelope&lt;T&gt;](./)

<a id="E2E_Desktop_Envelope_1_Success_"></a>
<a id="E2E_Desktop_Envelope_1_Success__0_"></a>

### Success(T)


```csharp
public static Envelope<T> Success(T data)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `data` | `T` |  |

**Returns:** [Envelope&lt;T&gt;](./)
