---
title: "MobileFixtures"
description: "What a context on a MobileEngineAdapter holds beside App: its Context (the app on the device, with the device's members flat on it), its Screen, and the app'..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileFixtures"
  hidden: true
---

<a id="E2E_Mobile_MobileFixtures"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class MobileFixtures
```


What a context on a [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/) holds beside `App`: its [Context](#E2E_Mobile_MobileFixtures_Context) (the app on the device, with the device's
members flat on it), its [Screen](#E2E_Mobile_MobileFixtures_Screen), and the app's builds as [App](#E2E_Mobile_MobileFixtures_App). Read it from `context.Members<MobileFixtures>()`
after a typed `LaunchAsync<T>`. Upstream's
`MobileFixtures` (`mobile/fixtures.ts`); the deprecated `device` alias is not exposed, since `Device` is internal here and
[MobileContext](/api/E2E.Mobile/MobileContext/) carries the device's own members.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileFixtures.cs)

## Properties

<a id="E2E_Mobile_MobileFixtures_App_"></a>
<a id="E2E_Mobile_MobileFixtures_App"></a>

### App


```csharp
public MobileApp App { get; }
```


The app of the device: its `InstallAsync`, `UninstallAsync`, and `IsInstalledAsync`, read through `app.Members<MobileApp>()`.

**Value:** [MobileApp](/api/E2E.Mobile/MobileApp/)

<a id="E2E_Mobile_MobileFixtures_Context_"></a>
<a id="E2E_Mobile_MobileFixtures_Context"></a>

### Context


```csharp
public MobileContext Context { get; }
```


The app on the device, with the device management flat on it: `Context.SetLocaleAsync(...)`.

**Value:** [MobileContext](/api/E2E.Mobile/MobileContext/)

<a id="E2E_Mobile_MobileFixtures_Screen_"></a>
<a id="E2E_Mobile_MobileFixtures_Screen"></a>

### Screen


```csharp
public Screen Screen { get; }
```


The app's one screen: the same object as the context's `Screen`.

**Value:** [Screen](/api/E2E/Screen/)
