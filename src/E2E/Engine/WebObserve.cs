// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Internal;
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

    // The most a child frame's web fonts are waited for. Upstream's FONTS_TIMEOUT_MS.
    private static readonly TimeSpan FontsTimeout = TimeSpan.FromMilliseconds(5_000);

    // Upstream's FONTS_LOADING: the layout read starts the loads that styles asked for and the page has not begun.
    private const string FontsLoading = """
        () => {
          document.documentElement?.getBoundingClientRect();
          return [...document.fonts].some((face) => face.status === 'loading');
        }
        """;

    // Upstream's FONTS_SETTLED, with the bound of upstream's `frameFontsLoaded`: a font that never loads does not keep the page waiting.
    private const string FontsSettled = """
        async (waitMs) => {
          const fonts = document.fonts;
          const loading = () => {
            document.documentElement?.getBoundingClientRect();
            return [...fonts].filter((face) => face.status === 'loading');
          };
          const loaded = async () => {
            for (let faces = loading(); faces.length > 0; faces = loading()) {
              await Promise.all(faces.map((face) => face.loaded.catch(() => undefined)));
            }
          };
          await Promise.race([fonts.ready, loaded(), new Promise((resolve) => setTimeout(resolve, waitMs))]);
        }
        """;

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
    /// Waits for the web fonts the page's child frames are loading, since Playwright's screenshot waits for the main frame's only. A frame too
    /// busy to answer, or a font that never loads, is captured as it is. Upstream's <c>settleFonts</c>, its child-frame half.
    /// </summary>
    public static async Task SettleFrameFontsAsync(IPage page, OperationBudget budget)
    {
        var children = page.Frames.Where(frame => frame.ParentFrame is not null).ToList();
        if (children.Count == 0)
        {
            return;
        }

        var half = TimeSpan.FromTicks(Math.Max(1, budget.Left.Ticks / 2));
        var probe = TimeSpan.FromTicks(Math.Min(FrameTimeout.Ticks, half.Ticks));
        var wait = TimeSpan.FromTicks(Math.Max(TimeSpan.TicksPerMillisecond, Math.Min(FontsTimeout.Ticks, half.Ticks)));
        await budget
            .WithinAsync(Task.WhenAll(children.Select(frame => FrameFontsLoadedAsync(frame, probe, wait))))
            .ConfigureAwait(false);
    }

    // Upstream's `frameFontsLoaded`, bounded as a whole by `wait`.
    [SlopwatchSuppress("SW003", "A frame whose fonts cannot be waited for is captured as it is, as upstream's")]
    private static async Task FrameFontsLoadedAsync(IFrame frame, TimeSpan probe, TimeSpan wait)
    {
        async Task WaitAsync()
        {
            if (await PageWorld.FrameEvaluateAsync<bool>(frame, FontsLoading).WaitAsync(probe).ConfigureAwait(false))
            {
                await PageWorld.FrameRunAsync(frame, FontsSettled, wait.TotalMilliseconds).ConfigureAwait(false);
            }
        }

        try
        {
            await WaitAsync().WaitAsync(wait).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Captured as it is.
        }
    }

    /// <summary>
    /// How far a page overflows to the left of where it starts, as a right-to-left one does, in CSS pixels: Chromium's whole-page image starts
    /// that far left of the viewport at rest. Zero on the other browsers, whose whole-page image starts at the viewport. Upstream's
    /// <c>leftOverflow</c>.
    /// </summary>
    public static async Task<double> LeftOverflowAsync(IPage page, OperationBudget budget)
    {
        if (!PageWorld.UsesEngineWorld(page))
        {
            return 0;
        }

        var opening = page.Context.NewCDPSessionAsync(page);
        ICDPSession session;
        try
        {
            session = await budget.WithinAsync(opening).ConfigureAwait(false);
        }
        catch
        {
            // A session that arrives after the budget ran out is detached when it does.
            _ = opening.ContinueWith(
                static late => FrameUpright.DetachQuietlyAsync(late.Result),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default
            );
            throw;
        }

        try
        {
            var metrics = (
                await budget.WithinAsync(session.SendAsync("Page.getLayoutMetrics")).ConfigureAwait(false)
            )!.Value;
            var visual = metrics.GetProperty("cssVisualViewport");
            var layout = metrics.GetProperty("cssLayoutViewport");
            return layout.GetProperty("pageX").GetDouble() - visual.GetProperty("pageX").GetDouble() >= 1
                ? metrics.GetProperty("cssContentSize").GetProperty("width").GetDouble()
                    - visual.GetProperty("clientWidth").GetDouble()
                : 0;
        }
        finally
        {
            await FrameUpright.DetachQuietlyAsync(session).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// <paramref name="shoot"/> with <paramref name="options"/> of a viewport capture, or, on a page that overflows to the left, with options
    /// that take the part the viewport shows out of the whole page: Playwright measures a viewport capture from the page's left edge, which
    /// such a page does not show. The whole page ends where a scrollbar starts, so a window that draws its scrollbars gets them back blank:
    /// the image keeps the viewport's size.
    /// </summary>
    public static async Task<byte[]> ShootShownAsync(
        IPage page,
        PageScreenshotOptions options,
        OperationBudget budget,
        Func<PageScreenshotOptions, Task<byte[]>> shoot
    )
    {
        var overflow =
            options.FullPage == true || options.Clip is not null
                ? 0
                : await LeftOverflowAsync(page, budget).ConfigureAwait(false);
        if (overflow <= 0)
        {
            return await shoot(options).ConfigureAwait(false);
        }

        var shown = await budget
            .WithinAsync(
                PageWorld.PageEvaluateAsync<ShownViewport>(
                    page,
                    "() => ({ x: window.scrollX, y: window.scrollY, width: window.innerWidth, height: window.innerHeight, ratio: window.devicePixelRatio })"
                )
            )
            .ConfigureAwait(false);
        var png = await shoot(
                new PageScreenshotOptions(options)
                {
                    FullPage = true,
                    Clip = new Clip
                    {
                        X = (float)(shown.X + overflow),
                        Y = (float)shown.Y,
                        Width = (float)shown.Width,
                        Height = (float)shown.Height,
                    },
                }
            )
            .ConfigureAwait(false);
        var scale = options.Scale == Microsoft.Playwright.ScreenshotScale.Css ? 1 : shown.Ratio;
        return Padded(png, (int)Math.Floor(shown.Width * scale), (int)Math.Floor(shown.Height * scale));
    }

    // The image on a white canvas of at least `width` by `height`.
    private static byte[] Padded(byte[] png, int width, int height)
    {
        if (E2E.Pixels.ReadPngSize(png) is not { } size || (size.Width >= width && size.Height >= height))
        {
            return png;
        }

        var image = ImageOps.DecodePng(png);
        var canvas = new RgbaImage(
            Math.Max(width, image.Width),
            Math.Max(height, image.Height),
            new byte[Math.Max(width, image.Width) * Math.Max(height, image.Height) * 4]
        );
        Array.Fill(canvas.Data, (byte)255);
        for (var row = 0; row < image.Height; row++)
        {
            Buffer.BlockCopy(image.Data, row * image.Width * 4, canvas.Data, row * canvas.Width * 4, image.Width * 4);
        }

        return ImageOps.EncodePng(canvas);
    }

    private sealed record ShownViewport(double X, double Y, double Width, double Height, double Ratio);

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
        await SettleFrameFontsAsync(page, budget).ConfigureAwait(false);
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
            if (fullPage)
            {
                var scrolled = await budget.WithinAsync(PageScrollAsync(page)).ConfigureAwait(false);
                var overflow = await LeftOverflowAsync(page, budget).ConfigureAwait(false);
                scroll = new Point(scrolled.X + overflow, scrolled.Y);
            }

            Task<byte[]> Shoot() =>
                ShootShownAsync(page, options, budget, shown =>
                    budget.WithinAsync(capture is null ? page.ScreenshotAsync(shown) : capture(page, shown))
                );
            png = pageHold
                ? await Shoot().ConfigureAwait(false)
                : await ScreenshotCaret.WithHiddenCaretAsync(page, Shoot).ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (fullPage && PastPaintedSize(ex) is { } refused)
        {
            throw refused;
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

    /// <summary>A browser's refusal to paint a whole page that large, as the contract's <c>UNSUPPORTED_CAPABILITY</c>; null for any other failure.</summary>
    public static EngineException? PastPaintedSize(PlaywrightException cause) =>
        TooLarge.Match(cause.Message) is { Success: true } limit
            ? new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "the page is past the "
                    + limit.Groups[1].Value
                    + " pixels on a side the browser paints in one full-page screenshot; capture a clip of the page",
                retryable: false,
                cause
            )
            : null;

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
