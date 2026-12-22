---
title: "E2E.Mobile.Lease"
description: "Public types in the `E2E.Mobile.Lease` namespace."
editUrl: false
sidebar:
  label: "E2E.Mobile.Lease"
---

[API reference](/api/)

Public types in the `E2E.Mobile.Lease` namespace.

## Classes

| Type | Summary |
| --- | --- |
| [AgentDeviceLeaseOptions](/api/E2E.Mobile.Lease/AgentDeviceLeaseOptions/) | One service agent-device leases devices from. |
| [AgentDeviceLeaseRequest](/api/E2E.Mobile.Lease/AgentDeviceLeaseRequest/) | What one AcquireAsync allocates. |
| [AgentDeviceLeases](/api/E2E.Mobile.Lease/AgentDeviceLeases/) | Leases from one service for a IDeviceProvider (upstream's agentDeviceLeases(), @e2e-dev/mobile/lease): one isolated agent-device daemon per lease, allocated with retainOnClose so closing the engine session keeps it, renewed while held, and ended via RPC on release before stopping the daemon (falling back to daemon stop). The daemon the provider starts is the pinned release. |
| [AgentDevicePlugin](/api/E2E.Mobile.Lease/AgentDevicePlugin/) | The plugin an integration depends on (upstream's agentDevicePlugin(entry)), as a package name the pinned agent-device is given: Pinned is the plugin's version too. |
| [LeaseSelectors](/api/E2E.Mobile.Lease/LeaseSelectors/) | The device a lease asks the service for, and the provider capabilities its session starts with (upstream's LeaseSelectors, a pick of the client configuration's keys). |

## Interfaces

| Type | Summary |
| --- | --- |
| [IAgentDeviceLeases](/api/E2E.Mobile.Lease/IAgentDeviceLeases/) | AcquireAsync and ReleaseAsync of a IDeviceProvider backed by agent-device leases (upstream's AgentDeviceLeases type; the I prefix is C# casing). |
| [IAgentDevicePlugin](/api/E2E.Mobile.Lease/IAgentDevicePlugin/) | An agent-device provider plugin a lease's daemon loads (upstream's AgentDevicePlugin type, plugin.ts; the I prefix is C# casing). |
