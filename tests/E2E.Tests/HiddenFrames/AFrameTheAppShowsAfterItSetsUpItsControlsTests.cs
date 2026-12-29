// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.HiddenFrames;

/// <summary>Upstream's <c>describe.each</c> 'a frame the app shows after it sets up its controls, in $name' of <c>hidden-frames.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class AFrameTheAppShowsAfterItSetsUpItsControlsTests
{
    private const string ShownLater = """
        <!doctype html>
        <iframe hidden srcdoc="<label><input type=checkbox checked> Save card</label><button class=pay hidden onclick=&quot;parent.paid = 'preview'&quot;>Preview</button><button onclick=&quot;parent.paid = 'pay'&quot;>Pay</button>"></iframe>
        <button onclick="setTimeout(ready, 300)">Continue</button>
        <script>
          function ready() {
            const frame = document.querySelector('iframe');
            const [preview, pay] = frame.contentDocument.querySelectorAll('button');
            frame.contentDocument.querySelector('input').checked = false;
            preview.classList.remove('pay');
            pay.classList.add('pay');
            frame.hidden = false;
          }
        </script>
        """;

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(
        BrowserName.Firefox,
        Skip = "Upstream skips the row when Firefox is not installed; this machine has no Firefox."
    )]
    public async Task Waits_for_the_frame_to_show_before_a_check_or_a_click_acts_inside_it(BrowserName browser)
    {
        using var site = await TinySite.StartAsync(ShownLater);
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { Headless = true, BrowserName = browser })
                ),
                HookApp = HookApps.At(site.Url),
                Model = new ScriptedModel(_ => throw new InvalidOperationException("no model call expected")),
                BaseUrl = site.Url,
                TestTitle = "hidden frames > a frame the app shows after it sets up its controls",
                ActionTimeout = TimeSpan.FromSeconds(10),
            }
        );
        var screen = session.Screen;
        await screen.NavigateAsync("/");
        await screen.GetByRole("button", "Continue").ClickAsync();
        var box = session.Web().FrameLocator("iframe").Locator("input");
        await box.CheckAsync();
        await box.WaitForAsync();
        Assert.True(await box.IsCheckedAsync());
        await screen.NavigateAsync("/");
        await screen.GetByRole("button", "Continue").ClickAsync();
        await session.Web().FrameLocator("iframe").Locator(".pay").ClickAsync();
        Assert.Equal("pay", await session.Web().EvaluateAsync<string>("() => window.paid"));
        session.Complete(null);
    }
}
