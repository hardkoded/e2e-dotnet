---
title: "ICancellableDeviceClient"
description: "Marks a client that sequences its own steps and stops them when its token is cancelled (a DevFlow boot reads the agent's status, then claims the lease). The..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ICancellableDeviceClient"
  hidden: true
---

<a id="E2E_Mobile_ICancellableDeviceClient"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public interface ICancellableDeviceClient : IDeviceClient
```


Marks a client that sequences its own steps and stops them when its token is cancelled (a DevFlow boot reads the agent's status, then
claims the lease). The session does not detach such a client from the caller's cancellation, so a cancel cannot be followed by a step
that outlives the cleanup. Only a client of a daemon that keeps running a command after the request ends is detached.
.NET-only: upstream's client takes no token.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/IDeviceClient.cs)
