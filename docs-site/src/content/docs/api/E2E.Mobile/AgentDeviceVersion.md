---
title: "AgentDeviceVersion"
description: "The agent-device this package pins exactly: the version every client speaks."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceVersion"
  hidden: true
---

<a id="E2E_Mobile_AgentDeviceVersion"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class AgentDeviceVersion
```


The agent-device this package pins exactly: the version every client speaks.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceVersion.cs)

## Fields

<a id="E2E_Mobile_AgentDeviceVersion_MinimumNode"></a>

### MinimumNode


```csharp
public static readonly Version MinimumNode
```


The oldest Node the agent-device daemon runs on.

**Value:** [Version](https://learn.microsoft.com/dotnet/api/system.version)

<a id="E2E_Mobile_AgentDeviceVersion_Pinned"></a>

### Pinned


```csharp
public const string Pinned = "0.22.6"
```


The agent-device release this client runs against. The wire format was read from 0.21.22 and rechecked in part on 0.21.25 and 0.21.29; 0.22.6 was read from its code and its daemon was started on Linux (see COMPATIBILITY.md).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_AgentDeviceVersion_RpcProtocol"></a>

### RpcProtocol


```csharp
public const int RpcProtocol = 3
```


The daemon's JSON-RPC protocol version the client speaks, as `GET /health` reports it.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
