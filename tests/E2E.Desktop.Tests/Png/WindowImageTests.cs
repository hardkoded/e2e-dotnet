// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Desktop.Tests.Png;

/// <summary>Ported from <c>describe('windowImage')</c> in upstream's <c>packages/desktop/tests/unit/png.test.ts</c>.</summary>
public sealed class WindowImageTests
{
    /// <summary>A capture as macOS takes it: the opaque window inside a half-transparent shadow.</summary>
    private static byte[] Capture(int width, int height, (int X, int Y, int Width, int Height) window)
    {
        var data = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var inside =
                    x >= window.X && x < window.X + window.Width && y >= window.Y && y < window.Y + window.Height;
                var at = ((y * width) + x) * 4;
                (inside ? new byte[] { 200, 200, 200, 255 } : [0, 0, 0, 90]).CopyTo(data, at);
            }
        }

        return ImageOps.EncodePng(new RgbaImage(width, height, data));
    }

    private static byte[] Pixel(RgbaImage image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return image.Data[at..(at + 4)];
    }

    private static void AssertSize(RgbaImage? image, int width, int height)
    {
        Assert.NotNull(image);
        Assert.Equal(width, image.Width);
        Assert.Equal(height, image.Height);
    }

    [Fact]
    public void Crops_the_shadow_off()
    {
        var image = DesktopPng.WindowImage(Capture(30, 24, (6, 3, 16, 10)), 16, 10);
        AssertSize(image, 16, 10);
        Assert.Equal(new byte[] { 200, 200, 200, 255 }, Pixel(image!, 0, 0));
        Assert.Equal(new byte[] { 200, 200, 200, 255 }, Pixel(image!, 15, 9));
        Assert.Equal(new byte[] { 0x50, 0x4e, 0x47 }, DesktopPng.EncodePng(image!)[1..4]);
    }

    [Fact]
    public void Takes_a_capture_with_no_shadow_as_the_window()
    {
        var image = DesktopPng.WindowImage(Capture(16, 10, (0, 0, 16, 10)), 16, 10);
        AssertSize(image, 16, 10);
    }

    [Fact]
    public void Crops_a_window_out_of_the_outline_macOS_draws_around_it()
    {
        // An 844x708 capture: a 1-px transparent margin, a 1-px opaque outline, and the 840x704 window inside.
        const int width = 844;
        const int height = 708;
        var data = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = ((y * width) + x) * 4;
                var margin = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                var outline = !margin && (x == 1 || y == 1 || x == width - 2 || y == height - 2);
                (
                    margin ? new byte[] { 0, 0, 0, 0 }
                    : outline ? [90, 90, 90, 255]
                    : [200, 200, 200, 255]
                ).CopyTo(data, at);
            }
        }

        var png = ImageOps.EncodePng(new RgbaImage(width, height, data));
        var image = DesktopPng.WindowImage(png, 840, 704);
        AssertSize(image, 840, 704);
        // The window's own corner, not the outline.
        Assert.Equal(new byte[] { 200, 200, 200, 255 }, Pixel(image!, 0, 0));
        Assert.Equal(new byte[] { 200, 200, 200, 255 }, Pixel(image!, 839, 703));
    }

    [Fact]
    public void Refuses_a_capture_whose_opaque_box_is_larger_by_an_odd_amount_or_by_more_than_an_outline_and_crops_the_center_of_an_even_one()
    {
        // Odd: 3 px wider.
        Assert.Null(DesktopPng.WindowImage(Capture(19, 12, (0, 0, 19, 12)), 16, 10));
        // Wider than any outline: 10 px on each side.
        Assert.Null(DesktopPng.WindowImage(Capture(36, 10, (0, 0, 36, 10)), 16, 10));
        // Even on each axis, within an outline: the center, even where the axes differ.
        AssertSize(DesktopPng.WindowImage(Capture(18, 14, (0, 0, 18, 14)), 16, 10), 16, 10);
    }

    [Fact]
    public void Refuses_a_capture_whose_window_is_not_the_size_expected()
    {
        Assert.Null(DesktopPng.WindowImage(Capture(30, 24, (6, 3, 16, 10)), 40, 10));
    }

    [Fact]
    public void WindowPng_returns_raw_bytes_untouched_when_unclipped_and_crops_directly_when_clipped()
    {
        var raw = Capture(16, 10, (0, 0, 16, 10));
        var direct = DesktopPng.WindowPng(raw, 16, 10);
        Assert.Equal(WindowPngKind.Ok, direct.Kind);
        Assert.Same(raw, direct.Data);
        var clipped = DesktopPng.WindowPng(raw, 16, 10, new Rect(2, 3, 6, 4));
        Assert.Equal(WindowPngKind.Ok, clipped.Kind);
        AssertSize(ImageOps.DecodePng(clipped.Data!), 6, 4);
        Assert.Equal((WindowPngKind.Outside, null), DesktopPng.WindowPng(raw, 16, 10, new Rect(50, 50, 4, 4)));
    }
}
