// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.MobileExperimental.Core;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental;

/// <summary>How a mask's points map to the image's pixels. Upstream's <c>PointScale</c>.</summary>
internal abstract record PointScale
{
    /// <summary>The image's width over the screen's width in points; one pixel a point when the width is unknown.</summary>
    internal sealed record Points(double? PointWidth = null, double? PointHeight = null) : PointScale;

    /// <summary>A screenshot of <paramref name="Screen"/> at <paramref name="PixelsPerUnit"/>.</summary>
    internal sealed record Density(double PixelsPerUnit, ViewportSize Screen) : PointScale;
}

/// <summary>Upstream's <c>png.ts</c>.</summary>
internal static class Png
{
    /// <summary>
    /// Paints each rect black. The bytes themselves when there is nothing to paint, and null (upstream's
    /// <c>'size-mismatch'</c>) when the image is not of the screen at its density.
    /// </summary>
    public static byte[]? MaskPng(byte[] bytes, IReadOnlyList<Rect> rects, PointScale? scale = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(rects);
        if (rects.Count == 0)
        {
            return bytes;
        }

        var image = ImageOps.DecodePng(bytes);
        var factor = 1.0;
        ViewportSize? turned = null;
        if (scale is PointScale.Density(var density, var screen))
        {
            if (Round(screen.Width * density) != image.Width || image.Height < Round(screen.Height * density))
            {
                return null;
            }

            factor = density;
        }
        else if (
            scale is PointScale.Points({ } pointWidth, var pointHeight)
            && double.IsFinite(pointWidth)
            && pointWidth > 0
        )
        {
            if (pointHeight is > 0 && (image.Width - image.Height) * (pointWidth - pointHeight.Value) < 0)
            {
                turned = new ViewportSize(pointWidth, pointHeight.Value);
            }

            factor = image.Width / (turned?.Height ?? pointWidth);
        }

        var masks = turned is { } size ? rects.SelectMany(rect => QuarterTurns(rect, size)) : rects;
        foreach (var points in masks)
        {
            var x0 = (int)Math.Clamp(Math.Floor(points.X * factor), 0, image.Width);
            var y0 = (int)Math.Clamp(Math.Floor(points.Y * factor), 0, image.Height);
            var x1 = (int)Math.Clamp(Math.Ceiling((points.X + points.Width) * factor), 0, image.Width);
            var y1 = (int)Math.Clamp(Math.Ceiling((points.Y + points.Height) * factor), 0, image.Height);
            if (x1 <= x0 || y1 <= y0)
            {
                continue;
            }

            var row = new byte[(x1 - x0) * 4];
            for (var at = 3; at < row.Length; at += 4)
            {
                row[at] = 255;
            }

            for (var y = y0; y < y1; y++)
            {
                row.CopyTo(image.Data, ((y * image.Width) + x0) * 4);
            }
        }

        return ImageOps.EncodePng(image);
    }

    private static Rect[] QuarterTurns(Rect rect, ViewportSize screen) =>
        [
            new Rect(screen.Height - rect.Y - rect.Height, rect.X, rect.Height, rect.Width),
            new Rect(rect.Y, screen.Width - rect.X - rect.Width, rect.Height, rect.Width),
        ];

    // .NET-only: JavaScript's `Math.round`.
    private static double Round(double value) => Math.Floor(value + 0.5);
}
