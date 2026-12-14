---
title: "EngineEvent.Network"
description: "A request: failed, or answered with an error status. Upstream's { type: 'network' }."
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


A request: failed, or answered with an error status. Upstream's `{ type: 'network' }`.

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


A request: failed, or answered with an error status. Upstream's `{ type: 'network' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Method` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The request's method. |
| `Url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The request's URL. |
| `Status` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | The status the response carried; unset when none arrived. |
| `StatusText` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The status line's text. |
| `Error` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Why a request with no response failed. |

## Properties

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
