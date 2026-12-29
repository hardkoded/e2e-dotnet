---
title: "DeviceBindings"
description: "The device bindings of the mobile pool: the names a binding's device is known by, and the client configuration a binding may carry. Upstream's bindings.ts he..."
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


The device bindings of the mobile pool: the names a binding's device is known by, and the client configuration a binding may carry.
Upstream's `bindings.ts` helpers and types.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceBindings.cs)

## Methods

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

<a id="E2E_Mobile_DeviceBindings_IsClientConfig_"></a>
<a id="E2E_Mobile_DeviceBindings_IsClientConfig_System_Text_Json_Nodes_JsonObject_"></a>

### IsClientConfig(JsonObject?)


```csharp
public static bool IsClientConfig(JsonObject? client)
```


Plain JSON data with none of the reserved keys: what is safe to send to a client and what the engine will not override.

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
