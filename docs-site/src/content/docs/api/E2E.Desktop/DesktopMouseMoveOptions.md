---
title: "DesktopMouseMoveOptions"
description: "Options for MoveAsync. Upstream's DesktopMouseMoveOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopMouseMoveOptions"
  hidden: true
---

<a id="E2E_Desktop_DesktopMouseMoveOptions"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopMouseMoveOptions : ActionOptions
```


Options for `MoveAsync`. Upstream's `DesktopMouseMoveOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ActionOptions](/api/E2E/ActionOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopContext.cs)

## Properties

<a id="E2E_Desktop_DesktopMouseMoveOptions_Steps_"></a>
<a id="E2E_Desktop_DesktopMouseMoveOptions_Steps"></a>

### Steps


```csharp
public int? Steps { get; init; }
```


Number of pointer events along the path from the previous `MoveAsync` position to the new one, from 1 to 1000. The first move in a
session, or one after another physical pointer action, jumps directly there in a single event, so the cursor never sweeps across other
apps. Null is one when no button is held, and interpolated steps along the path while dragging.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)
