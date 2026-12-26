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
    public static async Task<List<ILocator>> SecureFieldMasksAsync(IPage page) =>
        (await FrameDocument.ReadableFramesAsync(page.Frames).ConfigureAwait(false))
            .SelectMany(frame => new[] { frame.Locator(SecureFieldSelector), frame.Locator(ClosedSecureFieldSelector) })
            .ToList();

    /// <summary>
    /// Whether this page masks secure fields with the in-page overlay: on Chromium the masks run in the engine's isolated world, as
    /// upstream's do, so a page's replaced built-ins and replaced <c>querySelectorAll</c> cannot break them or hide a closed-root field.
    /// </summary>
    public static bool UsesPageMasks(IPage page) => PageWorld.UsesEngineWorld(page);

    /// <summary>The mask overlays placed before a shadowed page's capture, and how many secure-field regions they cover.</summary>
    internal sealed record PageMasks(IReadOnlyList<MaskState> States, IReadOnlyList<int> ClosedRootCounts, int Count)
    {
        public IReadOnlyList<IFrame> Frames { get; init; } = [];
    }

    // Monotonic count of closed roots attached in a document; a change across a capture means a closed root appeared during it.
    private const string ClosedRootCount = """
        () => globalThis[Symbol.for("e2e.closedShadowRoots")]?.count ?? 0
        """;

    private static Task<int> ClosedRootCountAsync(IFrame frame) =>
        PageWorld.FrameEvaluateAsync<int>(frame, ClosedRootCount);

    /// <summary>
    /// Places the in-page masks over every secure field (open and closed shadow roots) in every readable frame of a shadowed page.
    /// The overlay reaches the closed-root record in the main world, where the page's class bindings cannot hide it.
    /// </summary>
    public static async Task<PageMasks> PlacePageMasksAsync(IPage page, OperationBudget budget)
    {
        var frames = await budget.WithinAsync(FrameDocument.ReadableFramesAsync(page.Frames)).ConfigureAwait(false);
        var states = new List<MaskState>();
        var closedRoots = new List<int>();
        var placed = new List<IFrame>();
        try
        {
            foreach (var frame in frames)
            {
                var state = await budget
                    .WithinAsync(
                        PageWorld.FrameEvaluateAsync<MaskState>(frame, Masks.PlaceMasks, ReadNode.SecureFieldSelector)
                    )
                    .ConfigureAwait(false);
                states.Add(state);
                placed.Add(frame);
                closedRoots.Add(await budget.WithinAsync(ClosedRootCountAsync(frame)).ConfigureAwait(false));
            }
        }
        catch
        {
            await RemoveRawAsync(placed).ConfigureAwait(false);
            throw;
        }

        return new PageMasks(states, closedRoots, states.Sum(state => state.Count)) { Frames = placed };
    }

    /// <summary>
    /// Removes the masks and proves the capture was safe: every placed mask stayed whole over the same boxes, no frame lost its
    /// document under the capture, and no secure field or readable frame appeared after the masks were placed.
    /// </summary>
    public static async Task<bool> RemovePageMasksAsync(IPage page, PageMasks placed)
    {
        try
        {
            var readable = await FrameDocument.ReadableFramesAsync(page.Frames).ConfigureAwait(false);
            var before = new Dictionary<IFrame, MaskState>();
            var rootsBefore = new Dictionary<IFrame, int>();
            for (var i = 0; i < placed.Frames.Count && i < placed.States.Count; i++)
            {
                before[placed.Frames[i]] = placed.States[i];
                if (i < placed.ClosedRootCounts.Count)
                {
                    rootsBefore[placed.Frames[i]] = placed.ClosedRootCounts[i];
                }
            }

            var proven = true;
            foreach (var frame in page.Frames)
            {
                if (frame.IsDetached)
                {
                    if (before.ContainsKey(frame))
                    {
                        proven = false;
                    }

                    continue;
                }

                if (!readable.Contains(frame))
                {
                    if (before.ContainsKey(frame))
                    {
                        proven = false;
                    }

                    continue;
                }

                if (!before.ContainsKey(frame))
                {
                    // A readable frame appeared after the masks were placed and could have shown unmasked pixels.
                    proven = false;
                    continue;
                }

                MaskState? after;
                try
                {
                    after = await PageWorld
                        .FrameEvaluateAsync<MaskState?>(frame, Masks.RemoveMasks, ReadNode.SecureFieldSelector)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    proven = false;
                    continue;
                }

                if (before.TryGetValue(frame, out var was))
                {
                    if (after is null || !after.Placed || after.Count != was.Count || after.Boxes != was.Boxes)
                    {
                        proven = false;
                    }
                }
                else if (after is not null && after.Count > 0)
                {
                    // A secure field or a readable frame appeared after the masks were placed.
                    proven = false;
                }
            }

            foreach (var frame in placed.Frames)
            {
                if (!page.Frames.Contains(frame))
                {
                    proven = false;
                }
            }

            return proven;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    [SlopwatchSuppress("SW003", "Best effort while the caller's mask placement failure is the error to report")]
    private static async Task RemoveRawAsync(IEnumerable<IFrame> frames)
    {
        foreach (var frame in frames)
        {
            try
            {
                if (!frame.IsDetached)
                {
                    await PageWorld
                        .FrameEvaluateAsync<MaskState?>(frame, Masks.RemoveMasks, ReadNode.SecureFieldSelector)
                        .ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Best effort while the caller's placement failure is the error to report.
            }
        }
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
        if (UsesPageMasks(page))
        {
            return await CapturePixelsWithPageMasksAsync(
                    page,
                    budget,
                    viewport,
                    fullPage,
                    scale,
                    capture,
                    deviceScaleFactor
                )
                .ConfigureAwait(false);
        }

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

    /// <summary>Captures masked pixels of a page whose built-ins are shadowed, using the in-page masks that reach closed shadow roots.</summary>
    private static async Task<PixelCapture> CapturePixelsWithPageMasksAsync(
        IPage page,
        OperationBudget budget,
        ViewportSize viewport,
        bool fullPage,
        ScreenshotScale? scale,
        Func<IPage, PageScreenshotOptions, Task<byte[]>>? capture,
        double? deviceScaleFactor
    )
    {
        var placed = await PlacePageMasksAsync(page, budget).ConfigureAwait(false);
        Point? scroll = null;
        var options = new PageScreenshotOptions
        {
            Type = ScreenshotType.Png,
            Scale =
                scale == ScreenshotScale.Device
                    ? Microsoft.Playwright.ScreenshotScale.Device
                    : Microsoft.Playwright.ScreenshotScale.Css,
            Animations = ScreenshotAnimations.Allow,
            Caret = Microsoft.Playwright.ScreenshotCaret.Initial,
            FullPage = fullPage,
            Timeout = Math.Max(1, Math.Min(budget.PlaywrightTimeout, PixelCaptureTimeoutMs)),
        };
        byte[] png;
        bool proven;
        try
        {
            try
            {
                scroll = fullPage ? await budget.WithinAsync(PageScrollAsync(page)).ConfigureAwait(false) : null;
                png = await budget
                    .WithinAsync(capture is null ? page.ScreenshotAsync(options) : capture(page, options))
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
        }
        finally
        {
            proven = await RemovePageMasksAsync(page, placed).ConfigureAwait(false);
        }

        if (!proven)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the screenshot was withheld: a secure field or frame appeared or moved after its masks were placed",
                retryable: false
            );
        }

        var width = E2E.Pixels.ReadPngSize(png)?.Width ?? viewport.Width;
        var ratio = scroll is not null || viewport.Width <= 0 ? 1 : (double)width / viewport.Width;
        if (scroll is not null && scale == ScreenshotScale.Device)
        {
            ratio = deviceScaleFactor ?? await DevicePixelRatioAsync(page).ConfigureAwait(false);
        }

        return new PixelCapture(new EngineScreenshot(png, ratio, placed.Count, scroll), true);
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
