// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Mobile;

/// <summary>
/// How rectangles in logical points map to image pixels: by the image's width over <see cref="ByWidth.PointWidth"/>, by a
/// <see cref="ByDensity.Density"/> on an image of <see cref="ByDensity.Screen"/> at that density, or as they are on an image at least the size of
/// the <see cref="Physical.Screen"/>. Upstream's <c>PointScale</c> union of <c>png.ts</c>, as a closed set of records.
/// </summary>
public abstract record PointScale
{
    private PointScale() { }

    /// <summary>The image's width over <paramref name="PointWidth"/>; without a positive one, the rectangles are in image pixels. An image turned 90 degrees from the <paramref name="PointWidth"/> by <paramref name="PointHeight"/> screen is masked at both turns.</summary>
    public sealed record ByWidth(double? PointWidth = null, double? PointHeight = null) : PointScale;

    /// <summary>The image is <paramref name="Screen"/> at <paramref name="Density"/>, with the screen at its top left.</summary>
    public sealed record ByDensity(double Density, ViewportSize? Screen) : PointScale;

    /// <summary>The rectangles are in the pixels of <paramref name="Screen"/> already, wherever a system bar puts it in the image.</summary>
    public sealed record Physical(ViewportSize? Screen) : PointScale;
}

/// <summary>Screenshot masking policy; PNG parsing and encoding belong to <see cref="ImageOps"/>.</summary>
public static class ScreenshotMasking
{
    /// <summary>
    /// Paints each requested rectangle opaque black, rounding outward and clipping to the image. The rectangles are in logical points; the
    /// image may be at device scale, so they are scaled by its width over <see cref="PointScale.ByWidth.PointWidth"/>, and without a positive
    /// one they are in image pixels. At a <see cref="PointScale.ByDensity"/> the image must be the screen's width in whole pixels and at
    /// least its height, else the result is null (upstream's <c>'size-mismatch'</c>): the width proves the image is at that density, with the
    /// screen at its top left, which the placement takes for granted. Rows below the screen are a system bar the window leaves out.
    /// Rectangles in the <see cref="PointScale.Physical"/> screen's pixels are already the image's, wherever a system bar puts the screen in it,
    /// and an image smaller than that screen is null. An image that is portrait where the <see cref="PointScale.ByWidth.PointWidth"/> by
    /// <see cref="PointScale.ByWidth.PointHeight"/> screen is landscape, or the reverse, is that screen turned 90 degrees, as an iOS simulator's
    /// capture can be in landscape. Nothing says which way, so each rectangle is painted where either turn puts it. Returns <paramref name="bytes"/>
    /// itself when there is nothing to mask. Throws <see cref="InvalidDataException"/> when the bytes are not a whole PNG.
    /// </summary>
    public static byte[]? MaskPng(byte[] bytes, IReadOnlyList<Rect> rects, PointScale? scale = null)
    {
        if (rects.Count == 0)
        {
            return bytes;
        }

        var image = ImageOps.DecodePng(bytes);
        var factor = 1.0;
        ViewportSize? turned = null;
        switch (scale)
        {
            case PointScale.ByDensity { Density: var density, Screen: var screen }:
                if (
                    screen is not { } size
                    || Math.Round(size.Width * density, MidpointRounding.AwayFromZero) != image.Width
                    || image.Height < Math.Round(size.Height * density, MidpointRounding.AwayFromZero)
                )
                {
                    return null;
                }

                factor = density;
                break;
            case PointScale.Physical { Screen: var physical }:
                if (
                    physical is not { } screenSize
                    || image.Width < screenSize.Width
                    || image.Height < screenSize.Height
                )
                {
                    return null;
                }

                break;
            case PointScale.ByWidth byWidth when byWidth.PointWidth is { } width && double.IsFinite(width) && width > 0:
                if (
                    byWidth.PointHeight is { } pointHeight
                    && pointHeight > 0
                    && (image.Width - image.Height) * (width - pointHeight) < 0
                )
                {
                    turned = new ViewportSize(width, pointHeight);
                }

                factor = image.Width / (turned?.Height ?? width);
                break;
        }

        var boxes = turned is { } turnedScreen
            ? rects.SelectMany(rect => QuarterTurns(rect, turnedScreen)).ToList()
            : rects;
        foreach (var points in boxes)
        {
            var rect = new Rect(points.X * factor, points.Y * factor, points.Width * factor, points.Height * factor);
            // Clamp in double before the cast, so a huge or non-finite rect cannot wrap around to an empty box.
            var x0 = (int)Math.Clamp(Math.Floor(rect.X), 0, image.Width);
            var y0 = (int)Math.Clamp(Math.Floor(rect.Y), 0, image.Height);
            var x1 = (int)Math.Clamp(Math.Ceiling(rect.X + rect.Width), 0, image.Width);
            var y1 = (int)Math.Clamp(Math.Ceiling(rect.Y + rect.Height), 0, image.Height);
            for (var y = y0; y < y1; y++)
            {
                for (var x = x0; x < x1; x++)
                {
                    var at = ((y * image.Width) + x) * 4;
                    image.Data[at] = 0;
                    image.Data[at + 1] = 0;
                    image.Data[at + 2] = 0;
                    image.Data[at + 3] = 255;
                }
            }
        }

        return ImageOps.EncodePng(image);
    }

    /// <summary>Where a rectangle on <paramref name="screen"/> lands once the screen is turned 90 degrees, clockwise and counterclockwise.</summary>
    private static IReadOnlyList<Rect> QuarterTurns(Rect rect, ViewportSize screen) =>
        [
            new Rect(screen.Height - rect.Y - rect.Height, rect.X, rect.Height, rect.Width),
            new Rect(rect.Y, screen.Width - rect.X - rect.Width, rect.Height, rect.Width),
        ];
}
