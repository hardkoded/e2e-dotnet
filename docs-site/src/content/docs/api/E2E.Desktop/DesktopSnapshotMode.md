---
title: "DesktopSnapshotMode"
description: "What an observation captures. .NET-only enum for upstream's 'full' | 'interactive' string union."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopSnapshotMode"
  hidden: true
---

<a id="E2E_Desktop_DesktopSnapshotMode"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public enum DesktopSnapshotMode
```


What an observation captures. .NET-only enum for upstream's `'full' | 'interactive'` string union.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopOptions.cs)

## Fields

<a id="E2E_Desktop_DesktopSnapshotMode_Full"></a>

### Full


```csharp
Full = 0
```


Includes static text, so judgments can read labels.

**Value:** [DesktopSnapshotMode](./)

<a id="E2E_Desktop_DesktopSnapshotMode_Interactive"></a>

### Interactive


```csharp
Interactive = 1
```


Keeps only the controls and the nodes that hold them. Locators read the whole window either way.

**Value:** [DesktopSnapshotMode](./)
