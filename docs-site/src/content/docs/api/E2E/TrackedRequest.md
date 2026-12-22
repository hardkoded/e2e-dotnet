---
title: "TrackedRequest"
description: "One page request recorded by context.TrackRequestsAsync, together with its outcome. It is a WebRequest, so Url, Method, Headers, and PostData sit directly on..."
editUrl: false
prev: false
next: false
sidebar:
  label: "TrackedRequest"
  hidden: true
---

<a id="E2E_TrackedRequest"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record TrackedRequest : WebRequest, IEquatable<WebRequest>, IEquatable<TrackedRequest>
```


One page request recorded by `context.TrackRequestsAsync`, together with its outcome. It is a [WebRequest](/api/E2E.Engine/WebRequest/), so
`Url`, `Method`, `Headers`, and `PostData` sit directly on the entry.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [WebRequest](/api/E2E.Engine/WebRequest/)

**Implements:** [IEquatable&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;TrackedRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/RequestTracker.cs)

## Properties

<a id="E2E_TrackedRequest_Duration_"></a>
<a id="E2E_TrackedRequest_Duration"></a>

### Duration


```csharp
public TimeSpan? Duration { get; init; }
```


Elapsed time once a response or failure settled; `null` while pending.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_TrackedRequest_Error_"></a>
<a id="E2E_TrackedRequest_Error"></a>

### Error


```csharp
public string? Error { get; init; }
```


Browser failure text (such as `net::ERR_CONNECTION_REFUSED`) when [State](#E2E_TrackedRequest_State) is
[Failed](/api/E2E/TrackedRequestState/#E2E_TrackedRequestState_Failed).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TrackedRequest_ResourceType_"></a>
<a id="E2E_TrackedRequest_ResourceType"></a>

### ResourceType


```csharp
public required string ResourceType { get; init; }
```


Browser resource classification (`fetch`, `xhr`, `document`, ...).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TrackedRequest_Response_"></a>
<a id="E2E_TrackedRequest_Response"></a>

### Response


```csharp
public WebResponse? Response { get; init; }
```


The response once headers arrived; `null` while pending or when the request failed first.

**Value:** [WebResponse](/api/E2E/WebResponse/)

<a id="E2E_TrackedRequest_StartedAt_"></a>
<a id="E2E_TrackedRequest_StartedAt"></a>

### StartedAt


```csharp
public required DateTimeOffset StartedAt { get; init; }
```


When the request started.

**Value:** [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

<a id="E2E_TrackedRequest_State_"></a>
<a id="E2E_TrackedRequest_State"></a>

### State


```csharp
public required TrackedRequestState State { get; init; }
```


Lifecycle state of this request at the moment the snapshot was read.

**Value:** [TrackedRequestState](/api/E2E/TrackedRequestState/)
