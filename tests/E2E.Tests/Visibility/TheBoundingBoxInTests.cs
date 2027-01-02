// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Visibility;

/// <summary>
/// Upstream's <c>describe.each(['firefox', 'webkit'])('the bounding box in $browser')</c> of
/// <c>packages/web/tests/integration/visibility.test.ts</c>. Without the browser installed a test returns at once, as upstream's
/// <c>it.skipIf(!installed)</c> skips it. The arc with a non-scaling stroke (e2e-inc/e2e#4434) is issue #4996.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class TheBoundingBoxInTests
{
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Of_a_stroked_SVG_shape_under_CSS_zoom_covers_the_zoomed_stroke(BrowserName browser) =>
        BoxAsync(
            browser,
            """<body style="margin:0"><div style="zoom:2;padding-left:10px"><svg width="200" height="100" style="display:block"><g transform="translate(10 5)"><rect id="box" x="40" y="25" width="40" height="20" stroke="black" stroke-width="4"/></g></svg></div></body>""",
            [116, 56, 88, 48]
        );

    private static async Task BoxAsync(BrowserName name, string html, int[] expected)
    {
        using var playwright = await Playwright.CreateAsync();
        var type = name == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
        if (!File.Exists(type.ExecutablePath))
        {
            return;
        }

        await using var browser = await type.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        var page = await browser.NewPageAsync();
        await page.SetContentAsync(html);

        var rect = (
            await page.Locator("#box")
                .EvaluateAsync<JsonElement>(
                    ReadSemantics.Function,
                    new { mode = new { kind = "node" }, testIdAttribute = "data-testid" }
                )
        ).GetProperty("rect");

        Assert.Equal(
            expected,
            new[] { "x", "y", "width", "height" }.Select(key =>
                (int)Math.Round(rect.GetProperty(key).GetDouble(), MidpointRounding.AwayFromZero)
            )
        );
    }
}
