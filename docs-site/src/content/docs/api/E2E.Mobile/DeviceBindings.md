---
title: "DeviceBindings"
description: "What one worker slot drives, and how it travels from prepare to the worker's start. Every way a pool comes by devices (a configured list, the booted devices..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceBindings"
  hidden: true
---

<a id="E2E_Mobile_DeviceBindings"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class DeviceBindings
```


What one worker slot drives, and how it travels from `prepare` to the worker's start. Every way a pool
comes by devices (a configured list, the booted devices it discovered, the leases a provider granted) ends in
one [SlotBinding](/api/E2E.Mobile/SlotBinding/) per slot, read through one environment variable whatever produced it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceBindings.cs)

## Fields

<a id="E2E_Mobile_DeviceBindings_MaxEnvironmentBytes"></a>

### MaxEnvironmentBytes


```csharp
public const int MaxEnvironmentBytes = 16384
```


The most the serialized bindings of one target may occupy in a worker's environment: a lease comes from
third-party code, and an oversized environment fails the worker spawn with an opaque error.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

## Methods

<a id="E2E_Mobile_DeviceBindings_Decode_"></a>
<a id="E2E_Mobile_DeviceBindings_Decode_System_String_"></a>

### Decode(string?)


```csharp
public static IReadOnlyList<SlotBinding>? Decode(string? raw)
```


The bindings a `prepare` left in the environment, or null when there are none it can read.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `raw` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [IReadOnlyList&lt;SlotBinding&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_DeviceBindings_DeviceLabel_"></a>
<a id="E2E_Mobile_DeviceBindings_DeviceLabel_E2E_Mobile_SlotBinding_"></a>

### DeviceLabel(SlotBinding?)


```csharp
public static string? DeviceLabel(SlotBinding? binding)
```


What a binding calls its device in progress and error lines: the name, else the id, else nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `binding` | [SlotBinding](/api/E2E.Mobile/SlotBinding/) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceBindings_Encode_"></a>
<a id="E2E_Mobile_DeviceBindings_Encode_System_Collections_Generic_IReadOnlyList_E2E_Mobile_SlotBinding__"></a>

### `Encode(IReadOnlyList<SlotBinding>)`


```csharp
public static string Encode(IReadOnlyList<SlotBinding> bindings)
```


Serializes the bindings for the environment: declared fields only, bounded.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `bindings` | [IReadOnlyList&lt;SlotBinding&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceBindings_IsClientConfig_"></a>
<a id="E2E_Mobile_DeviceBindings_IsClientConfig_System_Text_Json_Nodes_JsonObject_"></a>

### IsClientConfig(JsonObject?)


```csharp
public static bool IsClientConfig(JsonObject? client)
```


Plain JSON data with none of the reserved keys: what survives the environment and what the engine will not override.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `client` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceBindings_PinnedApp_"></a>
<a id="E2E_Mobile_DeviceBindings_PinnedApp_E2E_Mobile_MobileAppDeclaration_System_String_"></a>

### PinnedApp(MobileAppDeclaration, string?)


```csharp
public static string? PinnedApp(MobileAppDeclaration app, string? installedApp)
```


The app a slot's `app.open()` launches: the target's bundle id, else the app
the build `appPath` installed once the suite's `app.install()` (or a device provider) has.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [MobileAppDeclaration](/api/E2E.Mobile/MobileAppDeclaration/) |  |
| `installedApp` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceBindings_ReceiptVariable_"></a>
<a id="E2E_Mobile_DeviceBindings_ReceiptVariable_System_String_System_String_"></a>

### ReceiptVariable(string, string?)


```csharp
public static string ReceiptVariable(string targetName, string? hostId = null)
```


The environment variable the directory of a target's cleanup receipts travels to its workers in, named like `Variable`. .NET-only:
upstream's `MobileResource.receiptDir` travels beside the binding, and the port's resource is the binding, which tests compare whole.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `targetName` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `hostId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceBindings_Variable_"></a>
<a id="E2E_Mobile_DeviceBindings_Variable_System_String_System_String_"></a>

### Variable(string, string?)


```csharp
public static string Variable(string targetName, string? hostId = null)
```


The environment variable a target's bindings travel to the workers in: the name made environment-safe for
reading, plus a digest of the exact name so `ios-a` and `ios.a` never share a key. A `launch()` host's `hostId` joins the digest: a host opened inside a test inherits the run's environment, where the run's own bindings for a target of the same name already sit.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `targetName` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `hostId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
