// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.CdpPageRegressions;

/// <summary>
/// Upstream's <c>describe('CdpPage regressions on real Chromium')</c> of <c>packages/web/tests/unit/chromium-page.test.ts</c> is
/// direct-CDP (<c>chrome</c> in COMPATIBILITY.md), so only the masks-popover regression, which runs the shared
/// <see cref="Masks.PlaceMasks"/> script on the same real Chromium and checks the captured pixels, and the library-override case, which
/// runs through the public API, are ported here.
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

    private const string LibraryPage =
        "<label>Note <input id=\"note\"></label><input type=\"password\" value=\"hunter2\"><button onclick=\"this.textContent = 'Saved'\">Save</button>";

    private const string MooTools = """
        Array.from = (item) => item == null ? [] : Array.isArray(item) ? item : [item];
        Array.prototype.erase = function (item) { for (let i = this.length; i--;) if (this[i] === item) this.splice(i, 1); return this; };
        Array.prototype.append = function (items) { this.push.apply(this, items); return this; };
        Function.prototype.bind = function (that, args) { const self = this; return function () { return self.apply(that, args || arguments); }; };
        window.Element = window.Document = window.Event = function (tag) { return typeof tag === 'string' ? document.createElement(tag) : tag; };
        window.Element.prototype = HTMLElement.prototype;
        Object.assign(HTMLElement.prototype, {
          get(name) { return this.getAttribute(name); },
          set(name, value) { this.setAttribute(name, value); return this; },
          contains() { return false; },
          getComputedStyle() { return null; },
          match() { return true; },
        });
        """;

    private const string PageClasses = """
        <script>
        const builtins = Object.getOwnPropertyNames(globalThis).filter((name) => /^[A-Z]\w*$/.test(name) && Object.getOwnPropertyDescriptor(globalThis, name).configurable);
        const script = document.createElement('script');
        script.textContent = builtins.map((name) => 'class ' + name + ' {}').join('\n');
        document.head.append(script);
        </script>
        <button onclick="this.textContent = 'Saved'">Save</button><input type="password" value="hunter2"><div style="height:2000px">Tall</div>
        """;

    // Upstream's 'locates, taps, swipes, captures, and sets the clock on a page that declares a top-level class named after every built-in'
    // (e2e-inc/e2e#3818), with the port's Playwright web engine using its CDP fallback for shadowed built-ins.
    [Fact]
    public async Task Locates_taps_swipes_captures_and_sets_the_clock_on_a_page_that_declares_a_top_level_class_named_after_every_built_in() =>
        await RunWithScreenAsync(PageClasses, async session =>
        {
            Assert.False(
                await session.Web().EvaluateAsync<bool>("Map === globalThis.Map || Element === globalThis.Element")
            );
            await session.Screen.GetByRole("button", "Save").TapAsync();
            Assert.Equal(
                "Saved",
                await session.Web().EvaluateAsync<string>("document.querySelector(\"button\").textContent")
            );
            await session.Screen.SwipeAsync(
                new SwipeOptions
                {
                    Direction = ScrollDirection.Down,
                    Distance = 0.5,
                    Duration = TimeSpan.FromMilliseconds(200),
                }
            );
            Assert.True(await session.Web().EvaluateAsync<double>("window.scrollY") > 0);
            Assert.True(new FileInfo(await session.Screen.ScreenshotAsync()).Length > 0);
            await session.BrowserCore.Clock.SetFixedTimeAsync(86_400_000L);
            Assert.Equal(86_400_000, await session.Web().EvaluateAsync<double>("globalThis.Date.now()"));
        });

    // .NET-only: the issue covers observation too, and the upstream test only locates, taps, swipes, captures and sets the clock.
    [Fact]
    public async Task Observes_a_page_that_declares_a_top_level_class_named_after_every_built_in() =>
        await RunWithScreenAsync(PageClasses, async session =>
        {
            var observation = await session.Screen.ObserveAsync(CancellationToken.None);
            Assert.Contains(Flatten(observation.Roots), node => node.Role == "button" && node.Name == "Save");
            await session.Screen.GetByRole("button", "Save").TapAsync();
            Assert.Equal(
                "Saved",
                await session.Web().EvaluateAsync<string>("document.querySelector(\"button\").textContent")
            );
        });

    // .NET-only: observed refs, masked observation pixels and the element bridge are covered directly through the engine session.
    [Fact]
    public async Task Captures_masked_pixels_and_taps_an_observed_ref_on_a_page_that_declares_built_in_class_names()
    {
        using var site = await TinySite.StartAsync(
            "<!DOCTYPE html><html><head></head><body>" + PageClasses + "</body></html>"
        );
        await using var session = await new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url },
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        var observation = await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            TimeSpan.FromSeconds(10),
            CancellationToken.None
        );
        Assert.NotNull(observation.Pixels);
        Assert.True(observation.Pixels.Png.Length > 0);
        Assert.True(observation.Pixels.MaskedRegionCount >= 1);
        var save = Flatten(observation.Roots).Single(node => node.Role == "button" && node.Name == "Save");
        await session.PerformAsync(save, new LocatorAction.Tap(), CancellationToken.None);
        var result = await ((IBrowserSession)session).EvaluateAsync(
            "document.querySelector(\"button\").textContent",
            null,
            hasArg: false,
            CancellationToken.None
        );
        Assert.Equal("\"Saved\"", result?.GetRawText());
    }

    // Upstream also runs it on a Prototype 1.7.3 page, which replaces window.Element: the port's main-world reader fails there (#4499).
    [Fact]
    public async Task Partial_Locates_fills_taps_and_captures_on_a_page_whose_library_overrides_globals_and_prototypes() =>
        await RunWithScreenAsync($"<script>{MooTools}</script>{LibraryPage}", async session =>
        {
            await session.Screen.GetByRole("textbox", "Note").FillAsync("ship it");
            await session.Screen.GetByRole("button", "Save").TapAsync();
            Assert.Equal(
                "ship itSaved",
                await session
                    .Web()
                    .EvaluateAsync<string>(
                        "document.querySelector(\"#note\").value + document.querySelector(\"button\").textContent"
                    )
            );
            Assert.True(new FileInfo(await session.Screen.ScreenshotAsync()).Length > 0);
        });

    private static byte[] PixelAt(RgbaImage image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return image.Data[at..(at + 4)];
    }
}
