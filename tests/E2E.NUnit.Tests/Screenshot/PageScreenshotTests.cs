// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using static E2E.NUnit.Tests.Helpers;
using static E2E.NUnit.Tests.Screenshot.Png;

namespace E2E.NUnit.Tests.Screenshot;

/// <summary>
/// <c>test.describe('page screenshot')</c> of upstream's <c>apps/testbed/tests/screenshot.e2e.ts</c> (Playwright's
/// <c>page-screenshot.spec.ts</c>), without its <c>mask option</c> describe (<see cref="PageScreenshotMaskOptionTests"/>). Playwright's
/// golden images belong to its own renderer, so, as upstream, a golden comparison becomes a check of the pixels it shows. Not ported, as
/// upstream: the tests of the <c>omitBackground</c>, <c>path</c>, <c>type</c>, <c>quality</c>,
/// <c>caret</c>, <c>animations</c> and <c>style</c> options (the port has none), the jpeg and webp tests (screenshots are PNG only),
/// should work for webgl and should capture css transform (golden only), should take fullPage screenshots and mask elements outside of
/// it (<c>Screen.ScreenshotAsync</c> has no <c>Mask</c>; <see cref="FullPageScreenshotTests"/> covers the masks), should take fullPage
/// screenshots during navigation and should throw if screenshot size is too large (as upstream), and the mask option test with an
/// element handle. Should run in parallel takes its three clips one at a time, as upstream: a test runs its steps one at a time.
/// </summary>
public sealed class PageScreenshotTests : ScreenshotTest
{
    [Test]
    public async Task Should_work()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var screenshot = Read(await Screen.ScreenshotAsync());
        Assert.That((screenshot.Width, screenshot.Height), Is.EqualTo((500, 500)));
        Assert.That(Rgb(screenshot, 0, 0), Is.EqualTo((169, 169, 169)));
        Assert.That(Near(Rgb(screenshot, 3, 3), (255, 204, 204)), Is.True);
        Assert.That(Near(Rgb(screenshot, 453, 453), (255, 204, 207)), Is.True);
    }

    [Test]
    public async Task Should_not_capture_blinking_caret_by_default()
    {
        await WebContext.GotoAsync(
            Content(
                $$"""
                <link rel=stylesheet href="{{CROSS}}/injectedstyle.css">
                <style>
                  div {
                    caret-color: #000 !important;
                  }
                </style>
                <div contenteditable="true"></div>
                """
            )
        );
        var div = WebContext.Locator("div");
        await div.PressSequentiallyAsync("foo bar");
        var box = (await div.BoundingBoxAsync())!;
        var screenshot = Crop(Read(await Screen.ScreenshotAsync()), box);
        for (var i = 0; i < 10; ++i)
        {
            await Task.Delay(150);
            var newScreenshot = Crop(Read(await Screen.ScreenshotAsync()), box);
            Assert.That(newScreenshot.AsSpan().SequenceEqual(screenshot), Is.True);
        }
    }

    [Test]
    public async Task Should_capture_blinking_caret_in_shadow_dom()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              class CustomElementContainer extends HTMLElement {
                #shadowRoot;
                constructor() {
                  super();
                  this.#shadowRoot = this.attachShadow({ mode: 'open' });
                  this.#shadowRoot.innerHTML = '<custom-element-input-wrapper><input type="text"/></custom-element-input-wrapper>';
                }
              }
              class CustomElementInputWrapper extends HTMLElement {
                #shadowRoot;
                constructor() {
                  super();
                  this.#shadowRoot = this.attachShadow({ mode: 'open' });
                  this.#shadowRoot.innerHTML = '<style>:host { all: initial; }</style><slot/>';
                }
              }
              customElements.define('custom-element-input-wrapper', CustomElementInputWrapper);
              customElements.define('custom-element-container', CustomElementContainer);

              const container = document.createElement('custom-element-container');
              document.body.appendChild(container);
            }
            """
        );

        var input = WebContext.Locator("input");
        await input.FocusAsync();

        var box = (await input.BoundingBoxAsync())!;
        var screenshot = Crop(Read(await Screen.ScreenshotAsync()), box);
        var hasDifferentScreenshots = false;
        for (var i = 0; !hasDifferentScreenshots && i < 10; ++i)
        {
            await Task.Delay(150);
            var newScreenshot = Crop(Read(await Screen.ScreenshotAsync()), box);
            hasDifferentScreenshots = !newScreenshot.AsSpan().SequenceEqual(screenshot);
        }

        Assert.That(hasDifferentScreenshots, Is.False);
    }

    [Test]
    public async Task Should_work_for_canvas()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/screenshots/canvas.html");
        var screenshot = Read(await Screen.ScreenshotAsync());
        Assert.That(Rgb(screenshot, 8 + 30, 8 + 30), Is.EqualTo((0, 0, 0)));
        Assert.That(Rgb(screenshot, 8 + 120, 8 + 120), Is.EqualTo((0, 0, 0)));
        Assert.That(Rgb(screenshot, 8 + 60, 8 + 60), Is.EqualTo((255, 255, 255)));
        Assert.That(Rgb(screenshot, 8 + 75, 8 + 75), Is.EqualTo((255, 255, 255)));
        Assert.That(Rgb(screenshot, 8 + 140, 8 + 140), Is.EqualTo((255, 255, 255)));
    }

    [Test]
    public async Task Should_capture_canvas_changes()
    {
        await WebContext.GotoAsync(Content("<canvas></canvas>"));
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              const canvas = document.querySelector('canvas');
              canvas.width = 600;
              canvas.height = 600;
            }
            """
        );

        // Draws the horizontal line of step, 100 pixels below the one before.
        async Task AddLine(int step) =>
            await WebContext.EvaluateAsync<object>(
                """
                (n) => {
                  const canvas = document.querySelector('canvas');
                  const ctx = canvas.getContext('2d');
                  ctx.lineWidth = 1;
                  ctx.beginPath();
                  ctx.moveTo(0, n * 100);
                  ctx.lineTo(300, n * 100);
                  ctx.stroke();
                }
                """,
                step
            );

        // Whether the line of step shows in screenshot: the canvas sits at the body margin, 8 pixels in.
        static bool HasLine(Internal.RgbaImage screenshot, int step)
        {
            var y = 8 + (step * 100);
            return new[] { y - 1, y }.Any(row => row >= 8 && Rgb(screenshot, 8 + 150, row).R < 200);
        }

        for (var i = 0; i < 3; i++)
        {
            await AddLine(i);
            await Task.Delay(100);
            var screenshot = Read(await Screen.ScreenshotAsync());
            for (var step = 0; step < 3; step++)
            {
                Assert.That(HasLine(screenshot, step), Is.EqualTo(step <= i));
            }
        }
    }

    [Test]
    public async Task Should_work_for_translateZ()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/screenshots/translateZ.html");
        var screenshot = Read(await Screen.ScreenshotAsync());
        Assert.That(Rgb(screenshot, 120, 120), Is.EqualTo((255, 0, 0)));
        Assert.That(Rgb(screenshot, 175, 175), Is.EqualTo((0, 128, 0)));
        Assert.That(Rgb(screenshot, 230, 230), Is.EqualTo((0, 128, 0)));
        Assert.That(Rgb(screenshot, 300, 300), Is.EqualTo((255, 255, 255)));
    }

    [Test]
    public async Task Should_work_while_navigating()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/redirectloop1.html");
        for (var i = 0; i < 10; i++)
        {
            var screenshot = Read(await Screen.ScreenshotAsync());
            Assert.That((screenshot.Width, screenshot.Height), Is.EqualTo((500, 500)));
        }
    }

    [Test]
    public async Task Should_work_with_iframe_in_shadow()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid-iframe-in-shadow.html");
        await Expect.That(WebContext.FrameLocator("iframe").Locator("div").First()).ToBeVisibleAsync();
        var screenshot = Read(await Screen.ScreenshotAsync());
        Assert.That(Near(Rgb(screenshot, 3, 3), (255, 204, 204)), Is.True);
        Assert.That(Rgb(screenshot, 400, 400), Is.EqualTo((255, 255, 255)));
    }

    [Test]
    public async Task Should_not_issue_resize_event()
    {
        await WebContext.GotoAsync("/grid.html");
        await WebContext.EvaluateAsync<object>(
            "() => { window.__resized = false; window.addEventListener('resize', () => { window.__resized = true; }); }"
        );
        await Screen.ScreenshotAsync();
        Assert.That(await WebContext.EvaluateAsync<bool>("window.__resized"), Is.False);
    }

    [Test]
    public async Task Should_work_with_Array_deleted()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        await WebContext.EvaluateAsync<object>("() => { delete window.Array; }");
        var screenshot = Read(await Screen.ScreenshotAsync());
        Assert.That((screenshot.Width, screenshot.Height), Is.EqualTo((500, 500)));
        Assert.That(Near(Rgb(screenshot, 3, 3), (255, 204, 204)), Is.True);
    }

    [Test]
    public async Task Should_clip_rect()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var clip = new ScreenshotClip(50, 100, 150, 100);
        var screenshot = Read(await Screen.ScreenshotAsync(new AppScreenshotOptions { Clip = clip }));
        Assert.That((screenshot.Width, screenshot.Height), Is.EqualTo((150, 100)));
        var expected = Crop(Read(await Screen.ScreenshotAsync()), new BoundingBox(50, 100, 150, 100));
        Assert.That(Crop(screenshot, new BoundingBox(0, 0, 150, 100)).AsSpan().SequenceEqual(expected), Is.True);
    }

    [Test]
    public async Task Should_clip_rect_with_fullPage()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var clip = new ScreenshotClip(50, 100, 150, 100);
        var unscrolled = Crop(Read(await Screen.ScreenshotAsync()), new BoundingBox(50, 100, 150, 100));
        await WebContext.EvaluateAsync<object>("() => window.scrollBy(150, 200)");
        var screenshot = Read(await Screen.ScreenshotAsync(new AppScreenshotOptions { FullPage = true, Clip = clip }));
        Assert.That((screenshot.Width, screenshot.Height), Is.EqualTo((150, 100)));
        Assert.That(Crop(screenshot, new BoundingBox(0, 0, 150, 100)).AsSpan().SequenceEqual(unscrolled), Is.True);
    }

    [Test]
    public async Task Should_clip_elements_to_the_viewport()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var screenshot = Read(
            await Screen.ScreenshotAsync(new AppScreenshotOptions { Clip = new ScreenshotClip(50, 450, 1000, 100) })
        );
        Assert.That((screenshot.Width, screenshot.Height), Is.EqualTo((450, 50)));
        var expected = Crop(Read(await Screen.ScreenshotAsync()), new BoundingBox(50, 450, 450, 50));
        Assert.That(Crop(screenshot, new BoundingBox(0, 0, 450, 50)).AsSpan().SequenceEqual(expected), Is.True);
    }

    [Test]
    public async Task Should_throw_on_clip_outside_the_viewport()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Screen.ScreenshotAsync(new AppScreenshotOptions { Clip = new ScreenshotClip(50, 650, 100, 100) })
        );
        Assert.That(error!.Code, Is.EqualTo("INVALID_ARGUMENT"));
        Assert.That(error.Message, Does.Contain("is outside the 500x500 viewport"));
    }

    [Test]
    public async Task Should_throw_on_a_negative_clip_size()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Screen.ScreenshotAsync(new AppScreenshotOptions { Clip = new ScreenshotClip(50, 50, -100, 100) })
        );
        Assert.That(error!.Code, Is.EqualTo("INVALID_ARGUMENT"));
        Assert.That(error.Message, Does.Contain("with a width and height above 0, got -100x100"));
    }

    [Test]
    public async Task Should_run_in_parallel()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var screenshots = new List<RgbaImage>();
        for (var i = 0; i < 3; ++i)
        {
            screenshots.Add(
                Read(
                    await Screen.ScreenshotAsync(
                        new AppScreenshotOptions { Clip = new ScreenshotClip(50 * i, 0, 50, 50) }
                    )
                )
            );
        }

        var viewport = Read(await Screen.ScreenshotAsync());
        for (var i = 0; i < screenshots.Count; i++)
        {
            Assert.That(
                Crop(screenshots[i], new BoundingBox(0, 0, 50, 50))
                    .AsSpan()
                    .SequenceEqual(Crop(viewport, new BoundingBox(50 * i, 0, 50, 50))),
                Is.True
            );
        }
    }

    [Test]
    public async Task Should_take_fullPage_screenshots()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var height = await WebContext.EvaluateAsync<int>("() => document.documentElement.scrollHeight");
        Assert.That(height, Is.GreaterThan(500));
        var screenshot = Read(await Screen.ScreenshotAsync(new AppScreenshotOptions { FullPage = true }));
        Assert.That((screenshot.Width, screenshot.Height), Is.EqualTo((500, height)));
        foreach (var top in new[] { 0, height - 500 })
        {
            await WebContext.EvaluateAsync<object>($"() => window.scrollTo(0, {top})");
            var shown = Crop(Read(await Screen.ScreenshotAsync()), new BoundingBox(0, 0, 500, 500));
            Assert.That(Crop(screenshot, new BoundingBox(0, top, 500, 500)).AsSpan().SequenceEqual(shown), Is.True);
        }
    }

    [Test]
    public async Task Should_restore_viewport_after_fullPage_screenshot()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        await Screen.ScreenshotAsync(new AppScreenshotOptions { FullPage = true });
        Assert.That(
            await WebContext.EvaluateAsync<int[]>("() => [window.innerWidth, window.innerHeight]"),
            Is.EqualTo(new[] { 500, 500 })
        );
    }
}
