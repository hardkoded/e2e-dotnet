---
title: "AgentToolFactory"
description: "Builds a project tool from the ServiceValues tests get, so the tool can call the config's services: upstream's ({ services }) => defineTool(...) entry of an..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentToolFactory"
  hidden: true
---

<a id="E2E_AgentToolFactory"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public delegate AgentTool AgentToolFactory(ServiceValues services)
```


Builds a project tool from the [ServiceValues](/api/E2E/ServiceValues/) tests get, so the tool can call the config's services: upstream's
`({ services }) => defineTool(...)` entry of an agent's `tools` (`AgentToolFactory`). It runs synchronously, possibly more than once,
and returns the tool; the tool's own execute function awaits the service. A throw, or a null return, is `INVALID_CONFIG`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `services` | [ServiceValues](/api/E2E/ServiceValues/) | The values of the config's services, the object tests get. |

**Returns:** [AgentTool](/api/E2E/AgentTool/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTool.cs)
