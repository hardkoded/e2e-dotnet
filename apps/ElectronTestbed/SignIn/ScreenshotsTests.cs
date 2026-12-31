// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using ElectronTestbed.E2ETests.Fixtures;
using SkiaSharp;

namespace ElectronTestbed.E2ETests.SignIn;

/// <summary>Upstream's <c>describe('screenshots')</c> of <c>apps/electron-testbed/tests/sign-in.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ScreenshotsTests : TestbedTest
{
    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await App.OpenAsync();
    }

    private async Task<double> ContentWidthAsync() =>
        double.Parse(
            Json(
                await ElectronApp.EvaluateAsync(
                    "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0].getContentBounds().width"
                )
            ),
            CultureInfo.InvariantCulture
        );

    [Fact]
    public async Task Leaves_the_password_field_as_drawn_like_the_field_beside_it()
    {
        var password = Screen.GetByTestId("password");
        await Screen.GetByTestId("username").FillAsync("ada");
        await password.FillAsync(Credentials.User("ada").Password);
        var field = await password.BoundingBoxAsync();
        var beside = await Screen.GetByTestId("username").BoundingBoxAsync();
        Assert.NotNull(field);
        Assert.NotNull(beside);
        using var image = SKBitmap.Decode(await Screen.ScreenshotAsync("filled"));
        // The capture's width over the content's is its scale: the window's own width counts its frame on Windows.
        var scale = image.Width / await ContentWidthAsync();
        Assert.True(BlackShare(image, field, scale) < 0.5);
        Assert.True(BlackShare(image, beside, scale) < 0.5);
    }

    [Fact]
    public async Task Captures_the_whole_page_with_the_password_field_below_the_window()
    {
        var password = Screen.GetByTestId("password");
        await password.FillAsync(Credentials.User("ada").Password);
        // A window shorter than the form leaves the password field below its bottom edge.
        var scale = double.Parse(
            Json(
                await ElectronApp.EvaluateAsync(
                    """
                    ({ BrowserWindow, screen: displays }) => {
                      const window = BrowserWindow.getAllWindows()[0];
                      window.setContentSize(window.getContentBounds().width, 60);
                      return displays.getDisplayMatching(window.getBounds()).scaleFactor;
                    }
                    """
                )
            ),
            CultureInfo.InvariantCulture
        );
        await Expect.Poll(async () => (await password.BoundingBoxAsync())!.Y).ToSatisfyAsync(y => y > 60, "above 60");
        var field = await password.BoundingBoxAsync();
        Assert.NotNull(field);
        using var image = SKBitmap.Decode(
            await Screen.ScreenshotAsync("whole", new AppScreenshotOptions { FullPage = true })
        );
        Assert.True(image.Height / scale > field.Y + field.Height);
        Assert.True(BlackShare(image, field, scale) < 0.5);
    }

    [Fact]
    public async Task Captures_a_window_whose_password_field_is_in_a_closed_shadow_root()
    {
        var settings = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        await Expect.That(settings.GetByRole("textbox", "Vault key")).ToHaveCountAsync(1);
        using var image = SKBitmap.Decode(await settings.GetByRole("textbox", "Vault key").ScreenshotAsync("vault"));
        Assert.True(image.Width > 0);
    }

    /// <summary>The share of opaque black pixels inside a box given in CSS pixels, a pixel in from each edge so rounding never reaches outside it. Upstream's <c>blackShare</c>.</summary>
    private static double BlackShare(SKBitmap image, BoundingBox box, double scale)
    {
        var left = (int)Math.Ceiling(box.X * scale) + 1;
        var top = (int)Math.Ceiling(box.Y * scale) + 1;
        var right = (int)Math.Floor((box.X + box.Width) * scale) - 1;
        var bottom = (int)Math.Floor((box.Y + box.Height) * scale) - 1;
        var black = 0;
        var total = 0;
        for (var row = top; row < bottom; row++)
        {
            for (var column = left; column < right; column++)
            {
                var pixel = image.GetPixel(column, row);
                total++;
                if (pixel is { Red: 0, Green: 0, Blue: 0, Alpha: 255 })
                {
                    black++;
                }
            }
        }

        return total == 0 ? 0 : (double)black / total;
    }
}
