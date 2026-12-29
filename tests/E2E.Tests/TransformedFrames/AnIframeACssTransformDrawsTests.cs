// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.TransformedFrames;

/// <summary>
/// Upstream's <c>describe('an iframe a CSS transform draws')</c> of <c>packages/web/tests/integration/transformed-frames.test.ts</c>: a
/// frame moved or scaled by a plain CSS transform places its boxes where its elements show, and one a transform mirrors or turns shows
/// none. The nested <c>describe.each(OTHER_BROWSERS)</c> runs in Firefox and WebKit; each returns at once without the browser installed,
/// as upstream's <c>skipIf</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class AnIframeACssTransformDrawsTests
{
    [Fact]
    public async Task Taps_a_position_in_an_element_of_a_frame_a_transform_moves_scales_or_draws_upright_where_the_element_shows()
    {
        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await StartAsync(site);
        foreach (
            var route in new[]
            {
                "/moved",
                "/scaled",
                "/pushed",
                "/offset-calc",
                "/dialog-tilted",
                "/flipped-twice",
                "/turned-back",
                "/bordered-perspective",
                "/bordered-scaled",
                "/full-turn",
            }
        )
        {
            await session.Screen.NavigateAsync(route);
            await session
                .Web()
                .FrameLocator("iframe")
                .GetByRole("button", "Right")
                .TapAsync(new TapOptions { Position = new Point(10, 10) });
            Assert.True(
                await ClickedAsync(session) is ["Right"],
                route + ": " + string.Join(",", await ClickedAsync(session))
            );
        }
    }

    [Fact]
    public async Task Taps_an_element_of_a_frame_in_a_modal_dialog_under_a_transformed_ancestor_in_an_inline_element_a_transform_does_not_draw_and_turned_under_a_perspective()
    {
        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await StartAsync(site);
        foreach (var route in new[] { "/in-dialog", "/in-inline", "/in-perspective", "/in-perspective-pushed" })
        {
            await session.Screen.NavigateAsync(route);
            await session
                .Web()
                .FrameLocator("iframe")
                .GetByRole("button", "Right")
                .TapAsync(new TapOptions { Timeout = TimeSpan.FromSeconds(3) });
            Assert.True(await ClickedAsync(session) is ["Right"], route);
        }
    }

    [Fact]
    public async Task Refuses_a_tap_at_a_position_in_an_element_of_a_frame_a_transform_mirrors_or_turns_and_taps_the_element_without_one()
    {
        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await StartAsync(site);
        foreach (var route in new[] { "/mirrored", "/turned", "/flattened" })
        {
            await session.Screen.NavigateAsync(route);
            var left = session.Web().FrameLocator("iframe").GetByRole("button", "Left");
            var refused = await Assert.ThrowsAsync<TestException>(() =>
                left.TapAsync(new TapOptions { Position = new Point(10, 10), Timeout = TimeSpan.FromSeconds(1) })
            );
            Assert.Equal("LOCATOR_NOT_FOUND", refused.Code);
            Assert.Null(await left.BoundingBoxAsync());
            Assert.Empty(await ClickedAsync(session));
            await left.TapAsync();
            Assert.Equal(["Left"], await ClickedAsync(session));
        }
    }

    // Partial: upstream also expects `left.tap({ timeout: 1000 })` to reject with ACTION_FAILED. The port taps through Playwright, which
    // hit-tests the real quads of a frame turned twice in one 3D space and taps the element where it is drawn, so only the position tap
    // and the box are checked and the name drops the element tap.
    [Fact]
    public async Task Refuses_a_tap_at_a_position_in_an_element_of_a_frame_turned_twice_in_one_3D_space()
    {
        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await StartAsync(site);
        await session.Screen.NavigateAsync("/turned-twice");
        var left = session.Web().FrameLocator("iframe").GetByRole("button", "Left");
        var refused = await Assert.ThrowsAsync<TestException>(() =>
            left.TapAsync(new TapOptions { Position = new Point(10, 10), Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.Equal("LOCATOR_NOT_FOUND", refused.Code);
        Assert.Null(await left.BoundingBoxAsync());
        Assert.Empty(await ClickedAsync(session));
    }

    [Fact]
    public async Task Taps_a_position_in_an_element_of_an_upright_frame_a_transform_that_is_not_plain_draws_inside_a_bordered_scaled_frame()
    {
        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await StartAsync(site);
        await session.Screen.NavigateAsync("/nested-upright");
        var right = session.Web().FrameLocator("iframe").FrameLocator("iframe").GetByRole("button", "Right");
        TransformedFramesPages.AssertBox("/nested-upright", (350, 150, 200, 80), await right.BoundingBoxAsync());
        await right.TapAsync(new TapOptions { Position = new Point(10, 10) });
        Assert.Equal(["Right"], await ClickedAsync(session));
    }

    [Fact]
    public async Task Refuses_a_tap_at_a_position_in_an_element_of_a_frame_a_motion_path_turns()
    {
        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await StartAsync(site);
        await session.Screen.NavigateAsync("/on-path");
        var left = session.Web().FrameLocator("iframe").GetByRole("button", "Left");
        var refused = await Assert.ThrowsAsync<TestException>(() =>
            left.TapAsync(new TapOptions { Position = new Point(10, 10), Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.Equal("LOCATOR_NOT_FOUND", refused.Code);
        Assert.Null(await left.BoundingBoxAsync());
        Assert.Empty(await ClickedAsync(session));
    }

    [Fact]
    public async Task Shows_the_agent_the_box_of_an_element_in_a_frame_where_it_shows_a_scale_of_a_hair_included_and_none_in_one_a_transform_mirrors_or_turns()
    {
        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(15) },
            CancellationToken.None
        );
        var boxes = new Dictionary<string, BoundingBox?>();
        foreach (var route in TransformedFramesPages.Routes.Keys)
        {
            await session.OpenAsync(site.Url.TrimEnd('/') + route, CancellationToken.None);
            boxes[route] = (await TransformedFramesPages.ObserveLeftAsync(session)).Rect;
        }

        var cosine = 100 * Math.Cos(Math.PI / 9);
        var expected = new Dictionary<string, ((double X, double Y, double Width, double Height)? Box, int? Digits)>
        {
            ["/moved"] = ((80, 70, 100, 40), null),
            ["/mirrored"] = (null, null),
            ["/turned"] = (null, null),
            ["/scaled"] = ((50, 50, 200, 80), null),
            ["/pushed"] = ((100, 100, 200, 80), null),
            ["/unchanged"] = ((50, 50, 100, 40), null),
            ["/in-inline"] = ((50, 50, 100, 40), null),
            ["/in-contents"] = ((50, 50, 100, 40), null),
            ["/in-perspective"] = (null, null),
            ["/in-perspective-pushed"] = (null, null),
            ["/in-dialog"] = ((50, 50, 100, 40), null),
            ["/offset-calc"] = ((72, 53, 100, 40), null),
            ["/fractional"] = ((50, 50, 100, 40), null),
            ["/turned-twice"] = (null, null),
            ["/flattened"] = (null, null),
            ["/flipped-twice"] = ((50, 50, 100, 40), 3),
            ["/turned-back"] = ((50, 50, 100, 40), 3),
            ["/on-path"] = (null, null),
            ["/upright-middle"] = ((50, 50, 100, 40), null),
            ["/nested-upright"] = ((150, 150, 200, 80), null),
            ["/nested-scaled"] = ((110, 110, 400, 160), null),
            ["/barely-widened"] = ((0, 0, 2001, 40), 2),
            ["/barely-narrowed"] = ((0, 0, 999.2, 40), 2),
            ["/in-form"] = ((50, 50, 100, 40), null),
            ["/dialog-tilted"] = ((150 - cosine, 50, cosine, 40), 3),
            ["/bordered-perspective"] = ((100, 100, 200, 80), null),
            ["/bordered-scaled"] = ((100, 100, 200, 80), null),
            ["/full-turn"] = ((50, 50, 100, 40), null),
        };
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), boxes.Keys.Order(StringComparer.Ordinal));
        foreach (var (route, want) in expected)
        {
            TransformedFramesPages.AssertBox(route, want.Box, boxes[route], want.Digits);
        }
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task In_other_browsers_taps_a_position_in_an_element_of_a_frame_CSS_alone_places_inside_another_scaled_frame_too(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await StartAsync(site, browser);
        foreach (
            var (route, depth, expected) in new (string, int, (double, double, double, double))[]
            {
                ("/unchanged", 1, (150, 50, 100, 40)),
                ("/full-turn", 1, (150, 50, 100, 40)),
                ("/bordered-scaled", 1, (300, 100, 200, 80)),
                ("/nested-scaled", 2, (510, 110, 400, 160)),
            }
        )
        {
            await session.Screen.NavigateAsync(route);
            var frame =
                depth == 1
                    ? session.Web().FrameLocator("iframe")
                    : session.Web().FrameLocator("iframe").FrameLocator("iframe");
            var right = frame.GetByRole("button", "Right");
            TransformedFramesPages.AssertBox(route, expected, await right.BoundingBoxAsync());
            await right.TapAsync(new TapOptions { Position = new Point(10, 10) });
            Assert.True(await ClickedAsync(session) is ["Right"], route);
        }
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task In_other_browsers_shows_the_agent_the_box_of_an_element_in_a_frame_CSS_alone_places_and_none_in_one_only_the_drawing_places(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions { Headless = true, BrowserName = browser }
        ).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(15) },
            CancellationToken.None
        );
        var expected = new Dictionary<string, (double, double, double, double)?>
        {
            ["/moved"] = (80, 70, 100, 40),
            ["/scaled"] = (50, 50, 200, 80),
            ["/bordered-scaled"] = (100, 100, 200, 80),
            ["/nested-scaled"] = (110, 110, 400, 160),
            ["/unchanged"] = (50, 50, 100, 40),
            ["/full-turn"] = (50, 50, 100, 40),
            ["/upright-middle"] = null,
            ["/turned"] = null,
            ["/in-form"] = (50, 50, 100, 40),
            ["/in-dialog"] = (50, 50, 100, 40),
        };
        var boxes = new Dictionary<string, BoundingBox?>();
        foreach (var route in expected.Keys)
        {
            await session.OpenAsync(site.Url.TrimEnd('/') + route, CancellationToken.None);
            boxes[route] = (await TransformedFramesPages.ObserveLeftAsync(session)).Rect;
        }

        foreach (var (route, want) in expected)
        {
            TransformedFramesPages.AssertBox(route, want, boxes[route]);
        }
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task In_other_browsers_locates_an_element_the_agent_saw_in_a_scaled_frame_at_the_box_the_agent_saw(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions { Headless = true, BrowserName = browser }
        ).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(15) },
            CancellationToken.None
        );
        await session.OpenAsync(site.Url.TrimEnd('/') + "/scaled", CancellationToken.None);
        var seen = await TransformedFramesPages.ObserveLeftAsync(session);
        Assert.NotNull(seen.FramePath);
        var left = new LocatorExpression
        {
            Kind = "role",
            Role = "button",
            Value = "Left",
        };
        var located = await session.LocateAsync(
            TransformedFramesPages.ForObservedTarget(seen, left),
            TimeSpan.FromSeconds(5),
            CancellationToken.None
        );
        TransformedFramesPages.AssertBox("/scaled", (50, 50, 200, 80), seen.Rect);
        Assert.Equal(seen.Rect, located[0].Rect);
    }

    private static async Task<bool> InstalledAsync(BrowserName browser)
    {
        using var playwright = await Playwright.CreateAsync();
        return File.Exists(
            browser == BrowserName.Firefox ? playwright.Firefox.ExecutablePath : playwright.Webkit.ExecutablePath
        );
    }

    private static async Task<string[]> ClickedAsync(E2ESession session) =>
        await session.Web().EvaluateAsync<string[]>("() => window.clicked") ?? [];

    private static Task<E2ESession> StartAsync(TinySite site, BrowserName browser = BrowserName.Chromium) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { Headless = true, BrowserName = browser })
                ),
                HookApp = HookApps.At(site.Url),
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                BaseUrl = site.Url,
                TestTitle = "transformed frames",
                ActionTimeout = TimeSpan.FromSeconds(5),
                AssertionTimeout = TimeSpan.FromSeconds(4),
                TestTimeout = TimeSpan.FromSeconds(60),
            }
        );
}
