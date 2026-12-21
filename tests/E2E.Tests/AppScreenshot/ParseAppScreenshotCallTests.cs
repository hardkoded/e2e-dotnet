// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.AppScreenshot;

/// <summary>
/// Upstream's <c>app-screenshot.test.ts</c>, <c>describe('parseAppScreenshotCall')</c>. Not ported: the rows of the refusal table that C#
/// types out (a label that is not a string, options given twice, an unknown option, a <c>fullPage</c> that is not a boolean, a clip that is
/// not an object, a clip side left out, an unknown clip key).
/// </summary>
public sealed class ParseAppScreenshotCallTests
{
    private static readonly AppScreenshotCall Viewport = new(null, new ScreenshotRegion(false, null));

    [Fact]
    public void Takes_a_label_options_or_both()
    {
        Assert.Equal(Viewport, AppScreenshots.ParseAppScreenshotCall(null, null));
        Assert.Equal(
            new AppScreenshotCall("home", new ScreenshotRegion(false, null)),
            AppScreenshots.ParseAppScreenshotCall("home", null)
        );
        Assert.Equal(
            new AppScreenshotCall(null, new ScreenshotRegion(true, null)),
            AppScreenshots.ParseAppScreenshotCall(null, new AppScreenshotOptions { FullPage = true })
        );
        Assert.Equal(
            new AppScreenshotCall("home", new ScreenshotRegion(false, new BoundingBox(1, 2, 3, 4))),
            AppScreenshots.ParseAppScreenshotCall(
                "home",
                new AppScreenshotOptions { Clip = new ScreenshotClip(1, 2, 3, 4) }
            )
        );
    }

    [Fact]
    public void Refuses_a_clip_side_that_is_not_finite_with_INVALID_ARGUMENT()
    {
        var error = Assert.Throws<TestException>(() =>
            AppScreenshots.ParseAppScreenshotCall(
                null,
                new AppScreenshotOptions { Clip = new ScreenshotClip(0, double.NaN, 10, 10) }
            )
        );
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains("clip must be", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_an_empty_clip_with_INVALID_ARGUMENT()
    {
        var error = Assert.Throws<TestException>(() =>
            AppScreenshots.ParseAppScreenshotCall(
                null,
                new AppScreenshotOptions { Clip = new ScreenshotClip(0, 0, 0, 10) }
            )
        );
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains("got 0x10", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_negative_clip_size_with_INVALID_ARGUMENT()
    {
        var error = Assert.Throws<TestException>(() =>
            AppScreenshots.ParseAppScreenshotCall(
                null,
                new AppScreenshotOptions { Clip = new ScreenshotClip(0, 0, 10, -1) }
            )
        );
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains("got 10x-1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Labels_the_step_with_what_part_of_the_screen_it_keeps()
    {
        Assert.Equal("", AppScreenshots.DescribeAppScreenshot(Viewport));
        Assert.Equal(
            "home, full page, clip { x: 0, y: 10, width: 20, height: 30 }",
            AppScreenshots.DescribeAppScreenshot(
                new AppScreenshotCall("home", new ScreenshotRegion(true, new BoundingBox(0, 10, 20, 30)))
            )
        );
    }

    [Fact]
    public void Names_screen_screenshot_in_option_errors()
    {
        var thrown = Assert.Throws<TestException>(() =>
            AppScreenshots.ParseAppScreenshotCall(
                null,
                new AppScreenshotOptions { Clip = new ScreenshotClip(0, double.NaN, 10, 10) }
            )
        );
        Assert.StartsWith("screen.screenshot()", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>Never run: it compiles only while a literal <c>null</c> label still binds to the label overloads, as before options.</summary>
    internal static async Task LiteralNullLabelsStayUnambiguousAsync(Screen screen)
    {
        await screen.ScreenshotAsync(null);
        await screen.ScreenshotAsync(null, CancellationToken.None);
    }
}
