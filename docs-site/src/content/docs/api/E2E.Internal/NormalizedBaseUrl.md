---
title: "NormalizedBaseUrl"
description: "An app base URL as NormalizeBaseUrl(string) read it. Upstream's NormalizedBaseUrl, exported so an engine resolves a navigation against the app's base."
editUrl: false
prev: false
next: false
sidebar:
  label: "NormalizedBaseUrl"
  hidden: true
---

<a id="E2E_Internal_NormalizedBaseUrl"></a>

Namespace: [E2E.Internal](/api/E2E.Internal/)


```csharp
public sealed record NormalizedBaseUrl : IEquatable<NormalizedBaseUrl>
```


An app base URL as [NormalizeBaseUrl(string)](https://learn.microsoft.com/dotnet/api/system.string) read it. Upstream's `NormalizedBaseUrl`, exported so an engine resolves a navigation against the app's `base`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;NormalizedBaseUrl&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Internal/Urls.cs)

## Constructors

<a id="E2E_Internal_NormalizedBaseUrl__ctor_"></a>
<a id="E2E_Internal_NormalizedBaseUrl__ctor_System_String_System_String_System_String_"></a>

### NormalizedBaseUrl(string, string, string)


```csharp
public NormalizedBaseUrl(string Href, string Origin, string BasePath)
```


An app base URL as [NormalizeBaseUrl(string)](https://learn.microsoft.com/dotnet/api/system.string) read it. Upstream's `NormalizedBaseUrl`, exported so an engine resolves a navigation against the app's `base`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Href` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The serialized URL, with a path of at least `/`. |
| `Origin` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The scheme, host, and a non-default port. |
| `BasePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The path every relative navigation resolves under. |

## Properties

<a id="E2E_Internal_NormalizedBaseUrl_BasePath_"></a>
<a id="E2E_Internal_NormalizedBaseUrl_BasePath"></a>

### BasePath


```csharp
public string BasePath { get; init; }
```


The path every relative navigation resolves under.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_NormalizedBaseUrl_Href_"></a>
<a id="E2E_Internal_NormalizedBaseUrl_Href"></a>

### Href


```csharp
public string Href { get; init; }
```


The serialized URL, with a path of at least `/`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_NormalizedBaseUrl_Origin_"></a>
<a id="E2E_Internal_NormalizedBaseUrl_Origin"></a>

### Origin


```csharp
public string Origin { get; init; }
```


The scheme, host, and a non-default port.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
