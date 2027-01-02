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
        await page.EvaluateAsync(Masks.PlaceMasks);
        Assert.Equal("none", await page.EvaluateAsync<string>(InputTransform));
        await page.EvaluateAsync(Masks.RemoveMasks);
        Assert.Equal("running", await page.EvaluateAsync<string>(PlayState));
    }

    [Fact]
    public async Task Draws_an_endless_CSS_animation_that_fills_backwards_without_the_animation_while_masks_are_placed_and_resumes_it_after()
    {
        var page = chromium.Page;
        await page.SetContentAsync(
            """
            <style>
              .dot { display: inline-block; animation: blink 1.2s infinite both }
              #second { animation-delay: -0.3s }
              @keyframes blink { 0%, 100% { opacity: 0 } 50% { opacity: 1 } }
            </style><span class="dot" id="first">LIVE</span><span class="dot" id="second">.</span>
            """
        );
        Task<string[]> OpacitiesAsync() =>
            page.EvaluateAsync<string[]>(
                "() => ['first', 'second'].map((id) => getComputedStyle(document.getElementById(id)).opacity)"
            );
        await page.EvaluateAsync(Masks.PlaceMasks);
        Assert.Equal(["1", "1"], await OpacitiesAsync());
        await page.EvaluateAsync(Masks.RemoveMasks);
        Assert.Equal(
            ["both running", "both running"],
            await page.EvaluateAsync<string[]>(
                "() => document.getAnimations().map((animation) => animation.effect.getTiming().fill + ' ' + animation.playState)"
            )
        );
    }

    [Fact]
    public async Task Resumes_an_endless_CSS_animation_where_it_was_once_masks_are_removed_still_under_the_pages_animation_play_state_and_without_an_animationend()
    {
        var page = chromium.Page;
        await page.SetContentAsync(
            """
            <style>
              #marquee { display: inline-block }
              #ticker.live #marquee { animation: scroll 100s linear infinite }
              #ticker.paused #marquee { animation-play-state: paused }
              @keyframes scroll { from { transform: translateX(100px) } to { transform: translateX(-100px) } }
            </style><div id="ticker"><span id="marquee">news</span></div>
            """
        );
        await page.EvaluateAsync(
            """
            () => {
              const element = document.getElementById('marquee');
              const events = [];
              Object.assign(window, { marqueeEvents: events });
              for (const type of ['animationstart', 'animationend', 'animationcancel']) element.addEventListener(type, (event) => events.push(event.type));
              document.getElementById('ticker').classList.add('live');
              element.getAnimations()[0].currentTime = 50000;
            }
            """
        );
        async Task EventsAsync(string expected)
        {
            await page.WaitForFunctionAsync(
                "(expected) => window.marqueeEvents.join() === expected",
                expected,
                new() { Timeout = 5_000 }
            );
        }

        await EventsAsync("animationstart");
        await page.EvaluateAsync(Masks.PlaceMasks);
        await EventsAsync("animationstart,animationcancel");
        await page.EvaluateAsync(Masks.RemoveMasks);
        var time = await page.EvaluateAsync<double>(MarqueeTime);
        // Within floating point: the time is set back through startTime, and no frame may have passed since.
        Assert.True(time >= 50000 - 1e-6, $"time {time}");
        await page.EvaluateAsync("() => document.getElementById('ticker').classList.add('paused')");
        Assert.Equal("paused", await page.EvaluateAsync<string>(MarqueePlayState));
    }

    [Fact]
    public async Task Leaves_an_endless_CSS_animation_the_page_removed_hid_paused_or_sped_up_while_masks_were_placed_as_the_page_left_it()
    {
        var page = chromium.Page;
        await page.SetContentAsync(
            """
            <style>
              .marquee { display: inline-block; animation: scroll 100s linear infinite }
              .marquee.done { animation: none }
              .marquee.paused { animation-play-state: paused }
              .closed { display: none }
              #badge { display: contents }
              @keyframes scroll { from { transform: translateX(100px) } to { transform: translateX(-100px) } }
            </style><span class="marquee" id="loading">loading</span><span class="marquee" id="news">news</span><span class="marquee" id="ticker">ticker</span><span class="marquee" id="feed">feed</span><div id="panel"><span class="marquee" id="spinner">spinner</span><span class="marquee" id="badge">new</span></div>
            """
        );
        await page.WaitForFunctionAsync(
            "() => document.getAnimations().map((animation) => animation.pending).join() === 'false,false,false,false,false,false'",
            null,
            new() { Timeout = 5_000 }
        );
        await page.EvaluateAsync(
            """
            () => {
              const [, , ticker, feed] = document.getAnimations();
              feed.currentTime = 50000;
              Object.assign(window, { ticker, feed });
            }
            """
        );
        await page.EvaluateAsync(Masks.PlaceMasks);
        await page.EvaluateAsync(
            """
            () => {
              document.getElementById('loading').classList.add('done');
              document.getElementById('news').classList.add('paused');
              document.getElementById('panel').classList.add('closed');
              const { ticker, feed } = window;
              ticker.pause();
              feed.playbackRate = 2;
            }
            """
        );
        await page.EvaluateAsync(
            "() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)))"
        );
        await page.EvaluateAsync(Masks.RemoveMasks);
        Assert.Equal(
            ["news paused", "ticker paused", "feed running"],
            await page.EvaluateAsync<string[]>(
                "() => document.getAnimations().map((animation) => animation.effect.target.id + ' ' + animation.playState)"
            )
        );
        Assert.True(await page.EvaluateAsync<double>("() => Number(window.feed.currentTime)") < 60000);
    }

    [Fact]
    public async Task Leaves_a_scroll_driven_animation_at_the_progress_its_scroller_gives_it_while_masks_are_placed()
    {
        var page = chromium.Page;
        await page.SetViewportSizeAsync(400, 300);
        await page.SetContentAsync(
            """
            <style>
              body { margin: 0 }
              #bar { position: fixed; top: 0; left: 0; width: 100%; height: 8px; transform-origin: 0 50%; animation: grow linear both; animation-timeline: scroll(root block); }
              @keyframes grow { from { transform: scaleX(0) } to { transform: scaleX(1) } }
            </style><div id="bar"></div><div style="height: 2300px"></div>
            """
        );
        await page.EvaluateAsync("() => scrollTo(0, 1000)");
        var transform = () =>
            page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('bar')).transform");
        async Task WaitForTransformAsync(string expected)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                if ((await transform()) == expected)
                    return;
                await Task.Delay(50);
            }
            throw new TimeoutException($"transform never became {expected}");
        }
        await WaitForTransformAsync("matrix(0.5, 0, 0, 1, 0, 0)");
        await page.EvaluateAsync(Masks.PlaceMasks);
        Assert.Equal("matrix(0.5, 0, 0, 1, 0, 0)", await transform());
        await page.EvaluateAsync(Masks.RemoveMasks);
        await page.EvaluateAsync("() => scrollTo(0, 0)");
        await WaitForTransformAsync("matrix(0, 0, 0, 1, 0, 0)");
    }

    [Fact]
    public async Task Keeps_an_endless_CSS_animation_paused_once_masks_are_removed_when_the_page_paused_it_in_the_same_task_as_the_masks()
    {
        var page = chromium.Page;
        await page.SetContentAsync(
            """
            <style>
              #marquee { display: inline-block; animation: scroll 100s linear infinite }
              #ticker.paused #marquee { animation-play-state: paused }
              @keyframes scroll { from { transform: translateX(100px) } to { transform: translateX(-100px) } }
            </style><div id="ticker"><span id="marquee">news</span></div>
            """
        );
        await page.WaitForFunctionAsync(
            "() => document.getElementById('marquee').getAnimations()[0].pending === false"
        );
        await page.EvaluateAsync(
            $"() => {{ document.getElementById('ticker').classList.add('paused'); ({Masks.PlaceMasks})(); }}"
        );
        await page.EvaluateAsync(Masks.RemoveMasks);
        await page.EvaluateAsync("() => new Promise(requestAnimationFrame)");
        Assert.Equal("paused", await page.EvaluateAsync<string>(MarqueePlayState));
    }

    [Fact]
    public async Task Hides_a_caret_whose_inline_style_sets_caret_color_with_important_while_masks_are_placed_and_restores_the_style_after()
    {
        var page = chromium.Page;
        const string style = "caret-color: #ff0000 !important; font: 28px monospace";
        await page.SetContentAsync(
            $"""<input id="notes" value="Deliver after 10" style="{style}"><form id="order" style="{style}"><input name="style"></form><div id="host"></div>"""
        );
        await page.EvaluateAsync(
            $$"""
            (inline) => {
              const shadow = document.getElementById('host').attachShadow({ mode: 'open' });
              shadow.innerHTML = `<textarea style="${inline}"></textarea>`;
            }
            """,
            style
        );
        Task<string[]> CaretsAsync() =>
            page.EvaluateAsync<string[]>(
                """
                () => [
                  getComputedStyle(document.getElementById('notes')).caretColor,
                  getComputedStyle(document.getElementById('order')).caretColor,
                  getComputedStyle(document.getElementById('host').shadowRoot.querySelector('textarea')).caretColor,
                ]
                """
            );
        Task<string?[]> StylesAsync() =>
            page.EvaluateAsync<string?[]>(
                """
                () => [
                  document.getElementById('notes').getAttribute('style'),
                  document.getElementById('order').getAttribute('style'),
                  document.getElementById('host').shadowRoot.querySelector('textarea').getAttribute('style'),
                ]
                """
            );
        Assert.Equal(["rgb(255, 0, 0)", "rgb(255, 0, 0)", "rgb(255, 0, 0)"], await CaretsAsync());
        await page.EvaluateAsync(Masks.PlaceMasks);
        Assert.Equal(["rgba(0, 0, 0, 0)", "rgba(0, 0, 0, 0)", "rgba(0, 0, 0, 0)"], await CaretsAsync());
        await page.EvaluateAsync(
            "() => document.getElementById('notes').style.setProperty('caret-color', 'transparent')"
        );
        await page.EvaluateAsync(Masks.RemoveMasks);
        Assert.Equal(["rgba(0, 0, 0, 0)", "rgb(255, 0, 0)", "rgb(255, 0, 0)"], await CaretsAsync());
        Assert.Equal(new string?[] { style, style }, (await StylesAsync()).Skip(1));
    }

    [Fact]
    public async Task Restores_a_caret_whose_inline_important_caret_color_the_page_set_through_CSSOM_under_a_CSP_that_blocks_style_attributes()
    {
        // A fresh page: a meta CSP outlives SetContentAsync on the class page and would block the inline styles of later tests.
        var page = await chromium.NewPageAsync();
        try
        {
            await page.SetContentAsync(
                """
                <meta http-equiv="Content-Security-Policy" content="style-src 'self'"><input id="notes" value="Deliver after 10">
                """
            );
            await page.EvaluateAsync(
                "() => document.getElementById('notes').style.setProperty('caret-color', '#ff0000', 'important')"
            );
            Task<string> CaretAsync() =>
                page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('notes')).caretColor");
            await page.EvaluateAsync(Masks.PlaceMasks);
            Assert.Equal("rgba(0, 0, 0, 0)", await CaretAsync());
            await page.EvaluateAsync(Masks.RemoveMasks);
            Assert.Equal("rgb(255, 0, 0)", await CaretAsync());
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [Fact]
    public async Task Finishes_a_finite_CSS_animation_the_page_paused_before_its_start_while_masks_are_placed()
    {
        var page = chromium.Page;
        await page.SetContentAsync(
            """
            <style>
              #card { animation: reveal 1s both; animation-play-state: paused }
              @keyframes reveal { from { opacity: 0 } to { opacity: 1 } }
            </style><div id="card">plan</div>
            """
        );
        Task<string> OpacityAsync() =>
            page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('card')).opacity");
        Assert.Equal("0", await OpacityAsync());
        await page.EvaluateAsync(Masks.PlaceMasks);
        Assert.Equal("1", await OpacityAsync());
        await page.EvaluateAsync(Masks.RemoveMasks);
    }
}
