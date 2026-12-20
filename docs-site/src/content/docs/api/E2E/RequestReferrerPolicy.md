---
title: "RequestReferrerPolicy"
description: "How much of Referrer goes into the Referer header (upstream's referrerPolicy option)."
editUrl: false
prev: false
next: false
sidebar:
  label: "RequestReferrerPolicy"
  hidden: true
---

<a id="E2E_RequestReferrerPolicy"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum RequestReferrerPolicy
```


How much of [Referrer](/api/E2E/APIRequestOptions/#E2E_APIRequestOptions_Referrer) goes into the `Referer` header (upstream's `referrerPolicy` option).

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Fields

<a id="E2E_RequestReferrerPolicy_Default"></a>

### Default


```csharp
Default = 0
```


Fetch's default, `strict-origin-when-cross-origin`.

**Value:** [RequestReferrerPolicy](./)

<a id="E2E_RequestReferrerPolicy_NoReferrer"></a>

### NoReferrer


```csharp
NoReferrer = 1
```


Send no referrer.

**Value:** [RequestReferrerPolicy](./)

<a id="E2E_RequestReferrerPolicy_NoReferrerWhenDowngrade"></a>

### NoReferrerWhenDowngrade


```csharp
NoReferrerWhenDowngrade = 2
```


Send the full referrer URL unless the target downgrades from HTTPS.

**Value:** [RequestReferrerPolicy](./)

<a id="E2E_RequestReferrerPolicy_Origin"></a>

### Origin


```csharp
Origin = 4
```


Send only the referrer's origin.

**Value:** [RequestReferrerPolicy](./)

<a id="E2E_RequestReferrerPolicy_OriginWhenCrossOrigin"></a>

### OriginWhenCrossOrigin


```csharp
OriginWhenCrossOrigin = 6
```


Send the full URL for same-origin requests, the origin otherwise.

**Value:** [RequestReferrerPolicy](./)

<a id="E2E_RequestReferrerPolicy_SameOrigin"></a>

### SameOrigin


```csharp
SameOrigin = 3
```


Send the full referrer URL only for same-origin requests.

**Value:** [RequestReferrerPolicy](./)

<a id="E2E_RequestReferrerPolicy_StrictOrigin"></a>

### StrictOrigin


```csharp
StrictOrigin = 5
```


Send the referrer's origin, except on a downgrade from HTTPS.

**Value:** [RequestReferrerPolicy](./)

<a id="E2E_RequestReferrerPolicy_StrictOriginWhenCrossOrigin"></a>

### StrictOriginWhenCrossOrigin


```csharp
StrictOriginWhenCrossOrigin = 7
```


Send the full URL for same-origin requests, the origin cross-origin unless it downgrades from HTTPS.

**Value:** [RequestReferrerPolicy](./)

<a id="E2E_RequestReferrerPolicy_UnsafeUrl"></a>

### UnsafeUrl


```csharp
UnsafeUrl = 8
```


Send the full referrer URL always, including cross-origin requests and downgrades.

**Value:** [RequestReferrerPolicy](./)
