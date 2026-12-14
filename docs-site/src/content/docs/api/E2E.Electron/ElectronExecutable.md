---
title: "ElectronExecutable"
description: "Which executable a launch starts: the one electron({ executablePath }) names, else the Electron binary of the electron package installed in the project. Port..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronExecutable"
  hidden: true
---

<a id="E2E_Electron_ElectronExecutable"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public static class ElectronExecutable
```


Which executable a launch starts: the one `electron({ executablePath })` names, else the Electron binary of the `electron`
package installed in the project. Port of upstream's `executable.ts`. .NET-only holder name: C# has no free functions.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

## Methods

<a id="E2E_Electron_ElectronExecutable_AppPathProblem_"></a>
<a id="E2E_Electron_ElectronExecutable_AppPathProblem_System_String_System_String_"></a>

### AppPathProblem(string, string)


```csharp
public static string? AppPathProblem(string projectRoot, string appPath)
```


Why `app.appPath` names no app Electron can start, or null when it does: a main script, or a directory whose `package.json`
names an existing `main` (else Electron runs its `index.js`). Upstream's `appPathProblem`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `appPath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronExecutable_DescribeExecutable_"></a>
<a id="E2E_Electron_ElectronExecutable_DescribeExecutable_System_String_System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_String_"></a>

### `DescribeExecutable(string, string?, IReadOnlyDictionary<string, string?>, string?)`


```csharp
public static ExecutableDescription DescribeExecutable(string projectRoot, string? executablePath, IReadOnlyDictionary<string, string?> env, string? platform = null)
```


For `e2e doctor`: what a run would start, without downloading anything. Upstream's `describeExecutable`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `executablePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `platform` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [ExecutableDescription](/api/E2E.Electron/ExecutableDescription/)

<a id="E2E_Electron_ElectronExecutable_EnsureElectronBinaryAsync_"></a>
<a id="E2E_Electron_ElectronExecutable_EnsureElectronBinaryAsync_System_String_System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_Action_System_String__System_Threading_CancellationToken_"></a>

### `EnsureElectronBinaryAsync(string, string?, IReadOnlyDictionary<string, string?>, Action<string>, CancellationToken)`


```csharp
public static Task EnsureElectronBinaryAsync(string projectRoot, string? executablePath, IReadOnlyDictionary<string, string?> env, Action<string> log, CancellationToken cancellationToken)
```


Downloads the project's Electron binary when it is missing. Nothing to do with `executablePath`, or with the binary
in place; a wrong path fails here, once for the run rather than once per test. Upstream's `ensureElectronBinary`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `executablePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `log` | [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronExecutable_InstalledVersion_"></a>
<a id="E2E_Electron_ElectronExecutable_InstalledVersion_System_String_System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_String_"></a>

### `InstalledVersion(string, string?, IReadOnlyDictionary<string, string?>, string?)`


```csharp
public static string? InstalledVersion(string projectRoot, string? executablePath, IReadOnlyDictionary<string, string?> env, string? platform = null)
```


The version of the project's installed Electron, or null for a packaged app or one not downloaded yet. Upstream's `installedVersion`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `executablePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `platform` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronExecutable_ResolveExecutable_"></a>
<a id="E2E_Electron_ElectronExecutable_ResolveExecutable_System_String_System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_String_"></a>

### `ResolveExecutable(string, string?, IReadOnlyDictionary<string, string?>, string?)`


```csharp
public static string ResolveExecutable(string projectRoot, string? executablePath, IReadOnlyDictionary<string, string?> env, string? platform = null)
```


The executable a launch starts, checked: an `executablePath` that runs, or the project's downloaded Electron binary. Upstream's `resolveExecutable`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `executablePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `platform` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
