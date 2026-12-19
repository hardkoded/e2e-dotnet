---
title: "WebResponse"
description: "An HTTP response: what the request fixture, WaitForResponseAsync, and a route's FetchAsync return. A body reader fails with ACTION_FAILED if the body cannot..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebResponse"
  hidden: true
---

<a id="E2E_WebResponse"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class WebResponse
```


An HTTP response: what the `request` fixture, `WaitForResponseAsync`, and a route's `FetchAsync` return.
A body reader fails with `ACTION_FAILED` if the body cannot be read. `WaitForResponseAsync` can return before the body
finishes, so its readers may wait for it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [PageResponse](/api/E2E/PageResponse/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Browser.cs)

## Properties

<a id="E2E_WebResponse_Headers_"></a>
<a id="E2E_WebResponse_Headers"></a>

### Headers


```csharp
public IReadOnlyDictionary<string, string> Headers { get; }
```


Response headers, with lower-cased names.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_WebResponse_Ok_"></a>
<a id="E2E_WebResponse_Ok"></a>

### Ok


```csharp
public bool Ok { get; }
```


Whether [Status](#E2E_WebResponse_Status) is 2xx, 200 to 299: the statuses `toBeOK` passes on, from the `request` fixture or the web engine.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_WebResponse_Status_"></a>
<a id="E2E_WebResponse_Status"></a>

### Status


```csharp
public int Status { get; }
```


HTTP status.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_WebResponse_StatusText_"></a>
<a id="E2E_WebResponse_StatusText"></a>

### StatusText


```csharp
public string StatusText { get; }
```


The status text the server sent, such as `Not Found`; empty when it sent none, as over HTTP/2.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_WebResponse_Url_"></a>
<a id="E2E_WebResponse_Url"></a>

### Url


```csharp
public string Url { get; }
```


Response URL.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_WebResponse_BodyAsync_"></a>
<a id="E2E_WebResponse_BodyAsync_System_Threading_CancellationToken_"></a>

### BodyAsync(CancellationToken)


```csharp
public Task<byte[]> BodyAsync(CancellationToken cancellationToken = default)
```


Returns the body bytes (upstream's `body()`), a copy on every call. Fails with `ACTION_FAILED` if the body cannot be
read or does not finish within the action timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;byte\[\]&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebResponse_JsonAsync_"></a>
<a id="E2E_WebResponse_JsonAsync__1_System_Threading_CancellationToken_"></a>

### `JsonAsync<T>(CancellationToken)`


```csharp
public Task<T?> JsonAsync<T>(CancellationToken cancellationToken = default)
```


Parses the body as JSON. Throws [JsonException](https://learn.microsoft.com/dotnet/api/system.text.json.jsonexception) (upstream's `SyntaxError`) if the body is not valid JSON, or
fails with `ACTION_FAILED` if the body cannot be read, as [TextAsync(CancellationToken)](#E2E_WebResponse_TextAsync_System_Threading_CancellationToken_) does.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebResponse_TextAsync_"></a>
<a id="E2E_WebResponse_TextAsync_System_Threading_CancellationToken_"></a>

### TextAsync(CancellationToken)


```csharp
public Task<string> TextAsync(CancellationToken cancellationToken = default)
```


Decodes the body as UTF-8 text. Fails with `ACTION_FAILED` if the body cannot be read or does not finish within the action
timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
