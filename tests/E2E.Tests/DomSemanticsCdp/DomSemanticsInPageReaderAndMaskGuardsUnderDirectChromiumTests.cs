// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Tests.DomSemanticsCdp;

/// <summary>
/// Upstream's <c>describe('DOM semantics in-page reader and mask guards under direct Chromium')</c> of
/// <c>packages/web/tests/unit/dom-semantics-cdp.test.ts</c>, read through the shared in-page reader and the shared masks script on a
/// real Chromium: the port drives Chromium through Playwright, so the read goes through the engine's locate and the capture through
/// the page's screenshot.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class DomSemanticsInPageReaderAndMaskGuardsUnderDirectChromiumTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private IEngineSession _engine = null!;
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        _engine = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        _page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
        await _page.SetContentAsync("<!doctype html><body></body>");
    }

    Task IAsyncLifetime.DisposeAsync() => _engine.DisposeAsync().AsTask();

    private Task SetBodyAsync(string html) => _page.EvaluateAsync("html => { document.body.innerHTML = html; }", html);

    private static LocatorExpression Selector(string css) => WebLocators.SelectorNode(css);

    private static TextMatch Exact(string value) => TextMatch.FromString(value);

    private static LocatorExpression ByRole(string role, string name) =>
        LocatorExpression.ForRole(role, Exact(name), new RoleOptions());

    private async Task<Point?> OriginOfAsync(string selector)
    {
        var nodes = await _engine.LocateAsync(Selector(selector), Timeout, CancellationToken.None);
        return nodes[0].Origin;
    }

    private async Task<(double X, double Y)> TopLeftAsync(string selector)
    {
        var point = await _page.EvaluateAsync<double[]>(
            "sel => { const r = document.querySelector(sel).getBoundingClientRect(); return [r.x, r.y]; }",
            selector
        );
        return (point[0], point[1]);
    }

    private static void AssertPoint(Point? origin, double x, double y, string? label = null, int precision = -1)
    {
        Assert.True(origin is not null, $"origin {label} missing");
        if (precision < 0)
        {
            Assert.Equal(new Point(x, y), origin!.Value);
        }
        else
        {
            Assert.Equal(x, origin!.Value.X, precision);
            Assert.Equal(y, origin.Value.Y, precision);
        }
    }

    [Fact]
    public async Task Scales_border_insets_by_effective_CSS_zoom_transform_scale_skew_and_180deg_rotate_when_computing_semantic_origin()
    {
        foreach (var css in new[] { "zoom:2", "transform:scale(2)", "scale:2", "zoom:1.5;transform:scale(2)" })
        {
            await SetBodyAsync(
                $"<svg id=\"z\" width=\"160\" height=\"80\" style=\"display:block;border:12px solid blue;transform-origin:top left;{css}\"><rect width=\"160\" height=\"80\"/></svg>"
            );
            var (innerX, innerY) = await TopLeftAsync("#z rect");
            AssertPoint(await OriginOfAsync("#z"), innerX, innerY, css);
        }

        await SetBodyAsync(
            "<div id=\"sk\" style=\"width:100px;height:100px;border-left:20px solid blue;transform:skewX(45deg);transform-origin:top left\"></div>"
        );
        var (skX, skY) = await TopLeftAsync("#sk");
        AssertPoint(await OriginOfAsync("#sk"), skX + 20, skY);

        await SetBodyAsync(
            "<span style=\"display:inline;transform:scale(3)\"><button id=\"inl\" style=\"border:10px solid blue;padding:0\">Inline</button></span><button id=\"neg\" style=\"margin-left:150px;border-left:5px solid blue;border-right:15px solid red;border-top:8px solid green;padding:0;scale:-2 2\"><span id=\"neg-in\" style=\"display:block;width:40px;height:20px\"></span></button>"
        );
        var (inlX, inlY) = await TopLeftAsync("#inl");
        AssertPoint(await OriginOfAsync("#inl"), inlX + 10, inlY + 10);
        var (negX, negY) = await TopLeftAsync("#neg-in");
        AssertPoint(await OriginOfAsync("#neg"), negX, negY);

        await SetBodyAsync(
            "<main style=\"display:contents;scale:3\"><button id=\"cnt\" style=\"border:10px solid blue;padding:0\">Contents</button></main><div id=\"rot\" style=\"margin-top:20px;width:60px;height:40px;border-left:5px solid;border-right:15px solid;border-top:3px solid;border-bottom:11px solid;rotate:180deg;scale:-1 -1\"><span id=\"rot-in\" style=\"display:block;width:10px;height:10px\"></span></div>"
        );
        var (cntX, cntY) = await TopLeftAsync("#cnt");
        AssertPoint(await OriginOfAsync("#cnt"), cntX + 10, cntY + 10);
        var (rotX, rotY) = await TopLeftAsync("#rot-in");
        AssertPoint(await OriginOfAsync("#rot"), rotX, rotY);

        await SetBodyAsync(
            "<div style=\"margin:120px;transform:rotate(90deg);transform-origin:top left\"><div id=\"rot90\" style=\"width:60px;height:40px;border-left:10px solid;border-right:10px solid;border-top:20px solid;border-bottom:20px solid;transform:scale(2,0.5);transform-origin:top left\"><span id=\"rot90-in\" style=\"display:block;width:60px;height:40px\"></span></div></div>"
        );
        var (rot90X, rot90Y) = await TopLeftAsync("#rot90-in");
        AssertPoint(await OriginOfAsync("#rot90"), rot90X, rot90Y, precision: 2);

        await SetBodyAsync(
            "<div id=\"ry\" style=\"width:60px;height:30px;border-left:4px solid blue;border-right:16px solid red;border-top:6px solid green;rotate:y 180deg\"><span id=\"ry-in\" style=\"display:block;width:60px;height:30px\"></span></div><div id=\"sz\" style=\"width:60px;height:30px;border-left:10px solid blue;border-top:8px solid green;scale:2 0;transform-origin:top left\"></div>"
        );
        var (ryX, ryY) = await TopLeftAsync("#ry-in");
        AssertPoint(await OriginOfAsync("#ry"), ryX, ryY, precision: 3);
        var (szX, szY) = await TopLeftAsync("#sz");
        AssertPoint(await OriginOfAsync("#sz"), szX + 20, szY);

        var deep = new (string Label, string Html)[]
        {
            (
                "off-axis rotate3d",
                "<div id=\"t\" style=\"margin:60px;width:80px;height:40px;border:10px solid;zoom:2;scale:.5;rotate:1 1 0 60deg\"><span id=\"t-in\" style=\"display:block;width:80px;height:40px\"></span></div>"
            ),
            (
                "preserve-3d",
                "<div style=\"margin:60px;transform-style:preserve-3d;rotate:y 60deg\"><div id=\"t\" style=\"width:80px;height:40px;border:10px solid;rotate:y -60deg\"><span id=\"t-in\" style=\"display:block;width:80px;height:40px\"></span></div></div>"
            ),
            (
                "perspective",
                "<div id=\"t\" style=\"margin:60px;width:80px;height:40px;border:5px solid;transform-origin:40px 20px 100px;transform:perspective(500px) translateZ(150px)\"><span id=\"t-in\" style=\"display:block;width:80px;height:40px\"></span></div>"
            ),
            (
                "ruby",
                "<p style=\"margin:60px\"><ruby id=\"t\" style=\"border-left:5px solid;transform:scale(2)\"><span id=\"t-in\">text</span></ruby></p>"
            ),
        };
        foreach (var (label, html) in deep)
        {
            await SetBodyAsync(html);
            var (x, y) = await TopLeftAsync("#t-in");
            AssertPoint(await OriginOfAsync("#t"), x, y, label, precision: 3);
        }
    }

    [Fact]
    public async Task Stops_ancestor_transform_accumulation_at_top_layer_boundaries_and_preserves_SVG_group_transforms()
    {
        await SetBodyAsync(
            "<div style=\"transform:scale(2);transform-origin:top left\"><dialog id=\"dlg\" style=\"border:10px solid blue;padding:0;margin:0\"><div id=\"dlg-in\" style=\"width:60px;height:30px\">Modal</div></dialog><div id=\"pop\" popover=\"manual\" style=\"border:10px solid green;padding:0;margin:0;transform:scale(0.5);transform-origin:top left\"><div id=\"pop-in\" style=\"width:60px;height:30px\">Popover</div></div></div>"
        );
        await _page.EvaluateAsync(
            "() => { document.getElementById('dlg').showModal(); document.getElementById('pop').showPopover(); }"
        );
        var (dlgX, dlgY) = await TopLeftAsync("#dlg-in");
        AssertPoint(await OriginOfAsync("#dlg"), dlgX, dlgY);
        var (popX, popY) = await TopLeftAsync("#pop-in");
        AssertPoint(await OriginOfAsync("#pop"), popX, popY);

        await SetBodyAsync(
            "<svg width=\"300\" height=\"200\"><g style=\"transform:scale(2);transform-origin:top left\"><foreignObject x=\"0\" y=\"0\" width=\"120\" height=\"80\"><div id=\"fo\" xmlns=\"http://www.w3.org/1999/xhtml\" style=\"border:10px solid red;width:40px;height:20px\"><span id=\"fo-in\" style=\"display:block;width:20px;height:10px\"></span></div></foreignObject></g></svg>"
        );
        var (foX, foY) = await TopLeftAsync("#fo-in");
        AssertPoint(await OriginOfAsync("#fo"), foX, foY);

        var svgCases = new (string Label, string Html)[]
        {
            (
                "viewBox cancels g scale",
                "<svg width=\"100\" height=\"100\" viewBox=\"0 0 200 200\"><g style=\"transform:scale(2);transform-origin:top left\"><foreignObject x=\"0\" y=\"0\" width=\"100\" height=\"100\"><div id=\"t\" xmlns=\"http://www.w3.org/1999/xhtml\" style=\"border:10px solid red;width:40px;height:20px\"><span id=\"t-in\" style=\"display:block;width:20px;height:10px\"></span></div></foreignObject></g></svg>"
            ),
            (
                "viewBox alone",
                "<svg width=\"100\" height=\"100\" viewBox=\"0 0 200 200\"><foreignObject x=\"0\" y=\"0\" width=\"100\" height=\"100\"><div id=\"t\" xmlns=\"http://www.w3.org/1999/xhtml\" style=\"border:10px solid red;width:40px;height:20px\"><span id=\"t-in\" style=\"display:block;width:20px;height:10px\"></span></div></foreignObject></svg>"
            ),
            (
                "outer svg own border",
                "<svg id=\"t\" width=\"100\" height=\"100\" viewBox=\"0 0 200 200\" style=\"display:block;border:10px solid blue\"><rect id=\"t-in\" x=\"0\" y=\"0\" width=\"200\" height=\"200\"/></svg>"
            ),
            (
                "svg directly under foreignObject",
                "<svg width=\"300\" height=\"200\"><foreignObject x=\"0\" y=\"0\" width=\"200\" height=\"200\"><svg id=\"t\" width=\"100\" height=\"100\" viewBox=\"0 0 200 200\" style=\"display:block;border:10px solid blue\"><rect id=\"t-in\" x=\"0\" y=\"0\" width=\"200\" height=\"200\"/></svg></foreignObject></svg>"
            ),
            (
                "zoom + viewBox + g scale",
                "<div style=\"zoom:2\"><svg width=\"100\" height=\"100\" viewBox=\"0 0 200 200\"><g style=\"transform:scale(2);transform-origin:top left\"><foreignObject x=\"0\" y=\"0\" width=\"100\" height=\"100\"><div id=\"t\" xmlns=\"http://www.w3.org/1999/xhtml\" style=\"border:10px solid red;width:40px;height:20px\"><span id=\"t-in\" style=\"display:block;width:20px;height:10px\"></span></div></foreignObject></g></svg></div>"
            ),
            (
                "svg transform attr + html ancestor scale",
                "<div style=\"transform:scale(2);transform-origin:top left\"><svg width=\"100\" height=\"100\" viewBox=\"0 0 200 200\"><g transform=\"scale(3)\"><foreignObject x=\"0\" y=\"0\" width=\"60\" height=\"60\"><div id=\"t\" xmlns=\"http://www.w3.org/1999/xhtml\" style=\"border:10px solid red;width:20px;height:10px\"><span id=\"t-in\" style=\"display:block;width:10px;height:5px\"></span></div></foreignObject></g></svg></div>"
            ),
        };
        foreach (var (label, html) in svgCases)
        {
            await SetBodyAsync(html);
            var (x, y) = await TopLeftAsync("#t-in");
            AssertPoint(await OriginOfAsync("#t"), x, y, label, precision: 3);
        }
    }

    [Fact]
    public async Task Reads_semantics_and_masks_screenshots_on_forms_whose_named_inputs_shadow_DOM_properties()
    {
        const string box =
            "position:fixed;left:20px;width:160px;height:40px;border:0;padding:0;background:#f00;color:#f00";
        await SetBodyAsync(
            $"<form id=\"sf\" aria-label=\"Shadowed\" style=\"zoom:2;border:10px solid blue\"><input name=\"getAttribute\"><input name=\"hasAttribute\"><input name=\"getBoundingClientRect\"><input name=\"getClientRects\"><input name=\"currentCSSZoom\"><input name=\"parentElement\"><input name=\"shadowRoot\"><input name=\"assignedSlot\"><input name=\"textContent\"><input name=\"ownerDocument\"><input name=\"getAnimations\"><input name=\"nextElementSibling\"><input name=\"firstElementChild\"><input name=\"firstElementChild\"><input name=\"firstChild\"><input name=\"firstChild\"><input name=\"childNodes\"><input name=\"closest\"><input name=\"attributes\"><input name=\"isContentEditable\"><input type=\"password\" value=\"secret\" style=\"{box};top:20px\"><input type=\"text\" value=\"plain\" style=\"{box};top:100px\"><button type=\"button\" id=\"go\" data-testid=\"go\">Go</button></form><form id=\"sf2\"><input name=\"childNodes\"><input name=\"closest\">Loose text</form><form id=\"sf3\" style=\"display:contents\" aria-label=\"Contents form\"><input name=\"getClientRects\"><span>Inside</span></form><div aria-labelledby=\"sf2\" data-testid=\"ref\"></div><button id=\"after\" data-testid=\"after\">After form</button>"
        );
        // The port's web role queries go through Playwright's role selector, which reads the form's shadowed getAttribute
        // (COMPATIBILITY.md, "Chromium raw selector and role-query parity"), so the reader's all-mode read is checked here.
        var read = await _page
            .Locator("html")
            .EvaluateAsync<JsonElement>(
                ReadSemantics.Function,
                new
                {
                    testIdAttribute = "data-testid",
                    secureFieldSelector = E2E.Engine.ReadNode.SecureFieldSelector,
                    mode = new
                    {
                        kind = "all",
                        maxNodes = 500,
                        idSeed = 1,
                    },
                }
            );
        var nodes = JsonSerializer.Deserialize<List<RawObservedNode>>(
            read.GetProperty("nodes").GetRawText(),
            JsonDefaults.Options
        )!;
        var form = Assert.Single(nodes, node => node.Role == "form" && node.Name == "Shadowed");
        Assert.Equal("sf", form.Attributes!["id"]);
        var sfRect = await _page.EvaluateAsync<double[]>(
            "() => { const r = Element.prototype.getBoundingClientRect.call(document.getElementById('sf')); return [r.x, r.y]; }"
        );
        Assert.True(form.Origin is not null, "origin missing");
        AssertPoint(form.Origin!.Point, sfRect[0] + 20, sfRect[1] + 20);
        Assert.Single(nodes, node => node.Role == "form" && node.Name == "Contents form");
        var go = Assert.Single(nodes, node => node.Role == "button" && node.Name == "Go");
        Assert.Equal("go", go.TestId);
        // A text read walks into the form's children and past the form to its next sibling.
        Assert.Equal("Go", go.Text);
        var after = Assert.Single(nodes, node => node.Role == "button" && node.Name == "After form");
        Assert.Equal("after", after.TestId);
        Assert.Equal("After form", after.Text);
        var reference = Assert.Single(nodes, node => node.TestId == "ref");
        Assert.Equal("Loose text", reference.Name);
        await _page.EvaluateAsync<MaskState>(Masks.PlaceMasks, E2E.Engine.ReadNode.SecureFieldSelector);
        var shot = ImageOps.DecodePng(await _page.ScreenshotAsync());
        Assert.Equal(new byte[] { 0, 0, 0 }, PixelAt(shot, 120, 60).Take(3).ToArray());
        Assert.Equal(new byte[] { 255, 0, 0 }, PixelAt(shot, 120, 220).Take(3).ToArray());
        await _page.EvaluateAsync<MaskState>(Masks.RemoveMasks, E2E.Engine.ReadNode.SecureFieldSelector);
    }

    private static byte[] PixelAt(RgbaImage image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return image.Data[at..(at + 4)];
    }

    [Fact]
    public async Task Reads_control_values_and_checked_state_through_native_accessors_not_ones_the_page_defines_on_the_element()
    {
        await using var engine = await WebSemanticsTests.OpenAsync(
            "about:blank",
            new WebEngineOptions { Headless = true }
        );
        await WebEngineAdapter
            .SurfaceOf(engine)!
            .Page()
            .EvaluateAsync(
                """
                () => {
                  document.body.innerHTML = '<input data-testid="phone" value="(555) 123-4567"><select data-testid="plan"><option value="basic">Basic</option><option value="pro" selected>Pro</option></select><input type="checkbox" data-testid="all">';
                  const phone = document.querySelector('[data-testid=phone]');
                  const native = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value');
                  Object.defineProperty(phone, 'value', { configurable: true, get() { return native.get.call(this).replace(/\D/g, ''); } });
                  Object.defineProperty(document.querySelector('[data-testid=plan]'), 'value', { configurable: true, get() { return 'page'; } });
                  Object.defineProperty(document.querySelector('[data-testid=all]'), 'checked', { configurable: true, get() { return true; } });
                }
                """
            );
        async Task<SemanticNode> ReadAsync(string testId) =>
            (
                await engine.LocateAsync(
                    new LocatorExpression { Kind = "testid", Value = testId },
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            )[0];
        Assert.Equal("(555) 123-4567", (await ReadAsync("phone")).Value);
        Assert.Equal("pro", (await ReadAsync("plan")).Value);
        Assert.False((await ReadAsync("all")).States?.Checked == true);
    }
}
