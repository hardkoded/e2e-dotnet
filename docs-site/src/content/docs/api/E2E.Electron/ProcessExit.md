---
title: "ProcessExit"
description: "How the app's process ended. Upstream's ProcessExit. .NET-only: Signal is always null, because .NET reports a process killed by a signal as the exit code 128..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProcessExit"
  hidden: true
---

<a id="E2E_Electron_ProcessExit"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record ProcessExit : IEquatable<ProcessExit>
```


How the app's process ended. Upstream's `ProcessExit`. .NET-only: [Signal](#E2E_Electron_ProcessExit_Signal) is always null, because .NET reports a
process killed by a signal as the exit code `128 + signal`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ProcessExit&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronProcess.cs)

## Constructors

<a id="E2E_Electron_ProcessExit__ctor_"></a>
<a id="E2E_Electron_ProcessExit__ctor_System_Nullable_System_Int32__System_String_"></a>

### ProcessExit(int?, string?)


```csharp
public ProcessExit(int? Code, string? Signal)
```


How the app's process ended. Upstream's `ProcessExit`. .NET-only: [Signal](#E2E_Electron_ProcessExit_Signal) is always null, because .NET reports a
process killed by a signal as the exit code `128 + signal`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Code` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Signal` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Electron_ProcessExit_Code_"></a>
<a id="E2E_Electron_ProcessExit_Code"></a>

### Code


```csharp
public int? Code { get; init; }
```


**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_ProcessExit_Signal_"></a>
<a id="E2E_Electron_ProcessExit_Signal"></a>

### Signal


```csharp
public string? Signal { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
