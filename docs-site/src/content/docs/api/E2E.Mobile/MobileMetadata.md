---
title: "MobileMetadata"
description: "What Metadata names about the device a mobile context drives. Upstream's MobileMetadata (mobile/device.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileMetadata"
  hidden: true
---

<a id="E2E_Mobile_MobileMetadata"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobileMetadata : IEquatable<MobileMetadata>
```


What [Metadata](/api/E2E.Mobile/MobileContext/#E2E_Mobile_MobileContext_Metadata) names about the device a mobile context drives. Upstream's `MobileMetadata` (`mobile/device.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobileMetadata&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Device.cs)

## Constructors

<a id="E2E_Mobile_MobileMetadata__ctor_"></a>
<a id="E2E_Mobile_MobileMetadata__ctor_System_String_System_String_System_String_"></a>

### MobileMetadata(string, string, string)


```csharp
public MobileMetadata(string DeviceId, string DeviceName, string Session)
```


What [Metadata](/api/E2E.Mobile/MobileContext/#E2E_Mobile_MobileContext_Metadata) names about the device a mobile context drives. Upstream's `MobileMetadata` (`mobile/device.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `DeviceId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The device id: a simulator UDID or an Android serial. |
| `DeviceName` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The device's name, such as `iPhone 16`. |
| `Session` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The raw driver session name. |

## Properties

<a id="E2E_Mobile_MobileMetadata_DeviceId_"></a>
<a id="E2E_Mobile_MobileMetadata_DeviceId"></a>

### DeviceId


```csharp
public string DeviceId { get; init; }
```


The device id: a simulator UDID or an Android serial.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileMetadata_DeviceName_"></a>
<a id="E2E_Mobile_MobileMetadata_DeviceName"></a>

### DeviceName


```csharp
public string DeviceName { get; init; }
```


The device's name, such as `iPhone 16`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileMetadata_Session_"></a>
<a id="E2E_Mobile_MobileMetadata_Session"></a>

### Session


```csharp
public string Session { get; init; }
```


The raw driver session name.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
