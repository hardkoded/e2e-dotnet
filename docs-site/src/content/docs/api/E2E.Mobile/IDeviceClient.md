---
title: "IDeviceClient"
description: "The agent-device client the engine drives one session through: the seam unit tests script. A call is named as upstream's client names it, namespace.method (d..."
editUrl: false
prev: false
next: false
sidebar:
  label: "IDeviceClient"
  hidden: true
---

<a id="E2E_Mobile_IDeviceClient"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public interface IDeviceClient
```


The agent-device client the engine drives one session through: the seam unit tests script. A call is named
as upstream's client names it, `namespace.method` (`devices.boot`, `apps.open`,
`capture.snapshot`), and takes the options object that method takes there. It answers with the
`data` the daemon returned, or throws [AgentDeviceError](/api/E2E.Mobile/AgentDeviceError/) when the daemon refused.

**Derived:** [AgentDeviceRpcClient](/api/E2E.Mobile/AgentDeviceRpcClient/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/IDeviceClient.cs)

## Methods

<a id="E2E_Mobile_IDeviceClient_CallAsync_"></a>
<a id="E2E_Mobile_IDeviceClient_CallAsync_System_String_System_Text_Json_Nodes_JsonObject_System_Threading_CancellationToken_"></a>

### CallAsync(string, JsonObject?, CancellationToken)


```csharp
Task<JsonNode?> CallAsync(string method, JsonObject? options, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `method` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;JsonNode&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
