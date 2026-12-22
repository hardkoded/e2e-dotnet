---
title: "AgentDevicePlugin"
description: "The plugin an integration depends on (upstream's agentDevicePlugin(entry)), as a package name the pinned agent-device is given: Pinned is the plugin's versio..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDevicePlugin"
  hidden: true
---

<a id="E2E_Mobile_Lease_AgentDevicePlugin"></a>

Namespace: [E2E.Mobile.Lease](/api/E2E.Mobile.Lease/)


```csharp
public sealed class AgentDevicePlugin : IAgentDevicePlugin
```


The plugin an integration depends on (upstream's `agentDevicePlugin(entry)`), as a package name the pinned agent-device is
given: [Pinned](/api/E2E.Mobile/AgentDeviceVersion/#E2E_Mobile_AgentDeviceVersion_Pinned) is the plugin's version too.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IAgentDevicePlugin](/api/E2E.Mobile.Lease/IAgentDevicePlugin/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Lease/AgentDevicePlugin.cs)

## Constructors

<a id="E2E_Mobile_Lease_AgentDevicePlugin__ctor_"></a>
<a id="E2E_Mobile_Lease_AgentDevicePlugin__ctor_System_String_"></a>

### AgentDevicePlugin(string)


```csharp
public AgentDevicePlugin(string name)
```


The plugin whose npm package is `name`: `@agent-device/revyl` (upstream's `agentDevicePlugin(entry)`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Methods

<a id="E2E_Mobile_Lease_AgentDevicePlugin_AssertVersion_"></a>
<a id="E2E_Mobile_Lease_AgentDevicePlugin_AssertVersion_System_String_"></a>

### AssertVersion(string)


```csharp
public void AssertVersion(string expected)
```


Throws unless `expected`, the agent-device this package runs its daemons with, is the version of the plugin it
installs (upstream's `assertVersion`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Mobile_Lease_AgentDevicePlugin_PrepareHomeAsync_"></a>
<a id="E2E_Mobile_Lease_AgentDevicePlugin_PrepareHomeAsync_System_String_System_Threading_CancellationToken_"></a>

### PrepareHomeAsync(string, CancellationToken)


```csharp
public Task PrepareHomeAsync(string home, CancellationToken cancellationToken)
```


Registers the plugin in a daemon's empty agent-device home, the layout `agent-device plugins add` writes (upstream's
`prepareHome`). Upstream links the package its integration installed; this port installs the pinned release from the npm
registry once per process, into a cache home, and copies that installed layout into each lease's home.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `home` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
