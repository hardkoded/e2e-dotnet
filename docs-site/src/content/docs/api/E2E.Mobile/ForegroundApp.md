---
title: "ForegroundApp"
description: "The app the session is on."
editUrl: false
prev: false
next: false
sidebar:
  label: "ForegroundApp"
  hidden: true
---

<a id="E2E_Mobile_ForegroundApp"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record ForegroundApp : IEquatable<ForegroundApp>
```


The app the session is on.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ForegroundApp&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Device.cs)

## Constructors

<a id="E2E_Mobile_ForegroundApp__ctor_"></a>
<a id="E2E_Mobile_ForegroundApp__ctor_System_String_System_String_"></a>

### ForegroundApp(string, string?)


```csharp
public ForegroundApp(string Name, string? BundleId = null)
```


The app the session is on.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Name` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The app's name, or its package on Android. |
| `BundleId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The bundle id or package, when the device reported one. |

## Properties

<a id="E2E_Mobile_ForegroundApp_BundleId_"></a>
<a id="E2E_Mobile_ForegroundApp_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


The bundle id or package, when the device reported one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_ForegroundApp_Name_"></a>
<a id="E2E_Mobile_ForegroundApp_Name"></a>

### Name


```csharp
public string Name { get; init; }
```


The app's name, or its package on Android.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
