---
title: "VideoReviewExpectations"
description: "The experimental video matcher. It is on an expectation only where this namespace is imported, as upstream's is only once a test imports e2e/experimental/vid..."
editUrl: false
prev: false
next: false
sidebar:
  label: "VideoReviewExpectations"
  hidden: true
---

<a id="E2E_Experimental_VideoReview_VideoReviewExpectations"></a>

Namespace: [E2E.Experimental.VideoReview](/api/E2E.Experimental.VideoReview/)


```csharp
public static class VideoReviewExpectations
```


The experimental video matcher. It is on an expectation only where this namespace is imported, as upstream's is only once a test imports
`e2e/experimental/video-review`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.VideoReview/VideoReviewExpectations.cs)

## Methods

<a id="E2E_Experimental_VideoReview_VideoReviewExpectations_ToPassVideoReviewAsync_"></a>
<a id="E2E_Experimental_VideoReview_VideoReviewExpectations_ToPassVideoReviewAsync_E2E_SoftValueExpectation_E2E_Experimental_VideoReview_VideoWindow__E2E_Experimental_VideoReview_VideoAssertionOptions_System_Threading_CancellationToken_"></a>

### `ToPassVideoReviewAsync(SoftValueExpectation<VideoWindow>, VideoAssertionOptions, CancellationToken)`


```csharp
public static Task ToPassVideoReviewAsync(this SoftValueExpectation<VideoWindow> expectation, VideoAssertionOptions options, CancellationToken cancellationToken = default)
```


`ToPassVideoReviewAsync`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expectation` | `SoftValueExpectation<VideoWindow>` |  |
| `options` | [VideoAssertionOptions](/api/E2E.Experimental.VideoReview/VideoAssertionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Experimental_VideoReview_VideoReviewExpectations_ToPassVideoReviewAsync_E2E_ValueExpectation_E2E_Experimental_VideoReview_VideoWindow__E2E_Experimental_VideoReview_VideoAssertionOptions_System_Threading_CancellationToken_"></a>

### `ToPassVideoReviewAsync(ValueExpectation<VideoWindow>, VideoAssertionOptions, CancellationToken)`


```csharp
public static Task ToPassVideoReviewAsync(this ValueExpectation<VideoWindow> expectation, VideoAssertionOptions options, CancellationToken cancellationToken = default)
```


Experimental. Reviews the recorded action once against a reference, using native video with explicit upload consent. Both windows are
encoded side by side with the ffmpeg `E2E_FFMPEG_PATH` names, uploaded, and judged. Then the upload's deletion is requested: one the
provider does not confirm fails with `MODEL_PROVIDER_FAILED`, and the file may stay there until it expires. Never retried, and
refused inside `ToPassAsync` and `expect.poll`. Negated, it passes on a verified defect. Upstream's `toPassVideoReview`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expectation` | `ValueExpectation<VideoWindow>` |  |
| `options` | [VideoAssertionOptions](/api/E2E.Experimental.VideoReview/VideoAssertionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `ASSERTION_FAILED` when the verdict fails the assertion. |
| [AgentException](/api/E2E/AgentException/) | `ASSERTION_INCONCLUSIVE`, `POLICY_DENIED`, or a `MODEL_*` code. |
