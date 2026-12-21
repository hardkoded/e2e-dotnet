---
title: "APIRequest"
description: "The request fixture: HTTP calls from a test, each one a step in the report bounded by the test's budget (upstream's APIRequest, core/types.ts). A path resolv..."
editUrl: false
prev: false
next: false
sidebar:
  label: "APIRequest"
  hidden: true
---

<a id="E2E_APIRequest"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public interface APIRequest
```


The `request` fixture: HTTP calls from a test, each one a step in the report bounded by the test's budget (upstream's
`APIRequest`, `core/types.ts`). A path resolves against the target's app URL; an absolute `http` or `https` URL goes
where it names. Each call returns a [Response](/api/E2E/Response/) once the response headers arrive, and the body is read later; with `Integrity`, it returns once the whole body matched.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Methods

<a id="E2E_APIRequest_DeleteAsync_"></a>
<a id="E2E_APIRequest_DeleteAsync_System_String_E2E_APIRequestOptions_System_Threading_CancellationToken_"></a>

### DeleteAsync(string, APIRequestOptions?, CancellationToken)


```csharp
Task<Response> DeleteAsync(string url, APIRequestOptions? options = null, CancellationToken cancellationToken = default)
```


Sends a `DELETE` request.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [APIRequestOptions](/api/E2E/APIRequestOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Response&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_APIRequest_FetchAsync_"></a>
<a id="E2E_APIRequest_FetchAsync_System_String_E2E_APIRequestFetchOptions_System_Threading_CancellationToken_"></a>

### FetchAsync(string, APIRequestFetchOptions?, CancellationToken)


```csharp
Task<Response> FetchAsync(string url, APIRequestFetchOptions? options = null, CancellationToken cancellationToken = default)
```


Sends a request with `options`'s method (`GET` by default).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [APIRequestFetchOptions](/api/E2E/APIRequestFetchOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Response&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_APIRequest_GetAsync_"></a>
<a id="E2E_APIRequest_GetAsync_System_String_E2E_APIRequestOptions_System_Threading_CancellationToken_"></a>

### GetAsync(string, APIRequestOptions?, CancellationToken)


```csharp
Task<Response> GetAsync(string url, APIRequestOptions? options = null, CancellationToken cancellationToken = default)
```


Sends a `GET` request.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [APIRequestOptions](/api/E2E/APIRequestOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Response&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_APIRequest_HeadAsync_"></a>
<a id="E2E_APIRequest_HeadAsync_System_String_E2E_APIRequestOptions_System_Threading_CancellationToken_"></a>

### HeadAsync(string, APIRequestOptions?, CancellationToken)


```csharp
Task<Response> HeadAsync(string url, APIRequestOptions? options = null, CancellationToken cancellationToken = default)
```


Sends a `HEAD` request.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [APIRequestOptions](/api/E2E/APIRequestOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Response&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_APIRequest_PatchAsync_"></a>
<a id="E2E_APIRequest_PatchAsync_System_String_E2E_APIRequestOptions_System_Threading_CancellationToken_"></a>

### PatchAsync(string, APIRequestOptions?, CancellationToken)


```csharp
Task<Response> PatchAsync(string url, APIRequestOptions? options = null, CancellationToken cancellationToken = default)
```


Sends a `PATCH` request.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [APIRequestOptions](/api/E2E/APIRequestOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Response&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_APIRequest_PostAsync_"></a>
<a id="E2E_APIRequest_PostAsync_System_String_E2E_APIRequestOptions_System_Threading_CancellationToken_"></a>

### PostAsync(string, APIRequestOptions?, CancellationToken)


```csharp
Task<Response> PostAsync(string url, APIRequestOptions? options = null, CancellationToken cancellationToken = default)
```


Sends a `POST` request.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [APIRequestOptions](/api/E2E/APIRequestOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Response&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_APIRequest_PutAsync_"></a>
<a id="E2E_APIRequest_PutAsync_System_String_E2E_APIRequestOptions_System_Threading_CancellationToken_"></a>

### PutAsync(string, APIRequestOptions?, CancellationToken)


```csharp
Task<Response> PutAsync(string url, APIRequestOptions? options = null, CancellationToken cancellationToken = default)
```


Sends a `PUT` request.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [APIRequestOptions](/api/E2E/APIRequestOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Response&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
