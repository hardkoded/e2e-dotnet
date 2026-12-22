---
title: "APIRequestErrorKind"
description: "Why a request call failed (upstream's APIRequestError.kind)."
editUrl: false
prev: false
next: false
sidebar:
  label: "APIRequestErrorKind"
  hidden: true
---

<a id="E2E_APIRequestErrorKind"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum APIRequestErrorKind
```


Why a request call failed (upstream's `APIRequestError.kind`).

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Fields

<a id="E2E_APIRequestErrorKind_Aborted"></a>

### Aborted


```csharp
Aborted = 3
```


The caller's [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) was canceled. When it was canceled through a [CancellationSignal](/api/E2E/CancellationSignal/),
[InnerException](https://learn.microsoft.com/dotnet/api/system.exception.innerexception) holds that signal's reason; e2e reports leave it out.

**Value:** [APIRequestErrorKind](./)

<a id="E2E_APIRequestErrorKind_Network"></a>

### Network


```csharp
Network = 0
```


The connection, upload, or integrity check failed.

**Value:** [APIRequestErrorKind](./)

<a id="E2E_APIRequestErrorKind_Redirect"></a>

### Redirect


```csharp
Redirect = 1
```


The server returned 301, 302, 303, 307, or 308 with [Error](/api/E2E/RequestRedirect/#E2E_RequestRedirect_Error).

**Value:** [APIRequestErrorKind](./)

<a id="E2E_APIRequestErrorKind_Timeout"></a>

### Timeout


```csharp
Timeout = 2
```


The call exceeded its own [Timeout](/api/E2E/APIRequestOptions/#E2E_APIRequestOptions_Timeout).

**Value:** [APIRequestErrorKind](./)
