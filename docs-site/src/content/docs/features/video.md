---
title: Video and screenshots
description: "Record video of an e2e test attempt in .NET, keep it only on failure, and compare the screen to a stored PNG with a visual snapshot assertion."
sidebar:
  label: "Video & screenshots"
---

## Video

With `video` on, an attempt on the web engine writes `video/001.webm` under `.e2e/results/<result>/attempt-<n>/`. Recording starts without opening the app: the first page `App.OpenAsync()` opens attaches its screencast, and there is no video until a page opens. A screencast belongs to one page, so each later page the attempt opens (after `App.RestartAsync`, `Context.Storage.ClearAsync`, or a reconnect) adds a segment, `video/002.webm` and on, and each segment has the instant it began, `StartedAt`. `retain-on-failure` records every attempt and deletes the video of one that passed. A browser provider that records (Kernel, Revyl) records in place of the screencast, and writes its own file, saved as `video/001.mp4`, or gives a link and no local file. The `.webm` files are the screencast's. `MobileEngine` on a local simulator or emulator records the whole device screen to `video/001.mp4` with agent-device, with the taps shown when `MobileOptions.VideoTouches` is `true` (off by default, so the recording is the plain screen); a hosted device provider that records its devices (`IDeviceProvider.RecordAsync`) records the attempt instead. `new WebEngineOptions { Screencast = new WebScreencastOptions { Size = new WebViewport(960, 540), Quality = 70 } }` sets the frame size and the JPEG quality of the screencast; the size defaults to the page's viewport. A mode set on the target or on a test is required: an engine that cannot record it (`DocumentEngine`, the MAUI DevFlow engine) fails the attempt with `UNSUPPORTED_CAPABILITY` as its session opens. A mode from the config root or `E2E_VIDEO` skips such an engine. The retry modes (`on-first-retry`, `on-all-retries`) need NUnit `[Retry]`; xUnit v3 has no retry, so they record nothing there. A video masks nothing and keeps what the screen showed, secrets included.

## Visual comparison

`ToHaveScreenshotAsync` compares what the app shows against a PNG stored next to the test file. It works on the web engine and on `MobileEngine` over agent-device. `DocumentEngine` fails with `UNSUPPORTED_CAPABILITY`.

```csharp
await Expect.That(Screen).ToHaveScreenshotAsync("checkout.png");
await Expect.That(Screen.GetByRole("button", "Pay")).ToHaveScreenshotAsync("pay-button.png");
await Expect.That(Screen).ToHaveScreenshotAsync("feed.png", new ScreenshotOptions
{
    Mask = [Screen.GetByTestId("timestamp")],
    MaxDiffPixels = 50,
});
```

`Expect.That(Screen)` compares the whole viewport. `Expect.That(locator)` compares the box of its one match, scrolled into view before every capture. A match larger than the viewport is compared whole on an engine that captures the whole page, and only its part inside the viewport on the others or when the page is past the size the browser captures in one screenshot (32,767 pixels on a side in Firefox, and in WebKit on Linux and Windows; 16,384 in Electron). Without a name the screenshot is named after the test, `my-test-title-1`.

**Animated match or mask.** On the web, the capture holds animations, but e2e reads the match's box and each `Mask` box from the running page. So it can't crop or mask an element that an animation moves. A match that never holds still in view fails with `ASSERTION_FAILED`. When the screenshots never match the stored one or each other, the failure names the match or mask that moved between the last two. Compare a container that holds still, cover the element's area with `MaskRegions`, or stop the animation first.

While it captures, the screenshot cancels an endless CSS animation, so the page sees `animationcancel` and not `animationend`, then `animationstart` when the animation goes on from where it was, under the page's `animation-play-state`.

