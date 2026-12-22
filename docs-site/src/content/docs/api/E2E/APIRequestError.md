---
title: "APIRequestError"
description: "A request that failed after validation, including a failed integrity check (upstream's APIRequestError). Its Code is ACTION_FAILED. Invalid options and expir..."
editUrl: false
prev: false
next: false
sidebar:
  label: "APIRequestError"
  hidden: true
---

<a id="E2E_APIRequestError"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class APIRequestError : TestException, ISerializable
```


A request that failed after validation, including a failed integrity check (upstream's `APIRequestError`). Its
[Code](/api/E2E/E2EException/#E2E_E2EException_Code) is `ACTION_FAILED`. Invalid options and expired test or hook budgets keep their own error codes.
When the caller's signal aborts the call, [InnerException](https://learn.microsoft.com/dotnet/api/system.exception.innerexception) holds the reason a [CancellationSignal](/api/E2E/CancellationSignal/)
carries, left out of e2e reports and failure messages; logging the exception itself can still show it through its inner exception.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Exception](https://learn.microsoft.com/dotnet/api/system.exception) → [E2EException](/api/E2E/E2EException/) → [TestException](/api/E2E/TestException/)

**Implements:** [ISerializable](https://learn.microsoft.com/dotnet/api/system.runtime.serialization.iserializable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Constructors

<a id="E2E_APIRequestError__ctor_"></a>
<a id="E2E_APIRequestError__ctor_E2E_APIRequestErrorKind_System_String_"></a>

### APIRequestError(APIRequestErrorKind, string)


```csharp
public APIRequestError(APIRequestErrorKind kind, string message)
```


Creates a request failure of the given `kind`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `kind` | [APIRequestErrorKind](/api/E2E/APIRequestErrorKind/) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_APIRequestError__ctor_E2E_APIRequestErrorKind_System_String_System_Exception_"></a>

### APIRequestError(APIRequestErrorKind, string, Exception)


```csharp
public APIRequestError(APIRequestErrorKind kind, string message, Exception inner)
```


Creates a request failure of the given `kind` caused by `inner`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `kind` | [APIRequestErrorKind](/api/E2E/APIRequestErrorKind/) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `inner` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

## Properties

<a id="E2E_APIRequestError_Kind_"></a>
<a id="E2E_APIRequestError_Kind"></a>

### Kind


```csharp
public APIRequestErrorKind Kind { get; }
```


What failed: the network, a refused redirect, the call's timeout, or the caller's cancel.

**Value:** [APIRequestErrorKind](/api/E2E/APIRequestErrorKind/)
