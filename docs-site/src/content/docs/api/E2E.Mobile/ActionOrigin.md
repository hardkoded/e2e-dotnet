---
title: "ActionOrigin"
description: "Who acts through a MobileSurface. Replaced by the OperationContext every action carries."
editUrl: false
prev: false
next: false
sidebar:
  label: "ActionOrigin"
  hidden: true
---

<a id="E2E_Mobile_ActionOrigin"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
[Obsolete("Every action now carries an OperationContext; the session no longer has an origin of its own. Removed in the next release.")]
public enum ActionOrigin
```


Who acts through a `MobileSurface`. Replaced by the [OperationContext](/api/E2E.Engine/OperationContext/) every action carries.

:::caution[Obsolete]
This API is obsolete.
:::

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileSurface.Screen.cs)

## Fields

<a id="E2E_Mobile_ActionOrigin_Agent"></a>

### Agent


```csharp
Agent = 1
```


The agent.

**Value:** [ActionOrigin](./)

<a id="E2E_Mobile_ActionOrigin_Test"></a>

### Test


```csharp
Test = 0
```


A test's own step.

**Value:** [ActionOrigin](./)
