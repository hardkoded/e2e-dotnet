// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.LocatorMisc2;

/// <summary>
/// <c>test.describe('locator misc 2')</c> of upstream's <c>apps/testbed/tests/locator-misc-2.e2e.ts</c> (Playwright's
/// <c>locator-misc-2.spec.ts</c>). <c>scrollIntoViewIfNeeded</c> is <c>ScrollIntoViewAsync</c>, and an element's own <c>evaluate</c>
/// is a page <c>EvaluateAsync</c>. Not ported, as upstream: should select textarea (no selectText), should type (deprecated; its
/// replacement, pressSequentially, is ported), should take screenshot (Playwright's own golden image), should combine visible with
/// other selectors (<c>&gt;&gt; visible=true</c> chains), should support filter(visible), should support visible(), and
/// Locator.locator() and FrameLocator.locator() should accept locator (no <c>locator(locator)</c>).
/// </summary>
public sealed class LocatorMisc2Tests : PlaywrightTest
{
    [Test]
    public async Task Should_press_smoke()
    {
        await WebContext.GotoAsync(Content("<input type='text' />"));
        await WebContext.Locator("input").PressAsync("h");
        Assert.That(
            await WebContext.EvaluateAsync<string>("() => document.querySelector('input').value"),
            Is.EqualTo("h")
        );
    }

    [Test]
    public async Task Should_scroll_into_view()
    {
        await WebContext.GotoAsync("/offscreenbuttons.html");
        const string Overflow = "(id) => document.getElementById(id).getBoundingClientRect().right - window.innerWidth";
        for (var i = 0; i < 11; ++i)
        {
            var before = await WebContext.EvaluateAsync<double>(Overflow, $"btn{i}");
            Assert.That(before, Is.EqualTo(10 * i));
            await WebContext.Locator($"#btn{i}").ScrollIntoViewAsync();
            var after = await WebContext.EvaluateAsync<double>(Overflow, $"btn{i}");
            Assert.That(after <= 0, Is.True);
            await WebContext.EvaluateAsync<object>("() => window.scrollTo(0, 0)");
        }
    }

    [Test]
    public async Task Should_scroll_zero_sized_element_into_view()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <style>
                  html,body { margin: 0; padding: 0; }
                  ::-webkit-scrollbar { display: none; }
                  * { scrollbar-width: none; }
                </style>
                <div style="height: 2000px; text-align: center; border: 10px solid blue;">
                  <h1>SCROLL DOWN</h1>
                </div>
                <div id=lazyload style="font-size:75px; background-color: green;"></div>
                <script>
                  const lazyLoadElement = document.querySelector('#lazyload');
                  const observer = new IntersectionObserver((entries) => {
                    if (entries.some(entry => entry.isIntersecting)) {
                      lazyLoadElement.textContent = 'LAZY LOADED CONTENT';
                      lazyLoadElement.style.height = '20px';
                      observer.disconnect();
                    }
                  });
                  observer.observe(lazyLoadElement);
                </script>
                """
            )
        );
        Assert.That(
            await WebContext.Locator("#lazyload").BoundingBoxAsync(),
            Is.EqualTo(new BoundingBox(0, 2020, 1280, 0))
        );
        await WebContext.Locator("#lazyload").ScrollIntoViewAsync();
        await Expect.That(WebContext.Locator("#lazyload")).ToHaveTextAsync("LAZY LOADED CONTENT");
        Assert.That(
            await WebContext.Locator("#lazyload").BoundingBoxAsync(),
            Is.EqualTo(new BoundingBox(0, 720, 1280, 20))
        );
    }

    [Test]
    public async Task Should_pressSequentially()
    {
        await WebContext.GotoAsync(Content("<input type='text' />"));
        await WebContext.Locator("input").PressSequentiallyAsync("hello");
        Assert.That(
            await WebContext.EvaluateAsync<string>("() => document.querySelector('input').value"),
            Is.EqualTo("hello")
        );
    }

    [Test]
    public async Task Should_return_bounding_box()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var element = WebContext.Locator(".box:nth-of-type(13)");
        var box = await element.BoundingBoxAsync();
        Assert.That(box, Is.EqualTo(new BoundingBox(100, 50, 50, 50)));
    }

    [Test]
    public async Task Should_waitFor()
    {
        await WebContext.GotoAsync(Content("<div></div>"));
        var locator = WebContext.Locator("span");
        var promise = locator.WaitForAsync();
        await WebContext.EvaluateAsync<object>(
            "() => { document.querySelector('div').innerHTML = '<span>target</span>'; }"
        );
        await promise;
        await Expect.That(locator).ToHaveTextAsync("target");
    }

    [Test]
    public async Task Should_waitFor_hidden()
    {
        await WebContext.GotoAsync(Content("<div><span>target</span></div>"));
        var locator = WebContext.Locator("span");
        var promise = locator.WaitForAsync(new LocatorWaitForOptions { State = WaitForState.Hidden });
        await WebContext.EvaluateAsync<object>("() => { document.querySelector('div').innerHTML = ''; }");
        await promise;
    }

    // Upstream: { fail: 'locators resolve in Playwright\'s main world, which a page that replaces `Map` breaks; Playwright resolves its own in a
    // utility world, but e2e\'s closed-shadow reach and locate reads need the main world' }. In the port, `EvaluateAsync` works on that page
    // and the locator fails with `EVALUATE_FAILED`.
    [Test]
    public async Task Locator_count_should_work_with_deleted_Map_in_main_world()
    {
        await ExpectedToFailAsync("the page deleted or replaced a JavaScript built-in", async () =>
        {
            await WebContext.GotoAsync("/empty.html");
            await WebContext.EvaluateAsync<object>("() => { window.Map = 1; }");
            await WebContext.Locator("#searchResultTableDiv .x-grid3-row").CountAsync();
            await Expect.That(WebContext.Locator("#searchResultTableDiv .x-grid3-row")).ToHaveCountAsync(0);
        });
    }

    [Test]
    public async Task Should_fill_programmatically_enabled_textarea()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <button>Enable</button>
                <form>
                  <textarea id="text" disabled></textarea>
                </form>
                <script>
                  document.querySelector('button').addEventListener('click', () => {
                    document.querySelector('#text').disabled = false;
                  });
                </script>
                """
            )
        );
        await WebContext.Locator("button").ClickAsync();
        await WebContext.Locator("#text").FillAsync("Hello");
        await Expect.That(WebContext.Locator("#text")).ToHaveValueAsync("Hello");
    }

    // Playwright throws on 'ё' and '😊' too. The e2e key grammar takes any single character, so in Chromium the web engine presses the
    // ones Playwright has no key for.
    [Test]
    public async Task Press_should_throw_on_unknown_keys_and_type_characters_off_the_US_layout()
    {
        await WebContext.GotoAsync(Content("<input type='text' />"));
        var locator = Screen.GetByRole("textbox");
        var error = await Assert.CatchAsync(() => locator.PressAsync("NotARealKey"));
        Assert.That(error!.Message, Does.Contain("NotARealKey"));
        await locator.PressAsync("ё");
        await locator.PressAsync("😊");
        await Expect.That(locator).ToHaveValueAsync("ё😊");
    }
}
