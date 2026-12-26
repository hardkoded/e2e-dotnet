// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// The masked pixels of an observation (upstream's <c>PixelCapture</c>). <see cref="Pixels"/> carries the image, its scale and the
/// number of regions covered (upstream's <c>pixels</c> and <c>maskedRegionCount</c>, as one <see cref="EngineScreenshot"/>).
/// </summary>
/// <param name="Pixels">The image, with every secure field covered.</param>
/// <param name="MaskingProven">Every secure-field probe completed, independently of semantic capture.</param>
internal sealed record PixelCapture(EngineScreenshot Pixels, bool MaskingProven)
{
    /// <summary>How many regions the masks cover (upstream's <c>maskedRegionCount</c>).</summary>
    public int MaskedRegionCount => Pixels.MaskedRegionCount ?? 0;
}

/// <summary>Masked pixel capture for an observation (upstream's <c>web/src/observe.ts</c>).</summary>
internal static class WebObserve
{
    // The fields the page script marks secure.
    private const string SecureFieldSelector = ReadNode.SecureFieldSelector;

    // The same fields inside the closed shadow roots Playwright's own selectors stop at.
    private const string ClosedSecureFieldSelector = PageScript.ClosedShadowSelectorEngine + "=" + SecureFieldSelector;

    // Budget for one masked screenshot, still capped by the operation timeout. A heavy page that cannot produce a frame promptly must
    // cost the observation a moment, not the whole step: the caller degrades to tree-only input rather than failing.
    private const float PixelCaptureTimeoutMs = 10_000;

    // Upstream's TOO_LARGE: what Firefox answers for a full page past its screenshot size.
    private static readonly Regex TooLarge = new(
        @"Cannot take screenshot larger than (\d+)",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// Two mask locators per frame Playwright can reach, covering every secure field: one through light DOM and open shadow roots, one
    /// through the closed roots the reader also walks. Sweeping every frame rather than only the frames an observation walked makes the
    /// masked set a superset of the observed secure set, the direction that is safe. A frame with no readable document shows nothing to
    /// mask, and probing it would wait for its navigation to commit.
    /// </summary>
    public static async Task<List<ILocator>> SecureFieldMasksAsync(IPage page)
    {
        var frames = await FrameDocument.ReadableFramesAsync(page.Frames).ConfigureAwait(false);
        var shadowed = PageWorld.IsPageShadowed(page);
        var closedRoots = !shadowed;
        if (shadowed)
        {
            foreach (var frame in frames)
            {
                if (
                    await PageWorld
                        .FrameEvaluateAsync<bool>(frame, ReadSelector.HasClosedShadowRootsFrameFunction)
                        .ConfigureAwait(false)
                )
                {
                    closedRoots = true;
                    break;
                }
            }
        }

        return frames
            .SelectMany(frame =>
                closedRoots
                    ? new[] { frame.Locator(SecureFieldSelector), frame.Locator(ClosedSecureFieldSelector) }
                    : [frame.Locator(SecureFieldSelector)]
            )
            .ToList();
    }

    /// <summary>
    /// Captures masked viewport pixels. Secure fields are covered before the image leaves the engine and the covered regions are counted, so
    /// the runner can prove the image is at least as redacted as the tree. <c>Scale = css</c> keeps the image in the CSS pixel space every
    /// observed node rect already uses, which is what lets the runner hit-test a point against the same tree.
    /// </summary>
    public static async Task<PixelCapture> CapturePixelsAsync(
        IPage page,
        OperationBudget budget,
        ViewportSize viewport,
        bool fullPage = false,
        ScreenshotScale? scale = null,
        Func<IPage, PageScreenshotOptions, Task<byte[]>>? capture = null,
        double? deviceScaleFactor = null
    )
    {
        var masks = await budget.WithinAsync(SecureFieldMasksAsync(page)).ConfigureAwait(false);

        // A frame that detaches mid-sweep contributes nothing to the count, which can only push the observation toward withholding the image.
        var counts = await budget.WithinAsync(Task.WhenAll(masks.Select(CountAsync))).ConfigureAwait(false);
        Point? scroll = fullPage ? await budget.WithinAsync(PageScrollAsync(page)).ConfigureAwait(false) : null;

        // The adopted stylesheet hides the caret where Playwright's own option would write an inline style a hydrating framework flags.
        var options = new PageScreenshotOptions
        {
            Type = ScreenshotType.Png,
            Scale =
                scale == ScreenshotScale.Device
                    ? Microsoft.Playwright.ScreenshotScale.Device
                    : Microsoft.Playwright.ScreenshotScale.Css,
            Animations = ScreenshotAnimations.Disabled,
            Caret = Microsoft.Playwright.ScreenshotCaret.Initial,
            FullPage = fullPage,
            Timeout = Math.Max(1, Math.Min(budget.PlaywrightTimeout, PixelCaptureTimeoutMs)),
        };
        if (masks.Count > 0)
        {
            options.Mask = masks;
            options.MaskColor = "#000000";
        }

        byte[] png;
        try
        {
            png = await ScreenshotCaret
                .WithHiddenCaretAsync(page, () =>
                    budget.WithinAsync(capture is null ? page.ScreenshotAsync(options) : capture(page, options))
                )
                .ConfigureAwait(false);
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

        // The bytes are the authority on their own size. `Scale = css` is asked for precisely so one image pixel is one CSS pixel, but the
        // ratio is measured rather than assumed: if a capture ever comes back at device scale, reporting the viewport instead would displace
        // every coordinate the model reads off it. A whole page has no width measured at the same moment as the capture (Playwright stops
        // animations first), so there the asked-for scale stands.
        var width = E2E.Pixels.ReadPngSize(png)?.Width ?? viewport.Width;
        // A viewport capture measures the ratio off the image. A whole page has no width measured at the same moment as the capture (Playwright stops
        // animations first), so a requested device scale stands: the device's pixel ratio.
        var ratio = scroll is not null || viewport.Width <= 0 ? 1 : (double)width / viewport.Width;
        if (scroll is not null && scale == ScreenshotScale.Device)
        {
            // The engine's configured factor, so page script cannot spoof the density a mask or crop is cut at.
            ratio = deviceScaleFactor ?? await DevicePixelRatioAsync(page).ConfigureAwait(false);
        }
        return new PixelCapture(
            new EngineScreenshot(png, ratio, counts.Sum(count => count ?? 0), scroll),
            masks.Count > 0 && counts.All(count => count is not null)
        );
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

    // The regions one mask covers, or null when its frame could not say (upstream's Promise.allSettled).
    private static async Task<int?> CountAsync(ILocator mask)
    {
        try
        {
            return await mask.CountAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
