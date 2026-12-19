---
title: "RequestRedirect"
description: "How a APIRequest call handles a redirect (upstream's redirect option)."
editUrl: false
prev: false
next: false
sidebar:
  label: "RequestRedirect"
  hidden: true
---

<a id="E2E_RequestRedirect"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum RequestRedirect
```


How a [APIRequest](/api/E2E/APIRequest/) call handles a redirect (upstream's `redirect` option).

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Fields

<a id="E2E_RequestRedirect_Error"></a>

### Error


```csharp
Error = 2
```


Fail the call with `ACTION_FAILED` when the server redirects.

**Value:** [RequestRedirect](./)

<a id="E2E_RequestRedirect_Follow"></a>

### Follow


```csharp
Follow = 0
```


Follow redirects. The default.

**Value:** [RequestRedirect](./)

<a id="E2E_RequestRedirect_Manual"></a>

### Manual


```csharp
Manual = 1
```


Return the 3xx response as is, with its `location` and `set-cookie` headers.

**Value:** [RequestRedirect](./)