- **Stored at** `<test file>-snapshots/<name>-<target>-<os>.png`, for example `CheckoutTests.cs-snapshots/checkout-web-linux.png`. The test file is the file the call is written in. The OS is `darwin`, `linux`, or `win32`. Commit the files. To keep them somewhere else, or to share one file between operating systems, set [`snapshotPathTemplate`](/reference/config/#where-screenshots-are-stored) in `e2e.config.json`, for example `"__screenshots__/{testFilePath}/{arg}-{target}{ext}"`. A workflow that uploads the screenshots from the project then uploads that folder.
- **Missing.** The first run writes the screenshot and fails. Look at it, commit it, and run again. In CI (`CI` set) nothing is written into the project: the screenshot is attached under `.e2e/results/` at `snapshots/<path in the project>`, so it can be downloaded and committed.
- **Ignore.** `"ignoreSnapshots": true` in `e2e.config.json`, or `E2E_IGNORE_SNAPSHOTS=1 dotnet test` for one run, passes every `ToHaveScreenshotAsync` without comparing, for a machine with no stored screenshots of its own, such as a Mac when CI stores Linux ones. The call still checks its arguments, then passes without reading the screen or a stored screenshot, and `.Not` passes too. Nothing is written, with `E2E_UPDATE_SNAPSHOTS=1` too. A fixture can override `IgnoreSnapshots`.
- **Update.** `E2E_UPDATE_SNAPSHOTS=1 dotnet test` writes each missing or different screenshot and passes. A fixture can also override `UpdateSnapshots`. A stored file that is not a readable PNG, such as a Git LFS pointer that was never pulled, is replaced too; without the update, for `.Not`, or when the file cannot be read from disk, the call fails with `INVALID_ARGUMENT`. Screenshots are per OS, so write CI's from a CI job.
- **Different.** The matcher captures again until one matches or the assertion timeout passes, then fails with the number of differing pixels and three images under `.e2e/results/<result>/attempt-<n>/screenshots/`: `-diff`, `-actual`, and `-expected`.
- **Options.** `Threshold` (0 to 1, default 0.2), `MaxDiffPixels`, `MaxDiffPixelRatio` (the smaller wins when both are set), `Mask`, `MaskRegions`, `MaskColor` (the color of both, `#rrggbb`, default `#ff00ff`), and `Timeout`. On the web and Electron, a hidden match of a `Mask` locator that keeps its box, such as one under `visibility: hidden`, is painted over too, unless it is inside a frame: there a hidden frame hides it, and nothing is painted. `.Not` passes once the screen differs from a stored screenshot.
- **Mask regions.** `MaskRegions` lists rectangles (`ScreenshotClip`) painted over beside the `Mask` boxes, for content no locator reaches, such as part of a canvas: `MaskRegions = [new ScreenshotClip(420, 120, 300, 180)]`. They are measured the way `Clip` is: in CSS pixels, at either `Scale`, from the viewport's top-left corner, or from the page's with `FullPage`, never from the clip's corner or the locator's box, so one region masks the same spot whatever the call keeps. Each region needs finite numbers and a width and height above 0, or the call is `INVALID_ARGUMENT` before the screen is read. The part of a region outside the kept image is left out, and a region with nothing inside it paints nothing. On a locator, a region stays at its viewport coordinates after the match is scrolled into view, so where it falls inside the match depends on the viewport's size and the content above the match; a `Mask` locator stays on its node wherever it sits.
- **Secrets.** A screenshot shows the screen as drawn: nothing is painted over on its own, a password field included (a browser draws one as dots). After a test fills a `Secret`, the matcher still compares. A secret the app renders in plain text is in the image, so cover it with `Mask` or `MaskRegions`.

## Video review (experimental)

A screenshot can miss a panel that disappears during a transition. `ToPassVideoReviewAsync` records the same action on two versions of your app, a reference and a candidate, and asks a model that reads video whether the candidate still does what your prompt says. It needs a model because a pixel comparison can't judge a prompt, and an upload because the model reads only files its provider holds. For a fixed picture use `ToHaveScreenshotAsync`, which compares locally. The API may change.

It is in the separate `E2E.VideoReview` package, and on an expectation only in a file that imports `E2E.Experimental.VideoReview`.

```bash
dotnet add package E2E.VideoReview
export OPENAI_API_KEY=<key>
export E2E_FFMPEG_PATH=/usr/local/bin/ffmpeg
```

`E2E_FFMPEG_PATH` is the absolute path of a trusted `ffmpeg` with `libx264` and `libvpx-vp9`, with `ffprobe` in the same directory.

```csharp
using E2E.Experimental.VideoReview;
using Vercel.AI.OpenAI;

var duration = TimeSpan.FromMilliseconds(2800);

async Task<VideoWindow> RecordAsync(string route)
{
    await Screen.NavigateAsync(route);
    var checkout = Screen.GetByRole("button", "Check out");
    await Expect.That(checkout).ToBeVisibleAsync();
    await Screen.StartRecordingAsync();
    var actionAt = DateTimeOffset.UtcNow;
    await checkout.TapAsync();
    await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("Complete");
    // The recording must cover the whole window, however fast the checkout was.
    var left = duration + TimeSpan.FromMilliseconds(200) - (DateTimeOffset.UtcNow - actionAt);
    if (left > TimeSpan.Zero)
    {
        await Task.Delay(left);
    }

    var videos = await Screen.StopRecordingAsync();
    var startedAt = DateTimeOffset.Parse(videos[0].StartedAt, CultureInfo.InvariantCulture);
    return new VideoWindow(videos, TimeSpan.FromMilliseconds((long)(actionAt - startedAt).TotalMilliseconds));
}

var reference = await RecordAsync("/reference");
var candidate = await RecordAsync("/candidate");
await Expect.That(candidate).ToPassVideoReviewAsync(new VideoAssertionOptions
{
    Reference = reference,
    Duration = duration,
    Native = new NativeReview
    {
        Provider = OpenAIProvider.Create(),
        Model = "gpt-6.3-astra",
        Prompt = "The checkout panel stays visible throughout the transition.",
        AllowUnredactedUpload = true,
    },
});
```

**This sends the prompt and both video windows, unmasked, to the provider, and may incur charges.** Use it only on a test app with test data, never in a run that drives a real account. Keep the locator checks: a model can miss a defect or report one that isn't there.

### Requirements

| Requirement | Rule |
| --- | --- |
| Model | An OpenAI Responses model that reads video, such as `gpt-6.3-astra`. Others are `MODEL_UNAVAILABLE` before anything is prepared. |
| Recording | The list `Screen.StopRecordingAsync()` returned, unchanged, with one local WebM the web engine recorded from an HTTP(S) app. Set the test's `video` to `off`. A copy of the list, a split recording, a hosted link or an edited file is `INVALID_ARGUMENT`. |
| Size and length | Up to 1280x720, 500 frames (about 19 seconds) and 32 MiB, both of the same size. For a larger or taller viewport set `WebEngineOptions.Screencast.Size`. |
| Window | `Start` is on the recording's own clock, in whole milliseconds. `Duration` is 200 to 10000 ms in steps of 40. Each window ends before the recording stops and before its page is closed or replaced. |
| Secrets | A process that has declared or learned an app secret or password is refused with `POLICY_DENIED`, even after that session closed. Provider keys don't count. |

### Verdict and errors

`.Not` passes on a verified defect. The assertion runs once: it is refused inside `ToPassAsync` and `Expect.Poll`. `Expect.Soft(Screen, window)` keeps an `ASSERTION_FAILED`.

| Code | When |
| --- | --- |
| `ASSERTION_FAILED` | The verdict fails the assertion. The message gives the defect's time range and the model's one-sentence reason. |
| `ASSERTION_INCONCLUSIVE` | The model answered `uncertain`. |
| `MODEL_OUTPUT_INVALID` | The model did not read every frame at 25 fps, stopped early, or gave an invalid verdict. |
| `MODEL_REFUSED` | The model refused the request. |
| `MODEL_PROVIDER_FAILED` | The upload or the review failed, or the provider did not confirm the deletion. |
| `UNSUPPORTED_CAPABILITY` | `E2E_FFMPEG_PATH` does not name an `ffmpeg`, or a tool was not found. |

The upload's deletion is requested after every review, also one that fails or is cancelled, and a deletion the provider does not confirm fails with `MODEL_PROVIDER_FAILED`. A file that was not deleted, as when the process is killed, is set to expire after an hour. The request sets `store: false` and stays out of `--ai-trace`.

