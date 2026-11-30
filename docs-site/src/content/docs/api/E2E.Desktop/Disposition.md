---
title: "Disposition"
description: "How the driver says whether a call reached the app. Upstream's Disposition."
editUrl: false
prev: false
next: false
sidebar:
  label: "Disposition"
  hidden: true
---

<a id="E2E_Desktop_Disposition"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record Disposition : IEquatable<Disposition>
```


How the driver says whether a call reached the app. Upstream's `Disposition`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;Disposition&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_Disposition__ctor_"></a>
<a id="E2E_Desktop_Disposition__ctor_System_String_"></a>

### Disposition(string?)


```csharp
public Disposition(string? Delivery)
```


How the driver says whether a call reached the app. Upstream's `Disposition`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Delivery` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Desktop_Disposition_Delivery_"></a>
<a id="E2E_Desktop_Disposition_Delivery"></a>

### Delivery


```csharp
public string? Delivery { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
