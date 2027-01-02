---
title: "NativeReview"
description: "A review by a model that reads video itself (upstream's native)."
editUrl: false
prev: false
next: false
sidebar:
  label: "NativeReview"
  hidden: true
---

<a id="E2E_Experimental_VideoReview_NativeReview"></a>

Namespace: [E2E.Experimental.VideoReview](/api/E2E.Experimental.VideoReview/)


```csharp
public sealed record NativeReview : IEquatable<NativeReview>
```


A review by a model that reads video itself (upstream's `native`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;NativeReview&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.VideoReview/VideoReviewTypes.cs)

## Properties

<a id="E2E_Experimental_VideoReview_NativeReview_AllowUnredactedUpload_"></a>
<a id="E2E_Experimental_VideoReview_NativeReview_AllowUnredactedUpload"></a>

### AllowUnredactedUpload


```csharp
public required bool AllowUnredactedUpload { get; init; }
```


Send both recordings, unmasked, to this provider in one silent, side-by-side MP4. Must be true.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Experimental_VideoReview_NativeReview_Model_"></a>
<a id="E2E_Experimental_VideoReview_NativeReview_Model"></a>

### Model


```csharp
public required string Model { get; init; }
```


A model that reads video, such as `gpt-6.3-astra`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Experimental_VideoReview_NativeReview_Prompt_"></a>
<a id="E2E_Experimental_VideoReview_NativeReview_Prompt"></a>

### Prompt


```csharp
public required string Prompt { get; init; }
```


What the candidate must do, judged against the reference.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Experimental_VideoReview_NativeReview_Provider_"></a>
<a id="E2E_Experimental_VideoReview_NativeReview_Provider"></a>

### Provider


```csharp
public required OpenAIProvider Provider { get; init; }
```


The OpenAI provider, for the upload, the review and the deletion.

**Value:** `OpenAIProvider`
