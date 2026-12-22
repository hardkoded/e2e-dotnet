---
title: "DeviceSelection"
description: "The fields agent-device commands select a device by: the platform, then one of a name, a simulator UDID, or an Android serial."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceSelection"
  hidden: true
---

<a id="E2E_Mobile_DeviceSelection"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record DeviceSelection : IEquatable<DeviceSelection>
```


The fields agent-device commands select a device by: the platform, then one of a name, a simulator UDID, or an Android serial.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DeviceSelection&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DevicePool.cs)

## Constructors

<a id="E2E_Mobile_DeviceSelection__ctor_"></a>
<a id="E2E_Mobile_DeviceSelection__ctor_E2E_Mobile_MobilePlatform_System_String_System_String_System_String_"></a>

### DeviceSelection(MobilePlatform, string?, string?, string?)


```csharp
public DeviceSelection(MobilePlatform Platform, string? Device = null, string? Udid = null, string? Serial = null)
```


The fields agent-device commands select a device by: the platform, then one of a name, a simulator UDID, or an Android serial.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Platform` | [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) |  |
| `Device` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Udid` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Serial` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Mobile_DeviceSelection_Device_"></a>
<a id="E2E_Mobile_DeviceSelection_Device"></a>

### Device


```csharp
public string? Device { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSelection_Platform_"></a>
<a id="E2E_Mobile_DeviceSelection_Platform"></a>

### Platform


```csharp
public MobilePlatform Platform { get; init; }
```


**Value:** [MobilePlatform](/api/E2E.Mobile/MobilePlatform/)

<a id="E2E_Mobile_DeviceSelection_Serial_"></a>
<a id="E2E_Mobile_DeviceSelection_Serial"></a>

### Serial


```csharp
public string? Serial { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSelection_Udid_"></a>
<a id="E2E_Mobile_DeviceSelection_Udid"></a>

### Udid


```csharp
public string? Udid { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Mobile_DeviceSelection_ToArgs_"></a>
<a id="E2E_Mobile_DeviceSelection_ToArgs_System_ValueTuple_System_String_System_Text_Json_Nodes_JsonNode____"></a>

### ToArgs(params (string Key, JsonNode? Value)[])


```csharp
public JsonObject ToArgs(params (string Key, JsonNode? Value)[] more)
```


The selection as command options, with any further options beside it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `more` | [(string Key, JsonNode Value)\[\]](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)
