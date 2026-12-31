// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.WinApp;
using E2E.WinApp.Tests.Helpers;

namespace E2E.WinApp.Tests.Png;

/// <summary>.NET-only: upstream has no Windows engine. The screenshot path: BGRA in, an RGBA PNG out.</summary>
public sealed class WindowScreenshotsTests
{
    private static RawScreenshot Shot(int width, int height) =>
        new(
            Enumerable.Repeat(new byte[] { 10, 20, 30, 0 }, width * height).SelectMany(pixel => pixel).ToArray(),
            width,
            height
        );

    [Fact]
    public void Swaps_the_channels_and_makes_the_image_opaque()
    {
        var image = PngReader.Read(WindowScreenshots.Render(Shot(2, 1)));
        Assert.Equal((30, 20, 10, 255), PngReader.Pixel(image, 0, 0));
    }

    [Fact]
    public void Refuses_a_capture_whose_bytes_do_not_match_its_size()
    {
        Assert.Throws<InvalidDataException>(() => WindowScreenshots.Render(new RawScreenshot(new byte[3], 1, 1)));
    }

    [Fact]
    public async Task The_session_screenshot_is_the_window_capture_as_drawn()
    {
        await using var harness = new Harness();
        var session = await harness.OpenAsync();
        harness.Driver.Screenshot = Shot(800, 600);
        var shot = await session.ScreenshotAsync(CancellationToken.None);
        Assert.Equal(1, shot.Scale);
        var image = PngReader.Read(shot.Png);

        // The password box sits at (120,120) 200x32 on the screen; the window's origin is (100,50).
        Assert.Equal((30, 20, 10, 255), PngReader.Pixel(image, 25, 75));
    }

    [Fact]
    public async Task The_session_screenshot_reports_image_pixels_per_logical_pixel()
    {
        await using var harness = new Harness();
        var session = await harness.OpenAsync();
        harness.Driver.Script(
            session.App!.ProcessId,
            FakeWindowDriver.MainHandle,
            "Settings",
            RawElements.Settings(),
            new Rect(100, 50, 1600, 1200),
            scale: 2
        );
        harness.Driver.Screenshot = Shot(1600, 1200);
        var shot = await session.ScreenshotAsync(CancellationToken.None);
        Assert.Equal(2, shot.Scale);
    }

    [Fact]
    public async Task The_screenshot_artifact_is_the_window_capture_as_drawn()
    {
        await using var harness = new Harness();
        var session = await harness.OpenAsync();
        harness.Driver.Screenshot = Shot(800, 600);
        var blob = await session.ScreenshotBlobAsync(null, OperationContext.Test, CancellationToken.None);
        using var stream = blob!.OpenRead();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        var image = PngReader.Read(copy.ToArray());
        Assert.Equal((30, 20, 10, 255), PngReader.Pixel(image, 25, 75));
    }
}
