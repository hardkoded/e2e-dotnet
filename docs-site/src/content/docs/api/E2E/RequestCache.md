---
title: "RequestCache"
description: "Fetch cache behavior for a APIRequest call (upstream's cache option)."
editUrl: false
prev: false
next: false
sidebar:
  label: "RequestCache"
  hidden: true
---

<a id="E2E_RequestCache"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum RequestCache
```


Fetch cache behavior for a [APIRequest](/api/E2E/APIRequest/) call (upstream's `cache` option).

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Fields

<a id="E2E_RequestCache_Default"></a>

### Default


```csharp
Default = 0
```


Adds no cache header. The default.

**Value:** [RequestCache](./)

<a id="E2E_RequestCache_ForceCache"></a>

### ForceCache


```csharp
ForceCache = 4
```


Accepted as Fetch's `force-cache`; adds no cache header.

**Value:** [RequestCache](./)

<a id="E2E_RequestCache_NoCache"></a>

### NoCache


```csharp
NoCache = 3
```


Adds `Cache-Control: max-age=0`, as Node's Fetch does.

**Value:** [RequestCache](./)

<a id="E2E_RequestCache_NoStore"></a>

### NoStore


```csharp
NoStore = 1
```


Adds `Cache-Control: no-cache` and `Pragma: no-cache`, as Node's Fetch does.

**Value:** [RequestCache](./)

<a id="E2E_RequestCache_OnlyIfCached"></a>

### OnlyIfCached


```csharp
OnlyIfCached = 5
```


Refused with `INVALID_ARGUMENT`: only `same-origin` mode can use it, and the fixture takes no `mode`.

**Value:** [RequestCache](./)

<a id="E2E_RequestCache_Reload"></a>

### Reload


```csharp
Reload = 2
```


Accepted as Fetch's `reload`; adds no cache header.

**Value:** [RequestCache](./)
