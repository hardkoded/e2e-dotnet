// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using E2E.Electron.InPage;
using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// Pixels: screenshots of the viewport or the whole page with every password field and nested document painted over, withheld when the
/// window holds one no mask reaches. Port of upstream's <c>capture.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static partial class Capture
{
    /// <summary>Everything that can hold a secure value or show another document in a screenshot: masked, or the capture is not taken. Upstream's <c>MASKED_SELECTOR</c>.</summary>
    private static readonly string MaskedSelector = string.Join(
        ", ",
        new[] { "input[type=password i]" }.Concat(Snapshot.MaskedTags.Select(tag => tag.ToLowerInvariant()))
    );

    /// <summary>The most pixels on a side one <c>Page.captureScreenshot</c> paints; Chromium's limit for a single compositor frame. Upstream's <c>MAX_CAPTURE_PIXELS</c>.</summary>
    private const int MaxCapturePixels = 16_384;

    private const string Unread =
        "the window's document could not be read to check what its masks cover, so the screenshot is withheld";

    // One capture of a page at a time: the masks are the page's, and a second capture would take the first one's away. Upstream's `captures`.
    private static readonly ConditionalWeakTable<PageTarget, Turns> Captures = new();

    /// <summary>
    /// Adds the pixels of the viewport, or with <paramref name="fullPage"/> of the whole page, to an observation of a read window, or leaves
    /// them out when they are withheld. Upstream's <c>withPixels</c>.
    /// </summary>
    public static async Task<EngineSnapshot> WithPixelsAsync(
        DevTools devtools,
        WindowRead raw,
        EngineSnapshot snapshot,
        bool fullPage = false
    )
    {
        // The pixels are of the document the snapshot describes, or the observation is taken again.
        var capture = await Locate
            .InDocumentAsync(raw.Window, raw.Generation, async () =>
                await MaskedCaptureAsync(
                        devtools,
                        raw.Window,
                        await UnmaskableAsync(devtools, raw.Window).ConfigureAwait(false),
                        Scale.Css,
                        fullPage ? new EngineScreenshotOptions() : null
                    )
                    .ConfigureAwait(false)
            )
            .ConfigureAwait(false);
        if (capture.Withheld is not null)
        {
            return snapshot with { MaskedRegionCount = capture.Masked };
        }

        var shot = capture.Shot!;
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
        return snapshot with { Pixels = pixels, MaskedRegionCount = capture.Masked };
    }

    /// <summary>
    /// <c>app.screenshot(label)</c>: the window's viewport, or the whole page the region asks for, with its masks painted over, written
    /// under the attempt's artifacts as <c>screenshots/&lt;n&gt;-&lt;label&gt;.png</c>. Refused with <c>POLICY_DENIED</c> when the capture is
    /// withheld, when <paramref name="refused"/> says why the window is not one to capture, or when the window loaded another document while
    /// the capture waited its turn: the pixels are of the document <paramref name="refused"/> approved, or none are kept. Upstream's
    /// <c>screenshotFile</c>.
    /// </summary>
    public static async Task<string> ScreenshotFileAsync(
        DevTools devtools,
        AppWindow window,
        string artifactsDir,
        string name,
        Func<string?> refused,
        EngineScreenshotOptions? region = null
    )
    {
        var before = refused();
        if (before is not null)
        {
            throw new ConfigurationException("POLICY_DENIED", before);
        }

        var generation = window.Page.Generation;
        var capture = await MaskedCaptureAsync(
                devtools,
                window,
                await UnmaskableAsync(devtools, window).ConfigureAwait(false),
                Scale.Device,
                region
            )
            .ConfigureAwait(false);
        if (capture.Withheld is not null)
        {
            throw new ConfigurationException("POLICY_DENIED", capture.Withheld);
        }

        if (window.Page.Generation != generation)
        {
            throw new ConfigurationException(
                "POLICY_DENIED",
                "the window loaded another document while the screenshot was taken, so the screenshot is withheld"
            );
        }

        var after = refused();
        if (after is not null)
        {
            throw new ConfigurationException("POLICY_DENIED", after);
        }

        var relative = $"screenshots/{name}";
        var absolute = Path.Combine(artifactsDir, "screenshots", name);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        // .NET-only: written through a unique temporary name, then moved, so a failed write leaves no partial PNG at the final path.
        var temporary = $"{absolute}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, capture.Shot!.Image).ConfigureAwait(false);
            File.Move(temporary, absolute, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        return relative;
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

    /// <summary>A screenshot's file name: its number in the attempt and a label that cannot turn into a path (letters, digits, dashes). Upstream's <c>screenshotName</c>.</summary>
    public static string ScreenshotName(int counter, string? label)
    {
        var safe = "";
        if (label is not null)
        {
            safe = UnsafeRun().Replace(label, "-");
            safe = EdgeRun().Replace(safe, "");
            safe = safe.Length > 60 ? safe[..60] : safe;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{counter:D3}") + (safe == "" ? "" : $"-{safe}") + ".png";
    }

    [GeneratedRegex("[^A-Za-z0-9._-]+", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex UnsafeRun();

    [GeneratedRegex("^[-.]+|[-.]+$", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex EdgeRun();

    /// <summary>
    /// How many password fields and nested documents in the window's document no selector mask reaches; see
    /// <see cref="DomSnapshot.UnmaskableCount"/>. Null when the document could not be read: nothing is then known to be masked. Upstream's
    /// <c>unmaskable</c>.
    /// </summary>
    private static async Task<int?> UnmaskableAsync(DevTools devtools, AppWindow window) =>
        (await devtools.SnapshotAsync(window.Page).ConfigureAwait(false))?.UnmaskableCount();

    private static string OutOfReach(int count)
    {
        var plural = count == 1 ? "" : "s";
        return $"the window shows {count} password field{plural} or nested document{plural} inside a closed shadow root, which no mask reaches, so the screenshot is withheld";
    }

    /// <summary>
    /// The one way pixels leave a window: every password field and nested document painted over, and nothing returned when one sits in a
    /// closed shadow root, out of every selector's reach. <paramref name="unmaskableBefore"/> is that count from a read the caller already
    /// has. The app may render such an element while the capture runs, inside a closed shadow root or beside the masks already placed, so the
    /// document is read again before the pixels go out. Upstream's <c>maskedCapture</c>.
    /// </summary>
    private static Task<MaskedCapture> MaskedCaptureAsync(
        DevTools devtools,
        AppWindow window,
        int? unmaskableBefore,
        Scale scale,
        EngineScreenshotOptions? region
    )
    {
        var turns = Captures.GetOrCreateValue(window.Page);
        lock (turns)
        {
            var turn = turns
                .Last.ContinueWith(
                    _ => CaptureUnderMasksAsync(devtools, window, unmaskableBefore, scale, region),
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

    private static async Task<MaskedCapture> CaptureUnderMasksAsync(
        DevTools devtools,
        AppWindow window,
        int? unmaskableBefore,
        Scale scale,
        EngineScreenshotOptions? region
    )
    {
        var page = window.Page;
        if (unmaskableBefore is null)
        {
            return new MaskedCapture((await RemoveAsync(page).ConfigureAwait(false))!.Count, null, Unread);
        }

        if (unmaskableBefore > 0)
        {
            return new MaskedCapture(
                (await RemoveAsync(page).ConfigureAwait(false))!.Count,
                null,
                OutOfReach(unmaskableBefore.Value)
            );
        }

        var placed = (await page.EvaluateAsync<MaskState>(Masks.PlaceMasks, MaskedSelector).ConfigureAwait(false))!;
        var masked = placed.Count;
        Shot shot;
        MaskState? after;
        try
        {
            shot = region is null
                ? await CaptureViewportAsync(window, scale).ConfigureAwait(false)
                : await CapturePageAsync(window, scale, region).ConfigureAwait(false);
        }
        finally
        {
            // The masks never outlive the capture, whatever became of it.
            after = await RemoveQuietlyAsync(page).ConfigureAwait(false);
        }

        // A document that navigated or reloaded under the capture took its masks with it: the image may show the new one bare.
        if (!placed.Placed)
        {
            return new MaskedCapture(
                masked,
                null,
                "a mask did not cover the password field or nested document it was placed over, so the screenshot is withheld"
            );
        }

        if (after?.Placed != true)
        {
            return new MaskedCapture(
                masked,
                null,
                "the masks did not last through the screenshot (the window loaded another document, or the page removed them), so the screenshot is withheld"
            );
        }

        var unmaskableAfter = await UnmaskableAsync(devtools, window).ConfigureAwait(false);
        if (unmaskableAfter is null)
        {
            return new MaskedCapture(masked, null, Unread);
        }

        if (unmaskableAfter > 0)
        {
            return new MaskedCapture(masked, null, OutOfReach(unmaskableAfter.Value));
        }

        if (after.Count > masked)
        {
            return new MaskedCapture(
                masked,
                null,
                "a password field or nested document appeared while the screenshot was taken, after its masks were placed, so the screenshot is withheld"
            );
        }

        // A mask is painted where its element was measured: one a script moved since may show beside its mask.
        if (after.Boxes != placed.Boxes)
        {
            return new MaskedCapture(
                masked,
                null,
                "a password field or nested document moved while the screenshot was taken, out from under its mask, so the screenshot is withheld"
            );
        }

        return new MaskedCapture(masked, shot, null);
    }

    private static Task<MaskState?> RemoveAsync(PageTarget page) =>
        page.EvaluateAsync<MaskState>(Masks.RemoveMasks, MaskedSelector);

    // Upstream's `.catch(() => undefined)`: a page that cannot say what is left of its masks answers nothing.
    private static async Task<MaskState?> RemoveQuietlyAsync(PageTarget page)
    {
        try
        {
            return await RemoveAsync(page).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure: the masks' state is then unknown.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>The window's viewport as a PNG: one image pixel per CSS pixel, or per device pixel. Upstream's <c>captureViewport</c>.</summary>
    private static async Task<Shot> CaptureViewportAsync(AppWindow window, Scale scale)
    {
        var page = window.Page;
        object? clip = null;
        if (scale == Scale.Css)
        {
            var metrics = page.Session.SendAsync("Page.getLayoutMetrics");
            var size = page.EvaluateAsync<Size>(NodeOps.ViewportSize);
            var pixelRatio = page.EvaluateAsync<double>(Masks.PixelRatio);
            await Task.WhenAll(metrics, size, pixelRatio).ConfigureAwait(false);
            var scrolled = (await metrics.ConfigureAwait(false)).GetProperty("cssVisualViewport");
            var (width, height) = (
                (await size.ConfigureAwait(false))!.Width,
                (await size.ConfigureAwait(false))!.Height
            );
            var ratio = await pixelRatio.ConfigureAwait(false);
            // A clip is in the document's coordinates, so the window's is where the document is scrolled to. It is the window's
            // whole inner size, scrollbars included, as a capture with no clip is.
            if (ratio != 1)
            {
                clip = new
                {
                    x = scrolled.GetProperty("pageX").GetDouble(),
                    y = scrolled.GetProperty("pageY").GetDouble(),
                    width,
                    height,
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
    /// window. A fixed element, the masks among them, lands where it shows at the current scroll, the same place in the page as the element it
    /// covers. Upstream's <c>capturePage</c>.
    /// </summary>
    private static async Task<Shot> CapturePageAsync(AppWindow window, Scale scale, EngineScreenshotOptions region)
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
        var factor = scale == Scale.Css ? 1 : ratio;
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
            scale = scale == Scale.Css ? 1 / ratio : 1,
        };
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
                scrolled.GetProperty("pageX").GetDouble(),
                scrolled.GetProperty("pageY").GetDouble()
            )
        );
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

    /// <summary>Whether a capture is in CSS pixels or in device pixels. Upstream's <c>'css' | 'device'</c>.</summary>
    private enum Scale
    {
        Css,
        Device,
    }

    private sealed class Turns
    {
        public Task Last = Task.CompletedTask;
    }

    /// <summary>A capture's pixels and, on a whole page, how many CSS pixels wide they are and how far the page is scrolled. Upstream's <c>Shot</c>.</summary>
    private sealed record Shot(byte[] Image, PageShot? Page);

    private sealed record PageShot(double Width, double ScrollX, double ScrollY);

    /// <summary>A capture with its masks painted over, or why it is withheld; <c>Masked</c> says how many regions the masks cover either way. Upstream's <c>MaskedCapture</c>.</summary>
    private sealed record MaskedCapture(int Masked, Shot? Shot, string? Withheld);
}
