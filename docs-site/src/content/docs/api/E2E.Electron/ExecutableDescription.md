---
title: "ExecutableDescription"
description: "What DescribeExecutable says: pass, warn or fail, and why."
editUrl: false
prev: false
next: false
sidebar:
  label: "ExecutableDescription"
  hidden: true
---

<a id="E2E_Electron_ExecutableDescription"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record ExecutableDescription : IEquatable<ExecutableDescription>
```


What `DescribeExecutable` says: `pass`, `warn` or `fail`, and why.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ExecutableDescription&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronExecutable.cs)

## Constructors

<a id="E2E_Electron_ExecutableDescription__ctor_"></a>
<a id="E2E_Electron_ExecutableDescription__ctor_System_String_System_String_"></a>

### ExecutableDescription(string, string)


```csharp
public ExecutableDescription(string Status, string Message)
```


What `DescribeExecutable` says: `pass`, `warn` or `fail`, and why.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Status` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Electron_ExecutableDescription_Message_"></a>
<a id="E2E_Electron_ExecutableDescription_Message"></a>

### Message


```csharp
public string Message { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ExecutableDescription_Status_"></a>
<a id="E2E_Electron_ExecutableDescription_Status"></a>

### Status


```csharp
public string Status { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
