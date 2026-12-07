---
title: "MachineInfo"
description: "The machine and runtime a run executes on (upstream's MachineInfo, report/run-context.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "MachineInfo"
  hidden: true
---

<a id="E2E_Reports_MachineInfo"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record MachineInfo : IEquatable<MachineInfo>
```


The machine and runtime a run executes on (upstream's `MachineInfo`, `report/run-context.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MachineInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Constructors

<a id="E2E_Reports_MachineInfo__ctor_"></a>
<a id="E2E_Reports_MachineInfo__ctor_System_String_System_String_System_String_"></a>

### MachineInfo(string, string, string)


```csharp
public MachineInfo(string Os, string Arch, string Runtime)
```


The machine and runtime a run executes on (upstream's `MachineInfo`, `report/run-context.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Os` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The platform and its release, such as `darwin 25.0.0`. |
| `Arch` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The processor architecture, in Node's spelling (`x64`, `arm64`). |
| `Runtime` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The runtime, such as `.NET 10.0.0`. |

## Properties

<a id="E2E_Reports_MachineInfo_Arch_"></a>
<a id="E2E_Reports_MachineInfo_Arch"></a>

### Arch


```csharp
public string Arch { get; init; }
```


The processor architecture, in Node's spelling (`x64`, `arm64`).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_MachineInfo_Os_"></a>
<a id="E2E_Reports_MachineInfo_Os"></a>

### Os


```csharp
public string Os { get; init; }
```


The platform and its release, such as `darwin 25.0.0`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_MachineInfo_Runtime_"></a>
<a id="E2E_Reports_MachineInfo_Runtime"></a>

### Runtime


```csharp
public string Runtime { get; init; }
```


The runtime, such as `.NET 10.0.0`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
