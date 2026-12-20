// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Tests.CdpPageRegressions;

/// <summary>
/// Upstream's <c>describe('CdpPage regressions on real Chromium')</c> of <c>packages/web/tests/unit/chromium-page.test.ts</c> is
/// direct-CDP (<c>chrome</c> in COMPATIBILITY.md), so only the masks-popover regression is ported here: it runs the shared
/// <see cref="Masks.PlaceMasks"/> script on the same real Chromium and checks the captured pixels.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class CdpPageRegressionsOnRealChromiumTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Leaves_the_pages_popover_rules_out_of_a_capture_with_nothing_to_mask_and_with_a_field_masked()
    {
        var page = chromium.Page;
        await page.SetContentAsync(
            """
            <!doctype html><style>body { margin: 0; background: rgb(0, 255, 0) } [popover]::backdrop { background: rgba(0, 0, 0, 0.5) !important } html:has(:popover-open) body { background: red }</style><body>
              <button popovertarget="menu">Options</button><div popover id="menu">CSV</div>
            </body>
            """
        );
        await page.EvaluateAsync<MaskState>(Masks.PlaceMasks, "input[type=password i]");
        var own = ImageOps.DecodePng(await page.ScreenshotAsync());
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, PixelAt(own, 400, 300));
        await page.EvaluateAsync<MaskState>(Masks.RemoveMasks, "input[type=password i]");
        // Over a field the masks are in the top layer, where the page's backdrop rule still must not dim it.
        await page.EvaluateAsync(
            "() => { document.styleSheets[0].deleteRule(2); document.body.insertAdjacentHTML('beforeend', '<input type=\"password\" value=\"hunter2\" style=\"position:absolute;left:0;top:100px;width:100px;height:40px\">'); }"
        );
        await page.EvaluateAsync<MaskState>(Masks.PlaceMasks, "input[type=password i]");
        var image = ImageOps.DecodePng(await page.ScreenshotAsync());
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, PixelAt(image, 50, 120));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, PixelAt(image, 400, 300));
        await page.EvaluateAsync<MaskState>(Masks.RemoveMasks, "input[type=password i]");
    }

    private static byte[] PixelAt(RgbaImage image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return image.Data[at..(at + 4)];
    }
}
