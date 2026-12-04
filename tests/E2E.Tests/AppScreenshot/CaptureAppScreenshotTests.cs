// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.AppScreenshot;

/// <summary>
/// Upstream's <c>app-screenshot.test.ts</c>, <c>describe('captureAppScreenshot')</c>: <c>app.screenshot()</c> cuts a clip of the viewport
/// from the engine's screenshot at its own pixel density on any engine, and hands a full page, clipped or not, to an engine that declares
/// <c>FullPageScreenshots</c>.
/// </summary>
public sealed class CaptureAppScreenshotTests : IDisposable
{
    private readonly string _artifactsDir = Path.Combine(
        Path.GetTempPath(),
        "e2e-app-screenshot-" + Guid.NewGuid().ToString("N")
    );

    public CaptureAppScreenshotTests() => Directory.CreateDirectory(Path.Combine(_artifactsDir, "screenshots"));

    public void Dispose() => Directory.Delete(_artifactsDir, recursive: true);

    private static readonly BoundingBox Nothing = new(0, 0, 0, 0);

    private Task<string> CaptureAsync(ScreenshotSession shown, bool fullPageScreenshots, AppScreenshotCall call) =>
        AppScreenshots.CaptureAppScreenshotAsync(
            ScreenshotSession.Over(shown, fullPageScreenshots),
            _artifactsDir,
            call,
            () => OperationContext.Test,
            CancellationToken.None
        );

    private RgbaImage Read(string relative) =>
        ImageOps.DecodePng(File.ReadAllBytes(Path.Combine(_artifactsDir, relative)));

    [Fact]
    public async Task Cuts_a_clip_of_the_viewport_at_the_screenshots_own_pixel_density()
    {
        var box = new BoundingBox(10, 20, 30, 15);
        var shown = new ScreenshotSession(ScreenshotSession.ScreenImage(2, box), _artifactsDir);
        var relative = await CaptureAsync(
            shown,
            false,
            new AppScreenshotCall("card", new ScreenshotRegion(false, box))
        );
        Assert.Equal("screenshots/001-card.png", relative);
        Assert.Equal([(EngineScreenshotOptions?)null], shown.Asked);
        var image = Read(relative);
        Assert.Equal((60, 30), (image.Width, image.Height));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, image.Data[..4]);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, image.Data[^4..]);
    }

    [Fact]
    public async Task Keeps_the_part_of_a_clip_inside_the_viewport()
    {
        var shown = new ScreenshotSession(ScreenshotSession.ScreenImage(1, Nothing), _artifactsDir);
        var relative = await CaptureAsync(
            shown,
            false,
            new AppScreenshotCall(null, new ScreenshotRegion(false, new BoundingBox(90, -10, 50, 20)))
        );
        var image = Read(relative);
        Assert.Equal((10, 10), (image.Width, image.Height));
    }

    [Fact]
    public async Task Refuses_a_clip_outside_the_viewport_before_it_captures()
    {
        var shown = new ScreenshotSession(ScreenshotSession.ScreenImage(1, Nothing), _artifactsDir);
        var error = await Assert.ThrowsAsync<TestException>(() =>
            CaptureAsync(
                shown,
                false,
                new AppScreenshotCall("far", new ScreenshotRegion(false, new BoundingBox(0, 400, 10, 10)))
            )
        );
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Matches(
            @"clip \{ x: 0, y: 400, width: 10, height: 10 \} is outside the 100x50 viewport; .*pass fullPage",
            error.Message
        );
        Assert.Empty(shown.Asked);
        Assert.False(File.Exists(Path.Combine(_artifactsDir, "screenshots", "001-far.png")));
    }

    [Fact]
    public async Task Keeps_no_file_when_the_cut_finds_nothing_of_the_clip_in_the_screenshot()
    {
        // Inside the viewport, and less than one pixel of the screenshot once rounded.
        var shown = new ScreenshotSession(ScreenshotSession.ScreenImage(1, Nothing), _artifactsDir);
        var error = await Assert.ThrowsAsync<TestException>(() =>
            CaptureAsync(
                shown,
                false,
                new AppScreenshotCall("edge", new ScreenshotRegion(false, new BoundingBox(10, 10, 0.2, 0.2)))
            )
        );
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains("covers less than one pixel of the screenshot", error.Message, StringComparison.Ordinal);
        Assert.Single(shown.Asked);
        Assert.False(File.Exists(Path.Combine(_artifactsDir, "screenshots", "001-edge.png")));
    }

    [Fact]
    public async Task Hands_a_full_page_and_its_clip_to_an_engine_that_declares_fullPageScreenshots_and_leaves_its_file_as_it_wrote_it()
    {
        var image = ScreenshotSession.ScreenImage(1, new BoundingBox(0, 0, 5, 5));
        var shown = new ScreenshotSession(image, _artifactsDir);
        var clip = new BoundingBox(0, 300, 100, 40);
        var relative = await CaptureAsync(shown, true, new AppScreenshotCall(null, new ScreenshotRegion(true, clip)));
        Assert.Equal([new EngineScreenshotOptions(clip)], shown.Asked);
        var stored = Read(relative);
        Assert.Equal((image.Width, image.Height), (stored.Width, stored.Height));
        Assert.Equal(image.Data, stored.Data);
        await CaptureAsync(shown, true, new AppScreenshotCall(null, new ScreenshotRegion(true, null)));
        Assert.Equal(new EngineScreenshotOptions(null), shown.Asked[1]);
    }

    [Fact]
    public async Task Refuses_a_full_page_on_an_engine_that_does_not_declare_fullPageScreenshots_before_it_captures()
    {
        var shown = new ScreenshotSession(ScreenshotSession.ScreenImage(1, new BoundingBox(0, 0, 5, 5)), _artifactsDir);
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            CaptureAsync(shown, false, new AppScreenshotCall(null, new ScreenshotRegion(true, null)))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Contains(
            "cannot capture the whole page: engine fake does not declare fullPageScreenshots",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Empty(shown.Asked);
    }
}
