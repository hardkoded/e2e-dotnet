---
title: "DesktopFixtures"
description: "What a session on a DesktopEngineAdapter holds beside Screen and App: the Desktop fixture. Read it from Fixtures on a host launched through LaunchAsync<T>. U..."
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


What a session on a [DesktopEngineAdapter](/api/E2E.Desktop/DesktopEngineAdapter/) holds beside `Screen` and `App`: the [Desktop](#E2E_Desktop_DesktopFixtures_Desktop) fixture. Read it from
`Fixtures` on a host launched through `LaunchAsync&lt;T&gt;`. Upstream's
`DesktopFixtures` (`fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/Desktop.cs)

## Properties

<a id="E2E_Desktop_DesktopFixtures_Desktop_"></a>
<a id="E2E_Desktop_DesktopFixtures_Desktop"></a>

### Desktop


```csharp
public Desktop Desktop { get; }
```


What a test asks of the desktop itself: its windows, a key into the app, quitting it.

**Value:** [Desktop](/api/E2E.Desktop/Desktop/)
