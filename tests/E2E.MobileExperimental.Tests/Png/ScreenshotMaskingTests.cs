// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.PngHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Png;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.Png;

/// <summary><c>describe('screenshot masking')</c> of <c>packages/mobile-experimental/tests/unit/png.test.ts</c>.</summary>
public sealed class ScreenshotMaskingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Masks_and_clips_RGBA_screenshots_encoded_with_filter(bool paeth)
    {
        var masked = Masking(EncodePng(Solid(10, 10, 4, 255), paeth), [new Rect(2, 2, 3, 2), new Rect(8, 8, 50, 50)]);

        byte[] At(int x, int y) => masked.Pixels.AsSpan(((y * 10) + x) * 4, 4).ToArray();
        Assert.Equal([0, 0, 0, 255], At(2, 2));
        Assert.Equal([0, 0, 0, 255], At(4, 3));
        Assert.Equal([255, 255, 255, 200], At(5, 3));
        Assert.Equal([255, 255, 255, 200], At(1, 2));
        Assert.Equal([0, 0, 0, 255], At(9, 9));
        Assert.Equal([255, 255, 255, 200], At(7, 7));
    }

    [Fact]
    public void Scales_logical_points_to_a_device_scale_screenshot_by_its_width_over_the_screen_width()
    {
        var masked = Masking(EncodePng(Solid(10, 10, 4, 255)), [new Rect(1, 1, 1, 1)], new PointScale.Points(5));

        byte[] At(int x, int y) => masked.Pixels.AsSpan(((y * 10) + x) * 4, 4).ToArray();
        Assert.Equal([0, 0, 0, 255], At(2, 2));
        Assert.Equal([0, 0, 0, 255], At(3, 3));
        Assert.Equal([255, 255, 255, 200], At(1, 1));
        Assert.Equal([255, 255, 255, 200], At(4, 4));
    }

    [Fact]
    public void Scales_logical_points_by_a_density_on_a_screenshot_of_the_screen_at_that_density_system_bar_rows_below_it_included()
    {
        var masked = Masking(
            EncodePng(Solid(10, 12, 4, 255)),
            [new Rect(1, 1, 1, 1)],
            new PointScale.Density(2.5, new ViewportSize(4, 4))
        );

        byte[] At(int x, int y) => masked.Pixels.AsSpan(((y * 10) + x) * 4, 4).ToArray();
        Assert.Equal([0, 0, 0, 255], At(2, 2));
        Assert.Equal([0, 0, 0, 255], At(4, 4));
        Assert.Equal([255, 255, 255, 200], At(1, 1));
        Assert.Equal([255, 255, 255, 200], At(5, 5));
    }

    [Theory]
    [InlineData("gray", 8, 0, new byte[] { 200 }, new byte[] { 200, 200, 200, 255 })]
    [InlineData("gray with alpha", 8, 4, new byte[] { 200, 128 }, new byte[] { 200, 200, 200, 128 })]
    [InlineData("RGB", 8, 2, new byte[] { 10, 20, 30 }, new byte[] { 10, 20, 30, 255 })]
    [InlineData("16-bit RGB", 16, 2, new byte[] { 255, 255, 128, 0, 1, 1 }, new byte[] { 255, 128, 1, 255 })]
    [InlineData("16-bit RGBA", 16, 6, new byte[] { 0, 0, 255, 255, 0, 0, 128, 0 }, new byte[] { 0, 255, 0, 128 })]
    public void Masks_a_screenshot_and_writes_the_rest_of_it_as_RGBA(
        string label,
        byte depth,
        byte colorType,
        byte[] samples,
        byte[] color
    )
    {
        Assert.NotEmpty(label);
        byte[] row = [.. samples, .. samples, .. samples, .. samples];
        var bytes = RawPng(4, 4, depth, colorType, [row, row, row, row]);

        var masked = Masking(bytes, [new Rect(0, 0, 2, 2)]);

        byte[] At(int x, int y) => masked.Pixels.AsSpan(((y * 4) + x) * 4, 4).ToArray();
        Assert.Equal([0, 0, 0, 255], At(0, 0));
        Assert.Equal([0, 0, 0, 255], At(1, 1));
        Assert.Equal(color, At(2, 0));
        Assert.Equal(color, At(3, 3));
    }

    [Fact]
    public void Returns_the_bytes_untouched_when_there_is_nothing_to_mask_and_refuses_other_formats()
    {
        var bytes = EncodePng(Solid(2, 2, 3, 9));
        Assert.Same(bytes, Subject.MaskPng(bytes, []));
        Rect[] rects = [new Rect(0, 0, 1, 1)];
        Assert.ThrowsAny<Exception>(() => Subject.MaskPng([1, 2, 3], rects));
        Assert.ThrowsAny<Exception>(() => Subject.MaskPng(bytes[..^10], rects));
        var corrupt = bytes.ToArray();
        corrupt[20] = 255;
        Assert.ThrowsAny<Exception>(() => Subject.MaskPng(corrupt, rects));
        byte[] jpeg = [0xff, 0xd8, 0xff, 0xe0, 0, 16, 0x4a, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xff, 0xd9];
        // The port's decoder says it its own way: upstream's is "the format jpeg is not supported".
        Assert.Equal("not a PNG", Assert.Throws<InvalidDataException>(() => Subject.MaskPng(jpeg, rects)).Message);
        var masked = Masking(bytes, rects);
        Assert.Equal([0, 0, 0, 255], masked.Pixels.AsSpan(0, 4).ToArray());
        Assert.Equal([9, 9, 9, 255], masked.Pixels.AsSpan(4, 4).ToArray());
    }

    private static DecodedPng Masking(byte[] bytes, IReadOnlyList<Rect> rects, PointScale? scale = null)
    {
        var masked = Subject.MaskPng(bytes, rects, scale)
            ?? throw new InvalidOperationException("the image does not match the screen");
        return DecodePng(masked);
    }

    private static DecodedPng Solid(int width, int height, int channels, byte value)
    {
        var pixels = new byte[width * height * channels];
        Array.Fill(pixels, value);
        if (channels == 4)
        {
            for (var i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 200;
            }
        }

        return new DecodedPng(width, height, channels, pixels);
    }
}
