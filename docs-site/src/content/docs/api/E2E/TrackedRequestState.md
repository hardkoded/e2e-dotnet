---
title: "TrackedRequestState"
description: "Lifecycle state of a TrackedRequest at the moment the snapshot was read."
editUrl: false
prev: false
next: false
sidebar:
  label: "TrackedRequestState"
  hidden: true
---

<a id="E2E_TrackedRequestState"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum TrackedRequestState
```


Lifecycle state of a [TrackedRequest](/api/E2E/TrackedRequest/) at the moment the snapshot was read.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/RequestTracker.cs)

## Fields

<a id="E2E_TrackedRequestState_Failed"></a>

### Failed


```csharp
Failed = 2
```


The request failed before a response arrived.

**Value:** [TrackedRequestState](./)

<a id="E2E_TrackedRequestState_Pending"></a>

### Pending


```csharp
Pending = 0
```


No response or failure yet.

**Value:** [TrackedRequestState](./)

<a id="E2E_TrackedRequestState_Responded"></a>

### Responded


```csharp
Responded = 1
```


The response headers arrived.

**Value:** [TrackedRequestState](./)
