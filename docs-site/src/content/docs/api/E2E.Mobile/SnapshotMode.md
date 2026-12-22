---
title: "SnapshotMode"
description: "What an observation captures."
editUrl: false
prev: false
next: false
sidebar:
  label: "SnapshotMode"
  hidden: true
---

<a id="E2E_Mobile_SnapshotMode"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public enum SnapshotMode
```


What an observation captures.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileOptions.cs)

## Fields

<a id="E2E_Mobile_SnapshotMode_Full"></a>

### Full


```csharp
Full = 0
```


Includes static text, so judgments can read values.

**Value:** [SnapshotMode](./)

<a id="E2E_Mobile_SnapshotMode_Interactive"></a>

### Interactive


```csharp
Interactive = 1
```


Keeps only actionable nodes. Cheaper on screens with long lists.

**Value:** [SnapshotMode](./)
