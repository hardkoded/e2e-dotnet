// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;

namespace E2E.Internal;

/// <summary>The part of the screen a screenshot keeps: the viewport or the whole page, cut to a clip when there is one. Upstream's <c>ScreenshotRegion</c> (<c>internal/screenshot-region.ts</c>).</summary>
/// <param name="FullPage">The whole scrollable page rather than the viewport.</param>
/// <param name="Clip">In CSS pixels from the viewport's top-left corner, or the page's with <paramref name="FullPage"/>.</param>
internal sealed record ScreenshotRegion(bool FullPage, BoundingBox? Clip);

/// <summary>
/// The part of the screen a screenshot keeps, as <c>app.screenshot()</c> and <c>toHaveScreenshot</c> take it, and the cut of an engine's
/// screenshot file. Upstream's <c>internal/screenshot-region.ts</c>.
/// </summary>
internal static class ScreenshotRegions
{
    /// <summary>The <c>fullPage</c> and <c>clip</c> options of <paramref name="api"/>, checked; <c>INVALID_ARGUMENT</c> before anything is captured. Upstream's <c>parseScreenshotRegion</c>.</summary>
    public static ScreenshotRegion ParseScreenshotRegion(string api, bool? fullPage, ScreenshotClip? clip) =>
        new(fullPage ?? false, ParseClip(api, clip));

    /// <summary>The <c>maskRegions</c> option of <paramref name="api"/>, checked; <c>INVALID_ARGUMENT</c> before anything is captured. Upstream's <c>parseMaskRegions</c>.</summary>
    public static IReadOnlyList<BoundingBox> ParseMaskRegions(string api, IReadOnlyList<ScreenshotClip>? regions) =>
        regions is null ? [] : [.. regions.Select((region, index) => ParseBox(api, $"maskRegions[{index}]", region))];

    /// <summary>A clip of the viewport with nothing of the viewport inside it, which no wait can fix. Upstream's <c>clipOutsideViewport</c>.</summary>
    public static TestException ClipOutsideViewport(string api, BoundingBox clip, double width, double height) =>
        new(
            "INVALID_ARGUMENT",
            $"{api} clip {DescribeClip(clip)} is outside the {Number(width)}x{Number(height)} viewport; measure it from the viewport's top-left corner, or pass fullPage to measure it from the page's"
        );

    /// <summary>A clip as a step label or a failure names it. Upstream's <c>describeClip</c>.</summary>
    public static string DescribeClip(BoundingBox clip) =>
        $"{{ x: {Number(clip.X)}, y: {Number(clip.Y)}, width: {Number(clip.Width)}, height: {Number(clip.Height)} }}";

    /// <summary>A number as JavaScript prints it: no trailing zero, no exponent for the sizes a screen has.</summary>
    internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Cuts the engine's screenshot at <paramref name="file"/> to <paramref name="box"/>, in the CSS pixels of a viewport
    /// <paramref name="viewportWidth"/> wide, at the screenshot's own pixel density, and rewrites the file. Returns false, leaving the file as it
    /// was, when none of the box is in the image. <paramref name="api"/> names the caller when the engine's screenshot is not a PNG. Upstream's
    /// <c>cutScreenshotFile</c>.
    /// </summary>
    public static bool CutScreenshotFile(string file, double viewportWidth, BoundingBox box, string api)
    {
        var image = DecodeScreenshot(file, api);

        // One scale for both axes, from the width, as the engines place their own masks.
        var scale = image.Width / viewportWidth;
        var kept = ImageOps.ClipBox(
            image.Width,
            image.Height,
            new BoundingBox(box.X * scale, box.Y * scale, box.Width * scale, box.Height * scale)
        );
        if (kept is not { } cut)
        {
            return false;
        }

        File.WriteAllBytes(file, ImageOps.EncodePng(ImageOps.CropImage(image, cut)));
        return true;
    }

    /// <summary>The <c>clip</c> option, checked as <see cref="ParseBox"/> checks it. Upstream's <c>parseClip</c>.</summary>
    private static BoundingBox? ParseClip(string api, ScreenshotClip? clip) =>
        clip is null ? null : ParseBox(api, "clip", clip);

    /// <summary>One rectangle option: <c>{ x, y, width, height }</c> in finite CSS pixels, with a width and height above 0. Upstream's <c>parseBox</c>.</summary>
    private static BoundingBox ParseBox(string api, string option, ScreenshotClip? box)
    {
        var shape =
            $"{api} option {option} must be {{ x, y, width, height }} in CSS pixels, with a width and height above 0";
        if (box is null)
        {
            throw new TestException("INVALID_ARGUMENT", $"{shape}, got null");
        }

        if (
            !double.IsFinite(box.X)
            || !double.IsFinite(box.Y)
            || !double.IsFinite(box.Width)
            || !double.IsFinite(box.Height)
        )
        {
            throw new TestException("INVALID_ARGUMENT", shape);
        }

        if (box.Width <= 0 || box.Height <= 0)
        {
            throw new TestException("INVALID_ARGUMENT", $"{shape}, got {Number(box.Width)}x{Number(box.Height)}");
        }

        return new BoundingBox(box.X, box.Y, box.Width, box.Height);
    }

    /// <summary>An engine's screenshot as pixels, for <paramref name="api"/> to cut. An engine may write another format, which a plain <c>app.screenshot()</c> passes on and a cut cannot read.</summary>
    private static RgbaImage DecodeScreenshot(string file, string api)
    {
        var bytes = File.ReadAllBytes(file);
        try
        {
            return ImageOps.DecodePng(bytes);
        }
        catch (InvalidDataException ex)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"{api} cuts a PNG of the viewport, and this engine's screenshot could not be read as one",
                ex
            );
        }
    }
}
