---
title: "DesktopMetadata"
description: "What Metadata names about a desktop target. Upstream's DesktopMetadata (desktop/desktop.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopMetadata"
  hidden: true
---

<a id="E2E_Desktop_DesktopMetadata"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record DesktopMetadata : IEquatable<DesktopMetadata>
```


What [Metadata](/api/E2E.Desktop/DesktopContext/#E2E_Desktop_DesktopContext_Metadata) names about a desktop target. Upstream's `DesktopMetadata` (`desktop/desktop.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DesktopMetadata&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopContext.cs)

## Constructors

<a id="E2E_Desktop_DesktopMetadata__ctor_"></a>
<a id="E2E_Desktop_DesktopMetadata__ctor_System_String_"></a>

### DesktopMetadata(string)


```csharp
public DesktopMetadata(string DriverVersion)
```


What [Metadata](/api/E2E.Desktop/DesktopContext/#E2E_Desktop_DesktopContext_Metadata) names about a desktop target. Upstream's `DesktopMetadata` (`desktop/desktop.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `DriverVersion` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The version of the package the native driver came from. |

## Properties

<a id="E2E_Desktop_DesktopMetadata_DriverVersion_"></a>
<a id="E2E_Desktop_DesktopMetadata_DriverVersion"></a>

### DriverVersion


```csharp
public string DriverVersion { get; init; }
```


The version of the package the native driver came from.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
