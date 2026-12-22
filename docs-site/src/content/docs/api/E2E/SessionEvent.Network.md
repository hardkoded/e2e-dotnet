---
title: "SessionEvent.Network"
description: "A request that failed, or was answered with an error status. Upstream's { type: 'network', method, url, status?, error? }."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionEvent.Network"
  hidden: true
---

<a id="E2E_SessionEvent_Network"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record SessionEvent.Network : SessionEvent, IEquatable<SessionEvent>, IEquatable<SessionEvent.Network>
```


A request that failed, or was answered with an error status. Upstream's `{ type: 'network', method, url, status?, error? }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.Network&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_Network__ctor_"></a>
<a id="E2E_SessionEvent_Network__ctor_System_String_System_String_System_Nullable_System_Int32__System_String_"></a>

### Network(string, string, int?, string?)


```csharp
public Network(string Method, string Url, int? Status = null, string? Error = null)
```


A request that failed, or was answered with an error status. Upstream's `{ type: 'network', method, url, status?, error? }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Method` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The request's method; empty when the engine reported the line alone. |
| `Url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The request's URL, with the host's secrets redacted; empty when the engine reported the line alone, which `Error` then holds. |
| `Status` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | The status the response carried; unset when none arrived. |
| `Error` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Why a request with no response failed, with the host's secrets redacted. |

## Properties

<a id="E2E_SessionEvent_Network_ContentType_"></a>
<a id="E2E_SessionEvent_Network_ContentType"></a>

### ContentType


```csharp
public string? ContentType { get; init; }
```


The response's MIME type without parameters, when known.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_Network_DurationMs_"></a>
<a id="E2E_SessionEvent_Network_DurationMs"></a>

### DurationMs


```csharp
public long? DurationMs { get; init; }
```


Elapsed milliseconds from request start to response or failure, when known.

**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_SessionEvent_Network_Error_"></a>
<a id="E2E_SessionEvent_Network_Error"></a>

### Error


```csharp
public string? Error { get; init; }
```


Why a request with no response failed, with the host's secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_Network_Method_"></a>
<a id="E2E_SessionEvent_Network_Method"></a>

### Method


```csharp
public string Method { get; init; }
```


The request's method; empty when the engine reported the line alone.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_Network_ResourceType_"></a>
<a id="E2E_SessionEvent_Network_ResourceType"></a>

### ResourceType


```csharp
public string? ResourceType { get; init; }
```


The browser's resource classification (`fetch`, `xhr`, `document`, ...), when the engine knows it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_Network_ResponseBody_"></a>
<a id="E2E_SessionEvent_Network_ResponseBody"></a>

### ResponseBody


```csharp
public string? ResponseBody { get; init; }
```


The body of a 4xx or 5xx response of a traced attempt, with the host's secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_Network_ResponseBytes_"></a>
<a id="E2E_SessionEvent_Network_ResponseBytes"></a>

### ResponseBytes


```csharp
public long? ResponseBytes { get; init; }
```


The response's payload size in bytes, when known.

**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_SessionEvent_Network_StartedAt_"></a>
<a id="E2E_SessionEvent_Network_StartedAt"></a>

### StartedAt


```csharp
public DateTimeOffset? StartedAt { get; init; }
```


When the request started, when known.

**Value:** [DateTimeOffset?](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

<a id="E2E_SessionEvent_Network_Status_"></a>
<a id="E2E_SessionEvent_Network_Status"></a>

### Status


```csharp
public int? Status { get; init; }
```


The status the response carried; unset when none arrived.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_SessionEvent_Network_StatusText_"></a>
<a id="E2E_SessionEvent_Network_StatusText"></a>

### StatusText


```csharp
public string? StatusText { get; init; }
```


The status line's text.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_Network_Url_"></a>
<a id="E2E_SessionEvent_Network_Url"></a>

### Url


```csharp
public string Url { get; init; }
```


The request's URL, with the host's secrets redacted; empty when the engine reported the line alone, which `Error` then holds.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
