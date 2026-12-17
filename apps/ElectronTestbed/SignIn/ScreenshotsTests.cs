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
                await ElectronContext.EvaluateAsync(
                    "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0].getContentBounds().width"
                )
            ),
            CultureInfo.InvariantCulture
        );

    [Fact]
    public async Task Paints_the_password_field_over_and_keeps_the_field_beside_it()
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
        Assert.Equal(1, BlackShare(image, field, scale));
        Assert.True(BlackShare(image, beside, scale) < 0.5);
    }

    [Fact]
    public async Task Paints_over_a_password_field_in_a_modal_dialog_which_sits_above_the_rest_of_the_page()
    {
        await Screen.GetByRole("button", "Open vault dialog").TapAsync();
        await Screen.GetByTestId("vault-pin").FillAsync("4321");
        var field = await Screen.GetByTestId("vault-pin").BoundingBoxAsync();
        Assert.NotNull(field);
        using var image = SKBitmap.Decode(await Screen.ScreenshotAsync("vault-dialog"));
        Assert.Equal(1, BlackShare(image, field, image.Width / await ContentWidthAsync()));
    }

    [Fact]
    public async Task Captures_the_whole_page_with_the_password_field_below_the_window_painted_over()
    {
        var password = Screen.GetByTestId("password");
        await password.FillAsync(Credentials.User("ada").Password);
        // A window shorter than the form leaves the password field below its bottom edge.
        var scale = double.Parse(
            Json(
                await ElectronContext.EvaluateAsync(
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
        Assert.Equal(1, BlackShare(image, field, scale));
    }

    [Fact]
    public async Task Withholds_a_screenshot_of_a_window_whose_password_field_no_mask_reaches()
    {
        var settings = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        await Expect.That(settings.GetByRole("textbox", "Vault key")).ToHaveCountAsync(1);
        var refused = await RefusedAsync(() => settings.GetByRole("textbox", "Vault key").ScreenshotAsync("vault"));
        Assert.Equal("POLICY_DENIED", refused.Code);
        // The observation's pixels, what an agent and toHaveScreenshot read, are withheld too.
        var compared = await RefusedAsync(() =>
            Expect
                .That((Screen)settings)
                .ToHaveScreenshotAsync("vault.png", new ScreenshotOptions { Timeout = TimeSpan.FromSeconds(2) })
        );
        Assert.Equal("POLICY_DENIED", compared.Code);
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
