---
title: "VideoAssertionOptions"
description: "What ToPassVideoReviewAsync compares and who judges it (upstream's VideoAssertionOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "VideoAssertionOptions"
  hidden: true
---

<a id="E2E_Experimental_VideoReview_VideoAssertionOptions"></a>

Namespace: [E2E.Experimental.VideoReview](/api/E2E.Experimental.VideoReview/)


```csharp
public sealed record VideoAssertionOptions : IEquatable<VideoAssertionOptions>
```


What `ToPassVideoReviewAsync` compares and who judges it (upstream's `VideoAssertionOptions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;VideoAssertionOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.VideoReview/VideoReviewTypes.cs)

## Properties

<a id="E2E_Experimental_VideoReview_VideoAssertionOptions_Duration_"></a>
<a id="E2E_Experimental_VideoReview_VideoAssertionOptions_Duration"></a>

### Duration


```csharp
public required TimeSpan Duration { get; init; }
```


Common action length, from 200 to 10000 milliseconds in steps of 40.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Experimental_VideoReview_VideoAssertionOptions_Native_"></a>
<a id="E2E_Experimental_VideoReview_VideoAssertionOptions_Native"></a>

### Native


```csharp
public required NativeReview Native { get; init; }
```


The model that reads the video, and the consent to send it.

**Value:** [NativeReview](/api/E2E.Experimental.VideoReview/NativeReview/)

<a id="E2E_Experimental_VideoReview_VideoAssertionOptions_Reference_"></a>
<a id="E2E_Experimental_VideoReview_VideoAssertionOptions_Reference"></a>

### Reference


```csharp
public required VideoWindow Reference { get; init; }
```


The recording that shows the expected behavior, from the same process.

**Value:** [VideoWindow](/api/E2E.Experimental.VideoReview/VideoWindow/)
