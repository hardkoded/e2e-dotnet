---
title: "APIRequestOptions"
description: "What one APIRequest call sends beside its URL (upstream's APIRequestOptions, core/types.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "APIRequestOptions"
  hidden: true
---

<a id="E2E_APIRequestOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public record APIRequestOptions : IEquatable<APIRequestOptions>
```


What one [APIRequest](/api/E2E/APIRequest/) call sends beside its URL (upstream's `APIRequestOptions`, `core/types.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;APIRequestOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [APIRequestFetchOptions](/api/E2E/APIRequestFetchOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Properties

<a id="E2E_APIRequestOptions_Body_"></a>
<a id="E2E_APIRequestOptions_Body"></a>

### Body


```csharp
public HttpContent? Body { get; init; }
```


A body sent as is: a [StringContent](https://learn.microsoft.com/dotnet/api/system.net.http.stringcontent) (text), a [FormUrlEncodedContent](https://learn.microsoft.com/dotnet/api/system.net.http.formurlencodedcontent) (a form), a
[MultipartFormDataContent](https://learn.microsoft.com/dotnet/api/system.net.http.multipartformdatacontent) (a multipart form), or a [ByteArrayContent](https://learn.microsoft.com/dotnet/api/system.net.http.bytearraycontent) (a blob or bytes). Not with [Json](#E2E_APIRequestOptions_Json).
The content is read when the call is made, so later changes to it change nothing; a stream is not supported.

**Value:** [HttpContent](https://learn.microsoft.com/dotnet/api/system.net.http.httpcontent)

<a id="E2E_APIRequestOptions_Headers_"></a>
<a id="E2E_APIRequestOptions_Headers"></a>

### Headers


```csharp
public IEnumerable<KeyValuePair<string, RequestHeaderValue>>? Headers { get; init; }
```


Request headers as entries: a dictionary or a list of pairs. Names are case-insensitive; repeated names are joined in order as Fetch
joins them, with `, `, or `; ` for `cookie`. Omit a key to leave it out. Non-string values become strings at runtime,
including null and the default value (`undefined`); a header value is not nullable.

**Value:** [IEnumerable&lt;KeyValuePair&lt;string, RequestHeaderValue&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1)

<a id="E2E_APIRequestOptions_Json_"></a>
<a id="E2E_APIRequestOptions_Json"></a>

### Json


```csharp
public object? Json { get; init; }
```


A body sent as JSON, with `content-type: application/json` unless [Headers](#E2E_APIRequestOptions_Headers) sets a content type. Not with [Body](#E2E_APIRequestOptions_Body).

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_APIRequestOptions_Params_"></a>
<a id="E2E_APIRequestOptions_Params"></a>

### Params


```csharp
public IEnumerable<KeyValuePair<string, RequestParamValue>>? Params { get; init; }
```


Query parameters, added after the query the URL already has: a dictionary or a list of pairs of names to string, finite number, or
boolean values. Give at most one of [Params](#E2E_APIRequestOptions_Params) and [Query](#E2E_APIRequestOptions_Query).

**Value:** [IEnumerable&lt;KeyValuePair&lt;string, RequestParamValue&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1)

<a id="E2E_APIRequestOptions_Query_"></a>
<a id="E2E_APIRequestOptions_Query"></a>

### Query


```csharp
public string? Query { get; init; }
```


A query string, added as text after one leading `?` is dropped, as upstream's string form of `params`. `%20` and
`+` stay; a space, a `#`, or a non-ASCII character is percent-encoded. Give at most one of [Params](#E2E_APIRequestOptions_Params) and
[Query](#E2E_APIRequestOptions_Query).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_APIRequestOptions_Redirect_"></a>
<a id="E2E_APIRequestOptions_Redirect"></a>

### Redirect


```csharp
public RequestRedirect Redirect { get; init; }
```


How redirects are handled. Defaults to [Follow](/api/E2E/RequestRedirect/#E2E_RequestRedirect_Follow).

**Value:** [RequestRedirect](/api/E2E/RequestRedirect/)

<a id="E2E_APIRequestOptions_Timeout_"></a>
<a id="E2E_APIRequestOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


How long to wait for the whole call; defaults to the action timeout. Zero sets no limit of its own, so only the running test's or hook's budget bounds the call.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
