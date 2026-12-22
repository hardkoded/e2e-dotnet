---
title: "EngineEvent.Network"
description: "A network request observed on the handle: a failure, an error status, or, when the attempt is traced, a completed API or document request."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.Network"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_Network"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.Network : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.Network>
```


A network request observed on the handle: a failure, an error status, or, when the attempt is traced, a completed API or document request.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Network&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Network__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Network__ctor_System_String_System_String_System_Nullable_System_Int32__System_String_System_String_"></a>

### Network(string, string, int?, string?, string?)


```csharp
public Network(string Method, string Url, int? Status = null, string? StatusText = null, string? Error = null)
```


A network request observed on the handle: a failure, an error status, or, when the attempt is traced, a completed API or document request.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Method` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The request's method. |
| `Url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The request's URL. |
| `Status` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | The status the response carried; unset when none arrived. |
| `StatusText` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The status line's text. |
| `Error` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Why a request with no response failed. |

## Properties

<a id="E2E_Engine_EngineEvent_Network_ContentType_"></a>
<a id="E2E_Engine_EngineEvent_Network_ContentType"></a>

### ContentType


```csharp
public string? ContentType { get; init; }
```


The response's MIME type without parameters, such as `application/json`, when known.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_Network_DurationMs_"></a>
<a id="E2E_Engine_EngineEvent_Network_DurationMs"></a>

### DurationMs


```csharp
public long? DurationMs { get; init; }
```


Elapsed milliseconds from request start to response or failure, when known.

**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Engine_EngineEvent_Network_Error_"></a>
<a id="E2E_Engine_EngineEvent_Network_Error"></a>

### Error


```csharp
public string? Error { get; init; }
```


Why a request with no response failed.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_Network_Method_"></a>
<a id="E2E_Engine_EngineEvent_Network_Method"></a>

### Method


```csharp
public string Method { get; init; }
```


The request's method.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_Network_ResourceType_"></a>
<a id="E2E_Engine_EngineEvent_Network_ResourceType"></a>

### ResourceType


```csharp
public string? ResourceType { get; init; }
```


The browser's resource classification (`fetch`, `xhr`, `document`, ...), when the engine knows it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_Network_ResponseBody_"></a>
<a id="E2E_Engine_EngineEvent_Network_ResponseBody"></a>

### ResponseBody


```csharp
public string? ResponseBody { get; init; }
```


The raw body text of a 4xx or 5xx response, only set when the attempt is traced. The harness keeps it only when
[Status](#E2E_Engine_EngineEvent_Network_Status) is 400 or more, and redacts it before it cuts it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_Network_ResponseBytes_"></a>
<a id="E2E_Engine_EngineEvent_Network_ResponseBytes"></a>

### ResponseBytes


```csharp
public long? ResponseBytes { get; init; }
```


The response's payload size in bytes, when known.

**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Engine_EngineEvent_Network_StartedAt_"></a>
<a id="E2E_Engine_EngineEvent_Network_StartedAt"></a>

### StartedAt


```csharp
public DateTimeOffset? StartedAt { get; init; }
```


When the request started, for ordering and step attribution.

**Value:** [DateTimeOffset?](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

<a id="E2E_Engine_EngineEvent_Network_Status_"></a>
<a id="E2E_Engine_EngineEvent_Network_Status"></a>

### Status


```csharp
public int? Status { get; init; }
```


The status the response carried; unset when none arrived.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_EngineEvent_Network_StatusText_"></a>
<a id="E2E_Engine_EngineEvent_Network_StatusText"></a>

### StatusText


```csharp
public string? StatusText { get; init; }
```


The status line's text.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_Network_Url_"></a>
<a id="E2E_Engine_EngineEvent_Network_Url"></a>

### Url


```csharp
public string Url { get; init; }
```


The request's URL.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
