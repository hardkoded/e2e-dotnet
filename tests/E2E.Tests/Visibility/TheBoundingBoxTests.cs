// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Visibility;

[Collection(BrowserCollection.Name)]
public sealed class TheBoundingBoxTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public Task Display_none() => BoxAsync("""<div id="box" style="display:none">gone</div>""", null);

    [Fact]
    public Task Under_a_display_none_ancestor() =>
        BoxAsync("""<div style="display:none"><span id="box">gone</span></div>""", null);

    [Fact]
    public Task An_empty_display_contents_element() =>
        BoxAsync("""<div id="box" style="display:contents"></div>""", null);

    [Fact]
    public Task Display_contents_around_text() =>
        BoxAsync("""<div id="box" style="display:contents">text</div>""", null);

    [Fact]
    public Task Visibility_hidden_which_keeps_its_box() =>
        BoxAsync("""<div id="box" style="visibility:hidden;width:30px;height:20px"></div>""", (30, 20));

    [Fact]
    public Task A_zero_size_box() => BoxAsync("""<div id="box" style="width:0;height:0"></div>""", (0, 0));

    [Fact]
    public Task Of_an_SVG_shape_a_horizontal_line_with_its_stroke_and_round_caps() =>
        SvgBoxAsync(
            """<line id="box" x1="20" x2="240" y1="70" y2="70" stroke="teal" stroke-width="12" stroke-linecap="round"/>""",
            (232, 12)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_line_with_square_caps() =>
        SvgBoxAsync(
            """<line id="box" x1="20" x2="240" y1="70" y2="70" stroke="teal" stroke-width="12" stroke-linecap="square"/>""",
            (236.97, 16.97)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_path_with_miter_joins() =>
        SvgBoxAsync(
            """<path id="box" d="M10 10 L60 60 L110 10" fill="none" stroke="red" stroke-width="10"/>""",
            (140, 90)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_single_segment_path_which_has_no_joins() =>
        SvgBoxAsync("""<path id="box" d="M20 70 H240" stroke="red" stroke-width="12"/>""", (232, 12));

    [Fact]
    public Task Of_an_SVG_shape_a_rotated_line() =>
        SvgBoxAsync(
            """<g transform="rotate(30 60 60)"><line id="box" x1="20" x2="100" y1="60" y2="60" stroke="teal" stroke-width="10"/></g>""",
            (82.94, 53.66)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_non_scaling_stroke_in_a_scaled_page() =>
        SvgBoxAsync(
            """<g transform="scale(3)"><line id="box" x1="10" x2="60" y1="20" y2="20" stroke="teal" stroke-width="4" vector-effect="non-scaling-stroke"/></g>""",
            (154, 4)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_stroke_width_in_percent() =>
        SvgBoxAsync(
            """<line id="box" x1="20" x2="240" y1="70" y2="70" stroke="teal" stroke-width="5%"/>""",
            (232.75, 12.75)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_stroke_width_that_mixes_units_in_calc() =>
        SvgBoxAsync(
            """<line id="box" x1="20" x2="240" y1="70" y2="70" stroke="teal" stroke-width="calc(2px + 2%)"/>""",
            (227.1, 7.1)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_stroke_width_in_percent_of_an_SVG_that_CSS_resizes() =>
        SvgBoxAsync(
            """<svg width="200" height="100" style="width:400px;height:200px"><line id="box" x1="20" x2="200" y1="60" y2="60" stroke="teal" stroke-width="10%"/></svg>""",
            (211.62, 31.62)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_stroked_rect_with_no_height_which_Chromium_does_not_paint() =>
        SvgBoxAsync("""<rect id="box" x="30" y="40" width="20" height="0" stroke="teal" stroke-width="1"/>""", (0, 0));

    [Fact]
    public Task Of_an_SVG_shape_a_stroked_path_with_no_data() =>
        SvgBoxAsync("""<path id="box" stroke="red" stroke-width="12"/>""", (0, 0));

    [Fact]
    public Task Of_an_SVG_shape_a_moveto_only_path_which_Chromium_grows_by_the_miter_limit() =>
        SvgBoxAsync("""<path id="box" d="M30,40" stroke="red" stroke-width="12"/>""", (48, 48));

    [Fact]
    public Task Of_an_SVG_shape_a_single_segment_path_from_CSS_d() =>
        SvgBoxAsync("""<path id="box" style="d: path('M20 70 H240')" stroke="red" stroke-width="12"/>""", (232, 12));

    [Fact]
    public Task Of_an_SVG_shape_a_diagonal_non_scaling_stroke_under_a_rotation_measured_on_the_rotated_line() =>
        SvgBoxAsync(
            """<g transform="translate(60 20) rotate(45)"><line id="box" x1="0" y1="0" x2="100" y2="100" stroke="teal" stroke-width="10" vector-effect="non-scaling-stroke"/></g>""",
            (161.42, 161.42)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_curved_non_scaling_stroke_under_a_rotation_measured_on_its_control_points() =>
        SvgBoxAsync(
            """<g transform="translate(60 20) rotate(30)"><path id="box" d="M0 0 c0 100 100 100 100 0" fill="none" stroke="teal" stroke-width="10" stroke-linejoin="round" vector-effect="non-scaling-stroke"/></g>""",
            (273.56, 273.56)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_rotated_elliptical_arc_with_a_non_scaling_stroke_measured_on_its_conic_control_points() =>
        SvgBoxAsync(
            """<path id="box" d="M10 130 A110 90 0 0 1 200 130" fill="none" stroke="teal" stroke-width="10" vector-effect="non-scaling-stroke" transform="rotate(-30 100 100)"/>""",
            (380.2, 380)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_one_third_circle_with_a_non_scaling_stroke_drawn_as_one_conic() =>
        SvgBoxAsync(
            """<g transform="translate(150 100) rotate(30)"><path id="box" d="M50 0 A50 50 0 0 1 -25 43.30127" fill="none" stroke="teal" stroke-width="5" vector-effect="non-scaling-stroke"/></g>""",
            (188.87, 187.32)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_non_scaling_stroke_under_a_root_viewBox() =>
        SvgBoxAsync(
            """<svg width="300" height="200" viewBox="0 0 150 100"><line id="box" x1="10" x2="140" y1="50" y2="50" stroke="teal" stroke-width="8" vector-effect="non-scaling-stroke"/></svg>""",
            (268, 8)
        );

    [Fact]
    public Task Of_an_SVG_shape_a_stroked_rect_under_a_CSS_perspective() =>
        WithBoxQuadsAsync(page =>
            SvgBoxAsync(
                """<svg width="400" height="200" style="transform:perspective(400px) rotateY(45deg)"><rect id="box" x="20" y="30" width="100" height="140" stroke="teal" stroke-width="8"/></svg>""",
                (130.75, 219.35),
                page
            )
        );

    [Fact]
    public Task Of_an_SVG_shape_a_stroked_rect_moved_toward_a_CSS_perspective() =>
        WithBoxQuadsAsync(page =>
            SvgBoxAsync(
                """<svg width="400" height="200" style="transform:perspective(400px) translateZ(100px)"><rect id="box" x="20" y="30" width="100" height="140" stroke="teal" stroke-width="8"/></svg>""",
                (144, 197.33),
                page
            )
        );

    [Fact]
    public async Task Of_an_SVG_shape_a_non_scaling_polyline_measured_on_the_points_an_animation_sets()
    {
        await chromium.Page.SetContentAsync(
            """<body style="margin:0"><svg width="200" height="100"><polyline id="box" data-testid="box" points="20,90 120,80" fill="none" stroke="teal" stroke-width="4" vector-effect="non-scaling-stroke"><set attributeName="points" to="20,90 60,60 120,80 180,40" begin="0s"/></polyline></svg></body>"""
        );
        await chromium.Page.WaitForFunctionAsync(
            "() => document.querySelector('#box').animatedPoints.numberOfItems === 4"
        );

        var (reader, box) = await BoxOfAsync("#box");

        Assert.Equal(new BoundingBox(12, 32, 176, 66), reader);
        Assert.Equal(box, reader);
    }

    [Fact]
    public Task Of_an_SVG_shape_a_stroked_line_under_a_preserve_3d_parent_in_a_Chromium_without_getBoxQuads() =>
        WithBoxQuadsAsync(async page =>
        {
            await page.SetContentAsync(
                """<body style="margin:8px"><div style="transform-style:preserve-3d"><svg width="300" height="200"><line id="box" data-testid="box" x1="20" x2="240" y1="70" y2="70" stroke="teal" stroke-width="10"/></svg></div></body>"""
            );
            await page.EvaluateAsync(
                """() => { Element.savedBoxQuads = Object.getOwnPropertyDescriptor(Element.prototype, "getBoxQuads"); delete Element.prototype.getBoxQuads; }"""
            );
            try
            {
                Assert.Equal(
                    "undefined",
                    await page.EvaluateAsync<string>("() => typeof Element.prototype.getBoxQuads")
                );

                var (reader, box) = await BoxOfAsync("#box", page);

                Assert.Equal(new BoundingBox(23, 73, 230, 10), reader);
                Assert.Equal(box, reader);
            }
            finally
            {
                await page.EvaluateAsync(
                    """() => { if (Element.savedBoxQuads !== undefined) Object.defineProperty(Element.prototype, "getBoxQuads", Element.savedBoxQuads); }"""
                );
            }
        });

    [Fact]
    public async Task Of_an_SVG_shape_a_stroked_line_under_display_none()
    {
        await chromium.Page.SetContentAsync(
            """<body style="margin:8px"><div style="zoom:2"><svg width="300" height="200"><g style="display:none"><line id="box" data-testid="box" x1="20" x2="240" y1="70" y2="70" stroke="teal" stroke-width="12"/></g></svg></div></body>"""
        );

        var (reader, _) = await BoxOfAsync("#box");

        Assert.Null(reader);
    }

    /// <summary>A shape in a zoomed page: the reader's rect next to Chromium's border box, and half its size.</summary>
    private async Task SvgBoxAsync(string shape, (double Width, double Height) size, IPage? on = null)
    {
        var page = on ?? chromium.Page;
        var svg = shape.StartsWith("<svg", StringComparison.Ordinal)
            ? shape
            : $"""<svg width="300" height="200">{shape}</svg>""";
        await page.SetContentAsync(
            $"""<body style="margin:8px"><div style="zoom:2">{svg.Replace("id=\"box\"", "id=\"box\" data-testid=\"box\"", StringComparison.Ordinal)}</div></body>"""
        );

        var (reader, box) = await BoxOfAsync("#box", page);

        Assert.NotNull(reader);
        Assert.NotNull(box);
        AssertClose(box.X, reader.X);
        AssertClose(box.Y, reader.Y);
        AssertClose(box.Width, reader.Width);
        AssertClose(box.Height, reader.Height);
        AssertClose(size.Width, reader.Width / 2);
        AssertClose(size.Height, reader.Height / 2);
    }

    // Upstream's pinned Chrome 161 has Element.getBoxQuads; the Chromium 160 of Playwright 1.66 has it only behind this flag.
    private static async Task WithBoxQuadsAsync(Func<IPage, Task> body)
    {
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(
            new BrowserTypeLaunchOptions { Args = ["--enable-experimental-web-platform-features"] }
        );
        var page = await browser.NewPageAsync(
            new BrowserNewPageOptions
            {
                ViewportSize = new ViewportSize { Width = 1280, Height = 720 },
            }
        );
        Assert.Equal("function", await page.EvaluateAsync<string>("() => typeof Element.prototype.getBoxQuads"));
        await body(page);
    }

    // Vitest's toBeCloseTo(expected, 1).
    private static void AssertClose(double expected, double actual) =>
        Assert.InRange(actual, expected - 0.05, expected + 0.05);

    private async Task<(BoundingBox? Reader, BoundingBox? Box)> BoxOfAsync(string selector, IPage? on = null)
    {
        var locator = (on ?? chromium.Page).Locator(selector);
        var node = await chromium.ReadAsync(locator);
        Assert.NotNull(node);
        var box = await locator.BoundingBoxAsync();
        return (node.Rect, box is null ? null : new BoundingBox(box.X, box.Y, box.Width, box.Height));
    }

    /// <summary>The reader's rect for the element next to Playwright's own bounding box, and its size.</summary>
    private async Task BoxAsync(string html, (double Width, double Height)? size)
    {
        // The id is the reader's test id too, so the box is listed whatever its role.
        await chromium.Page.SetContentAsync(
            $"""<body style="margin:0">{html.Replace("id=\"box\"", "id=\"box\" data-testid=\"box\"", StringComparison.Ordinal)}</body>"""
        );
        var locator = chromium.Page.Locator("#box");
        var node = await chromium.ReadAsync(locator);
        Assert.NotNull(node);
        var reader = node.Rect;
        var box = await locator.BoundingBoxAsync();
        Assert.Equal(box is null ? null : new BoundingBox(box.X, box.Y, box.Width, box.Height), reader);
        Assert.Equal(size, reader is null ? null : ((double Width, double Height)?)(reader.Width, reader.Height));
    }
}
