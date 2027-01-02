// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Engine.InPage;

namespace E2E.Electron;

/// <summary>
/// Pixels: screenshots of the viewport or the whole page, held still while they are taken. Port of upstream's <c>capture.ts</c>. .NET-only
/// holder name: C# has no free functions.
/// </summary>
internal static partial class Capture
{
    /// <summary>The most pixels on a side one <c>Page.captureScreenshot</c> paints; Chromium's limit for a single compositor frame. Upstream's <c>MAX_CAPTURE_PIXELS</c>.</summary>
    private const int MaxCapturePixels = 16_384;

    // One capture of a page at a time: the hold on the page is shared, and a second capture would end the first one's. Upstream's `captures`.
    private static readonly ConditionalWeakTable<PageTarget, Turns> Captures = new();

    /// <summary>
    /// Adds the pixels of the viewport, or with <paramref name="fullPage"/> of the whole page, to an observation of a read window. Upstream's
    /// <c>withPixels</c>.
    /// </summary>
    public static async Task<EngineSnapshot> WithPixelsAsync(
        WindowRead raw,
        EngineSnapshot snapshot,
        bool fullPage = false,
        ScreenshotScale scale = ScreenshotScale.Css
    )
    {
        // The pixels are of the document the snapshot describes, or the observation is taken again.
        var shot = await Locate
            .InDocumentAsync(raw.Window, raw.Generation, () =>
                CaptureAsync(raw.Window, scale, fullPage ? new EngineScreenshotOptions(true) : null)
            )
            .ConfigureAwait(false);
        var size = ReadPngSize(shot.Image) ?? throw new InvalidOperationException("the window capture is not a PNG");
        var css = shot.Page?.Width
            ?? (await raw.Window.Page.EvaluateAsync<Size>(NodeOps.ViewportSize).ConfigureAwait(false))!.Width;
        var pixels = new ObservationPixels(
            shot.Image,
            "image/png",
            size.Width,
            size.Height,
            css > 0 ? size.Width / css : 1,
            shot.Page is { } page ? new Point(page.ScrollX, page.ScrollY) : null
        );
        return snapshot with { Pixels = pixels };
    }

    /// <summary>
    /// <c>app.screenshot()</c>: the PNG of the window's viewport, or the whole page the region asks for; the session names and writes the
    /// file. Refused with <c>POLICY_DENIED</c> when the window loaded another document while the capture waited its turn. Upstream's
    /// <c>screenshotBytes</c>.
    /// </summary>
    public static async Task<byte[]> ScreenshotBytesAsync(AppWindow window, EngineScreenshotOptions? region = null)
    {
        var generation = window.Page.Generation;
        var shot = await CaptureAsync(window, ScreenshotScale.Device, region).ConfigureAwait(false);
        if (window.Page.Generation != generation)
        {
            throw new ConfigurationException(
                "POLICY_DENIED",
                "the window loaded another document while the screenshot was taken, so the screenshot is withheld"
            );
        }

        return shot.Image;
    }

