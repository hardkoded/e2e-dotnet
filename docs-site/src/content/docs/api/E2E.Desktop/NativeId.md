---
title: "NativeId"
description: "A native name and value pair a node carries, upstream's native_id."
editUrl: false
prev: false
next: false
sidebar:
  label: "NativeId"
  hidden: true
---

<a id="E2E_Desktop_NativeId"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record NativeId : IEquatable<NativeId>
```


A native name and value pair a node carries, upstream's `native_id`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;NativeId&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_NativeId__ctor_"></a>
<a id="E2E_Desktop_NativeId__ctor_System_String_System_String_"></a>

### NativeId(string, string)


```csharp
public NativeId(string Kind, string Value)
```


A native name and value pair a node carries, upstream's `native_id`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Kind` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Desktop_NativeId_Kind_"></a>
<a id="E2E_Desktop_NativeId_Kind"></a>

### Kind


```csharp
public string Kind { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_NativeId_Value_"></a>
<a id="E2E_Desktop_NativeId_Value"></a>

### Value


```csharp
public string Value { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
