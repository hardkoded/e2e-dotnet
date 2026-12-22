---
title: "InstalledApp"
description: "What an install put on the device, as agent-device identified it."
editUrl: false
prev: false
next: false
sidebar:
  label: "InstalledApp"
  hidden: true
---

<a id="E2E_Mobile_InstalledApp"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record InstalledApp : IEquatable<InstalledApp>
```


What an install put on the device, as agent-device identified it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;InstalledApp&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileSurface.Apps.cs)

## Constructors

<a id="E2E_Mobile_InstalledApp__ctor_"></a>
<a id="E2E_Mobile_InstalledApp__ctor_System_String_System_String_"></a>

### InstalledApp(string, string?)


```csharp
public InstalledApp(string App, string? BundleId = null)
```


What an install put on the device, as agent-device identified it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `App` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The bundle id or package to open the app by. |
| `BundleId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The identity agent-device reported, when it reported one. |

## Properties

<a id="E2E_Mobile_InstalledApp_App_"></a>
<a id="E2E_Mobile_InstalledApp_App"></a>

### App


```csharp
public string App { get; init; }
```


The bundle id or package to open the app by.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_InstalledApp_BundleId_"></a>
<a id="E2E_Mobile_InstalledApp_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


The identity agent-device reported, when it reported one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
