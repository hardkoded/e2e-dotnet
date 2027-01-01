---
title: "VideoWindow"
description: "A recorded action on one recording (upstream's VideoWindow)."
editUrl: false
prev: false
next: false
sidebar:
  label: "VideoWindow"
  hidden: true
---

<a id="E2E_Experimental_VideoReview_VideoWindow"></a>

Namespace: [E2E.Experimental.VideoReview](/api/E2E.Experimental.VideoReview/)


```csharp
public sealed record VideoWindow : IEquatable<VideoWindow>
```


A recorded action on one recording (upstream's `VideoWindow`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;VideoWindow&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.VideoReview/VideoReviewTypes.cs)

## Constructors

<a id="E2E_Experimental_VideoReview_VideoWindow__ctor_"></a>
<a id="E2E_Experimental_VideoReview_VideoWindow__ctor_System_Collections_Generic_IReadOnlyList_E2E_RecordedVideo__System_TimeSpan_"></a>

### `VideoWindow(IReadOnlyList<RecordedVideo>, TimeSpan)`


```csharp
public VideoWindow(IReadOnlyList<RecordedVideo> videos, TimeSpan start)
```


Names the window of `videos` that starts at `start`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `videos` | [IReadOnlyList&lt;RecordedVideo&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | The list `screen.StopRecordingAsync()` returned, unchanged, with one local WebM. |
| `start` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) | Start of the aligned action on this recording's own clock, in whole milliseconds. |

## Properties

<a id="E2E_Experimental_VideoReview_VideoWindow_Start_"></a>
<a id="E2E_Experimental_VideoReview_VideoWindow_Start"></a>

### Start


```csharp
public TimeSpan Start { get; init; }
```


Start of the aligned action on this recording's own clock, in whole milliseconds.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Experimental_VideoReview_VideoWindow_Videos_"></a>
<a id="E2E_Experimental_VideoReview_VideoWindow_Videos"></a>

### Videos


```csharp
public IReadOnlyList<RecordedVideo> Videos { get; init; }
```


The list `screen.StopRecordingAsync()` returned, unchanged, with one local WebM.

**Value:** [IReadOnlyList&lt;RecordedVideo&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
