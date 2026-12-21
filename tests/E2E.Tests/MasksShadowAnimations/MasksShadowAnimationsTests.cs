// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.MasksShadowAnimations;

/// <summary>
/// Ported from <c>packages/web/tests/integration/masks-shadow-animations.test.ts</c> upstream: mask placement stops animations inside
/// shadow roots too, holds endless ones before their start, and keeps the page's animation-play-state when resuming.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class MasksShadowAnimationsTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    private const string PlayState = "() => window.passwordAnimation.playState";
    private const string InputTransform =
        "() => getComputedStyle(document.getElementById('host').shadowRoot.querySelector('input')).transform";
    private const string MarqueeTime =
        "() => Number(document.getElementById('marquee').getAnimations()[0].currentTime)";
    private const string MarqueePlayState = "() => document.getElementById('marquee').getAnimations()[0].playState";

    [Fact]
    public async Task Holds_an_endless_animation_inside_a_shadow_root_before_its_start_while_masks_are_placed_and_resumes_it_after()
    {
        var page = chromium.Page;
        await page.SetContentAsync("<div id=\"host\"></div>");
        await page.EvaluateAsync(
            """
            () => {
              const shadow = document.getElementById('host').attachShadow({ mode: 'open' });
              const input = document.createElement('input');
              input.type = 'password';
              shadow.append(input);
              const animation = input.animate([{ transform: 'translateX(0)' }, { transform: 'translateX(100px)' }], { duration: 1000, iterations: Infinity });
              animation.currentTime = 500;
              Object.assign(window, { passwordAnimation: animation });
            }
            """
        );
        var state = await page.EvaluateAsync<MaskState>(Masks.PlaceMasks, "input[type=password i]");
        Assert.Equal(1, state.Count);
        Assert.Equal("none", await page.EvaluateAsync<string>(InputTransform));
        var after = await page.EvaluateAsync<MaskState>(Masks.RemoveMasks, "input[type=password i]");
        Assert.Equal(state.Boxes, after.Boxes);
        Assert.Equal("running", await page.EvaluateAsync<string>(PlayState));
    }

    [Fact]
    public async Task Resumes_an_endless_css_animation_where_it_was_once_masks_are_removed_still_under_the_pages_animation_play_state()
    {
        await chromium.Page.SetContentAsync(
            """
            <style>
              #marquee { display: inline-block; animation: scroll 100s linear infinite }
              #ticker.paused #marquee { animation-play-state: paused }
              @keyframes scroll { from { transform: translateX(100px) } to { transform: translateX(-100px) } }
            </style>
            <div id="ticker"><span id="marquee">news</span></div>
            <input type="password">
            """
        );
        await chromium.Page.EvaluateAsync(
            "() => { document.getElementById('marquee').getAnimations()[0].currentTime = 50000; }"
        );
        await chromium.Page.EvaluateAsync<MaskState>(Masks.PlaceMasks, "input[type=password i]");
        await chromium.Page.EvaluateAsync<MaskState>(Masks.RemoveMasks, "input[type=password i]");
        var time = await chromium.Page.EvaluateAsync<double>(MarqueeTime);
        Assert.True(time >= 50000, $"time {time}");
        Assert.Equal("running", await chromium.Page.EvaluateAsync<string>(MarqueePlayState));
        await chromium.Page.EvaluateAsync("() => document.getElementById('ticker').classList.add('paused')");
        Assert.Equal("paused", await chromium.Page.EvaluateAsync<string>(MarqueePlayState));
    }
}
