---
title: "InstallAppOptions"
description: "How InstallAppAsync puts a build on the device."
editUrl: false
prev: false
next: false
sidebar:
  label: "InstallAppOptions"
  hidden: true
---

<a id="E2E_Mobile_InstallAppOptions"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record InstallAppOptions : IEquatable<InstallAppOptions>
```


How `InstallAppAsync` puts a build on the device.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;InstallAppOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileSurface.Apps.cs)

## Properties

<a id="E2E_Mobile_InstallAppOptions_App_"></a>
<a id="E2E_Mobile_InstallAppOptions_App"></a>

### App


```csharp
public string? App { get; init; }
```


Bundle id or package of the build. [Reinstall](#E2E_Mobile_InstallAppOptions_Reinstall) needs one: agent-device removes that app before
installing. Defaults to the pinned app.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_InstallAppOptions_Reinstall_"></a>
<a id="E2E_Mobile_InstallAppOptions_Reinstall"></a>

### Reinstall


```csharp
public bool Reinstall { get; init; }
```


Remove the installed app first so the build starts with no data.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
