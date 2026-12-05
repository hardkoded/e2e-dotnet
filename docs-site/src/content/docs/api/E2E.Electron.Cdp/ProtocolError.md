---
title: "ProtocolError"
description: "A protocol command's failure: the method that failed and the protocol's own error code. Port of upstream's ProtocolError in cdp/connection.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProtocolError"
  hidden: true
---

<a id="E2E_Electron_Cdp_ProtocolError"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public sealed class ProtocolError : Exception, ISerializable
```


A protocol command's failure: the method that failed and the protocol's own error code. Port of upstream's `ProtocolError`
in `cdp/connection.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

**Implements:** [ISerializable](https://learn.microsoft.com/dotnet/api/system.runtime.serialization.iserializable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Connection.cs)

## Constructors

<a id="E2E_Electron_Cdp_ProtocolError__ctor_"></a>
<a id="E2E_Electron_Cdp_ProtocolError__ctor_System_String_System_String_System_Nullable_System_Int32__"></a>

### ProtocolError(string, string, int?)


```csharp
public ProtocolError(string method, string message, int? code = null)
```


Creates the failure of `method`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `method` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `code` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |

## Properties

<a id="E2E_Electron_Cdp_ProtocolError_Code_"></a>
<a id="E2E_Electron_Cdp_ProtocolError_Code"></a>

### Code


```csharp
public int? Code { get; }
```


The protocol's own error code, when it gave one.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_Cdp_ProtocolError_Method_"></a>
<a id="E2E_Electron_Cdp_ProtocolError_Method"></a>

### Method


```csharp
public string Method { get; }
```


The method that failed.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
