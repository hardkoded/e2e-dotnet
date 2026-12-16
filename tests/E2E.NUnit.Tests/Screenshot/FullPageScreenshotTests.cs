// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.NUnit.Tests.Helpers;
using static E2E.NUnit.Tests.Screenshot.Png;

namespace E2E.NUnit.Tests.Screenshot;

/// <summary>
/// <c>test.describe('full page screenshot')</c> of upstream's <c>apps/testbed/tests/screenshot.e2e.ts</c>: the whole page masks every
/// password field on it, a full-page <c>ToHaveScreenshotAsync</c> puts its masks where they sit on the page however far it is scrolled, and a
/// clip past the end of the page is refused.
/// </summary>
public sealed class FullPageScreenshotTests : ScreenshotTest
{
    [Test]
    public async Task Masks_a_password_field_below_the_viewport()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync(
            Content(
                """
                <style>body { margin: 0; } input { position: absolute; top: 900px; left: 0; width: 200px; height: 40px; background: white; border: 0; }</style>
                <div style="height: 1200px;"></div>
                <input type="password" value="hunter2">
                """
            )
        );
        var screenshot = Read(await Screen.ScreenshotAsync(new AppScreenshotOptions { FullPage = true }));
        Assert.That(screenshot.Height, Is.EqualTo(1200));
        Assert.That(Rgb(screenshot, 100, 920), Is.EqualTo((0, 0, 0)));
        Assert.That(Rgb(screenshot, 100, 960), Is.EqualTo((255, 255, 255)));
    }

    [Test]
    public async Task Compares_the_whole_page_masks_where_they_sit_on_it_however_far_it_is_scrolled()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");

        // The boxes take the page's own coordinates, so the reference holds wherever the page is scrolled.
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              for (const index of [5, 144]) {
                const rect = document.querySelectorAll('.box')[index].getBoundingClientRect();
                const box = document.createElement('div');
                box.setAttribute('data-test-mask', '');
                box.style.cssText = 'position: absolute; z-index: 2147483647; background: #ff00ff;';
                box.style.left = (rect.left + window.scrollX) + 'px';
                box.style.top = (rect.top + window.scrollY) + 'px';
                box.style.width = rect.width + 'px';
                box.style.height = rect.height + 'px';
                document.documentElement.appendChild(box);
              }
            }
            """
        );
        await StoreReferenceAsync("full-page-masks", new AppScreenshotOptions { FullPage = true });
        await WebContext.EvaluateAsync<object>(
            "() => { for (const box of document.querySelectorAll('[data-test-mask]')) box.remove(); }"
        );
        await WebContext.EvaluateAsync<object>("() => window.scrollTo(0, 300)");
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                "full-page-masks",
                new ScreenScreenshotOptions
                {
                    FullPage = true,
                    Mask = [WebContext.Locator(".box").Nth(5), WebContext.Locator(".box").Nth(144)],
                }
            );
    }

    [Test]
    public async Task Refuses_a_clip_past_the_end_of_the_page()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Screen.ScreenshotAsync(
                new AppScreenshotOptions { FullPage = true, Clip = new ScreenshotClip(0, 100_000, 10, 10) }
            )
        );
        Assert.That(error!.Code, Is.EqualTo("INVALID_ARGUMENT"));
        Assert.That(error.Message, Does.Contain("is outside the page"));
    }

    [Test]
    public async Task Compares_a_clip_of_the_page_below_the_viewport()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var clip = new ScreenshotClip(50, 700, 200, 100);
        await StoreReferenceAsync("full-page-clip", new AppScreenshotOptions { FullPage = true, Clip = clip });
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync("full-page-clip", new ScreenScreenshotOptions { FullPage = true, Clip = clip });
        Assert.That(await WebContext.EvaluateAsync<int>("() => window.scrollY"), Is.EqualTo(0));
    }
}
