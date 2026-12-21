---
title: "CheckedLaunchOptions"
description: "What app.open() was given, checked. Upstream's return shape of checkLaunchOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "CheckedLaunchOptions"
  hidden: true
---

<a id="E2E_Electron_CheckedLaunchOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record CheckedLaunchOptions : IEquatable<CheckedLaunchOptions>
```


What `app.open()` was given, checked. Upstream's return shape of `checkLaunchOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CheckedLaunchOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronOptions.cs)

## Constructors

<a id="E2E_Electron_CheckedLaunchOptions__ctor_"></a>
<a id="E2E_Electron_CheckedLaunchOptions__ctor_System_Boolean_E2E_Electron_LaunchExtra_"></a>

### CheckedLaunchOptions(bool, LaunchExtra?)


```csharp
public CheckedLaunchOptions(bool Restart, LaunchExtra? Extra = null)
```


What `app.open()` was given, checked. Upstream's return shape of `checkLaunchOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Restart` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the app is launched again when it runs. |
| `Extra` | [LaunchExtra](/api/E2E.Electron/LaunchExtra/) | The arguments, variables, and directory of the test's own, or null when it gave none. |

## Properties

<a id="E2E_Electron_CheckedLaunchOptions_Extra_"></a>
<a id="E2E_Electron_CheckedLaunchOptions_Extra"></a>

### Extra


```csharp
public LaunchExtra? Extra { get; init; }
```


The arguments, variables, and directory of the test's own, or null when it gave none.

**Value:** [LaunchExtra](/api/E2E.Electron/LaunchExtra/)

<a id="E2E_Electron_CheckedLaunchOptions_Restart_"></a>
<a id="E2E_Electron_CheckedLaunchOptions_Restart"></a>

### Restart


```csharp
public bool Restart { get; init; }
```


Whether the app is launched again when it runs.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
