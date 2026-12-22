---
title: "LeaseSelectors"
description: "The device a lease asks the service for, and the provider capabilities its session starts with (upstream's LeaseSelectors, a pick of the client configuration..."
editUrl: false
prev: false
next: false
sidebar:
  label: "LeaseSelectors"
  hidden: true
---

<a id="E2E_Mobile_Lease_LeaseSelectors"></a>

Namespace: [E2E.Mobile.Lease](/api/E2E.Mobile.Lease/)


```csharp
public sealed record LeaseSelectors : IEquatable<LeaseSelectors>
```


The device a lease asks the service for, and the `provider*` capabilities its session starts with (upstream's
`LeaseSelectors`, a pick of the client configuration's keys).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;LeaseSelectors&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Lease/AgentDeviceLeases.cs)

## Properties

<a id="E2E_Mobile_Lease_LeaseSelectors_Device_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_Device"></a>

### Device


```csharp
public required string Device { get; init; }
```


The device, as the service's catalog names it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderApp_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderApp"></a>

### ProviderApp


```csharp
public string? ProviderApp { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderAppiumVersion_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderAppiumVersion"></a>

### ProviderAppiumVersion


```csharp
public string? ProviderAppiumVersion { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderBuild_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderBuild"></a>

### ProviderBuild


```csharp
public string? ProviderBuild { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderCustomNetwork_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderCustomNetwork"></a>

### ProviderCustomNetwork


```csharp
public string? ProviderCustomNetwork { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderDeviceOrientation_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderDeviceOrientation"></a>

### ProviderDeviceOrientation


```csharp
public string? ProviderDeviceOrientation { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderDeviceType_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderDeviceType"></a>

### ProviderDeviceType


```csharp
public string? ProviderDeviceType { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderGeoLocation_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderGeoLocation"></a>

### ProviderGeoLocation


```csharp
public string? ProviderGeoLocation { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderLanguage_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderLanguage"></a>

### ProviderLanguage


```csharp
public string? ProviderLanguage { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderLocale_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderLocale"></a>

### ProviderLocale


```csharp
public string? ProviderLocale { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderNetworkProfile_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderNetworkProfile"></a>

### ProviderNetworkProfile


```csharp
public string? ProviderNetworkProfile { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderNoResignApp_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderNoResignApp"></a>

### ProviderNoResignApp


```csharp
public bool? ProviderNoResignApp { get; init; }
```


Sent only when true: a flag is allocated only when set.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderOsVersion_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderOsVersion"></a>

### ProviderOsVersion


```csharp
public string? ProviderOsVersion { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderProject_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderProject"></a>

### ProviderProject


```csharp
public string? ProviderProject { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderSessionName_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderSessionName"></a>

### ProviderSessionName


```csharp
public string? ProviderSessionName { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderTimezone_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ProviderTimezone"></a>

### ProviderTimezone


```csharp
public string? ProviderTimezone { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Mobile_Lease_LeaseSelectors_ToJson_"></a>
<a id="E2E_Mobile_Lease_LeaseSelectors_ToJson"></a>

### ToJson()


```csharp
public JsonObject ToJson()
```


The selectors as the agent-device client configuration and the allocate call spell them. A key that is not set is left out.

**Returns:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)
