---
title: "AgentDeviceRpcClient"
description: "The client for an agent-device daemon over HTTP JSON-RPC 2.0: POST /rpc with method agent_device.command and params { session, command, positionals, flags, m..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceRpcClient"
  hidden: true
---

<a id="E2E_Mobile_AgentDeviceRpcClient"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class AgentDeviceRpcClient : IDeviceClient
```


The client for an agent-device daemon over HTTP JSON-RPC 2.0: `POST /rpc` with method
`agent_device.command` and params `{ session, command, positionals, flags, meta }`, answered by
`{ ok, data }` or by a JSON-RPC error whose `data` carries the daemon's code, hint, and details.
The protocol is not a documented public one: it was read from agent-device's code and checked against a running
0.21.22 daemon (`GET /health`, `devices`, `boot`, `close`, `session_list`, `prepare`,
`snapshot`). It can change between versions, so [Pinned](/api/E2E.Mobile/AgentDeviceVersion/#E2E_Mobile_AgentDeviceVersion_Pinned) is exact.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IDeviceClient](/api/E2E.Mobile/IDeviceClient/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceRpcClient.cs)

## Constructors

<a id="E2E_Mobile_AgentDeviceRpcClient__ctor_"></a>
<a id="E2E_Mobile_AgentDeviceRpcClient__ctor_System_String_System_Text_Json_Nodes_JsonObject_System_Func_System_Threading_CancellationToken_System_Threading_Tasks_Task_E2E_Mobile_DaemonEndpoint___System_Net_Http_HttpClient_"></a>

### `AgentDeviceRpcClient(string, JsonObject?, Func<CancellationToken, Task<DaemonEndpoint>>, HttpClient)`


```csharp
public AgentDeviceRpcClient(string session, JsonObject? settings, Func<CancellationToken, Task<DaemonEndpoint>> endpoint, HttpClient http)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The agent-device session every command runs under. |
| `settings` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) | The client configuration of a lease ([Client](/api/E2E.Mobile/DeviceConnection/#E2E_Mobile_DeviceConnection_Client)): flags every command carries. |
| `endpoint` | [Func&lt;CancellationToken, Task&lt;DaemonEndpoint&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) | Resolves the daemon, once, on the first call: a local daemon may need starting. |
| `http` | [HttpClient](https://learn.microsoft.com/dotnet/api/system.net.http.httpclient) | The transport. Its timeout must be infinite: the daemon and the caller's token bound each command. |

## Methods

<a id="E2E_Mobile_AgentDeviceRpcClient_CallAsync_"></a>
<a id="E2E_Mobile_AgentDeviceRpcClient_CallAsync_System_String_System_Text_Json_Nodes_JsonObject_System_Threading_CancellationToken_"></a>

### CallAsync(string, JsonObject?, CancellationToken)


```csharp
public Task<JsonNode?> CallAsync(string method, JsonObject? options, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `method` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;JsonNode&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
