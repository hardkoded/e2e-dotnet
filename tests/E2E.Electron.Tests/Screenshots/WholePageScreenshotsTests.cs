// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Engine;
using static E2E.Electron.Tests.Screenshots.ScreenshotsHelpers;
using ElectronCapture = E2E.Electron.Capture;
using ElectronReading = E2E.Electron.Tests.IntegrationLaunch.Reading;

namespace E2E.Electron.Tests.Screenshots;

/// <summary>Ported from <c>describe('whole-page screenshots')</c> in upstream's <c>packages/electron/tests/integration/screenshots.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class WholePageScreenshotsTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Draws_password_fields_above_and_below_a_scrolled_window_in_a_whole_page_screenshot()
    {
        var page =
            $"<body style=\"margin:0;background:white\"><div style=\"height:100px\"></div>{Password}<div style=\"height:900px\"></div>{Password}<div style=\"height:300px\"></div></body>";
        var launched = PageApp(_apps, page, 300, 200, 1);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        await window.Page.EvaluateAsync<object>("() => scrollTo(0, 500)");
        var png = await ElectronCapture.ScreenshotBytesAsync(window, new EngineScreenshotOptions(true));
        var image = Inspect(png);
        Assert.Equal([255, 0, 0], image.At(150, 120));
        Assert.Equal([255, 0, 0], image.At(150, 1060));
        Assert.Equal(500, await window.Page.EvaluateAsync<double>("() => scrollY"));
    }

    [Fact]
    public async Task Captures_the_whole_page_and_its_clip_at_the_windows_zoom_and_reads_the_pixels_back_at_one_per_CSS_pixel()
    {
        var page =
            $"<body style=\"margin:0;background:white\"><div style=\"height:900px\"></div>{Password}<div style=\"height:640px\"></div></body>";
        var launched = PageApp(_apps, page, 300, 200, 1);
        await launched.LaunchAsync();
        await launched.App.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0].webContents.setZoomFactor(1.5)",
            null
        );
        var window = launched.Windows.Require();
        await ElectronReading.PollAsync(() => window.Page.EvaluateAsync<double>("() => devicePixelRatio"), 1.5);
        var whole = Inspect(await ElectronCapture.ScreenshotBytesAsync(window, new EngineScreenshotOptions(true)));
        // 200 CSS pixels wide and 1580 tall, at 1.5 image pixels each.
        Assert.Equal((300, 2370), (whole.Width, whole.Height));
        Assert.Equal([255, 0, 0], whole.At(200, 1380));
        var clipped = Inspect(
            await ElectronCapture.ScreenshotBytesAsync(
                window,
                new EngineScreenshotOptions(true, new BoundingBox(100, 900, 100, 40))
            )
        );
        Assert.Equal((150, 60), (clipped.Width, clipped.Height));
        Assert.Equal([255, 0, 0], clipped.At(75, 30));
        var pixels = await PixelsAsync(window, fullPage: true);
        Assert.Equal((200, 1580, 1.0), (pixels!.Width, pixels.Height, pixels.Scale));
    }

    [Fact]
    public async Task Refuses_a_whole_page_capture_past_the_pixels_Electron_paints_in_one_screenshot_and_takes_a_clip_of_it()
    {
        var page = "<body style=\"margin:0;background:white\"><div style=\"height:20000px\"></div></body>";
        var launched = PageApp(_apps, page, 300, 200, 1);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            ElectronCapture.ScreenshotBytesAsync(window, new EngineScreenshotOptions(true))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("past the 16384 pixels", refused.Message);
        var clipped = Inspect(
            await ElectronCapture.ScreenshotBytesAsync(
                window,
                new EngineScreenshotOptions(true, new BoundingBox(0, 18000, 100, 100))
            )
        );
        Assert.Equal((100, 100), (clipped.Width, clipped.Height));
    }

    [Fact]
    public async Task Cuts_a_whole_page_screenshot_to_a_clip_in_the_page_and_refuses_one_with_nothing_of_the_page_inside_it()
    {
        var page =
            "<body style=\"margin:0;overflow-x:hidden\"><div style=\"height:1000px;background:rgb(255,0,0)\"></div><div style=\"height:1000px;background:rgb(0,128,0)\"></div></body>";
        var launched = PageApp(_apps, page, 300, 200, 1);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var png = await ElectronCapture.ScreenshotBytesAsync(
            window,
            new EngineScreenshotOptions(true, new BoundingBox(10, 1500, 50, 40))
        );
        var image = Inspect(png);
        Assert.Equal((50, 40), (image.Width, image.Height));
        Assert.Equal([0, 128, 0], image.At(0, 0));
        var outside = await Assert.ThrowsAnyAsync<E2EException>(() =>
            ElectronCapture.ScreenshotBytesAsync(
                window,
                new EngineScreenshotOptions(true, new BoundingBox(0, 5000, 10, 10))
            )
        );
        Assert.Equal("INVALID_ARGUMENT", outside.Code);
        Assert.Contains("is outside the", outside.Message);
    }
}
