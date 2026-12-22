---
title: "AppOpenOptions"
description: "What OpenAsync opens the app with (upstream's AppOpenOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppOpenOptions"
  hidden: true
---

<a id="E2E_AppOpenOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public record AppOpenOptions : IEquatable<AppOpenOptions>
```


What `OpenAsync` opens the app with (upstream's `AppOpenOptions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AppOpenOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [ElectronAppOpenOptions](/api/E2E.Electron/ElectronAppOpenOptions/), [MobileAppOpenOptions](/api/E2E.Mobile/MobileAppOpenOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/AppOpenOptions.cs)

## Properties

<a id="E2E_AppOpenOptions_Restart_"></a>
<a id="E2E_AppOpenOptions_Restart"></a>

### Restart


```csharp
public bool Restart { get; init; }
```


Opens the app again even when it runs, keeping cookies and storage (upstream's `restart`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_AppOpenOptions_Timeout_"></a>
<a id="E2E_AppOpenOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


Deadline of the open; defaults to the lifecycle timeout (upstream's `timeout`). Zero is no limit of the open's own.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
