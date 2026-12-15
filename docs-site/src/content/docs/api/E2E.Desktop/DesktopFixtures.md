---
title: "DesktopFixtures"
description: "What a context on a DesktopEngineAdapter holds beside Screen and App: nothing of its own, since the app's members are flat on DesktopContext. Read it from co..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopFixtures"
  hidden: true
---

<a id="E2E_Desktop_DesktopFixtures"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopFixtures
```


What a context on a [DesktopEngineAdapter](/api/E2E.Desktop/DesktopEngineAdapter/) holds beside `Screen` and `App`: nothing of its own, since the app's members are flat on [DesktopContext](/api/E2E.Desktop/DesktopContext/). Read it from
`context.Members<DesktopFixtures>()` after a typed `LaunchAsync&lt;T&gt;`. Upstream's
`DesktopFixtures` (`fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/Desktop.cs)
