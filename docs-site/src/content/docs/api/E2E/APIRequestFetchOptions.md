---
title: "APIRequestFetchOptions"
description: "FetchAsync options: the method beside the rest (upstream's APIRequestFetchOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "APIRequestFetchOptions"
  hidden: true
---

<a id="E2E_APIRequestFetchOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record APIRequestFetchOptions : APIRequestOptions, IEquatable<APIRequestOptions>, IEquatable<APIRequestFetchOptions>
```


`FetchAsync` options: the method beside the rest (upstream's `APIRequestFetchOptions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [APIRequestOptions](/api/E2E/APIRequestOptions/)

**Implements:** [IEquatable&lt;APIRequestOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;APIRequestFetchOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Properties

<a id="E2E_APIRequestFetchOptions_Method_"></a>
<a id="E2E_APIRequestFetchOptions_Method"></a>

### Method


```csharp
public string? Method { get; init; }
```


The HTTP method; `GET` by default. Fetch uppercases `DELETE`, `GET`, `HEAD`, `OPTIONS`, `POST`, and `PUT`, and other methods keep their spelling. `CONNECT`, `TRACE`, and `TRACK` are refused in any case.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
