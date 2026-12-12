// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.Visual;

/// <summary>Upstream's <c>describe('viewport, screenshots, password masking, and semantic tree')</c> of <c>apps/bidi-testbed/tests/visual.e2e.ts</c>. The tree test is partial: the port's tree text spells a secure field differently.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class ViewportScreenshotsPasswordMaskingAndSemanticTreeTests : TestbedTest
{
    private sealed record Spot(double X, double Y);

    private sealed record MaskProbe(
        double PageWidth,
        double PageHeight,
        Spot MainInput,
        Spot MainBackdrop,
        Spot FrameInput,
        Spot FrameBackdrop
    );

    private sealed record BandBox(double Width, double Height, double Dpr);

    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await App.OpenAsync("/visual");
    }

    [Fact]
    public async Task Resizes_viewport_with_setViewport_and_updates_responsive_breakpoints()
    {
        await BidiContext.SetViewportAsync(1000, 700);
        await Expect.That(ScreenMembers.Locator("#viewport-label")).ToHaveTextAsync("desktop");
        await Expect.That(ScreenMembers.Locator("#viewport-size")).ToHaveTextAsync("1000x700");

        await BidiContext.SetViewportAsync(520, 640);
        await Expect.That(ScreenMembers.Locator("#viewport-label")).ToHaveTextAsync("compact");
        await Expect.That(ScreenMembers.Locator("#viewport-size")).ToHaveTextAsync("520x640");
    }

    [Fact]
    public async Task Captures_viewport_full_page_clipped_and_locator_screenshots_and_masks_password_fields()
    {
        await BidiContext.SetViewportAsync(960, 600);

        var viewportShot = await App.ScreenshotAsync("visual-viewport");
        Assert.True(File.Exists(viewportShot));
        Assert.True(new FileInfo(viewportShot).Length > 100);
        var viewportPng = PngPixels.Read(viewportShot);

        var fullPageShot = await App.ScreenshotAsync("visual-full", new AppScreenshotOptions { FullPage = true });
        Assert.True(File.Exists(fullPageShot));
        var fullPng = PngPixels.Read(fullPageShot);
        Assert.True(fullPng.Height > viewportPng.Height);

        // Verify password masking in both main document and iframe pixels against their #ff0000 fill and #00ff00 surround.
        var probe = await EvaluateAsync<MaskProbe>(
            """
            () => {
              const scrollX = window.scrollX;
              const scrollY = window.scrollY;
              const mainInput = document.getElementById('visual-password').getBoundingClientRect();
              const stage = document.querySelector('.mask-stage').getBoundingClientRect();
              const frame = document.getElementById('mask-frame');
              const frameRect = frame.getBoundingClientRect();
              const frameInput = frame.contentDocument.getElementById('frame-password').getBoundingClientRect();
              return {
                pageWidth: Math.max(document.documentElement.scrollWidth, window.innerWidth),
                pageHeight: Math.max(document.documentElement.scrollHeight, window.innerHeight),
                mainInput: { x: mainInput.left + scrollX + mainInput.width / 2, y: mainInput.top + scrollY + mainInput.height / 2 },
                mainBackdrop: { x: stage.left + scrollX + 6, y: stage.top + scrollY + 6 },
                frameInput: { x: frameRect.left + scrollX + frameInput.left + frameInput.width / 2, y: frameRect.top + scrollY + frameInput.top + frameInput.height / 2 },
                frameBackdrop: { x: frameRect.left + scrollX + 6, y: frameRect.top + scrollY + frameRect.height - 10 },
              };
            }
            """
        );
        var scaleX = fullPng.Width / probe.PageWidth;
        var scaleY = fullPng.Height / probe.PageHeight;

        var mainMasked = fullPng.RgbAt(probe.MainInput.X * scaleX, probe.MainInput.Y * scaleY);
        var mainSurround = fullPng.RgbAt(probe.MainBackdrop.X * scaleX, probe.MainBackdrop.Y * scaleY);
        Assert.True(mainMasked.R < 50);
        Assert.True(mainSurround.G > 200);
        Assert.True(mainSurround.R < 50);

        var frameMasked = fullPng.RgbAt(probe.FrameInput.X * scaleX, probe.FrameInput.Y * scaleY);
        var frameSurround = fullPng.RgbAt(probe.FrameBackdrop.X * scaleX, probe.FrameBackdrop.Y * scaleY);
        Assert.True(frameMasked.R < 50);
        Assert.True(frameSurround.G > 200);
        Assert.True(frameSurround.R < 50);

        var clippedShot = await App.ScreenshotAsync(
            "visual-clip",
            new AppScreenshotOptions { Clip = new ScreenshotClip(0, 0, 200, 120) }
        );
        Assert.True(File.Exists(clippedShot));
        var clipPng = PngPixels.Read(clippedShot);
        Assert.True(clipPng.Width > 0);
        Assert.True(clipPng.Height > 0);
        Assert.True(clipPng.Width < viewportPng.Width);

        var bandBox = await EvaluateAsync<BandBox>(
            "() => { const r = document.querySelector('[data-testid=\"band-red\"]').getBoundingClientRect(); return { width: r.width, height: r.height, dpr: window.devicePixelRatio }; }"
        );
        var bandShot = await Screen.GetByTestId("band-red").ScreenshotAsync("band-red");
        Assert.True(File.Exists(bandShot));
        var bandPng = PngPixels.Read(bandShot);
        Assert.True(Math.Abs(bandPng.Width - bandBox.Width * bandBox.Dpr) <= 4);
        Assert.True(Math.Abs(bandPng.Height - bandBox.Height * bandBox.Dpr) <= 4);
        Assert.True(bandPng.Height < viewportPng.Height);
        var bandPixel = bandPng.RgbAt(bandPng.Width / 4.0, bandPng.Height / 4.0);
        Assert.True(bandPixel.R > 180);
        Assert.True(bandPixel.G < 80);
        Assert.True(bandPixel.B < 80);
    }

    [Fact]
    public async Task Partial_Redacts_password_values_in_screen_tree_and_stays_responsive_after_console_and_500_fetch_triggers()
    {
        var tree = await Screen.TreeAsync();
        Assert.Contains("Viewport, Screenshots & Masking", tree, StringComparison.Ordinal);
        // The port's tree lists a secure field as `secure purpose=password` and no value, where upstream's reads `value=<secure>`.
        Assert.Contains("textbox \"Top secret\" secure", tree, StringComparison.Ordinal);
        Assert.Contains("textbox \"Frame secret\" secure", tree, StringComparison.Ordinal);
        Assert.DoesNotContain("never-show-this", tree, StringComparison.Ordinal);
        Assert.DoesNotContain("iframe-secret", tree, StringComparison.Ordinal);

        await Screen.GetByRole("button", "Emit console error").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Diagnostic status")).ToHaveTextAsync("logged");

        await Screen.GetByRole("button", "Trigger 500 fetch").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Diagnostic status")).ToHaveTextAsync("status:500");
    }
}
