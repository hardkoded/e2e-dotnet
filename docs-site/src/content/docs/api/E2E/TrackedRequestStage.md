---
title: "TrackedRequestStage"
description: "When WaitForAsync resolves."
editUrl: false
prev: false
next: false
sidebar:
  label: "TrackedRequestStage"
  hidden: true
---

<a id="E2E_TrackedRequestStage"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum TrackedRequestStage
```


When `WaitForAsync` resolves.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/RequestTracker.cs)

## Fields

<a id="E2E_TrackedRequestStage_Request"></a>

### Request


```csharp
Request = 1
```


As soon as the page sends the request, before any response arrives.

**Value:** [TrackedRequestStage](./)

<a id="E2E_TrackedRequestStage_Settled"></a>

### Settled


```csharp
Settled = 0
```


Once a response arrives or the request fails. The default.

**Value:** [TrackedRequestStage](./)
