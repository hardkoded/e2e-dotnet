---
title: "Paths"
description: "Upstream's internal/paths.ts. PortableAppPath is what an engine names an app by."
editUrl: false
prev: false
next: false
sidebar:
  label: "Paths"
  hidden: true
---

<a id="E2E_Internal_Paths"></a>

Namespace: [E2E.Internal](/api/E2E.Internal/)


```csharp
public static class Paths
```


Upstream's `internal/paths.ts`. `PortableAppPath` is what an engine names an app by.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Internal/Paths.cs)

## Methods

<a id="E2E_Internal_Paths_PortableAppPath_"></a>
<a id="E2E_Internal_Paths_PortableAppPath_System_String_System_String_"></a>

### PortableAppPath(string, string?)


```csharp
public static string PortableAppPath(string appPath, string? projectRoot)
```


Normalizes a declared build path for the app's identity (upstream's `portableAppPath`). A path inside the project, relative or
absolute, becomes relative to `projectRoot`, so checkouts in different directories agree. A path outside the project
stays as declared. Symbolic links count only when the path is outside as written. Without a project root the path is only normalized.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `appPath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
