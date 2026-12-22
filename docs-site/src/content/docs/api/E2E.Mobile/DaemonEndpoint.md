---
title: "DaemonEndpoint"
description: "Where one agent-device daemon answers: its base URL and the bearer token it expects, when it wants one. A daemon whose metadata advertises agent-device's soc..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DaemonEndpoint"
  hidden: true
---

<a id="E2E_Mobile_DaemonEndpoint"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record DaemonEndpoint : IEquatable<DaemonEndpoint>
```


Where one agent-device daemon answers: its base URL and the bearer token it expects, when it wants one. A daemon
whose metadata advertises agent-device's socket transport ([SocketPort](#E2E_Mobile_DaemonEndpoint_SocketPort)) answers newline-delimited JSON
on the TCP loopback port instead of HTTP; [BaseUrl](#E2E_Mobile_DaemonEndpoint_BaseUrl) still names its loopback origin.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DaemonEndpoint&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceRpcClient.cs)

## Constructors

<a id="E2E_Mobile_DaemonEndpoint__ctor_"></a>
<a id="E2E_Mobile_DaemonEndpoint__ctor_System_Uri_System_String_"></a>

### DaemonEndpoint(Uri, string?)


```csharp
public DaemonEndpoint(Uri BaseUrl, string? Token)
```


Where one agent-device daemon answers: its base URL and the bearer token it expects, when it wants one. A daemon
whose metadata advertises agent-device's socket transport ([SocketPort](#E2E_Mobile_DaemonEndpoint_SocketPort)) answers newline-delimited JSON
on the TCP loopback port instead of HTTP; [BaseUrl](#E2E_Mobile_DaemonEndpoint_BaseUrl) still names its loopback origin.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `BaseUrl` | [Uri](https://learn.microsoft.com/dotnet/api/system.uri) |  |
| `Token` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Mobile_DaemonEndpoint_BaseUrl_"></a>
<a id="E2E_Mobile_DaemonEndpoint_BaseUrl"></a>

### BaseUrl


```csharp
public Uri BaseUrl { get; init; }
```


**Value:** [Uri](https://learn.microsoft.com/dotnet/api/system.uri)

<a id="E2E_Mobile_DaemonEndpoint_Capabilities_"></a>
<a id="E2E_Mobile_DaemonEndpoint_Capabilities"></a>

### Capabilities


```csharp
public IReadOnlyList<string>? Capabilities { get; init; }
```


The capabilities the daemon's `daemon.json` declared, when the endpoint was read from one.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_DaemonEndpoint_SocketPort_"></a>
<a id="E2E_Mobile_DaemonEndpoint_SocketPort"></a>

### SocketPort


```csharp
public int? SocketPort { get; init; }
```


The TCP loopback port of the daemon's socket transport, when that is how it answers; null for HTTP.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_DaemonEndpoint_Token_"></a>
<a id="E2E_Mobile_DaemonEndpoint_Token"></a>

### Token


```csharp
public string? Token { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
