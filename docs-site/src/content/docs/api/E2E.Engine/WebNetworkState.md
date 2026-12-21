---
title: "WebNetworkState"
description: "The network state context.setNetwork puts the browser in: online, or offline with requests that reach the network failing as with no connection (upstream's '..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebNetworkState"
  hidden: true
---

<a id="E2E_Engine_WebNetworkState"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public enum WebNetworkState
```


The network state `context.setNetwork` puts the browser in: online, or offline with requests that reach the network failing as with no connection (upstream's `'online' | 'offline'`).

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IBrowserSession.cs)

## Fields

<a id="E2E_Engine_WebNetworkState_Offline"></a>

### Offline


```csharp
Offline = 1
```


Offline: a request that reaches the network fails, and `navigator.onLine` is `false`.

**Value:** [WebNetworkState](./)

<a id="E2E_Engine_WebNetworkState_Online"></a>

### Online


```csharp
Online = 0
```


Online: every request reaches the network.

**Value:** [WebNetworkState](./)
