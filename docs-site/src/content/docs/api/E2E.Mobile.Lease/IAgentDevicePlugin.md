---
title: "IAgentDevicePlugin"
description: "An agent-device provider plugin a lease's daemon loads (upstream's AgentDevicePlugin type, plugin.ts; the I prefix is C# casing)."
editUrl: false
prev: false
next: false
sidebar:
  label: "IAgentDevicePlugin"
  hidden: true
---

<a id="E2E_Mobile_Lease_IAgentDevicePlugin"></a>

Namespace: [E2E.Mobile.Lease](/api/E2E.Mobile.Lease/)


```csharp
public interface IAgentDevicePlugin
```


An agent-device provider plugin a lease's daemon loads (upstream's `AgentDevicePlugin` type, `plugin.ts`; the `I` prefix is C# casing).

**Derived:** [AgentDevicePlugin](/api/E2E.Mobile.Lease/AgentDevicePlugin/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Lease/AgentDevicePlugin.cs)

## Methods

<a id="E2E_Mobile_Lease_IAgentDevicePlugin_AssertVersion_"></a>
<a id="E2E_Mobile_Lease_IAgentDevicePlugin_AssertVersion_System_String_"></a>

### AssertVersion(string)


```csharp
void AssertVersion(string expected)
```


Throws unless the plugin's version is `expected`, the agent-device this package runs its daemons with.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Mobile_Lease_IAgentDevicePlugin_PrepareHomeAsync_"></a>
<a id="E2E_Mobile_Lease_IAgentDevicePlugin_PrepareHomeAsync_System_String_System_Threading_CancellationToken_"></a>

### PrepareHomeAsync(string, CancellationToken)


```csharp
Task PrepareHomeAsync(string home, CancellationToken cancellationToken)
```


Registers the plugin in a daemon's empty agent-device home, the layout `agent-device plugins add` writes.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `home` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
