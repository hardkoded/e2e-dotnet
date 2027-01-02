// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.ClickScroll;

/// <summary>
/// <c>test.describe('page click scroll')</c> of upstream's <c>apps/testbed/tests/click-scroll.e2e.ts</c> (Playwright's
/// <c>page-click-scroll.spec.ts</c>). <c>TapAsync</c> stands for <c>page.click</c>, and a <c>text=</c> selector is a substring
/// <c>GetByText</c>. Not ported, as upstream: should not crash when force-clicking hidden input (no <c>force</c>); should not scroll the page
/// when scroll is "none", should click in-viewport element when scroll is "none", should not scroll nested container when scroll is "none",
/// should not scroll on hover when scroll is "none" (no <c>scroll</c> option); should scroll into view display:contents with position
/// (Playwright skips it on Chromium).
/// </summary>
public sealed class PageClickScrollTests : PlaywrightTest
{
    [Test]
    public async Task Should_not_hit_scroll_bar()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <style>
                  .categories { width: 180px; display: flex; overflow-x: scroll; }
                  button { flex: none; height: 28px; }
                </style>
                <div class="categories">
                  <button>One</button>
                  <button>Two</button>
                  <button>Three</button>
                  <button onclick="window._clicked=true;">Story</button>
                  <button>More</button>
                  <button>Items</button>
                  <button>Here</button>
                </div>
                """
            )
        );
        await Screen.GetByText("Story", exact: false).TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(2) });
        Assert.That(await WebContext.EvaluateAsync<bool>("window._clicked"), Is.True);
    }

    [Test]
    public async Task Should_scroll_into_view_display_contents()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <div style="background:red;height:2000px">filler</div>
                <div>
                  Example text, and button here:
                  <button style="display: contents" onclick="window._clicked=true;">click me</button>
                </div>
                """
            )
        );
        await Screen
            .GetByText("click me", exact: false)
            .TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(5) });
        Assert.That(await WebContext.EvaluateAsync<bool>("window._clicked"), Is.True);
    }

    [Test]
    public async Task Should_scroll_into_view_display_contents_with_a_child()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <div style="background:red;height:2000px">filler</div>
                Example text, and button here:
                <button style="display: contents" onclick="window._clicked=true;"><div>click me</div></button>
                """
            )
        );
        await Screen
            .GetByText("click me", exact: false)
            .TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(5) });
        Assert.That(await WebContext.EvaluateAsync<bool>("window._clicked"), Is.True);
    }

    [Test]
    public async Task Should_scroll_into_view_span_element()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <div id=big style="height: 10000px;"></div>
                <span id=small>foo</span>
                """
            )
        );
        await WebContext.Locator("#small").ScrollIntoViewAsync();
        Assert.That(await WebContext.EvaluateAsync<double>("() => window.scrollY"), Is.GreaterThan(9000));
    }

    [Test]
    public async Task Should_scroll_into_view_element_in_iframe()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.GotoAsync(
            Content(
                $"""
                <div id=big style="height: 10000px;"></div>
                <iframe src='{CROSS}/input/button.html'></iframe>
                """
            )
        );
        await WebContext
            .FrameLocator("iframe")
            .GetByRole("button")
            .TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(5) });
    }

    [Test]
    public async Task Should_scroll_instantly_on_retry_when_scroll_behavior_is_smooth()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <style>
                  html { scroll-behavior: smooth; }
                  body { margin: 0; }
                  .spacer { height: 2000px; }
                  #header { position: fixed; top: 0; left: 0; right: 0; bottom: 50px; background: rgba(0, 0, 0, 0.1); }
                  button { height: 30px; }
                </style>
                <div id="header"></div>
                <div class="spacer"></div>
                <button onclick="window.clicked = true">Target</button>
                <div class="spacer"></div>
                <script>
                  window.scrolls = [];
                  addEventListener('scroll', () => window.scrolls.push(window.scrollY));
                </script>
                """
            )
        );
        await WebContext.Locator("button").TapAsync();
        Assert.That(await WebContext.EvaluateAsync<bool>("window.clicked"), Is.True);
        var scrolls = await WebContext.EvaluateAsync<double[]>("() => window['scrolls']");
        Assert.That(scrolls!.Length, Is.LessThanOrEqualTo(2));
    }

    [TestCase("horizontal-tb")]
    [TestCase("vertical-rl")]
    public async Task A_click_below_a_scroll_pane_scrolls_it_only_down_when_the_target_already_fits_across(
        string writingMode
    )
    {
        var rows = string.Concat(
            Enumerable
                .Range(1, 12)
                .Select(index =>
                    $"<div class=row><span>Order {index}</span><button onclick=\"window.clicked = this.textContent\">Inspect {index}</button><span>Address</span></div>"
                )
        );
        await WebContext.GotoAsync(
            Content(
                $$"""
                <style>
                  #pane { width: 320px; height: 160px; overflow: auto; }
                  .row { display: grid; grid-template-columns: 160px 140px 240px; width: 540px; height: 40px; align-items: center; }
                  .row button { justify-self: start; writing-mode: {{writingMode}}; }
                </style>
                <div id=pane>{{rows}}</div>
                """
            )
        );
        await Screen.GetByRole("button", "Inspect 12").TapAsync();
        Assert.That(await WebContext.EvaluateAsync<string>("window.clicked"), Is.EqualTo("Inspect 12"));
        Assert.That(
            await WebContext.EvaluateAsync<double>("document.querySelector('#pane').scrollLeft"),
            Is.EqualTo(0)
        );
        Assert.That(await WebContext.EvaluateAsync<bool>("document.querySelector('#pane').scrollTop > 0"), Is.True);
    }
}