    /// <summary>
    /// The dimensions out of a PNG's IHDR chunk, which comes first; null for anything else. Upstream's <c>readPngSize</c> from the core
    /// engine package. .NET-only copy: the core's is internal to <c>E2E</c> and exposing it to this assembly would also expose its other
    /// internals, which collide with this assembly's names.
    /// </summary>
    internal static (int Width, int Height)? ReadPngSize(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (data.Length < 24 || !data[..8].SequenceEqual(signature) || !data[12..16].SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data[16..20]);
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data[20..24]);
        return width > 0 && height > 0 ? (width, height) : null;
    }

    /// <summary>One capture of the page at a time. Upstream's <c>capture</c>.</summary>
    private static Task<Shot> CaptureAsync(AppWindow window, ScreenshotScale scale, EngineScreenshotOptions? region)
    {
        var turns = Captures.GetOrCreateValue(window.Page);
        lock (turns)
        {
            var turn = turns
                .Last.ContinueWith(
                    _ => CaptureStillAsync(window, scale, region),
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                )
                .Unwrap();
            turns.Last = turn.ContinueWith(
                static _ => { },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
            return turn;
        }
    }

    // The page is held still, caret hidden and animations stopped, and let go whatever became of the capture. Upstream's `captureStill`.
    private static async Task<Shot> CaptureStillAsync(
        AppWindow window,
        ScreenshotScale scale,
        EngineScreenshotOptions? region
    )
    {
        var page = window.Page;
        await page.EvaluateAsync<System.Text.Json.JsonElement>(Masks.PlaceMasks).ConfigureAwait(false);
        try
        {
            return region is not ({ FullPage: true } or { Clip: not null })
                ? await CaptureViewportAsync(window, scale).ConfigureAwait(false)
                : await CapturePageAsync(window, scale, region).ConfigureAwait(false);
        }
        finally
        {
            await LetGoAsync(page).ConfigureAwait(false);
        }
    }

    // Upstream's `.catch(() => undefined)`: a page that cannot let go keeps the hold until it loads another document.
    private static async Task LetGoAsync(PageTarget page)
    {
        try
        {
            await page.EvaluateAsync<System.Text.Json.JsonElement>(Masks.RemoveMasks).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine(cause.Message);
        }
    }

    /// <summary>The window's viewport as a PNG: one image pixel per CSS pixel, or per device pixel. Upstream's <c>captureViewport</c>.</summary>
    private static async Task<Shot> CaptureViewportAsync(AppWindow window, ScreenshotScale scale)
    {
        var page = window.Page;
        object? clip = null;
        if (scale == ScreenshotScale.Css)
        {
            var metrics = page.Session.SendAsync("Page.getLayoutMetrics");
            var size = page.EvaluateAsync<Size>(NodeOps.ViewportSize);
            var pixelRatio = page.EvaluateAsync<double>(Masks.PixelRatio);
            await Task.WhenAll(metrics, size, pixelRatio).ConfigureAwait(false);
            var layoutMetrics = await metrics.ConfigureAwait(false);
            var scrolled = layoutMetrics.GetProperty("cssVisualViewport");
            var (width, height) = (
                (await size.ConfigureAwait(false))!.Width,
                (await size.ConfigureAwait(false))!.Height
            );
            var ratio = await pixelRatio.ConfigureAwait(false);
            // A clip is in the document's coordinates, so the window's is where the document is scrolled to. It is the window's
            // whole inner size, scrollbars included, as a capture with no clip is. The clip is read in the page's zoomed pixels.
            var zoom =
                scrolled.TryGetProperty("zoom", out var z) && z.ValueKind == System.Text.Json.JsonValueKind.Number
                    ? z.GetDouble()
                    : 1;
            if (ratio != 1)
            {
                clip = new
                {
                    x = (scrolled.GetProperty("pageX").GetDouble() + LeftOverflow(layoutMetrics)) * zoom,
                    y = scrolled.GetProperty("pageY").GetDouble() * zoom,
                    width = width * zoom,
                    height = height * zoom,
                    scale = 1 / ratio,
                };
            }
        }

        var data = await page.CapturedAsync(() =>
                page.Session.SendAsync(
                    "Page.captureScreenshot",
                    clip is null ? new { format = "png" } : new { format = "png", clip }
                )
            )
            .ConfigureAwait(false);
        return new Shot(Convert.FromBase64String(data.GetProperty("data").GetString()!), null);
    }

    /// <summary>
    /// The window's whole page as a PNG, cut to the region's clip: Chromium paints past the viewport without scrolling or resizing the
    /// window. Upstream's <c>capturePage</c>.
    /// </summary>
    private static async Task<Shot> CapturePageAsync(
        AppWindow window,
        ScreenshotScale scale,
        EngineScreenshotOptions region
    )
    {
        var page = window.Page;
        var metricsTask = page.Session.SendAsync("Page.getLayoutMetrics");
        var pixelRatio = page.EvaluateAsync<double>(Masks.PixelRatio);
        await Task.WhenAll(metricsTask, pixelRatio).ConfigureAwait(false);
        var metrics = await metricsTask.ConfigureAwait(false);
        var ratio = await pixelRatio.ConfigureAwait(false);
        var content = metrics.GetProperty("cssContentSize");
        var scrolled = metrics.GetProperty("cssVisualViewport");
        var whole = new Box(
            0,
            0,
            Math.Ceiling(content.GetProperty("width").GetDouble()),
            Math.Ceiling(content.GetProperty("height").GetDouble())
        );
        var kept = whole;
        if (region.Clip is { } requested)
        {
            var inside = Overlap(new Box(requested.X, requested.Y, requested.Width, requested.Height), whole);
            if (inside is null)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"screenshot clip {{ x: {requested.X}, y: {requested.Y}, width: {requested.Width}, height: {requested.Height} }} is outside the {whole.Width}x{whole.Height} page"
                    )
                );
            }

            kept = inside.Value;
        }

        // Past this many image pixels on a side, Chromium repeats the start of the page instead of painting the rest.
        var factor = scale == ScreenshotScale.Css ? 1 : ratio;
        var outputWidth = kept.Width * factor;
        var outputHeight = kept.Height * factor;
        if (Math.Max(outputWidth, outputHeight) > MaxCapturePixels)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"a {Math.Ceiling(outputWidth)}x{Math.Ceiling(outputHeight)} capture is past the {MaxCapturePixels} pixels on a side Electron paints in one screenshot; capture a clip of the page"
                )
            );
        }

        // The clip is read in the page's zoomed pixels, and `devicePixelRatio` counts the zoom too.
        var zoom =
            scrolled.TryGetProperty("zoom", out var z) && z.ValueKind == System.Text.Json.JsonValueKind.Number
                ? z.GetDouble()
                : 1;
        var clip = new
        {
            x = kept.X * zoom,
            y = kept.Y * zoom,
            width = kept.Width * zoom,
            height = kept.Height * zoom,
            scale = scale == ScreenshotScale.Css ? 1 / ratio : 1,
        };
        try
        {
            var data = await page.CapturedAsync(() =>
                    page.Session.SendAsync(
                        "Page.captureScreenshot",
                        new
                        {
                            format = "png",
                            clip,
                            captureBeyondViewport = true,
                        }
                    )
                )
                .ConfigureAwait(false);
            return new Shot(
                Convert.FromBase64String(data.GetProperty("data").GetString()!),
                new PageShot(
                    kept.Width,
                    scrolled.GetProperty("pageX").GetDouble() + LeftOverflow(metrics),
                    scrolled.GetProperty("pageY").GetDouble()
                )
            );
        }
        finally
        {
            // Chromium can reset touch emulation on `captureBeyondViewport: true`, so re-apply it after full-page screenshots.
            // The screenshot stands either way: a window that refuses fails its next step instead.
            if (page.EmulatesTouch && !page.IsClosed())
            {
                try
                {
                    await DevTools.EmulateTouchAsync(page.Session).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Upstream's .catch(...): a window that refuses fails its next step instead.
                catch (Exception cause)
#pragma warning restore CA1031
                {
                    if (!ElectronErrors.ClosedWindow(cause) && !page.IsClosed())
                    {
                        page.FailTouchEmulation(
                            TouchEmulationScope.Window,
                            DevTools.TouchEmulationError(TouchEmulationScope.Window, cause)
                        );
                    }
                }
            }
        }
    }

    /// <summary>
    /// How far the page overflows to the left of where it starts, as a right-to-left one does, in CSS pixels; a capture's coordinates start
    /// that far left of the viewport at rest. Upstream's inline <c>layout.pageX - visual.pageX &gt;= 1</c> test.
    /// </summary>
    private static double LeftOverflow(System.Text.Json.JsonElement metrics)
    {
        var visual = metrics.GetProperty("cssVisualViewport");
        var layout = metrics.GetProperty("cssLayoutViewport");
        return layout.GetProperty("pageX").GetDouble() - visual.GetProperty("pageX").GetDouble() >= 1
            ? metrics.GetProperty("cssContentSize").GetProperty("width").GetDouble()
                - visual.GetProperty("clientWidth").GetDouble()
            : 0;
    }

    /// <summary>The part of <paramref name="box"/> inside <paramref name="bounds"/>; null when none of it is. Upstream's <c>overlap</c>.</summary>
    private static Box? Overlap(Box box, Box bounds)
    {
        var x = Math.Max(box.X, bounds.X);
        var y = Math.Max(box.Y, bounds.Y);
        var width = Math.Min(box.X + box.Width, bounds.X + bounds.Width) - x;
        var height = Math.Min(box.Y + box.Height, bounds.Y + bounds.Height) - y;
        return width > 0 && height > 0 ? new Box(x, y, width, height) : null;
    }

    private sealed class Turns
    {
        public Task Last = Task.CompletedTask;
    }

    /// <summary>A capture's pixels and, on a whole page, how many CSS pixels wide they are and how far the page is scrolled. Upstream's <c>Shot</c>.</summary>
    private sealed record Shot(byte[] Image, PageShot? Page);

    private sealed record PageShot(double Width, double ScrollX, double ScrollY);
}
