// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>Pixel capture (upstream's <c>web/src/observe.ts</c> and <c>captureStill</c> of <c>capture.ts</c>).</summary>
internal static class WebObserve
{
    // Budget for one observation screenshot, still capped by the operation timeout. A heavy page that cannot produce a frame promptly must
    // cost the observation a moment, not the whole step: the caller degrades to tree-only input rather than failing.
    private const float PixelCaptureTimeoutMs = 10_000;

    // The most one child frame may take to be held still or let go. Upstream's FRAME_TIMEOUT_MS.
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromMilliseconds(2_000);

    // Upstream's HOLD_STILL: a document that cannot be held is captured as it is.
    private static readonly string HoldStill = $$"""
        () => {
          try {
            if (document.documentElement !== null) ({{Masks.PlaceMasks}})();
          } catch {}
        }
        """;

    private static readonly string LetGo = $"() => ({Masks.RemoveMasks})()";

    // Upstream's TOO_LARGE: what Firefox answers for a full page past its screenshot size.
    private static readonly Regex TooLarge = new(
        @"Cannot take screenshot larger than (\d+)",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// Whether this page is held still with the in-page script (<see cref="HoldStillAsync"/>): on Chromium it runs in the engine's isolated
    /// world, as upstream's does, so a page's replaced built-ins cannot break it, and it reaches closed shadow roots. Elsewhere Playwright
    /// holds the page still.
    /// </summary>
    public static bool UsesPageHold(IPage page) => PageWorld.UsesEngineWorld(page);

    /// <summary>
    /// Holds every readable frame of the page still for a screenshot, caret hidden and animations stopped. The main frame's failure is the
    /// caller's; a child frame has a short budget of its own and is captured as it is when it does not answer. Returns the frames to hand
    /// <see cref="LetGoAsync"/>, each with whether it answered.
    /// </summary>
    public static async Task<IReadOnlyList<(IFrame Frame, bool Answered)>> HoldStillAsync(
        IPage page,
        OperationBudget budget
    )
    {
        var frames = await budget.WithinAsync(FrameDocument.ReadableFramesAsync(page.Frames)).ConfigureAwait(false);
        var main = page.MainFrame;
        var childBudget = TimeSpan.FromTicks(Math.Min(FrameTimeout.Ticks, Math.Max(1, budget.Left.Ticks / 2)));
        var children = frames.Where(frame => frame != main).ToList();
        var holding = children.Select(frame => TryRunAsync(frame, HoldStill, childBudget)).ToList();
        try
        {
            await budget.WithinAsync(PageWorld.FrameRunAsync(main, HoldStill)).ConfigureAwait(false);
        }
        catch
        {
            await LetGoAsync(Held(await Task.WhenAll(holding).ConfigureAwait(false))).ConfigureAwait(false);
            throw;
        }

        return Held(await Task.WhenAll(holding).ConfigureAwait(false));

        List<(IFrame, bool)> Held(bool[] answered) => [(main, true), .. children.Zip(answered)];
    }

    /// <summary>
    /// Lets the frames <see cref="HoldStillAsync"/> held go on. Best effort, each frame bounded. A frame that did not answer the hold is told
    /// too, since its hold may still run, but is not waited for.
    /// </summary>
    public static async Task LetGoAsync(IReadOnlyList<(IFrame Frame, bool Answered)> frames)
    {
        var released = frames
            .Select(held => (held.Answered, Task: TryRunAsync(held.Frame, LetGo, FrameTimeout)))
            .ToList();
        await Task.WhenAll(released.Where(one => one.Answered).Select(one => one.Task)).ConfigureAwait(false);
    }

    [SlopwatchSuppress("SW003", "A frame that cannot be held or let go is captured as it is, as upstream's")]
    private static async Task<bool> TryRunAsync(IFrame frame, string script, TimeSpan timeout)
    {
        try
        {
            if (frame.IsDetached)
            {
                return false;
            }

            await PageWorld.FrameRunAsync(frame, script).WaitAsync(timeout).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Captures viewport pixels for an observation, the page held still. <c>Scale = css</c> keeps the image in the CSS pixel space every
    /// observed node rect already uses, which is what lets the runner hit-test a point against the same tree. Upstream's <c>capturePixels</c>.
    /// </summary>
    public static async Task<EngineScreenshot> CapturePixelsAsync(
        IPage page,
        OperationBudget budget,
        ViewportSize viewport,
        bool fullPage = false,
        ScreenshotScale? scale = null,
        Func<IPage, PageScreenshotOptions, Task<byte[]>>? capture = null,
        double? deviceScaleFactor = null
    )
    {
        var pageHold = UsesPageHold(page);
        var held = pageHold ? await HoldStillAsync(page, budget).ConfigureAwait(false) : [];
        Point? scroll = null;
        byte[] png;
        try
        {
            var options = new PageScreenshotOptions
            {
                Type = ScreenshotType.Png,
                Scale =
                    scale == ScreenshotScale.Device
                        ? Microsoft.Playwright.ScreenshotScale.Device
                        : Microsoft.Playwright.ScreenshotScale.Css,
                Animations = pageHold ? ScreenshotAnimations.Allow : ScreenshotAnimations.Disabled,
                // The adopted stylesheet hides the caret where Playwright's own option would write an inline style a hydrating framework flags.
                Caret = Microsoft.Playwright.ScreenshotCaret.Initial,
                FullPage = fullPage,
                Timeout = Math.Max(1, Math.Min(budget.PlaywrightTimeout, PixelCaptureTimeoutMs)),
            };
            scroll = fullPage ? await budget.WithinAsync(PageScrollAsync(page)).ConfigureAwait(false) : null;
            Task<byte[]> Shoot() =>
                budget.WithinAsync(capture is null ? page.ScreenshotAsync(options) : capture(page, options));
            png = pageHold
                ? await Shoot().ConfigureAwait(false)
                : await ScreenshotCaret.WithHiddenCaretAsync(page, Shoot).ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (fullPage && TooLarge.Match(ex.Message) is { Success: true } limit)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "the page is past the "
                    + limit.Groups[1].Value
                    + " pixels on a side the browser paints in one full-page screenshot",
                retryable: false,
                ex
            );
        }
        finally
        {
            await LetGoAsync(held).ConfigureAwait(false);
        }

        // The bytes are the authority on their own size. `Scale = css` is asked for precisely so one image pixel is one CSS pixel, but the
        // ratio is measured rather than assumed: if a capture ever comes back at device scale, reporting the viewport instead would displace
        // every coordinate the model reads off it. A whole page has no width measured at the same moment as the capture (Playwright stops
        // animations first), so there the asked-for scale stands: the device's pixel ratio for a device scale.
        var width = E2E.Pixels.ReadPngSize(png)?.Width ?? viewport.Width;
        var ratio = scroll is not null || viewport.Width <= 0 ? 1 : (double)width / viewport.Width;
        if (scroll is not null && scale == ScreenshotScale.Device)
        {
            // The engine's configured factor, so page script cannot spoof the density a mask or crop is cut at.
            ratio = deviceScaleFactor ?? await DevicePixelRatioAsync(page).ConfigureAwait(false);
        }

        return new EngineScreenshot(png, ratio, scroll);
    }

    /// <summary>How far the page is scrolled, in CSS pixels. Upstream's <c>pageScroll</c>.</summary>
    private static async Task<Point> PageScrollAsync(IPage page) =>
        await PageWorld
            .PageEvaluateAsync<Point>(page, "() => ({ x: window.scrollX, y: window.scrollY })")
            .ConfigureAwait(false);

    /// <summary>The page's device pixel ratio, for a whole page captured at device scale (upstream's <c>pageGeometry</c> dpr).</summary>
    private static async Task<double> DevicePixelRatioAsync(IPage page) =>
        await PageWorld.PageEvaluateAsync<double>(
            page,
            "() => (Number.isFinite(window.devicePixelRatio) && window.devicePixelRatio > 0 ? window.devicePixelRatio : 1)"
        );
}
