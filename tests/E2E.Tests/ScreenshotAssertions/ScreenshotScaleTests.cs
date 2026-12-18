// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.ScreenshotAssertions;

/// <summary>
/// <c>ToHaveScreenshotAsync</c> scale: <c>'device'</c> keeps the engine's native device pixels, and node boxes are cut and masked in device pixels; <c>'css'</c> (the default) keeps one image pixel per CSS pixel. Ported from upstream's
/// <c>scale</c> option (e2e-inc/e2e#3202).
/// </summary>
public sealed class ScreenshotScaleTests
{
    private static readonly string Suffix = ScreenProject.Suffix;

    private static RgbaImage ReadPng(string file) => ImageOps.DecodePng(File.ReadAllBytes(file));

    private static (byte R, byte G, byte B) PixelAt(RgbaImage image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return (image.Data[at], image.Data[at + 1], image.Data[at + 2]);
    }

    [Fact]
    public async Task Keeps_native_device_pixels_when_a_call_sets_scale_device()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 3) };
        using var project = new ScreenProject(engine);
        async Task Body(Screen screen) =>
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync("device", new ScreenshotOptions { Scale = ScreenshotScale.Device });

        await project.RunAsync("device", "device", Body);
        var image = ReadPng(Path.Combine(project.Snapshots("device"), "device" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width * 3, ScreenEngine.Height * 3), (image.Width, image.Height));
        // The button is scaled with the image: its top-left pixel is blue, outside it is white.
        Assert.Equal(ScreenEngine.Blue, PixelAt(image, 100 * 3, 50 * 3));
        Assert.Equal(ScreenEngine.White, PixelAt(image, 0, 0));
    }

    [Fact]
    public async Task Scales_a_mask_by_the_capture_pixel_scale_when_scale_is_device()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 3) };
        using var project = new ScreenProject(engine);
        async Task Body(Screen screen) =>
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "masked",
                    new ScreenshotOptions
                    {
                        Scale = ScreenshotScale.Device,
                        Mask = [screen.GetByTestId("clock")],
                        MaskColor = "#00ff00",
                    }
                );

        await project.RunAsync("masked", "masked", Body);
        var image = ReadPng(Path.Combine(project.Snapshots("masked"), "masked" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width * 3, ScreenEngine.Height * 3), (image.Width, image.Height));
        // The clock is at (300, 10, 50, 10) in logical pixels: (900, 30, 150, 30) at 3x.
        Assert.Equal((0, 255, 0), PixelAt(image, 900, 30));
        Assert.Equal(ScreenEngine.White, PixelAt(image, 899, 30));
    }

    [Fact]
    public async Task The_config_scale_sets_the_default_and_a_call_can_override_it()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 3) };
        using var project = new ScreenProject(engine);
        const string config = "{ \"expect\": { \"toHaveScreenshot\": { \"scale\": \"device\" } } }";
        async Task Body(Screen screen) => await Expect.That(screen).ToHaveScreenshotAsync("from-config");
        async Task CssBody(Screen screen) =>
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync("override-css", new ScreenshotOptions { Scale = ScreenshotScale.Css });

        await project.RunAsync("config", "config", Body, config: config);
        var fromConfig = ReadPng(Path.Combine(project.Snapshots("config"), "from-config" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width * 3, ScreenEngine.Height * 3), (fromConfig.Width, fromConfig.Height));

        await project.RunAsync("config", "config override", CssBody, config: config);
        var overrideCss = ReadPng(Path.Combine(project.Snapshots("config"), "override-css" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width, ScreenEngine.Height), (overrideCss.Width, overrideCss.Height));
    }

    [Fact]
    public async Task Cuts_a_locator_to_its_box_at_device_scale()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 3) };
        using var project = new ScreenProject(engine);
        async Task Body(Screen screen) =>
            await Expect
                .That(screen.GetByRole("button"))
                .ToHaveScreenshotAsync("button-3x", new ScreenshotOptions { Scale = ScreenshotScale.Device });

        await project.RunAsync("button", "button", Body);
        var image = ReadPng(Path.Combine(project.Snapshots("button"), "button-3x" + Suffix + ".png"));
        Assert.Equal((int)(ScreenEngine.Button.Width * 3), image.Width);
        Assert.Equal((int)(ScreenEngine.Button.Height * 3), image.Height);
        // The cut is the button's box, scaled with the image.
        Assert.Equal(ScreenEngine.Blue, PixelAt(image, 0, 0));
        Assert.Equal(
            ScreenEngine.Blue,
            PixelAt(image, (int)(ScreenEngine.Button.Width * 3 - 1), (int)(ScreenEngine.Button.Height * 3 - 1))
        );
    }

    [Fact]
    public async Task Masks_a_locators_box_at_device_scale()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 3) };
        using var project = new ScreenProject(engine);
        async Task Body(Screen screen) =>
            await Expect
                .That(screen.GetByRole("button"))
                .ToHaveScreenshotAsync(
                    "button-masked-3x",
                    new ScreenshotOptions
                    {
                        Scale = ScreenshotScale.Device,
                        Mask = [screen.GetByRole("button")],
                        MaskColor = "#00ff00",
                    }
                );

        await project.RunAsync("button", "button-masked-3x", Body);
        var image = ReadPng(Path.Combine(project.Snapshots("button"), "button-masked-3x" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Button.Width * 3, ScreenEngine.Button.Height * 3), (image.Width, image.Height));
        Assert.Equal((0, 255, 0), PixelAt(image, 0, 0));
    }

    [Fact]
    public async Task Cuts_a_clip_to_device_pixels_and_scales_a_mask_by_it()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 2) };
        using var project = new ScreenProject(engine);
        async Task Body(Screen screen) =>
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "clipped-2x",
                    new ScreenScreenshotOptions
                    {
                        Clip = new ScreenshotClip(90, 0, 300, 100),
                        Scale = ScreenshotScale.Device,
                        Mask = [screen.GetByTestId("clock")],
                        MaskColor = "#00ff00",
                    }
                );

        await project.RunAsync("clip", "clipped-2x", Body);
        var image = ReadPng(Path.Combine(project.Snapshots("clip"), "clipped-2x" + Suffix + ".png"));
        Assert.Equal((600, 200), (image.Width, image.Height));
        // The clock (300, 10, 50, 10) in logical units is (420, 20) to (520, 40) in the clipped image at 2x.
        Assert.Equal((0, 255, 0), PixelAt(image, 440, 30));
        // The button (100, 50, 40, 20) lies inside the clip: (20, 100) in the clipped image at 2x.
        Assert.Equal(ScreenEngine.Blue, PixelAt(image, 20, 100));
        Assert.Equal(ScreenEngine.White, PixelAt(image, 0, 0));
    }

    [Fact]
    public async Task Refuses_a_clip_outside_the_viewport_at_device_scale()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 2) };
        using var project = new ScreenProject(engine);
        var below = await project.RunAsync("below", "clip below the viewport", screen =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "below",
                    new ScreenScreenshotOptions
                    {
                        Clip = new ScreenshotClip(0, ScreenEngine.Height + 10, 10, 10),
                        Scale = ScreenshotScale.Device,
                    }
                )
        );
        Assert.Equal("INVALID_ARGUMENT", below?.Code);
        Assert.Contains("is outside the", below!.Message);
    }

    [Fact]
    public async Task Keeps_a_whole_page_at_device_scale_with_masks_moved_by_it()
    {
        var engine = new ScreenEngine
        {
            FullPage = true,
            Current = () => ScreenEngine.Page(ScreenEngine.Height * 3, 600, 2),
        };
        using var project = new ScreenProject(engine);
        async Task Body(Screen screen) =>
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "page-2x",
                    new ScreenScreenshotOptions
                    {
                        FullPage = true,
                        Scale = ScreenshotScale.Device,
                        Mask = [screen.GetByTestId("clock")],
                        MaskColor = "#00ff00",
                    }
                );

        await project.RunAsync("page", "page-2x", Body);
        var image = ReadPng(Path.Combine(project.Snapshots("page"), "page-2x" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width * 2, ScreenEngine.Height * 3 * 2), (image.Width, image.Height));
        // The clock (300, 10, 50, 10) plus the 600 scroll: (310, 615) in logical units, at 2x.
        Assert.Equal((0, 255, 0), PixelAt(image, 310 * 2, (600 + 15) * 2));
        Assert.Equal(ScreenEngine.White, PixelAt(image, 310 * 2, 15 * 2));
    }
}
