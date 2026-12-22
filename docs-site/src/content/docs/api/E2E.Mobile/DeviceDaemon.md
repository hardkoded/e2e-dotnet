---
title: "DeviceDaemon"
description: "An agent-device daemon other than the local one."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceDaemon"
  hidden: true
---

<a id="E2E_Mobile_DeviceDaemon"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record DeviceDaemon : IEquatable<DeviceDaemon>
```


An agent-device daemon other than the local one.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DeviceDaemon&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceBindings.cs)

## Constructors

<a id="E2E_Mobile_DeviceDaemon__ctor_"></a>
<a id="E2E_Mobile_DeviceDaemon__ctor_System_String_System_String_"></a>

### DeviceDaemon(string, string?)


```csharp
public DeviceDaemon(string BaseUrl, string? AuthToken = null)
```


An agent-device daemon other than the local one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `BaseUrl` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Base URL answering agent-device's `GET /health` and `POST /rpc`. |
| `AuthToken` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Bearer token the daemon expects, when it wants one. |

## Properties

<a id="E2E_Mobile_DeviceDaemon_AuthToken_"></a>
<a id="E2E_Mobile_DeviceDaemon_AuthToken"></a>

### AuthToken


```csharp
public string? AuthToken { get; init; }
```


Bearer token the daemon expects, when it wants one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceDaemon_BaseUrl_"></a>
<a id="E2E_Mobile_DeviceDaemon_BaseUrl"></a>

### BaseUrl


```csharp
public string BaseUrl { get; init; }
```


Base URL answering agent-device's `GET /health` and `POST /rpc`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
