---
title: "Response"
description: "What a request call returns once the response headers arrive (the Fetch Response upstream returns); with Integrity set, the whole body is read from a clone a..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Response"
  hidden: true
---

<a id="E2E_Response"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class Response
```


What a `request` call returns once the response headers arrive (the Fetch `Response` upstream returns); with
[Integrity](/api/E2E/APIRequestOptions/#E2E_APIRequestOptions_Integrity) set, the whole body is read from a clone and checked before the call returns. The returned
response's body is not read yet: read it once, with [TextAsync(CancellationToken)](#E2E_Response_TextAsync_System_Threading_CancellationToken_), `JsonAsync<T>`, [BytesAsync(CancellationToken)](#E2E_Response_BytesAsync_System_Threading_CancellationToken_),
[FormDataAsync(CancellationToken)](#E2E_Response_FormDataAsync_System_Threading_CancellationToken_), [BlobAsync(CancellationToken)](#E2E_Response_BlobAsync_System_Threading_CancellationToken_), or in chunks from [Body](#E2E_Response_Body), or [Clone()](#E2E_Response_Clone) the response first.
Reads fail with [OperationCanceledException](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) when the call's signal aborts or the attempt ends while the body is still
unfinished; a body that finished is not failed by a later abort, and another branch can still read its buffered bytes. When the signal is a
[CancellationSignal](/api/E2E/CancellationSignal/) with a reason, that reason is the exception's [InnerException](https://learn.microsoft.com/dotnet/api/system.exception.innerexception) (upstream's
`AbortError` cause).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Response.cs)

## Properties

<a id="E2E_Response_Body_"></a>
<a id="E2E_Response_Body"></a>

### Body


```csharp
public Stream? Body { get; }
```


The body as a forward-only stream, `null` when the response has none (a `HEAD` call, 204, 205, and 304). Taking it locks the
body: the whole-body readers then fail, as Fetch's do on a locked stream. A response with an `integrity` option is read to its end and checked before the
stream returns its first byte.

**Value:** [Stream](https://learn.microsoft.com/dotnet/api/system.io.stream)

<a id="E2E_Response_BodyUsed_"></a>
<a id="E2E_Response_BodyUsed"></a>

### BodyUsed


```csharp
public bool BodyUsed { get; }
```


Whether a read of the body started. A cloned response keeps its own flag.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Response_Headers_"></a>
<a id="E2E_Response_Headers"></a>

### Headers


```csharp
public Headers Headers { get; }
```


Response headers.

**Value:** [Headers](/api/E2E/Headers/)

<a id="E2E_Response_Ok_"></a>
<a id="E2E_Response_Ok"></a>

### Ok


```csharp
public bool Ok { get; }
```


Whether [Status](#E2E_Response_Status) is 2xx, 200 to 299: the statuses `toBeOK` passes on.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Response_Redirected_"></a>
<a id="E2E_Response_Redirected"></a>

### Redirected


```csharp
public bool Redirected { get; }
```


Whether the call followed a redirect to reach this response.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Response_Status_"></a>
<a id="E2E_Response_Status"></a>

### Status


```csharp
public int Status { get; }
```


HTTP status.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Response_StatusText_"></a>
<a id="E2E_Response_StatusText"></a>

### StatusText


```csharp
public string StatusText { get; }
```


The status text the server sent, such as `Not Found`; empty when it sent none, as over HTTP/2.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Response_Type_"></a>
<a id="E2E_Response_Type"></a>

### Type


```csharp
public string Type { get; }
```


Fetch's response type. A response from the `request` fixture is always `basic`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Response_Url_"></a>
<a id="E2E_Response_Url"></a>

### Url


```csharp
public string Url { get; }
```


Response URL, without a fragment. The URL the last redirect led to when the call followed one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Response_BlobAsync_"></a>
<a id="E2E_Response_BlobAsync_System_Threading_CancellationToken_"></a>

### BlobAsync(CancellationToken)


```csharp
public Task<Blob> BlobAsync(CancellationToken cancellationToken = default)
```


Reads the body to its end as a [Blob](/api/E2E.Engine/Blob/) whose [Type](/api/E2E.Engine/Blob/#E2E_Engine_Blob_Type) is the lower-cased `content-type` (upstream's
`blob()`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Blob&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Response_BytesAsync_"></a>
<a id="E2E_Response_BytesAsync_System_Threading_CancellationToken_"></a>

### BytesAsync(CancellationToken)


```csharp
public Task<byte[]> BytesAsync(CancellationToken cancellationToken = default)
```


Reads the body to its end as bytes (upstream's `bytes()` and `arrayBuffer()`). A response with no body gives no bytes.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;byte\[\]&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Response_Clone_"></a>
<a id="E2E_Response_Clone"></a>

### Clone()


```csharp
public Response Clone()
```


Copies the response so its body can be read twice. Fails with [InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) when the body was read or its
stream was taken.

**Returns:** [Response](./)

<a id="E2E_Response_FormDataAsync_"></a>
<a id="E2E_Response_FormDataAsync_System_Threading_CancellationToken_"></a>

### FormDataAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<FormDataEntry>> FormDataAsync(CancellationToken cancellationToken = default)
```


Parses an `application/x-www-form-urlencoded` or `multipart/form-data` body into its entries, in order (upstream's
`formData()`). A multipart part with a `filename` is an entry whose [File](/api/E2E/FormDataEntry/#E2E_FormDataEntry_File) is set. Fails with
[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) for any other content type, or a multipart body that does not parse.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;FormDataEntry&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Response_JsonAsync_"></a>
<a id="E2E_Response_JsonAsync__1_System_Threading_CancellationToken_"></a>

### `JsonAsync<T>(CancellationToken)`


```csharp
public Task<T?> JsonAsync<T>(CancellationToken cancellationToken = default)
```


Parses the body as JSON. Throws [JsonException](https://learn.microsoft.com/dotnet/api/system.text.json.jsonexception) (upstream's `SyntaxError`) when it is not valid JSON; the message names
the call and quotes nothing of the body.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Response_TextAsync_"></a>
<a id="E2E_Response_TextAsync_System_Threading_CancellationToken_"></a>

### TextAsync(CancellationToken)


```csharp
public Task<string> TextAsync(CancellationToken cancellationToken = default)
```


Reads the body to its end and decodes it as UTF-8 text.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
