// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.Screenshot;

/// <summary>
/// <c>test.describe('mask option')</c>, inside <c>page screenshot</c>, of upstream's <c>apps/testbed/tests/screenshot.e2e.ts</c>
/// (Playwright's <c>page-screenshot.spec.ts</c>). A <c>mask</c> is the <c>ToHaveScreenshotAsync</c> option, compared against the same
/// viewport with boxes of the mask color painted over the masked elements. Not ported, as upstream: mask option should work with
/// elementhandle (element handles), and should hide and remove elements based on attr (no <c>style</c> option).
/// </summary>
public sealed class PageScreenshotMaskOptionTests : ScreenshotTest
{
    [Test]
    public async Task Should_work()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        await StoreMaskedReferenceAsync("mask-should-work", [new MaskTarget("div", 5)]);
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                "mask-should-work",
                new ScreenshotOptions { Mask = [WebContext.Locator("div").Nth(5)] }
            );
    }

    [Test]
    public async Task Should_work_with_locator()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var bodyLocator = WebContext.Locator("body");
        var body = await bodyLocator.BoundingBoxAsync();
        await StoreMaskedReferenceAsync(
            "mask-should-work-with-locator",
            [new MaskTarget("div", 5)],
            region: new AppScreenshotOptions
            {
                FullPage = true,
                Clip = new ScreenshotClip(body!.X, body.Y, body.Width, body.Height),
            }
        );
        await Expect
            .That(bodyLocator)
            .ToHaveScreenshotAsync(
                "mask-should-work-with-locator",
                new ScreenshotOptions { Mask = [WebContext.Locator("div").Nth(5)] }
            );
    }

    [Test]
    public async Task Should_mask_multiple_elements()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        await StoreMaskedReferenceAsync(
            "should-mask-multiple-elements",
            [new MaskTarget("div", 5), new MaskTarget("div", 12)]
        );
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                "should-mask-multiple-elements",
                new ScreenshotOptions { Mask = [WebContext.Locator("div").Nth(5), WebContext.Locator("div").Nth(12)] }
            );
    }

    [Test]
    public async Task Should_mask_inside_iframe()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        await AttachFrameAsync("frame1", $"{PREFIX}/grid.html");
        await AddStyleTagAsync("iframe { border: none; }");
        await StoreMaskedReferenceAsync(
            "should-mask-inside-iframe",
            [new MaskTarget("div", 5), new MaskTarget("div", 12, Frame: "#frame1")]
        );
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                "should-mask-inside-iframe",
                new ScreenshotOptions
                {
                    Mask =
                    [
                        WebContext.Locator("div").Nth(5),
                        WebContext.FrameLocator("#frame1").Locator("div").Nth(12),
                    ],
                }
            );
    }

    [Test]
    public async Task Should_mask_in_parallel()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/empty.html");
        await AttachFrameAsync("frame1", $"{PREFIX}/grid.html");
        await AttachFrameAsync("frame2", $"{PREFIX}/grid.html");
        await AddStyleTagAsync("iframe { border: none; }");
        await StoreMaskedReferenceAsync("should-mask-in-parallel-1", [new MaskTarget("div", 1, Frame: "#frame1")]);
        await StoreMaskedReferenceAsync("should-mask-in-parallel-2", [new MaskTarget("div", 3, Frame: "#frame2")]);
        var results = new[]
        {
            Record(() =>
                Expect
                    .That(Screen)
                    .ToHaveScreenshotAsync(
                        "should-mask-in-parallel-1",
                        new ScreenshotOptions { Mask = [WebContext.FrameLocator("#frame1").Locator("div").Nth(1)] }
                    )
            ),
            Record(() =>
                Expect
                    .That(Screen)
                    .ToHaveScreenshotAsync(
                        "should-mask-in-parallel-2",
                        new ScreenshotOptions { Mask = [WebContext.FrameLocator("#frame2").Locator("div").Nth(3)] }
                    )
            ),
        };
        foreach (var result in await Task.WhenAll(results))
        {
            if (result is not null)
            {
                throw result;
            }
        }
    }

    [Test]
    public async Task Should_remove_mask_after_screenshot()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        var screenshot1 = await File.ReadAllBytesAsync(await Screen.ScreenshotAsync());
        await StoreMaskedReferenceAsync("should-remove-mask-after-screenshot", [new MaskTarget("div", 1)]);
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                "should-remove-mask-after-screenshot",
                new ScreenshotOptions { Mask = [WebContext.Locator("div").Nth(1)] }
            );
        var screenshot2 = await File.ReadAllBytesAsync(await Screen.ScreenshotAsync());
        Assert.That(screenshot1.AsSpan().SequenceEqual(screenshot2), Is.True);
    }

    [Test]
    public async Task Should_work_when_subframe_has_stalled_navigation()
    {
        var routed = Deferred();
        var released = Deferred();
        await WebContext.RouteAsync("**/subframe.html", async route =>
        {
            routed.TrySetResult();
            await released.Task;
            await route.FulfillAsync(new RouteFulfillResponse { Body = "" });
        });

        await WebContext.GotoAsync(Content("<iframe></iframe>"));
        await StoreReferenceAsync("mask-stalled-subframe");
        await WebContext.GotoAsync(
            Content("<iframe src='/subframe.html'></iframe>"),
            new GotoOptions { WaitUntil = GotoWaitUntil.DomContentLoaded }
        );
        await routed.Task;

        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                "mask-stalled-subframe",
                new ScreenshotOptions { Mask = [WebContext.Locator("non-existent")] }
            );
        released.TrySetResult();
        await Expect.That(WebContext.FrameLocator("iframe").Locator("body")).ToBeAttachedAsync();
    }

    [Test]
    public async Task Should_work_when_subframe_used_document_open_after_a_weird_url()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              const iframe = document.createElement('iframe');
              iframe.src = 'javascript:hi';
              document.body.appendChild(iframe);
              iframe.contentDocument.open();
              iframe.contentDocument.write('Hello');
              iframe.contentDocument.close();
            }
            """
        );
        await StoreReferenceAsync("mask-document-open");
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                "mask-document-open",
                new ScreenshotOptions { Mask = [WebContext.Locator("non-existent")] }
            );
    }

    [Test]
    public async Task Should_work_when_mask_color_is_not_pink_F0F()
    {
        await WebContext.SetViewportAsync(500, 500);
        await WebContext.GotoAsync("/grid.html");
        await StoreMaskedReferenceAsync("mask-color-should-work", [new MaskTarget("div", 5)], "#00ff00");
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                "mask-color-should-work",
                new ScreenshotOptions { Mask = [WebContext.Locator("div").Nth(5)], MaskColor = "#00FF00" }
            );
    }
}
