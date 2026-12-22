---
title: "DeviceCommands"
description: "The translation of a client call (namespace.method with its options object) into the command, positionals, and flags the daemon takes on agent_device.command..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceCommands"
  hidden: true
---

<a id="E2E_Mobile_DeviceCommands"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class DeviceCommands
```


The translation of a client call (`namespace.method` with its options object) into the command, positionals,
and flags the daemon takes on `agent_device.command`. Upstream's client does it in minified writers that read
each command's input. The commands here are the ones the port calls so far; a method not listed is refused until
the code that calls it lands. The flag names are the daemon's own: the ones its CLI accepts.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceCommands.cs)

## Methods

<a id="E2E_Mobile_DeviceCommands_IsLease_"></a>
<a id="E2E_Mobile_DeviceCommands_IsLease_System_String_"></a>

### IsLease(string)


```csharp
public static bool IsLease(string command)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `command` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceCommands_LeaseParameters_"></a>
<a id="E2E_Mobile_DeviceCommands_LeaseParameters_E2E_Mobile_DeviceCommand_System_Text_Json_Nodes_JsonObject_System_String_"></a>

### LeaseParameters(DeviceCommand, JsonObject, string)


```csharp
public static JsonObject LeaseParameters(DeviceCommand command, JsonObject settings, string session)
```


The params of a lease request, as the client's lease writer sends them. Each field is the call's option, else the
client configuration's: `tenant` is `tenantId` on the wire and `leaseBackend` is `backend`.
Allocate carries the lease's life (`ttlMs`, `retainOnClose`) and its backend, heartbeat and release the
lease id, heartbeat also `ttlMs`. Each names the client's `session`, which agent-device
requires of a provider lease.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `command` | [DeviceCommand](/api/E2E.Mobile/DeviceCommand/) |  |
| `settings` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) |  |
| `session` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

<a id="E2E_Mobile_DeviceCommands_Translate_"></a>
<a id="E2E_Mobile_DeviceCommands_Translate_System_String_System_Text_Json_Nodes_JsonObject_"></a>

### Translate(string, JsonObject?)


```csharp
public static DeviceCommand Translate(string method, JsonObject? options)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `method` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) |  |

**Returns:** [DeviceCommand](/api/E2E.Mobile/DeviceCommand/)
