---
title: "AppLogRequest"
description: "A request that failed or got an error status: the fields of upstream's network engine event."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppLogRequest"
  hidden: true
---

<a id="E2E_Engine_AppLogRequest"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record AppLogRequest : IEquatable<AppLogRequest>
```


A request that failed or got an error status: the fields of upstream's `network` engine event.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AppLogRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/AppLogEntry.cs)

## Constructors

<a id="E2E_Engine_AppLogRequest__ctor_"></a>
<a id="E2E_Engine_AppLogRequest__ctor_System_String_System_String_System_Nullable_System_Int32__System_String_"></a>

### AppLogRequest(string, string, int?, string?)


```csharp
public AppLogRequest(string Method, string Url, int? Status = null, string? Error = null)
```


A request that failed or got an error status: the fields of upstream's `network` engine event.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Method` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The request's method. |
| `Url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The request's URL. |
| `Status` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | The status the response carried; unset for a request that failed with no response. |
| `Error` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Why a request with no response failed. |

## Properties

<a id="E2E_Engine_AppLogRequest_Error_"></a>
<a id="E2E_Engine_AppLogRequest_Error"></a>

### Error


```csharp
public string? Error { get; init; }
```


Why a request with no response failed.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_AppLogRequest_Method_"></a>
<a id="E2E_Engine_AppLogRequest_Method"></a>

### Method


```csharp
public string Method { get; init; }
```


The request's method.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_AppLogRequest_Status_"></a>
<a id="E2E_Engine_AppLogRequest_Status"></a>

### Status


```csharp
public int? Status { get; init; }
```


The status the response carried; unset for a request that failed with no response.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_AppLogRequest_Url_"></a>
<a id="E2E_Engine_AppLogRequest_Url"></a>

### Url


```csharp
public string Url { get; init; }
```


The request's URL.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
