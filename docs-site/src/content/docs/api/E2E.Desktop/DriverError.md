---
title: "DriverError"
description: "The error of a failed envelope. Port of upstream's DriverError."
editUrl: false
prev: false
next: false
sidebar:
  label: "DriverError"
  hidden: true
---

<a id="E2E_Desktop_DriverError"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record DriverError : IEquatable<DriverError>
```


The `error` of a failed envelope. Port of upstream's `DriverError`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DriverError&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_DriverError__ctor_"></a>
<a id="E2E_Desktop_DriverError__ctor_System_String_System_String_E2E_Desktop_Disposition_System_Collections_Generic_IReadOnlyDictionary_System_String_System_Object__"></a>

### `DriverError(string, string, Disposition?, IReadOnlyDictionary<string, object?>?)`


```csharp
public DriverError(string Code, string Message, Disposition? Disposition = null, IReadOnlyDictionary<string, object?>? Details = null)
```


The `error` of a failed envelope. Port of upstream's `DriverError`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Disposition` | [Disposition](/api/E2E.Desktop/Disposition/) |  |
| `Details` | [IReadOnlyDictionary&lt;string, object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

## Properties

<a id="E2E_Desktop_DriverError_Code_"></a>
<a id="E2E_Desktop_DriverError_Code"></a>

### Code


```csharp
public string Code { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DriverError_Details_"></a>
<a id="E2E_Desktop_DriverError_Details"></a>

### Details


```csharp
public IReadOnlyDictionary<string, object?>? Details { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Desktop_DriverError_Disposition_"></a>
<a id="E2E_Desktop_DriverError_Disposition"></a>

### Disposition


```csharp
public Disposition? Disposition { get; init; }
```


**Value:** [Disposition](/api/E2E.Desktop/Disposition/)

<a id="E2E_Desktop_DriverError_Message_"></a>
<a id="E2E_Desktop_DriverError_Message"></a>

### Message


```csharp
public string Message { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
