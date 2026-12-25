---
title: "DesktopMetadata"
description: "What context.Metadata names about a desktop target. Upstream's DesktopMetadata (desktop/fixtures.ts). Each read asks the running driver, and fails with INVAL..."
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
public sealed class DesktopMetadata
```


What `context.Metadata` names about a desktop target. Upstream's `DesktopMetadata` (`desktop/fixtures.ts`). Each read asks the
running driver, and fails with `INVALID_STATE` once the context has closed.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopContext.cs)

## Properties

<a id="E2E_Desktop_DesktopMetadata_DriverVersion_"></a>
<a id="E2E_Desktop_DesktopMetadata_DriverVersion"></a>

### DriverVersion


```csharp
public string DriverVersion { get; }
```


The version of the package the native driver came from.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
